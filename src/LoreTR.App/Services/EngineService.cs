using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using LoreTR.Core;
using LoreTR.Fonts;
using LoreTR.GameData;
using LoreTR.GameDetection;
using LoreTR.PatchEngine;

namespace LoreTR.App.Services;

/// <summary>Kullanıcı ayarları (%LOCALAPPDATA%\LoreTR\settings.json).</summary>
public sealed class AppSettings
{
    public string? GameDir { get; set; }
    /// <summary>Eşya, silah, zırh ve yetenek adları Türkçe mi (false = orijinal adlar, "Souls Klasik").</summary>
    public bool NamesTurkish { get; set; } = true;
    /// <summary>Shadow of the Erdtree metinleri Türkçe (DLC kuruluysa).</summary>
    public bool Sote { get; set; } = true;
    /// <summary>"game" (oyunun kendi fontu), "system" (Windows'taki yazı tipi) ya da "file" (kullanıcının seçtiği dosya).</summary>
    public string FontKind { get; set; } = "game";
    public string? FontFamily { get; set; }
    public string? FontFile { get; set; }
    /// <summary>Yazı boyutu yüzdesi (80–120).</summary>
    public int FontScale { get; set; } = 100;

    // Gizli ayarlar (arayüzde yok)
    public bool DesktopShortcut { get; set; } = true;
    /// <summary>İncelenmemiş (taslak) çevirileri de kur. Paketteki her şey şu an taslak olduğundan açık.</summary>
    public bool AllowDrafts { get; set; } = true;
    public string? UpdateUrl { get; set; }
    /// <summary>"Çeviri hatası bildir" penceresinde raporun nereye iletileceği (ör. e-posta ya da Discord adresi); boşsa gösterilmez.</summary>
    public string? ReportContact { get; set; }
    /// <summary>Formspree public form endpoint (örn. https://formspree.io/f/abcxyz). Form ID is public, not a secret.</summary>
    public string? ReportEndpoint { get; set; } = FeedbackConfig.FormspreeEndpoint;
    /// <summary>Eski sürümlerden kalan profil adı; ilk açılışta <see cref="NamesTurkish"/>'e çevrilir.</summary>
    public string? ActiveProfile { get; set; }
}

/// <summary>
/// Arayüz ile LoreTR.PatchEngine arasındaki tek kapı. Bütün durum gerçek motordan okunur; sahte veri yoktur.
/// Uzun işlemler arka planda (Task.Run) çalışır.
/// </summary>
public sealed class EngineService
{
    public LoreTrPaths Paths { get; }
    public Installer Installer { get; }
    public AppSettings Settings { get; private set; } = new();
    public GameInstall? Game { get; private set; }
    public string? GameProblem { get; private set; }
    public List<TranslationPack> Packs { get; private set; } = [];
    public ObservableCollection<string> LogLines { get; } = [];
    public string Version { get; } = typeof(EngineService).Assembly.GetName().Version?.ToString(3) ?? "?";

    public EngineService(string? root = null)
    {
        Paths = new LoreTrPaths(root);
        Installer = new Installer(Paths);
        LoadSettings();
    }

    // ---------------------------------------------------------------- günlük
    public string LogFile => Path.Combine(Paths.Logs, $"loretr-{DateTime.Now:yyyyMMdd}.log");

    private static readonly string UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>SECURITY §10: günlükte Windows kullanıcı klasörü → %USERPROFILE%, SteamID64 → &lt;SteamID&gt;.</summary>
    public static string Mask(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        s = s.Replace(UserProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase)
             .Replace(UserProfile.Replace('\\', '/'), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        return System.Text.RegularExpressions.Regex.Replace(s, @"7656119\d{10}", "<SteamID>");
    }

    public void Log(string line)
    {
        string l = $"{DateTime.Now:HH:mm:ss}  {Mask(line)}";
        try { Directory.CreateDirectory(Paths.Logs); File.AppendAllText(LogFile, l + Environment.NewLine); } catch { /* günlük yazılamazsa uygulama durmasın */ }
        void Add() { LogLines.Add(l); while (LogLines.Count > 300) LogLines.RemoveAt(0); }
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess()) d.Invoke(Add); else Add();
    }

    // ---------------------------------------------------------------- ayarlar
    private string SettingsPath => Path.Combine(Paths.Root, "settings.json");

    public void LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath)) Settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), Json.Pretty) ?? new();
        }
        catch (Exception ex) { Log("Ayarlar okunamadı, varsayılanlar kullanılıyor: " + ex.Message); Settings = new(); }
        if (Settings.ActiveProfile != null)
        {
            // 0.6 → 0.7: profil sistemi kaldırıldı; yalnızca "isimler Türkçe mi" seçimi kaldı
            Settings.NamesTurkish = Settings.ActiveProfile != "Souls Klasik";
            Settings.ActiveProfile = null;
            TrySave();
        }
        Settings.FontScale = Math.Clamp(Settings.FontScale, 80, 120);
    }

    public void SaveSettings() => Installer.AtomicWrite(SettingsPath, JsonSerializer.Serialize(Settings, Json.Pretty));
    private void TrySave() { try { SaveSettings(); } catch { /* ilk açılışta klasör yoksa sonra yazılır */ } }

    // ---------------------------------------------------------------- algılama ve paketler
    public void Detect()
    {
        string why;
        Game = Settings.GameDir is { Length: > 0 } dir ? GameDetector.FromFolder(dir, out why) : GameDetector.Detect(out why);
        GameProblem = Game == null ? why : null;
        _gameFonts.Clear();
        Log(Game != null ? $"Oyun bulundu: {Game.GameDir} (exe {Game.ExeVersion}, SotE {(Game.HasSote ? "var" : "yok")})" : "Oyun bulunamadı: " + why);
    }

    /// <summary>Paket arama sırası: LoreTR\packs (güncellemeyle gelen) → uygulama klasörü\packs → geliştirici deposu.</summary>
    public void LoadPacks()
    {
        var candidates = new List<string> { Path.Combine(Paths.Root, "packs"), Path.Combine(AppContext.BaseDirectory, "packs") };
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            candidates.Add(Path.Combine(d.FullName, "translations", "eldenring", "packs"));
        var byId = new Dictionary<string, (TranslationPack Pack, string Dir)>();
        foreach (string c in candidates.Where(Directory.Exists))
            foreach (string d in Directory.GetDirectories(c).Where(x => !Path.GetFileName(x).StartsWith('.') && File.Exists(Path.Combine(x, "pack.json"))))
            {
                try
                {
                    var pk = TranslationPack.Load(d);
                    if (!byId.ContainsKey(pk.Info.Id)) byId[pk.Info.Id] = (pk, c);
                }
                catch (Exception ex) { Log($"Paket okunamadı ({d}): {ex.Message}"); }
            }
        Packs = byId.Values.Select(v => v.Pack).OrderBy(p => p.Info.Id).ToList();
        Log(Packs.Count == 0 ? "Çeviri paketi bulunamadı." : "Paketler: " + string.Join(", ", byId.Select(kv => $"{kv.Key} {kv.Value.Pack.Info.Version} ({Mask(kv.Value.Dir)})")));
    }

    public async Task RefreshAllAsync() => await Task.Run(() => { Detect(); LoadPacks(); });

    // ---------------------------------------------------------------- seçimler → profil ve yazı tipi
    /// <summary>Ayarlardan kurulum profili: isimler Türkçe/orijinal, SotE açık/kapalı.</summary>
    public PatchProfile CurrentProfile()
    {
        // DLC (Shadow of the Erdtree) ayrı bir seçenek değildir: kuruluysa her zaman aynı isim seçimini izler (paket "auto").
        return Settings.NamesTurkish ? PatchProfile.TamTurkce() : PatchProfile.SoulsKlasik();
    }

    /// <summary>Seçili yazı tipini açar (arka plan iş parçacığında çağrılır). null = oyunun kendi fontu.</summary>
    public IGameFont? OpenFont() => Settings.FontKind switch
    {
        "system" when Settings.FontFamily is { } fam => WindowsFont.FromSystem(fam),
        "file" when Settings.FontFile is { } file => WindowsFont.FromFile(file),
        _ => null,
    };

    public double FontScale => Settings.FontScale / 100.0;

    /// <summary>Seçili yazı tipinin anahtarı (derlemedeki ile karşılaştırılır). Dosya yazı tipinde içerik özeti de vardır.</summary>
    public string CurrentFontKey()
    {
        string? key = Settings.FontKind switch
        {
            "system" when Settings.FontFamily != null => "system:" + Settings.FontFamily,
            "file" when Settings.FontFile is { } f && File.Exists(f) => FileFontKey(f),
            _ => null,
        };
        return BuildOptions.FontKeyOf(key, FontScale);
    }

    private (string Path, DateTime Time, string Key)? _fileKey;
    private string FileFontKey(string path)
    {
        var t = File.GetLastWriteTimeUtc(path);
        if (_fileKey is { } k && k.Path == path && k.Time == t) return k.Key;
        string key = WindowsFont.FromFile(path).Key;
        _fileKey = (path, t, key);
        return key;
    }

    /// <summary>Kullanıcının seçtiği yazı tipi dosyası LoreTR klasörüne kopyalanır (asıl dosya silinse de kurulum tekrarlanabilsin).</summary>
    public string ImportFontFile(string path)
    {
        var gt = FontCatalog.FromFile(path);
        if (FontCatalog.Problem(gt) is { } p) throw new InvalidOperationException(p);
        string dir = Path.Combine(Paths.Root, "fonts");
        Directory.CreateDirectory(dir);
        string dest = Path.Combine(dir, Path.GetFileName(path));
        if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase)) File.Copy(path, dest, overwrite: true);
        Log($"Yazı tipi dosyası eklendi: {FontCatalog.FamilyName(gt)} ({Path.GetFileName(path)})");
        return dest;
    }

    private readonly Dictionary<string, byte[]> _gameFonts = [];

    /// <summary>Oyuncunun kendi (özgün) font dosyası; önizleme için bellekte tutulur, diske yazılmaz.</summary>
    public byte[] GameFont(string slot)
    {
        lock (_gameFonts)
        {
            if (_gameFonts.TryGetValue(slot, out var b)) return b;
            if (Game == null) throw new InvalidOperationException("Oyun bulunamadı.");
            using var data0 = new ErArchive(Game.GameDir, "Data0");
            b = data0.TryRead($"font/{slot}/font.gfx") ?? throw new InvalidDataException($"{slot} fontu okunamadı");
            _gameFonts[slot] = b;
            return b;
        }
    }

    // ---------------------------------------------------------------- kurulum durumu
    public InstallState State => Installer.LoadState();
    public bool Installed => State.ActiveBuild is { } b && Directory.Exists(b) && File.Exists(Paths.Me3Profile);

    public BuildManifest? ActiveManifest()
    {
        string? b = State.ActiveBuild;
        string f = b == null ? "" : Path.Combine(b, "build.json");
        try { return File.Exists(f) ? JsonSerializer.Deserialize<BuildManifest>(File.ReadAllText(f), Json.Pretty) : null; }
        catch { return null; }
    }

    /// <summary>Kurulu yama şu anki seçimlerle uyumlu mu? Değilse kısa neden (ana düğme "Uygula" olur).</summary>
    public string? Staleness()
    {
        var m = ActiveManifest();
        if (m == null) return null;
        if (Game != null && m.ExeVersion != Game.ExeVersion) return "Oyun güncellenmiş; yamanın yeniden üretilmesi gerekiyor.";
        foreach (var p in Packs)
            if (m.Packs.TryGetValue(p.Info.Id, out var v) && v != p.Info.Version) return "Yeni çeviri paketi var.";
        if (m.Profile != CurrentProfile().Name) return "Ayarlar değişti.";
        string fk;
        try { fk = CurrentFontKey(); } catch { fk = "?"; }
        if ((m.FontKey ?? "game@100") != fk) return "Yazı tipi değişti.";
        return null;
    }

    /// <summary>me3 kaynağı: LoreTR araç klasörü → uygulama klasörü\tools\me3 → geliştirici deposu (prototype\tools).</summary>
    public string? Me3Source()
    {
        if (File.Exists(Paths.Me3Exe)) return Paths.Me3Dir;
        var c = new List<string> { Path.Combine(AppContext.BaseDirectory, "tools", "me3") };
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            c.Add(Path.Combine(d.FullName, "prototype", "tools", "me3-v0.13.0"));
        return c.FirstOrDefault(x => File.Exists(Path.Combine(x, "bin", "me3.exe")));
    }

    // ---------------------------------------------------------------- işlemler (arka planda çağrılır)
    public BuildManifest Install()
    {
        if (Game == null) throw new InvalidOperationException("Oyun bulunamadı.");
        if (Installer.GameRunning()) throw new InvalidOperationException("Oyun açıkken kurulum yapılamaz. Önce oyunu kapatın.");
        EnsurePacks();
        if (Packs.Count == 0) throw new InvalidOperationException("Çeviri paketi bulunamadı.");
        var profile = CurrentProfile();
        var font = OpenFont();
        Log($"Kurulum başladı: {profile.Name}, yazı tipi {font?.Title ?? "oyunun kendi fontu"} %{Settings.FontScale}");
        var opts = new BuildOptions { AllowDrafts = Settings.AllowDrafts, Font = font, FontScale = FontScale };
        var (dir, man) = PatchBuilder.Build(Game, Packs, profile, Paths.Builds, opts, Log);
        foreach (string l in man.FontLog) Log("  " + l);
        if (Me3Source() == null)
        {
            Log("me3 bilgisayarda yok; imzalı manifestteki resmî kaynaktan indirilecek.");
            InstallMe3FromManifest();
        }
        Installer.EnsureMe3(Me3Source() ?? throw new FileNotFoundException("me3 bulunamadı."));
        foreach (string l in Installer.Activate(Game, dir, profile.Name, Settings.DesktopShortcut, PlayExe()).Log) Log(l);
        Log($"Kurulum tamam: {man.TurkishTotal:N0} metin Türkçe.");
        return man;
    }

    /// <summary>
    /// Çeviri paketleri programla birlikte gelmez; ilk kurulumda imzalı manifestten indirilir (SHA-256 ve imza doğrulanır).
    /// Ana oyun paketi zaten varsa hiçbir şey yapmaz (çevrimdışı kurulum çalışmaya devam eder).
    /// </summary>
    public void EnsurePacks()
    {
        if (Packs.Any(p => p.Info.Id == "er-base")) return;
        if (ManifestUrl == null)
            throw new InvalidOperationException("Çeviri dosyaları bulunamadı ve indirme adresi tanımlı değil.");
        Log("Çeviri dosyaları bilgisayarda yok; internetten indirilecek.");
        CheckUpdates();
        if (LastCheck == null)
            throw new InvalidOperationException("Çeviri dosyaları internetten indirilecek ama sunucuya ulaşılamadı. İnternet bağlantınızı kontrol edip tekrar deneyin.");
        InstallPackUpdates();
        if (!Packs.Any(p => p.Info.Id == "er-base"))
            throw new InvalidOperationException("Çeviri dosyaları indirilemedi (" + (LastCheck?.Packs.FirstOrDefault(p => p.Release.Id == "er-base")?.Problem ?? "bilinmeyen neden") + ").");
    }

    /// <summary>Kısayolun açacağı uygulama (TurkceYamaMerkezi.exe); geliştirme ortamında (dotnet.exe vb.) null.</summary>
    private static string? PlayExe() =>
        Environment.ProcessPath is { } p && string.Equals(Path.GetFileName(p), "TurkceYamaMerkezi.exe", StringComparison.OrdinalIgnoreCase) ? p : null;

    public void Launch()
    {
        if (Game == null) throw new InvalidOperationException("Oyun bulunamadı.");
        var p = Installer.Launch(Game);
        Log($"Türkçe oyun başlatıldı (me3, pid {p.Id}).");
    }

    public List<string> Uninstall()
    {
        var l = Installer.Uninstall(Game);
        foreach (string x in l) Log(x);
        return l;
    }

    public (List<string> Changed, List<string> Noise)? Verify()
    {
        var s = State;
        if (s.Baseline == null || !File.Exists(s.Baseline) || Game == null) return null;
        return GameSnapshot.Compare(s.Baseline, Game.GameDir);
    }

    // ---------------------------------------------------------------- güncellemeler (Aşama 6; arayüzde yalnızca bildirim)
    /// <summary>Resmî manifest adresi; proje yayımlanınca buraya yazılır. O zamana kadar boş (denetim yapılmaz).</summary>
    public const string? DefaultManifestUrl = null;
    public string? ManifestUrl => string.IsNullOrWhiteSpace(Settings.UpdateUrl) ? DefaultManifestUrl : Settings.UpdateUrl.Trim();
    public LoreTR.Updates.CheckResult? LastCheck { get; private set; }

    private LoreTR.Updates.UpdateClient NewClient(string? url = null) => new(new LoreTR.Updates.UpdateOptions
    {
        ManifestUrl = url ?? ManifestUrl ?? throw new InvalidOperationException("Güncelleme adresi henüz yayımlanmadı."),
        Root = Paths.Root, TrustedKeys = LoreTR.Updates.TrustedKeysStore.All, AppVersion = Version,
    });

    public string? Me3InstalledVersion =>
        LoreTR.Updates.UpdateClient.InstalledToolVersion(Paths.Me3Dir)
        ?? (File.Exists(Paths.Me3Exe) ? FileVersionInfo.GetVersionInfo(Paths.Me3Exe).ProductVersion : null);

    /// <summary>İmzalı manifesti indirir ve doğrular (SECURITY §5.3). Hata olursa kurulu durum değişmez.</summary>
    public void CheckUpdates()
    {
        try
        {
            using var c = NewClient();
            var tools = Me3InstalledVersion is { } v ? new Dictionary<string, string> { ["me3"] = v } : [];
            // Oyun sürümü burada denetlenmez (null): oyun güncellenmiş olsa da paket inmeli; uyumsuz metinleri derleme sırasında
            // kaynak özetleri eler ve İngilizce bırakır (oyun güncellemesine dayanıklılık).
            LastCheck = c.CheckAsync(Packs.ToDictionary(p => p.Info.Id, p => p.Info.Version), tools, null).GetAwaiter().GetResult();
            Log($"Güncelleme denetimi: seq {LastCheck.Manifest.Seq}, {PackUpdates} paket güncellemesi.");
        }
        catch (Exception ex)
        {
            LastCheck = null;
            Log("Güncelleme denetimi başarısız (kurulu durum değişmedi): " + ex.Message);
        }
    }

    public int PackUpdates => LastCheck?.Packs.Count(p => p.Newer && p.Compatible) ?? 0;

    public void InstallPackUpdates()
    {
        if (LastCheck == null) throw new InvalidOperationException("Önce güncellemeleri denetleyin.");
        if (Installer.GameRunning()) throw new InvalidOperationException("Oyun açıkken güncellenemez. Önce oyunu kapatın.");
        using var c = NewClient();
        foreach (var u in LastCheck.Packs.Where(p => p.Newer && p.Compatible).OrderBy(p => p.Release.Id == "er-base" ? 0 : 1))
        {
            Log($"Paket indiriliyor: {u.Release.Id} {u.Release.Version} ({u.Release.Size:N0} B)");
            string dir = c.InstallPackAsync(u).GetAwaiter().GetResult();
            Log($"Paket doğrulandı ve kuruldu: {u.Release.Id} {u.Release.Version} → {dir}");
        }
        LoadPacks();
        CheckUpdates();
    }

    /// <summary>İmzalı manifestte, çalışandan daha yeni ve indirme bilgisi tam bir program sürümü varsa o.</summary>
    public LoreTR.Updates.AppRelease? AppUpdate =>
        LastCheck?.App is { IsNewerThanCurrent: true, Url.Length: > 0, Sha256.Length: > 0, Size: > 0 } a ? a : null;

    /// <summary>
    /// Yeni program sürümünün kurulum dosyasını indirir (boyut ve SHA-256 imzalı manifestte sabit) ve yolunu döndürür.
    /// Çalıştırmak çağıranın işidir (kurulum dosyası sessiz kurulumla yeni sürümü yerine koyar).
    /// </summary>
    public string DownloadAppUpdate()
    {
        var a = AppUpdate ?? throw new InvalidOperationException("Yeni program sürümü yok.");
        if (!System.Text.RegularExpressions.Regex.IsMatch(a.Version, "^[0-9A-Za-z.-]{1,30}$")) throw new InvalidDataException("Geçersiz sürüm numarası");
        using var c = NewClient();
        string dest = Path.Combine(Paths.Root, "updates", "tmp", $"TurkceYamaMerkezi-Kurulum-{a.Version}.exe");
        Log($"Yeni program sürümü indiriliyor: {a.Version} ({a.Size:N0} B)");
        c.DownloadVerifiedAsync(a.Url, a.Size, a.Sha256, dest, null, CancellationToken.None).GetAwaiter().GetResult();
        Log("Kurulum dosyası doğrulandı (SHA-256 imzalı manifestle aynı).");
        return dest;
    }

    /// <summary>me3'ü imzalı manifestteki resmî kaynaktan indirir (D-04).</summary>
    public void InstallMe3FromManifest()
    {
        if (Installer.GameRunning()) throw new InvalidOperationException("Oyun açıkken me3 güncellenemez.");
        using var c = NewClient(ManifestUrl ?? "https://127.0.0.1/");
        var tool = LastCheck?.Tools.FirstOrDefault(t => t.Release.Id == "me3")?.Release
                   ?? c.CachedManifest()?.Tools.FirstOrDefault(t => t.Id == "me3")
                   ?? throw new InvalidOperationException("me3 bulunamadı ve indirme bilgisi yok.");
        Log($"me3 {tool.Version} indiriliyor (resmî kaynak, SHA-256 imzalı manifestte sabit): {tool.Url}");
        c.InstallToolAsync(tool, Paths.Me3Dir).GetAwaiter().GetResult();
        Log($"me3 {tool.Version} kuruldu: {Paths.Me3Dir}");
    }

    /// <summary>
    /// Tanı raporu (yerel dosya; hiçbir yere gönderilmez): sürümler, algılama, ayarlar, son derleme özeti, günlük kuyruğu,
    /// me3 günlüğünün son satırları. Kayıt dosyası ve API anahtarı içermez.
    /// </summary>
    public string DiagnosticReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Türkçe Yama Merkezi {Version} tanı raporu — {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Windows: {Environment.OSVersion.VersionString}, .NET {Environment.Version}");
        sb.AppendLine();
        if (Game != null)
        {
            sb.AppendLine($"Oyun: {Game.GameDir}\nexe {Game.ExeVersion}, build {Game.BuildId}, dil {Game.SteamLanguage}, SotE {Game.HasSote}");
            sb.AppendLine($"Diğer modlar: {string.Join(", ", Game.OtherMods)}\nEski yama kalıntıları: {string.Join(", ", Game.OldPatchRemnants)}");
            foreach (string w in Game.Warnings) sb.AppendLine("Uyarı: " + w);
        }
        else sb.AppendLine("Oyun bulunamadı: " + GameProblem);
        sb.AppendLine($"Paketler: {string.Join(", ", Packs.Select(p => $"{p.Info.Id} {p.Info.Version} ({p.Entries.Count})"))}");
        sb.AppendLine($"Seçimler: {CurrentProfile().Name}; yazı tipi {Settings.FontKind} {Settings.FontFamily ?? Path.GetFileName(Settings.FontFile ?? "")} %{Settings.FontScale}");
        sb.AppendLine();
        sb.AppendLine("state.json:");
        sb.AppendLine(File.Exists(Paths.State) ? File.ReadAllText(Paths.State) : "(yok)");
        var m = ActiveManifest();
        if (m != null)
        {
            sb.AppendLine($"Son derleme: {m.Created}, {m.TurkishTotal} metin Türkçe, exe {m.ExeVersion}, yazı tipi {m.FontKey}");
            foreach (var (c, n) in m.Categories) sb.AppendLine($"  {c}: Türkçe {n.Turkish}, orijinal {n.Original}, çevrilmemiş {n.Untranslated}, güncelleme {n.Outdated}, reddedilen {n.Rejected}, taslak {n.Draft}");
            foreach (string l in m.FontLog) sb.AppendLine("  " + l);
        }
        sb.AppendLine();
        sb.AppendLine("Son günlük satırları:");
        foreach (string l in LogLines.TakeLast(80)) sb.AppendLine(l);
        string me3Logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "garyttierney", "me3", "data", "logs", "loretr-eldenring");
        if (Directory.Exists(me3Logs) && Directory.GetFiles(me3Logs, "*.log").OrderByDescending(f => f).FirstOrDefault() is { } last)
        {
            sb.AppendLine();
            sb.AppendLine($"me3 günlüğü ({Path.GetFileName(last)}), son 40 satır:");
            try
            {
                using var fs = new FileStream(last, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var r = new StreamReader(fs);
                foreach (string l in r.ReadToEnd().Split('\n').TakeLast(40)) sb.AppendLine(l.TrimEnd());
            }
            catch (Exception ex) { sb.AppendLine("(okunamadı: " + ex.Message + ")"); }
        }
        return Mask(sb.ToString());
    }

    public static void OpenFolder(string path)
    {
        if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }
}
