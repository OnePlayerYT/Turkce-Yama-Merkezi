using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LoreTR.App.Services;
using LoreTR.App.ViewModels;
using LoreTR.GameData;

namespace LoreTR.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show("Beklenmeyen hata: " + ex.Exception.Message + "\n\nAyrıntı Günlükler sayfasında ve tanı raporunda.", "Türkçe Yama Merkezi",
                MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };
        string? root = Arg(e.Args, "--root");
        bool headless = e.Args.Contains("--render") || e.Args.Contains("--selftest");
        // Güvenlik: test/çizim kipleri ayarları ve yamayı kurup kaldırır. --root verilmediyse gerçek kullanıcı verisine ASLA dokunmaz,
        // geçici bir klasörde çalışır (0.9.3'ten önce bu korunmuyordu).
        if (headless && root == null) root = Path.Combine(Path.GetTempPath(), "LoreTR-test-" + Guid.NewGuid().ToString("N")[..8]);

        // Tek kopya: LoreTR zaten açıksa ikinci kopya açılmaz, mevcut pencere öne getirilir.
        if (!headless)
        {
            _single = new System.Threading.Mutex(true, @"Local\LoreTR.App.SingleInstance", out bool first);
            if (!first)
            {
                BringExistingToFront();
                Shutdown();
                return;
            }
        }

        var engine = new EngineService(root);
        var vm = new MainViewModel(engine);
        var shell = new ShellViewModel(vm);
        var win = new MainWindow(shell);
        MainWindow = win;

        // Geliştirici/test kipi: ekranı gerçek verilerle birkaç durumda PNG'ye çizer ve kapanır (görsel denetim için).
        // Ayar değiştirdiği için --root ile ayrı bir klasörde çalıştırılmalıdır.
        string? renderDir = Arg(e.Args, "--render");
        if (renderDir != null)
        {
            Offscreen(win);
            if (Arg(e.Args, "--width") is { } wArg && double.TryParse(wArg, out double ww)) win.Width = ww; // dar pencere denemesi
            win.Height = 1320; // sayfaların tamamını görmek için uzun çizim
            Directory.CreateDirectory(renderDir);
            await vm.StartAsync();
            if (vm.PreviewTask != null) await vm.PreviewTask;
            await Settle(win);
            Render(win, Path.Combine(renderDir, "00-ana-sayfa.png"));
            shell.Open(shell.Home.Games[0]);
            win.Height = 2900; // oyun sayfası uzundur (DLC, kapsam, SSS)
            await Settle(win);
            Render(win, Path.Combine(renderDir, "01-ana.png"));
            // Sayfanın tamamı (pencere ekrandan uzun olamaz): kaydırma alanının içeriği boyunca çiz
            if (FindChild<System.Windows.Controls.ScrollViewer>(win) is { Content: FrameworkElement full })
                RenderElement(full, Path.Combine(renderDir, "01b-oyun-tam.png"));
            shell.OpenFaq();
            await Settle(win);
            Render(win, Path.Combine(renderDir, "04-sss.png"));
            shell.Open(shell.Home.Games[0]);
            await Settle(win);
            if (vm.FontItems.FirstOrDefault(i => i.Family == "Georgia") is { } georgia)
            {
                vm.SelectedFont = georgia;
                if (vm.PreviewTask != null) await vm.PreviewTask;
                await Settle(win);
                Render(win, Path.Combine(renderDir, "02-georgia.png"));
                // Açılır liste ayrı bir pencerede (Popup) çizilir; içeriği ayrıca resme dökülür
                if (FindChild<System.Windows.Controls.ComboBox>(win) is { } combo)
                {
                    combo.IsDropDownOpen = true;
                    await Settle(win);
                    if (combo.Template.FindName("PART_Popup", combo) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement pc })
                    {
                        await pc.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        RenderElement(pc, Path.Combine(renderDir, "03-yazi-tipi-listesi.png"));
                    }
                    combo.IsDropDownOpen = false;
                }
                vm.SelectedFont = vm.FontItems[0];
                if (vm.PreviewTask != null) await vm.PreviewTask;
            }
            Shutdown();
            return;
        }

        // Öz-test kipi: ekrandaki düğmelerin bağlı olduğu komutları aynı yoldan çalıştırır, sonuçları denetler ve her adımda
        // ekranı PNG'ye çizer. Oyun başlatılmaz; onay penceresi gerektiren kaldırma motor üzerinden çağrılır.
        // --root ile ayrı bir klasörde çalıştırılır; masaüstü kısayolu oluşturulmaz.
        string? selfDir = Arg(e.Args, "--selftest");
        if (selfDir != null)
        {
            Offscreen(win);
            Directory.CreateDirectory(selfDir);
            var log = new List<string>();
            int step = 0;
            async Task Shot(string name) { await Settle(win); Render(win, Path.Combine(selfDir, $"{++step:00}-{name}.png")); }
            void Check(bool ok, string what) => log.Add($"{(ok ? "GEÇTİ" : "KALDI")}  {what}");
            async Task Idle() { while (vm.IsBusy) await Task.Delay(100); await Settle(win); }
            async Task Preview() { if (vm.PreviewTask != null) await vm.PreviewTask; }
            GfxFontFile BuiltFont(string slot) =>
                GfxFontFile.Load(File.ReadAllBytes(Path.Combine(engine.State.ActiveBuild!, "mod", "font", slot, "font.gfx")));
            try
            {
                engine.Settings.DesktopShortcut = false;
                engine.SaveSettings();
                // Güncelleme sunucusu testi (LORETR_SELFTEST_UPDATE_URL): paketler programla gelmez, ilk kurulumda internetten iner.
                string? e2eUrl = Environment.GetEnvironmentVariable("LORETR_SELFTEST_UPDATE_URL");
                if (e2eUrl != null) { engine.Settings.UpdateUrl = e2eUrl; engine.SaveSettings(); }
                await vm.StartAsync();
                if (e2eUrl != null)
                {
                    Check(engine.Packs.Count == 0 && !vm.UpdatesAvailable, "ilk açılış: çeviri paketi yok, 'güncelleme var' bildirimi gösterilmiyor (kurulumda inecek)");
                    await Task.Run(engine.EnsurePacks);
                    vm.Refresh();
                    Check(engine.Packs.Count == 2 && Directory.Exists(Path.Combine(engine.Paths.Root, "packs", "er-base")), "paketler imzalı sunucudan indirildi, SHA-256 ve imza doğrulandı");
                    Check(!vm.UpdatesAvailable && vm.DlcTextCount.Contains("metin"), $"indirmeden sonra güncel: '{vm.DlcTextCount}'");
                    if (engine.AppUpdate is { } au)
                    {
                        string setup = await Task.Run(engine.DownloadAppUpdate);
                        Check(vm.AppUpdateAvailable && File.Exists(setup) && new FileInfo(setup).Length == au.Size, $"program güncellemesi bildirimi ve doğrulanmış kurulum dosyası indirildi ({au.Version})");
                    }
                }
                await Preview();
                Check(engine.Game != null && engine.Packs.Count == 2, "açılışta oyun ve 2 çeviri paketi bulundu");
                Check(vm.FontItems.Count > 1 && vm.SelectedFont?.Kind == "game", $"yazı tipi listesi: {vm.FontItems.Count} seçenek, varsayılan oyunun fontu");
                Check(vm.Preview != null && vm.PreviewNote == null, "önizleme çizildi (oyunun fontu + türetilmiş Türkçe harfler)");
                Check(!vm.Installed && vm.PrimaryText == "Türkçe Yamayı Kur", $"boş kurulumda ana düğme: '{vm.PrimaryText}'");
                // Ana sayfa ve gezinme
                var card = shell.Home.Games[0];
                Check(shell.OnHome && shell.Home.Games.Count == 1 && card.State == "none" && card.StatusTitle == "Türkçe yama kurulu değil",
                      $"ana sayfa: {card.Title} kartı, durum '{card.StatusTitle}'");
                await Shot("ana-sayfa");
                shell.Open(card);
                Check(ReferenceEquals(shell.Page, vm) && ReferenceEquals(shell.CurrentGame, card) && card.IsActive && shell.BackCommand.CanExecute(null), "karta tıklayınca oyun sayfası açıldı, Geri etkin");
                shell.Back();
                Check(shell.OnHome && !shell.BackCommand.CanExecute(null), "Geri: ana sayfaya dönüldü");
                shell.Open(card);
                shell.GoHome();
                Check(shell.OnHome, "Ana Sayfa düğmesi");
                shell.OpenFaq();
                Check(shell.OnFaq && !card.IsActive && shell.Faq.QuestionCount >= 12, $"genel SSS sayfası açıldı ({shell.Faq.QuestionCount} soru)");
                // Genel SSS oyundan bağımsız, oyunun SSS'si ayrı: birbirine karışmaz
                static string All(FaqViewModel f) => string.Join(" ", f.Groups.SelectMany(g => g.Items).Select(i => i.Question + " " + i.Answer));
                Check(!All(shell.Faq).Contains("Elden", StringComparison.OrdinalIgnoreCase) && !All(shell.Faq).Contains("me3") && !All(shell.Faq).Contains("ER0000"),
                      "genel SSS'de oyuna özgü bilgi yok (Elden Ring, me3, ER0000 geçmiyor)");
                Check(vm.Faq.QuestionCount >= 12 && All(vm.Faq).Contains("ER0000") && !ReferenceEquals(vm.Faq, shell.Faq), $"oyunun kendi SSS'si ayrı ({vm.Faq.QuestionCount} soru)");
                // Çeviri hatası raporu: yazılan Türkçe metin paketlerde aranır, rapora kayıt anahtarı eklenir, kişisel yol içermez
                {
                    var pe = vm.Engine.Packs.SelectMany(p => p.Entries.Values).FirstOrDefault(x => x.K.Contains("WeaponCaption") && x.T.Length > 60);
                    string probe = pe!.T.Replace("\n", " ")[10..40];
                    string hataRaporu = ReportService.Build(vm.Engine, probe, "silah açıklaması", "deneme");
                    Check(hataRaporu.Contains(pe.K) && hataRaporu.Contains(vm.Engine.Game?.DisplayVersion ?? "?") && !hataRaporu.Contains(Environment.UserName + "\\"), $"hata raporu: yazılan metin pakette bulundu, anahtar eklendi ({pe.K})");
                    Check(ReportService.Build(vm.Engine, "zzzxxyyqq yok böyle metin", "", "").Contains("eşleşen kayıt bulunamadı"), "hata raporu: eşleşme yoksa açıkça söylüyor");
                }
                Check(vm.Coverage.Count >= 5 && vm.CoverageSplit.StartsWith("toplam"), $"oyun sayfası: kapsam {vm.Coverage.Count} satır, '{vm.CoverageSplit}'");
                shell.Faq.ExpandAllCommand.Execute(null);
                await Shot("sss");
                shell.Open(card);
                await Shot("baslangic");

                // İsimler: Orijinal → Souls Klasik
                vm.NamesOriginal = true;
                Check(!engine.Settings.NamesTurkish && engine.CurrentProfile().Name == "Souls Klasik", "isimler 'Orijinal' → Souls Klasik profili");

                // Kur
                vm.PrimaryCommand.Execute(null);
                await Idle();
                var m = engine.ActiveManifest();
                Check(vm.Installed && vm.Stale == null && m?.Profile == "Souls Klasik" && m.FontKey == "game@100" && !vm.ToastIsError,
                      $"Kur: kuruldu, profil {m?.Profile}, yazı tipi {m?.FontKey} ({vm.Toast})");
                Check(vm.PrimaryText == "Türkçe Oyna", "kurulumdan sonra ana düğme 'Türkçe Oyna'");
                // Tek tuşla çeviri güncellemesi: sunucuda daha yeni paket varsa bildirim çıkar, Güncelle indirir + yamayı yeniler
                if (Environment.GetEnvironmentVariable("LORETR_SELFTEST_UPDATE_URL2") is { Length: > 0 } url2)
                {
                    engine.Settings.UpdateUrl = url2; engine.SaveSettings();
                    await Task.Run(engine.CheckUpdates);
                    vm.Refresh();
                    Check(vm.UpdatesAvailable && vm.UpdateText.Contains("0.1.37"), $"yeni çeviri bildirimi: '{vm.UpdateText}'");
                    await Shot("guncelleme-bildirimi");
                    vm.UpdateCommand.Execute(null);
                    await Idle();
                    var mu = engine.ActiveManifest();
                    Check(!vm.ToastIsError && mu?.Packs.GetValueOrDefault("er-base") == "0.1.37-taslak" && vm.Stale == null && !vm.UpdatesAvailable,
                          $"Güncelle: indirildi, doğrulandı ve yama yenilendi (yama paketi {mu?.Packs.GetValueOrDefault("er-base")}; {vm.Toast})");
                }
                await Shot("kuruldu");

                // Yazı tipi: Georgia, %95
                var georgia = vm.FontItems.FirstOrDefault(i => i.Family == "Georgia");
                Check(georgia != null, "Georgia listede");
                if (georgia != null)
                {
                    vm.SelectedFont = georgia;
                    vm.FontScale = 95;
                    await Preview();
                    Check(vm.Stale == "Yazı tipi değişti." && vm.PrimaryText == "Değişiklikleri Uygula", $"yazı tipi değişince: '{vm.Stale}' / '{vm.PrimaryText}'");
                    Check(vm.Preview != null, "Georgia önizlemesi çizildi");
                    await Shot("georgia-uygulanmadi");
                    vm.PrimaryCommand.Execute(null);
                    await Idle();
                    m = engine.ActiveManifest();
                    Check(m?.FontKey == "system:Georgia@95" && m.FontTitle == "Georgia" && vm.Stale == null, $"Uygula: derleme yazı tipi {m?.FontKey}");
                    var std = BuiltFont("eu_std"); var map = BuiltFont("eu_map");
                    double cap = -std['H']!.Box().MinY;
                    Check(std.Name == "Agmena W1G For Bandai" && map.Name == "ITC Caslon 224 Std Medium", "derlenen fontların oyun içi adları korunmuş");
                    Check(Math.Abs(cap - 13030 * 0.95) < 40, $"eu_std büyük harf yüksekliği {cap:0} (beklenen ≈ {13030 * 0.95:0})");
                    Check(TurkishGlyphDeriver.TurkishSpecific.All(c => std[c] is { Contours.Count: > 0 } && map[c] is { Contours.Count: > 0 }),
                          "iki fontta da ı İ Ğ ğ Ş ş Georgia'dan geldi");
                    Check(m!.FontLog.Any(l => l.Contains("Georgia")), "derleme günlüğünde dönüştürme kaydı var");
                    await Shot("georgia-kuruldu");
                }

                // Oyun klasörü hiç değişmedi
                var v = engine.Verify();
                Check(v != null && v.Value.Changed.Count == 0, $"oyun klasörü taban görüntüyle aynı ({v?.Changed.Count ?? -1} değişiklik)");

                // Dosyadan yazı tipi
                string pala = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "pala.ttf");
                if (File.Exists(pala))
                {
                    await vm.AddFontFileAsync(pala);
                    await Preview();
                    Check(vm.SelectedFont?.Kind == "file" && File.Exists(Path.Combine(engine.Paths.Root, "fonts", "pala.ttf"))
                          && engine.CurrentFontKey().StartsWith("file:pala.ttf:") && vm.Preview != null,
                          $"dosyadan yazı tipi: {vm.SelectedFont?.Title}, anahtar {engine.CurrentFontKey()}");
                    await Shot("dosya-yazi-tipi");
                }

                // Oyunun fontuna ve Türkçe isimlere dön, uygula
                vm.SelectedFont = vm.FontItems[0];
                vm.FontScale = 100;
                vm.NamesTurkish = true;
                await Preview();
                vm.PrimaryCommand.Execute(null);
                await Idle();
                m = engine.ActiveManifest();
                Check(m?.FontKey == "game@100" && m.Profile == "Tam Türkçe" && vm.Stale == null, $"oyunun fontuna dönüldü: {m?.Profile}, {m?.FontKey}");
                var e2 = new EngineService(engine.Paths.Root);
                Check(e2.Settings.FontKind == "game" && e2.Settings.NamesTurkish && e2.Settings.FontScale == 100, "seçimler ayar dosyasına kaydedildi");

                // DLC ayrı bir seçenek değildir: paket her iki isim seçiminde de açık kalır ("auto" = DLC kuruluysa)
                {
                    bool dlcAlways = engine.CurrentProfile().Packages["er-sote"] != "off";
                    vm.NamesOriginal = true;
                    dlcAlways &= engine.CurrentProfile().Packages["er-sote"] != "off";
                    vm.NamesTurkish = true;
                    Check(dlcAlways && vm.Stale == null, "DLC için ayrı seçenek yok; isim seçimi DLC dahil her şeyi etkiler");
                }

                // Oyun güncellemesi benzetimi: kurulu derlemenin kaydı eski sürümden kalmış gibi yapılır
                {
                    string bj = Path.Combine(engine.State.ActiveBuild!, "build.json");
                    string txt = File.ReadAllText(bj);
                    File.WriteAllText(bj, txt.Replace($"\"exeVersion\": \"{engine.Game!.ExeVersion}\"", "\"exeVersion\": \"2.0.0.0\""));
                    vm.Refresh();
                    Check(vm.Stale?.StartsWith("Oyun güncellenmiş") == true && vm.PrimaryText == "Değişiklikleri Uygula",
                          $"oyun güncellenmiş gibi: '{vm.Stale}' / '{vm.PrimaryText}'");
                    bool healed = await vm.Run("yenile", () => engine.Install());
                    var mh = engine.ActiveManifest();
                    Check(healed && vm.Stale == null && mh?.ExeVersion == engine.Game.ExeVersion && mh.TurkishTotal > 20000,
                          $"yama kendini yeniledi (Türkçe {mh?.TurkishTotal:N0}, sürüm {mh?.ExeVersion})");
                }

                // Tanı raporu
                string rep = engine.DiagnosticReport();
                File.WriteAllText(Path.Combine(selfDir, "tani-raporu.txt"), rep);
                Check(rep.Contains("state.json") && !rep.Contains("sk-or-"), "tanı raporu üretildi (API anahtarı içermez)");

                // Kaldır (onay penceresi olmadan motor üzerinden)
                await vm.Run("Türkçe yama kaldırılıyor…", () => engine.Uninstall(), "Türkçe yama kaldırıldı.");
                Check(!vm.Installed && vm.PrimaryText == "Türkçe Yamayı Kur", "Kaldır: yama kaldırıldı");
                await Shot("kaldirildi");
            }
            catch (Exception ex) { log.Add("HATA  " + ex); }
            File.WriteAllLines(Path.Combine(selfDir, "selftest.log"), log);
            Shutdown();
            return;
        }

        win.Show();
        if (e.Args.Contains("--play")) shell.Open(shell.Home.Games[0]); // kısayol doğrudan oyun sayfasını açar
        await vm.StartAsync();
        // Masaüstü kısayolu: gerekirse yamayı yenile, oyunu aç ve kapan
        if (e.Args.Contains("--play") && await vm.AutoPlayAsync())
        {
            await Task.Delay(4000);
            Shutdown();
        }
    }

    private static void Offscreen(Window win)
    {
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Left = -30000; win.Top = 0; win.ShowInTaskbar = false; win.ShowActivated = false;
        win.Show();
    }

    private System.Threading.Mutex? _single;

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);

    private static void BringExistingToFront()
    {
        var me = System.Diagnostics.Process.GetCurrentProcess();
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(me.ProcessName))
            if (p.Id != me.Id && p.MainWindowHandle != IntPtr.Zero)
            {
                ShowWindow(p.MainWindowHandle, 9); // SW_RESTORE
                SetForegroundWindow(p.MainWindowHandle);
                return;
            }
    }

    private static string? Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static async Task Settle(Window w)
    {
        for (int k = 0; k < 4; k++)
        {
            w.UpdateLayout();
            await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }

    private static T? FindChild<T>(DependencyObject d) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var c = VisualTreeHelper.GetChild(d, i);
            if (c is T t) return t;
            if (FindChild<T>(c) is { } r) return r;
        }
        return null;
    }

    private static void RenderElement(FrameworkElement root, string path)
    {
        int width = (int)root.ActualWidth, height = (int)root.ActualHeight;
        var bmp = new RenderTargetBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawRectangle((Brush)Current.Resources["Bg0"], null, new Rect(0, 0, width, height));
        bmp.Render(dv);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private static void Render(Window w, string path)
    {
        var root = (FrameworkElement)w.Content;
        int width = (int)root.ActualWidth, height = (int)root.ActualHeight;
        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawRectangle((Brush)Current.Resources["Bg0"], null, new Rect(0, 0, width, height));
        bmp.Render(dv);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
