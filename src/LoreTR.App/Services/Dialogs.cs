using System.Runtime.InteropServices;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace LoreTR.App.Services;

/// <summary>Koyu temalı onay ve metin girişi pencereleri (Windows'un açık renkli MessageBox'ı yerine).</summary>
public static class Dialogs
{
    public static bool Confirm(string title, string message, string ok = "Devam", bool danger = false) =>
        Show(title, message, ok, danger, input: null, out _);

    public static string? Ask(string title, string message, string initial, string ok = "Tamam") =>
        Show(title, message, ok, false, initial, out string? value) ? value : null;

    private static bool Show(string title, string message, string ok, bool danger, string? input, out string? value)
    {
        var owner = Application.Current?.MainWindow;
        var win = new Window
        {
            Title = title, Width = 480, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Owner = owner, ShowInTaskbar = false, Background = (Brush)Application.Current!.Resources["Bg1"],
        };
        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        root.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["H2"] });
        root.Children.Add(new TextBlock { Text = message, Style = (Style)Application.Current.Resources["Body"], Margin = new Thickness(0, 0, 0, 16) });
        TextBox? box = null;
        if (input != null)
        {
            box = new TextBox { Text = input, Margin = new Thickness(0, 0, 0, 16) };
            root.Children.Add(box);
            win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Vazgeç", Style = (Style)Application.Current.Resources["Secondary"], IsCancel = true, Margin = new Thickness(0, 0, 10, 0) };
        var okBtn = new Button { Content = ok, Style = (Style)Application.Current.Resources[danger ? "Danger" : "Primary"], IsDefault = true };
        okBtn.Click += (_, _) => win.DialogResult = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(okBtn);
        root.Children.Add(buttons);
        win.Content = root;
        win.SourceInitialized += (_, _) => DarkTitleBar(win);
        bool result = win.ShowDialog() == true;
        value = box?.Text.Trim();
        return result && (box == null || !string.IsNullOrWhiteSpace(value));
    }

    /// <summary>Bilgi penceresi: metin, isteğe bağlı ek düğme ve "Kapat".</summary>
    public static void Info(string title, string message, string? extra = null, Action? extraAction = null)
    {
        var owner = Application.Current?.MainWindow;
        var win = new Window
        {
            Title = title, Width = 500, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Owner = owner, ShowInTaskbar = false, Background = (Brush)Application.Current!.Resources["Bg1"],
        };
        var root = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
        root.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["H2"] });
        root.Children.Add(new TextBlock { Text = message, Style = (Style)Application.Current.Resources["Muted"], Margin = new Thickness(0, 0, 0, 18) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (extra != null && extraAction != null)
        {
            var b = new Button { Content = extra, Style = (Style)Application.Current.Resources["Secondary"], Margin = new Thickness(0, 0, 10, 0) };
            b.Click += (_, _) => extraAction();
            buttons.Children.Add(b);
        }
        var close = new Button { Content = "Kapat", Style = (Style)Application.Current.Resources["Primary"], IsDefault = true, IsCancel = true };
        close.Click += (_, _) => win.Close();
        buttons.Children.Add(close);
        root.Children.Add(buttons);
        win.Content = root;
        win.SourceInitialized += (_, _) => DarkTitleBar(win);
        win.ShowDialog();
    }

    /// <summary>
    /// "Çeviri hatası bildir" penceresi: rapor yerel olarak hazırlanabilir veya kullanıcının açık tıklamasıyla çevrimiçi gönderilebilir.
    /// </summary>
    public static void Report(EngineService e, string? endpoint)
    {
        var owner = Application.Current?.MainWindow;
        var win = new Window
        {
            Title = "Çeviri hatası bildir", Width = 560, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Owner = owner, ShowInTaskbar = false, Background = (Brush)Application.Current!.Resources["Bg1"],
        };
        var res = Application.Current.Resources;
        var root = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
        root.Children.Add(new TextBlock { Text = "Çeviri hatası bildir", Style = (Style)res["H2"] });
        root.Children.Add(new TextBlock
        {
            Text = "Oyunda yanlış, anlamsız ya da yarım kalmış bir Türkçe metin mi gördünüz? Aşağıya yazın. Program, metni çeviri paketlerinde arayıp " +
                   "hazırlanan rapora kaydın kimliğini ekler; böylece hata kolayca bulunur.",
            Style = (Style)res["Muted"], Margin = new Thickness(0, 0, 0, 14)
        });
        TextBox Field(string label, string hint, double minHeight, bool multi)
        {
            root.Children.Add(new TextBlock { Text = label, Style = (Style)res["Value"], FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
            root.Children.Add(new TextBlock { Text = hint, Style = (Style)res["Muted"], Margin = new Thickness(0, 0, 0, 6) });
            var tb = new TextBox { MinHeight = minHeight, AcceptsReturn = multi, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 0, 14), VerticalContentAlignment = VerticalAlignment.Top };
            root.Children.Add(tb);
            return tb;
        }
        var wrong = Field("Yanlış görünen metin", "Oyunda gördüğünüz Türkçe metni olduğu gibi yazın ya da yapıştırın.", 72, true);
        var where = Field("Nerede gördünüz?", "Örn. ana menü, bir NPC konuşması, silah açıklaması.", 38, false);
        var note = Field("Doğrusu ne olmalı? (isteğe bağlı)", "Aklınızdaki doğru çeviri ya da kısa bir not.", 56, true);
        root.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(endpoint)
                ? "Çevrimiçi gönderim henüz yapılandırılmadı. Raporu hazırladığınızda bilgisayarınıza kaydedilir ve panoya kopyalanır."
                : "Çevrimiçi gönderim yalnızca “Raporu gönder” düğmesine bastığınızda yapılır. Yazdığınız metin ve yama/oyun bilgileri Formspree'ye iletilir; kişisel klasör yolunuz gönderilmez.",
            Style = (Style)res["Muted"], Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap,
        });
        var result = new TextBlock { Style = (Style)res["Muted"], Margin = new Thickness(0, 0, 0, 12), Visibility = Visibility.Collapsed };
        root.Children.Add(result);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var close = new Button { Content = "Kapat", Style = (Style)res["Secondary"], IsCancel = true, Margin = new Thickness(0, 0, 10, 0) };
        close.Click += (_, _) => win.Close();
        var save = new Button { Content = "Raporu hazırla", Style = (Style)res["Secondary"], IsDefault = true, Margin = new Thickness(0, 0, 10, 0) };
        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(wrong.Text)) { result.Text = "Önce yanlış görünen metni yazın."; result.Visibility = Visibility.Visible; return; }
            try
            {
                string report = ReportService.Build(e, wrong.Text, where.Text, note.Text);
                string file = ReportService.Save(e, report);
                try { Clipboard.SetText(report); } catch { /* pano başka program tarafından kilitliyse dosya yine hazırdır */ }
                result.Text = $"Rapor hazır ve panoya kopyalandı. Dosya: {file}";
                result.Visibility = Visibility.Visible;
                save.Content = "Tekrar hazırla";
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { result.Text = "Rapor yazılamadı: " + ex.Message; result.Visibility = Visibility.Visible; }
        };
        var send = new Button { Content = "Raporu gönder", Style = (Style)res["Primary"], IsEnabled = !string.IsNullOrWhiteSpace(endpoint) };
        send.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(wrong.Text)) { result.Text = "Önce yanlış görünen metni yazın."; result.Visibility = Visibility.Visible; return; }
            if (string.IsNullOrWhiteSpace(endpoint)) return;
            save.IsEnabled = false;
            send.IsEnabled = false;
            send.Content = "Gönderiliyor…";
            result.Text = "Rapor gönderiliyor…";
            result.Visibility = Visibility.Visible;
            string report;
            string file;
            try
            {
                report = ReportService.Build(e, wrong.Text, where.Text, note.Text);
                file = ReportService.Save(e, report);
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                result.Text = "Rapor bu bilgisayara kaydedilemedi, bu nedenle gönderilmedi. Ayrıntı: " + ex.Message;
                save.IsEnabled = true;
                send.IsEnabled = true;
                send.Content = "Raporu gönder";
                return;
            }
            try
            {
                await ReportService.SubmitAsync(endpoint, report);
                result.Text = $"Rapor gönderildi ve bu bilgisayara da kaydedildi. Dosya: {file}";
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
            {
                result.Text = "Rapor çevrimiçi gönderilemedi; bilgisayara kaydedildi. İnternet bağlantısını kontrol edip yeniden deneyin. Ayrıntı: " + ex.Message;
            }
            finally
            {
                save.IsEnabled = true;
                send.IsEnabled = true;
                send.Content = "Raporu gönder";
            }
        };
        buttons.Children.Add(close);
        buttons.Children.Add(save);
        buttons.Children.Add(send);
        root.Children.Add(buttons);
        win.Content = root;
        win.SourceInitialized += (_, _) => DarkTitleBar(win);
        win.Loaded += (_, _) => wrong.Focus();
        win.ShowDialog();
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Windows 10 20H1+ / 11: koyu başlık çubuğu.</summary>
    public static void DarkTitleBar(Window w)
    {
        try { int on = 1; DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref on, sizeof(int)); } catch { /* eski Windows */ }
    }
}
