using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using LoreTR.App.Services;
using LoreTR.Fonts;
using LoreTR.GameData;
using LoreTR.GameDetection;
using Microsoft.Win32;

namespace LoreTR.App.ViewModels;

/// <summary>Yazı tipi listesindeki bir seçenek.</summary>
public sealed class FontItem
{
    public required string Kind { get; init; }      // game | system | file
    public required string Title { get; init; }
    public string? Family { get; init; }
    public string? File { get; init; }
    public string Hint { get; init; } = "";
    private FontFamily? _display;
    /// <summary>Listede her yazı tipi kendi görünüşüyle gösterilir (oyunun fontu için uygulama fontu).</summary>
    public FontFamily Display => _display ??= Kind == "system" && Family != null
        ? new FontFamily(Family) : (FontFamily)Application.Current.Resources["UiFont"];
    public override string ToString() => Title;
}

/// <summary>
/// Tek ekran: oyun ve yama durumu, tek ana düğme (Kur / Uygula / Türkçe Oyna) ve birkaç seçenek (isimler, DLC,
/// yazı tipi, boyut). Bütün durum gerçek motordan okunur.
/// </summary>
public sealed class MainViewModel : Observable
{
    public EngineService Engine { get; }
    private EngineService E => Engine;

    public MainViewModel(EngineService engine)
    {
        Engine = engine;
        PrimaryCommand = new Command(Primary, () => !IsBusy && !IsLoading);
        ChooseFolderCommand = new Command(ChooseGameFolder, () => !IsBusy);
        ChooseFontFileCommand = new Command(ChooseFontFile, () => !IsBusy && GameFound);
        UninstallCommand = new Command(Uninstall, () => !IsBusy && (E.Installed || File.Exists(E.Paths.State)));
        AboutCommand = new Command(About);
        ReportCommand = new Command(() => Dialogs.Report(E, E.Settings.ReportEndpoint));
        // Tek tuş: yeni çeviriyi indirir, doğrular ve kuruluysa yamayı da hemen yeniler.
        UpdateCommand = new Command(() => _ = Run("Çeviri güncelleniyor…", () =>
        {
            E.InstallPackUpdates();
            if (E.Installed && E.Game != null) E.Install();
        }, E.Installed ? "Çeviri güncellendi ve yama yenilendi. Türkçe Oyna'ya basabilirsiniz." : "Çeviri dosyaları güncellendi."), () => !IsBusy);
        AppUpdateCommand = new Command(UpdateApp, () => !IsBusy);
        CloseToast = new Command(() => Toast = null);
        E.LogLines.CollectionChanged += (_, _) => BusyDetail = E.LogLines.LastOrDefault()?[10..];
    }

    // ---------------------------------------------------------------- oyun kimliği (sayfa başlığı ve görseller)
    public string GameName => GameCatalog.EldenRing.Title;
    public string GameTagline => GameCatalog.EldenRing.Tagline + " · Türkçe yama";
    /// <summary>Afiş ve banner oyuncunun kendi Steam önbelleğinden okunur (bulunamazsa null → yedek çizim).</summary>
    public ImageSource? Poster { get; } = PosterService.Poster(GameCatalog.EldenRing.SteamAppId);
    public ImageSource? Hero { get; } = PosterService.Hero(GameCatalog.EldenRing.SteamAppId);

    // ---------------------------------------------------------------- DLC kartı, kapsam, oyunun SSS'si
    public string DlcTitle => GameCatalog.EldenRing.DlcTitle ?? "";
    public ImageSource? DlcHeader { get; } = GameCatalog.EldenRing.DlcAppId is { } d ? PosterService.Header(d) : null;
    /// <summary>Oyunun kendi sıkça sorulan soruları; yalnızca bu oyunun sayfasında gösterilir (genel SSS'den ayrıdır).</summary>
    public FaqViewModel Faq { get; } = new(FaqContent.EldenRing());

    /// <summary>DLC paketindeki hazır çeviri sayısı (gerçek paket verisi).</summary>
    public string DlcTextCount => E.Packs.FirstOrDefault(p => p.Info.Id == "er-sote") is { } pk ? $"{pk.Entries.Count:N0} metin Türkçe"
        : E.Packs.Count == 0 ? "Çeviri kurulumda indirilir" : "Çeviri paketi yok";
    public string DlcStatus => !GameFound ? "Oyun bulunamadı" : HasSote ? "DLC oyununuzda kurulu" : "DLC oyununuzda kurulu değil";
    public bool DlcInstalled => HasSote;

    /// <summary>Çeviri kapsamı satırı: kategori, paketteki hazır çeviri sayısı, çubuk oranı.</summary>
    public sealed record CoverageRow(string Label, int Total, double Fraction);
    private string _packSig = "";
    private IReadOnlyList<CoverageRow>? _coverage;
    public IReadOnlyList<CoverageRow> Coverage => _coverage ??= BuildCoverage();
    public string CoverageTotal => $"{E.Packs.Sum(p => p.Entries.Count):N0} metin";
    /// <summary>"Ana oyun 27.214 · Shadow of the Erdtree 5.715 · toplam 32.929 metin" (gerçek paket sayıları).</summary>
    public string CoverageSplit
    {
        get
        {
            var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            int baseN = E.Packs.Where(p => p.Info.Id == "er-base").Sum(p => p.Entries.Count);
            int soteN = E.Packs.Where(p => p.Info.Id == "er-sote").Sum(p => p.Entries.Count);
            return string.Format(tr, "toplam {0:N0} metin", baseN + soteN);
        }
    }

    private IReadOnlyList<CoverageRow> BuildCoverage()
    {
        var counts = new Dictionary<string, int>();
        foreach (var pack in E.Packs)
            foreach (var key in pack.Entries.Keys)
            {
                var parts = key.Split('/');
                if (parts.Length < 3) continue;
                string cat;
                try { cat = LoreTR.Translation.Categories.CategoryOf(parts[1] + ".fmg"); }
                catch (Exception) { continue; }
                counts[cat] = counts.GetValueOrDefault(cat) + 1;
            }
        var rows = counts.Where(kv => kv.Value > 0)
            .Select(kv => (Label: SafeLabel(kv.Key), Total: kv.Value)).OrderByDescending(r => r.Total).ToList();
        if (rows.Count == 0) return [];
        int max = rows[0].Total;
        var shown = rows.Take(8).Select(r => new CoverageRow(r.Label, r.Total, r.Total / (double)max)).ToList();
        int rest = rows.Skip(8).Sum(r => r.Total);
        if (rest > 0) shown.Add(new CoverageRow("Diğer", rest, rest / (double)max));
        return shown;
    }

    private static string SafeLabel(string cat)
    {
        try { return LoreTR.Translation.Categories.Info(cat).Label; }
        catch (InvalidOperationException) { return cat; }
    }

    // ---------------------------------------------------------------- genel durum
    private bool _loading = true;
    public bool IsLoading { get => _loading; set { if (Set(ref _loading, value)) Requery(); } }
    private bool _busy;
    public bool IsBusy { get => _busy; set { if (Set(ref _busy, value)) Requery(); } }
    private string _busyText = "";
    public string BusyText { get => _busyText; set => Set(ref _busyText, value); }
    private string? _busyDetail;
    public string? BusyDetail { get => _busyDetail; set => Set(ref _busyDetail, value); }
    private string? _toast;
    public string? Toast { get => _toast; set => Set(ref _toast, value); }
    private bool _toastError;
    public bool ToastIsError { get => _toastError; set => Set(ref _toastError, value); }

    public Command PrimaryCommand { get; }
    public Command ChooseFolderCommand { get; }
    public Command ChooseFontFileCommand { get; }
    public Command UninstallCommand { get; }
    public Command AboutCommand { get; }
    public Command ReportCommand { get; }
    public Command UpdateCommand { get; }
    public Command AppUpdateCommand { get; }
    public Command CloseToast { get; }
    public string Version => "v" + E.Version;

    // ---------------------------------------------------------------- oyun ve yama durumu
    public bool GameFound => E.Game != null;
    public string GameTitle => IsLoading ? "Oyun aranıyor…" : E.Game != null ? $"Elden Ring · sürüm {E.Game.DisplayVersion}" : "Elden Ring bulunamadı";
    public string GameDetail => E.Game != null
        ? "Oyun klasörü bulundu"
        : IsLoading ? "" : E.GameProblem ?? "";

    public bool Installed => E.Installed;
    public string? Stale => E.Installed ? E.Staleness() : null;
    /// <summary>ok | stale | none | missing (durum noktası rengi)</summary>
    public string PatchState => !GameFound ? "missing" : !Installed ? "none" : Stale != null ? "stale" : "ok";
    public string PatchTitle => !Installed ? "Türkçe yama kurulu değil" : Stale != null ? "Türkçe yama güncel değil" : "Türkçe yama kurulu";
    public string PatchDetail
    {
        get
        {
            if (!Installed) return Packs;
            if (Stale != null) return Stale + " Uygula'ya basın.";
            var m = E.ActiveManifest();
            if (m == null) return "";
            string d = $"{m.TurkishTotal:N0} metin Türkçe · {m.FontTitle ?? "oyunun kendi fontu"}";
            // Oyun güncellemesinden sonra: yeni ya da değişen metinler çeviri gelene kadar İngilizce kalır
            return m.UnverifiedVersion && m.EnglishLeft > 0 ? d + $" · güncellemeyle gelen {m.EnglishLeft:N0} metin henüz çevrilmedi" : d;
        }
    }
    private string Packs => E.Packs.Count == 0 ? "Çeviri dosyaları kurulum sırasında internetten indirilir."
        : $"Çeviri hazır ({E.Packs.Sum(p => p.Entries.Count):N0} metin)";

    public string PrimaryText => !GameFound ? "Oyun Klasörünü Seç" : !Installed ? "Türkçe Yamayı Kur" : Stale != null ? "Değişiklikleri Uygula" : "Türkçe Oyna";
    public string PrimaryIcon => !GameFound ? "" : !Installed ? "" : Stale != null ? "" : "";
    public string PrimaryHint => !GameFound ? "Steam kütüphanenizdeki ELDEN RING klasörünü gösterin."
        : !Installed ? (E.Packs.Count == 0 ? "İnternet gerekir: çeviri dosyaları indirilir. " : "") + "Oyun dosyalarınız değişmez. Türkçe dosyalar oyununuzdan üretilip ayrı bir klasöre yazılır."
        : Stale != null ? "Seçimleriniz yeni yamaya işlenir (yaklaşık 15 saniye)."
        : "Türkçe oyun yalnızca çevrimdışı oynanır. Çevrimiçi oynamak için oyunu Steam'den açın (İngilizce olur).";

    /// <summary>Çeviri güncellemesi bildirimi. İlk kurulumda (paket hiç yokken) gösterilmez; paketler Kur'a basınca iner.</summary>
    public bool UpdatesAvailable => E.Packs.Count > 0 && E.PackUpdates > 0;
    public string UpdateText
    {
        get
        {
            var v = E.LastCheck?.Packs.FirstOrDefault(p => p.Newer && p.Compatible && p.Release.Id == "er-base")?.Release.Version
                    ?? E.LastCheck?.Packs.FirstOrDefault(p => p.Newer && p.Compatible)?.Release.Version;
            return E.Installed ? $"Yeni çeviri güncellemesi var (sürüm {v}). Güncelle'ye basınca indirilir ve yamaya işlenir."
                               : $"Yeni çeviri güncellemesi var (sürüm {v}).";
        }
    }

    /// <summary>Program sürümü bildirimi (imzalı manifestte daha yeni bir kurulum dosyası varsa).</summary>
    public bool AppUpdateAvailable => E.AppUpdate != null;
    public string AppUpdateText => E.AppUpdate is { } a ? $"Programın yeni sürümü var ({a.Version})." + (string.IsNullOrWhiteSpace(a.Notes) ? "" : " " + a.Notes) : "";

    private void UpdateApp()
    {
        _ = Run("Yeni sürüm indiriliyor…", () =>
        {
            string setup = E.DownloadAppUpdate();
            // Sessiz kurulum: program kapanır, yeni sürüm yerine konur ve yeniden açılır.
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS") { UseShellExecute = true });
            Application.Current.Dispatcher.Invoke(() => Application.Current.Shutdown());
        });
    }

    // ---------------------------------------------------------------- seçenekler
    public bool NamesTurkish
    {
        get => E.Settings.NamesTurkish;
        set { if (value && !E.Settings.NamesTurkish) { E.Settings.NamesTurkish = true; SaveAndRefresh(); } }
    }
    public bool NamesOriginal
    {
        get => !E.Settings.NamesTurkish;
        set { if (value && E.Settings.NamesTurkish) { E.Settings.NamesTurkish = false; SaveAndRefresh(); } }
    }
    public bool HasSote => E.Game?.HasSote == true;

    public ObservableCollection<FontItem> FontItems { get; } = [];
    private FontItem? _font;
    public FontItem? SelectedFont
    {
        get => _font;
        set
        {
            if (value == null || ReferenceEquals(_font, value)) return;
            _font = value;
            Raise();
            if (_fontsReady)
            {
                E.Settings.FontKind = value.Kind;
                E.Settings.FontFamily = value.Kind == "system" ? value.Family : null;
                E.Settings.FontFile = value.Kind == "file" ? value.File : null;
                SaveAndRefresh();
            }
            UpdatePreview();
        }
    }
    private bool _fontsReady;

    public int FontScale
    {
        get => E.Settings.FontScale;
        set
        {
            value = Math.Clamp((int)(Math.Round(value / 5.0) * 5), 80, 120);
            if (value == E.Settings.FontScale) return;
            E.Settings.FontScale = value;
            Raise(); Raise(nameof(FontScaleText));
            SaveAndRefresh();
            UpdatePreview();
        }
    }
    public string FontScaleText => $"%{FontScale}";

    private Geometry? _preview;
    public Geometry? Preview { get => _preview; set => Set(ref _preview, value); }
    private string? _previewNote = "Önizleme hazırlanıyor…";
    public string? PreviewNote { get => _previewNote; set => Set(ref _previewNote, value); }

    // ---------------------------------------------------------------- yaşam döngüsü
    public async Task StartAsync()
    {
        IsLoading = true;
        E.Log($"Türkçe Yama Merkezi {E.Version} açıldı.");
        try { await E.RefreshAllAsync(); }
        catch (Exception ex) { ShowError("Başlangıç denetimi başarısız: " + ex.Message); }
        IsLoading = false;
        Refresh();
        await LoadFontsAsync();
        if (E.ManifestUrl != null) { await Task.Run(E.CheckUpdates); Refresh(); }
    }

    /// <summary>
    /// Masaüstü kısayolu (--play): oyun güncellenmişse yamayı önce kendisi yeniler, sonra oyunu açar. Yenileme başarısız
    /// olursa eski (artık uyumsuz) yama ile oyun AÇILMAZ; hata gösterilir. Dönüş: oyun başlatıldı mı.
    /// </summary>
    public async Task<bool> AutoPlayAsync()
    {
        if (!GameFound || !Installed) return false;
        if (Stale != null && !await Run("Oyun güncellenmiş; Türkçe yama yenileniyor…", () => E.Install())) return false;
        if (Stale != null) return false;
        return await Run("Oyun başlatılıyor…", E.Launch, "Oyun Türkçe ve çevrimdışı açılıyor.");
    }

    public async Task LoadFontsAsync()
    {
        _fontsReady = false;
        var families = await Task.Run(() => { try { return FontCatalog.SystemFamilies(); } catch { return new List<string>(); } });
        FontItem? fileItem = null;
        if (E.Settings.FontFile is { } ff && File.Exists(ff))
            fileItem = await Task.Run(() => { try { return FileItem(ff); } catch { return null; } });
        FontItems.Clear();
        FontItems.Add(new FontItem { Kind = "game", Title = "Oyunun kendi fontu", Hint = "Önerilen · Türkçe harfler oyunun fontundan türetilir" });
        if (fileItem != null) FontItems.Add(fileItem);
        foreach (string f in families) FontItems.Add(new FontItem { Kind = "system", Title = f, Family = f });

        FontItem? sel = E.Settings.FontKind switch
        {
            "system" => FontItems.FirstOrDefault(i => i.Kind == "system" && string.Equals(i.Family, E.Settings.FontFamily, StringComparison.OrdinalIgnoreCase)),
            "file" => fileItem,
            _ => null,
        };
        if (sel == null && E.Settings.FontKind != "game")
            ShowError($"Seçili yazı tipi ({E.Settings.FontFamily ?? Path.GetFileName(E.Settings.FontFile ?? "")}) artık bulunamıyor; oyunun kendi fontu gösteriliyor.");
        _font = null;
        SelectedFont = sel ?? FontItems[0];
        _fontsReady = true;
    }

    private static FontItem FileItem(string path)
    {
        var gt = FontCatalog.FromFile(path);
        return new FontItem { Kind = "file", Title = FontCatalog.FamilyName(gt) + " (dosya)", File = path, Hint = Path.GetFileName(path) };
    }

    private void SaveAndRefresh()
    {
        if (!ToastIsError) Toast = null; // eski "hazır" bildirimi yeni seçimle çelişmesin
        try { E.SaveSettings(); } catch (Exception ex) { ShowError("Ayarlar kaydedilemedi: " + ex.Message); }
        Refresh();
    }

    public void Refresh()
    {
        foreach (string p in new[]
                 {
                     nameof(GameFound), nameof(GameTitle), nameof(GameDetail), nameof(Installed), nameof(Stale), nameof(PatchState),
                     nameof(PatchTitle), nameof(PatchDetail), nameof(PrimaryText), nameof(PrimaryIcon), nameof(PrimaryHint),
                     nameof(NamesTurkish), nameof(NamesOriginal), nameof(HasSote),nameof(UpdatesAvailable), nameof(UpdateText),
                     nameof(AppUpdateAvailable), nameof(AppUpdateText),
                 })
            Raise(p);
        // Paketler sonradan inebilir ya da güncellenebilir: kapsam ve DLC sayıları yeniden hesaplanır
        string packSig = string.Join(",", E.Packs.Select(p => p.Info.Id + p.Info.Version));
        if (packSig != _packSig)
        {
            _packSig = packSig; _coverage = null;
            foreach (string p in new[] { nameof(Coverage), nameof(CoverageTotal), nameof(CoverageSplit), nameof(DlcTextCount) }) Raise(p);
        }
        Requery();
    }

    private static void Requery() => System.Windows.Input.CommandManager.InvalidateRequerySuggested();

    // ---------------------------------------------------------------- önizleme
    public static readonly string[] Sample = ["Kılıç ve Kalkan · Ağaç Şövalyesi", "İğne, ışık, gölge: ÇĞİÖŞÜ çğıöşü"];
    private int _previewVersion;
    public Task? PreviewTask { get; private set; }

    private void UpdatePreview() => PreviewTask = UpdatePreviewAsync();

    private async Task UpdatePreviewAsync()
    {
        int v = ++_previewVersion;
        var item = SelectedFont;
        double scale = FontScale / 100.0;
        if (item == null) return;
        if (E.Game == null) { Preview = null; PreviewNote = "Önizleme için oyun gerekli."; return; }
        await Task.Delay(80);
        if (v != _previewVersion) return;
        try
        {
            var geo = await Task.Run(() => BuildPreview(item, scale));
            if (v != _previewVersion) return;
            Preview = geo;
            PreviewNote = null;
        }
        catch (Exception ex)
        {
            if (v != _previewVersion) return;
            Preview = null;
            PreviewNote = "Önizleme çizilemedi: " + ex.Message;
        }
    }

    /// <summary>Oyuna yazılacak glif şekillerinin kendisinden çizilir (oyunun fontu: türetilmiş Türkçe harflerle).</summary>
    private Geometry BuildPreview(FontItem item, double scale)
    {
        var f = GfxFontFile.Load(E.GameFont("eu_std"));
        if (item.Kind == "game")
        {
            TurkishGlyphDeriver.Derive(f, null);
            f.ScaleGlyphs(scale);
        }
        else
        {
            IGameFont font = item.Kind == "system" ? WindowsFont.FromSystem(item.Family!) : WindowsFont.FromFile(item.File!);
            font.ApplyTo(f, scale, Sample.SelectMany(s => s).Select(c => (int)c).ToHashSet());
        }
        return GfxPreview.Render(f, Sample, 25);
    }

    // ---------------------------------------------------------------- eylemler
    private void Primary()
    {
        if (!GameFound) ChooseGameFolder();
        else if (!Installed || Stale != null)
            _ = Run(E.Packs.Count == 0 ? "Çeviri dosyaları indiriliyor, yama hazırlanıyor…" : "Türkçe yama hazırlanıyor…", () => E.Install(),"Türkçe yama hazır. Türkçe Oyna'ya basabilirsiniz.");
        else
            _ = Run("Oyun başlatılıyor…", E.Launch, "Oyun Türkçe ve çevrimdışı açılıyor.");
    }

    private void ChooseGameFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Elden Ring klasörünü seçin (…\\ELDEN RING ya da …\\ELDEN RING\\Game)" };
        if (dlg.ShowDialog() != true) return;
        var g = GameDetector.FromFolder(dlg.FolderName, out string why);
        if (g == null) { ShowError(why); return; }
        E.Settings.GameDir = g.GameDir;
        E.SaveSettings();
        _ = Run("Oyun klasörü denetleniyor…", E.Detect, "Oyun klasörü ayarlandı.").ContinueWith(_ => Application.Current.Dispatcher.Invoke(UpdatePreview));
    }

    private void ChooseFontFile()
    {
        var dlg = new OpenFileDialog { Title = "Yazı tipi dosyası seçin", Filter = "Yazı tipleri (*.ttf;*.otf;*.ttc)|*.ttf;*.otf;*.ttc" };
        if (dlg.ShowDialog() != true) return;
        string src = dlg.FileName;
        _ = AddFontFileAsync(src);
    }

    public async Task AddFontFileAsync(string src)
    {
        try
        {
            var item = await Task.Run(() => FileItem(E.ImportFontFile(src)));
            var old = FontItems.FirstOrDefault(i => i.Kind == "file");
            if (old != null) FontItems.Remove(old);
            FontItems.Insert(1, item);
            SelectedFont = item;
        }
        catch (Exception ex) { ShowError("Bu yazı tipi kullanılamıyor: " + ex.Message); }
    }

    private void Uninstall()
    {
        if (!Dialogs.Confirm("Türkçe yama kaldırılsın mı?",
                "Türkçe Yama Merkezi'nin oluşturduğu Türkçe dosyalar, me3 ve kısayol silinir. Oyun dosyalarınız ve kaydınız zaten hiç değişmedi.", "Kaldır", danger: true)) return;
        _ = Run("Türkçe yama kaldırılıyor…", () =>
        {
            var l = E.Uninstall();
            if (l.Any(x => x.StartsWith("SİLİNEMEDİ"))) throw new InvalidOperationException("Bazı dosyalar silinemedi; oyunu kapatıp tekrar deneyin.");
        }, "Türkçe yama kaldırıldı.");
    }

    private void About()
    {
        const string channel = "https://www.youtube.com/@OnePlayerT";
        string text =
            "Bu program \"One Player\" YouTube kanalı tarafından tüm oyun severler için ücretsizdir.\n\n" +
            "Yapılan tüm çeviriler yapay zekâ yardımıyla yapılmıştır.\n\n" +
            "İleride farklı oyunlar için de Türkçe yamalar bu programa eklenecektir.\n\n" +
            channel;
        Dialogs.Info("Hakkında", text, "YouTube kanalı", () =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(channel) { UseShellExecute = true }); }
            catch { /* tarayıcı açılamazsa sessizce geç */ }
        });
    }

    /// <summary>Uzun işi arka planda çalıştırır; meşgul katmanı ve bildirim.</summary>
    public async Task<bool> Run(string busyText, Action work, string? done = null)
    {
        if (IsBusy) return false;
        IsBusy = true; BusyText = busyText; BusyDetail = null; Toast = null;
        try
        {
            await Task.Run(work);
            if (done != null) ShowInfo(done);
            return true;
        }
        catch (Exception ex)
        {
            E.Log("HATA: " + ex.Message);
            ShowError(ex.Message);
            return false;
        }
        finally
        {
            Refresh();
            IsBusy = false;
        }
    }

    /// <summary>Bilgi bildirimi 6 sn sonra kendiliğinden kapanır; hata bildirimi kapatılana kadar kalır.</summary>
    public void ShowInfo(string m)
    {
        ToastIsError = false; Toast = m;
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        t.Tick += (_, _) => { t.Stop(); if (Toast == m && !ToastIsError) Toast = null; };
        t.Start();
    }
    public void ShowError(string m) { ToastIsError = true; Toast = m; }
}
