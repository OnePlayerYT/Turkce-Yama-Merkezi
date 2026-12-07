using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LoreTR.GameDetection;

/// <summary>Algılanan Elden Ring kurulumu (salt-okunur inceleme sonucu).</summary>
public sealed record GameInstall
{
    public required string GameDir { get; init; }           // …\ELDEN RING\Game
    public string? SteamPath { get; init; }
    public string? LibraryPath { get; init; }
    public string ExeVersion { get; init; } = "?";
    /// <summary>Oyuncunun bildiği sürüm adı (ör. 1.17.2). Dosya sürümü 2.7.2.0 ↔ oyun sürümü 1.17.2: "2.A.B.0" → "1.1A.B".</summary>
    public string DisplayVersion => GameVersionName.FromExe(ExeVersion);
    public string? BuildId { get; init; }
    public string? SteamLanguage { get; init; }
    public string? SteamId { get; init; }                     // appmanifest LastOwner (kayıt klasörü adı)
    /// <summary>Shadow of the Erdtree kurulu mu (Game\DLC.bdt + DLC.bhd dosyaları varsa; Steam kaydı şart değil).</summary>
    public bool HasSote { get; init; }
    public List<string> SoteEvidence { get; init; } = [];
    /// <summary>Üçüncü taraf eski Türkçe yamanın kalıntıları (LoreTR bunları SİLMEZ, yalnızca bildirir).</summary>
    public List<string> OldPatchRemnants { get; init; } = [];
    /// <summary>Kullanıcının başka mod araçları (Mod Engine 2 vb.). LoreTR bunlara DOKUNMAZ.</summary>
    public List<string> OtherMods { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
}

/// <summary>
/// Steam ve Elden Ring kurulumunu bulur (DECISIONS D-03, DLC_COMPATIBILITY §3). Hiçbir dosyaya yazmaz.
/// Algılama klasörün varlığına değil appmanifest'e dayanır (C: sürücüsündeki boş "ELDEN RING" klasörü gibi
/// kalıntılar yanıltmasın diye).
/// </summary>
public static class GameDetector
{
    public const string AppId = "1245620", SoteAppId = "2778580";

    /// <summary>Otomatik algılama. Bulunamazsa null döner ve neden açıklanır.</summary>
    public static GameInstall? Detect(out string why)
    {
        string? steam = SteamPath();
        if (steam == null) { why = "Steam bulunamadı (kayıt defterinde SteamPath yok). Oyun klasörünü elle seçin."; return null; }
        foreach (string lib in Libraries(steam))
        {
            string acf = Path.Combine(lib, "steamapps", $"appmanifest_{AppId}.acf");
            if (!File.Exists(acf)) continue;
            var kv = ReadAcf(acf);
            string gameDir = Path.Combine(lib, "steamapps", "common", kv.GetValueOrDefault("installdir", "ELDEN RING"), "Game");
            var g = FromFolder(gameDir, out why, steam, lib, acf);
            if (g != null) return g;
        }
        why = "Elden Ring bulunamadı: hiçbir Steam kütüphanesinde appmanifest_1245620.acf yok. Oyun klasörünü elle seçin.";
        return null;
    }

    /// <summary>Elle seçilen ya da algılanan klasörü doğrular. "…\ELDEN RING" seçilirse "Game" alt klasörüne iner.</summary>
    public static GameInstall? FromFolder(string folder, out string why, string? steam = null, string? library = null, string? acf = null)
    {
        string dir = Path.GetFullPath(folder);
        if (!File.Exists(Path.Combine(dir, "eldenring.exe")) && File.Exists(Path.Combine(dir, "Game", "eldenring.exe")))
            dir = Path.Combine(dir, "Game");
        if (!File.Exists(Path.Combine(dir, "eldenring.exe"))) { why = $"Bu klasörde eldenring.exe yok: {dir}"; return null; }
        if (!File.Exists(Path.Combine(dir, "Data0.bhd")) || !File.Exists(Path.Combine(dir, "oo2core_6_win64.dll")))
        { why = "Klasörde Data0.bhd ya da oo2core_6_win64.dll eksik; kurulum bozuk olabilir (Steam'de dosyaları doğrulayın)."; return null; }

        // appmanifest: verilmediyse klasörden yukarı doğru bul (…\steamapps\common\ELDEN RING\Game)
        if (acf == null)
        {
            var steamapps = Directory.GetParent(dir)?.Parent?.Parent;
            string cand = steamapps == null ? "" : Path.Combine(steamapps.FullName, $"appmanifest_{AppId}.acf");
            if (File.Exists(cand)) { acf = cand; library ??= steamapps!.Parent?.FullName; }
        }
        var kv = acf != null ? ReadAcf(acf) : [];
        string text = acf != null ? File.ReadAllText(acf) : "";
        var warnings = new List<string>();
        // appmanifest yoksa (Steam dışı ya da taşınmış kurulum) uyarı gerekmez: gerekli dosyalar varsa devam edilir.

        var evidence = new List<string>();
        bool depot = Regex.IsMatch(text, $"\"dlcappid\"\\s+\"{SoteAppId}\"");
        if (depot) evidence.Add($"appmanifest: DLC deposu {SoteAppId} kurulu");
        bool files = File.Exists(Path.Combine(dir, "DLC.bdt")) && File.Exists(Path.Combine(dir, "DLC.bhd"));
        if (files) evidence.Add($"Game\\DLC.bdt ({new FileInfo(Path.Combine(dir, "DLC.bdt")).Length:N0} B) + DLC.bhd");
        // D-17: DLC kararı dosyalara bağlıdır (Steam kaydı şart değil): Steam, başka sürüm ya da farklı kopya fark etmez.
        if (acf != null && depot != files) warnings.Add("DLC işaretleri tutarsız (appmanifest ile DLC.bdt uyuşmuyor); karar oyun dosyalarına göre verildi.");

        var old = new[] { "eldenringTR.exe", "ER_TR_YAMA_SIL.exe", "engus", "fn" }
            .Where(n => File.Exists(Path.Combine(dir, n)) || Directory.Exists(Path.Combine(dir, n))).Select(n => "Game\\" + n).ToList();
        var mods = new[] { "modengine2", "modengine2_launcher.exe", "config_eldenring.toml", "mod", "mods", "hunter_mod.dll", "dinput8.dll" }
            .Where(n => File.Exists(Path.Combine(dir, n)) || Directory.Exists(Path.Combine(dir, n))).Select(n => "Game\\" + n).ToList();
        string? lang = Regex.Match(text, "\"language\"\\s+\"([^\"]+)\"") is { Success: true } m ? m.Groups[1].Value : null;
        if (lang != null && lang != "english")
            warnings.Add($"Steam oyun dili '{lang}'. LoreTR İngilizce (engus) metinlerin yerine yazar; oyunun dilini Steam'de English yapın.");

        why = "";
        return new GameInstall
        {
            GameDir = dir, SteamPath = steam ?? SteamPath(), LibraryPath = library,
            ExeVersion = FileVersionInfo.GetVersionInfo(Path.Combine(dir, "eldenring.exe")).FileVersion ?? "?",
            BuildId = kv.GetValueOrDefault("buildid"), SteamLanguage = lang, SteamId = kv.GetValueOrDefault("LastOwner"),
            HasSote = files, SoteEvidence = evidence, OldPatchRemnants = old, OtherMods = mods, Warnings = warnings,
        };
    }

    public static string? SteamPath()
    {
        if (!OperatingSystem.IsWindows()) return null;
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        string? p = key?.GetValue("SteamPath") as string;
        return p == null ? null : Path.GetFullPath(p.Replace('/', '\\'));
    }

    public static IEnumerable<string> Libraries(string steam)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(steam) };
        yield return Path.GetFullPath(steam);
        string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
        {
            string p = Path.GetFullPath(m.Groups[1].Value.Replace(@"\\", @"\"));
            if (seen.Add(p)) yield return p;
        }
    }

    /// <summary>Basit ACF/VDF okuyucu: üst düzey "anahtar" "değer" çiftleri.</summary>
    public static Dictionary<string, string> ReadAcf(string path)
    {
        var d = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(File.ReadAllText(path), "^\\t\"([^\"]+)\"\\t+\"([^\"]*)\"", RegexOptions.Multiline))
            d.TryAdd(m.Groups[1].Value, m.Groups[2].Value);
        return d;
    }

    /// <summary>Kayıt klasörü: %APPDATA%\EldenRing\&lt;SteamID64&gt;.</summary>
    public static string? SaveDir(GameInstall g)
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EldenRing");
        if (g.SteamId != null && Directory.Exists(Path.Combine(root, g.SteamId))) return Path.Combine(root, g.SteamId);
        return Directory.Exists(root) ? Directory.GetDirectories(root).FirstOrDefault(d => Path.GetFileName(d).All(char.IsDigit)) : null;
    }
}

/// <summary>Exe dosya sürümünden oyun sürümü adı. Eşleşme tek veri noktasıyla doğrulandı (2.7.2.0 = 1.17.2); tanınmayan biçimde ham sürüm döner.</summary>
public static class GameVersionName
{
    public static string FromExe(string exe)
    {
        var p = exe.Split('.');
        return p.Length >= 3 && p[0] == "2" && int.TryParse(p[1], out int a) && int.TryParse(p[2], out int b) ? $"1.1{a}.{b}" : exe;
    }
}
