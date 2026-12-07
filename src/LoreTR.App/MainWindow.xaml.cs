using System.Windows;
using LoreTR.App.Services;
using LoreTR.App.ViewModels;

namespace LoreTR.App;

public partial class MainWindow : Window
{
    public MainWindow(ShellViewModel shell)
    {
        InitializeComponent();
        DataContext = shell;
        // Küçük ekranlarda pencere çalışma alanına sığar
        var wa = SystemParameters.WorkArea;
        Width = Math.Min(Width, wa.Width - 24);
        Height = Math.Min(Height, wa.Height - 24);
        SourceInitialized += (_, _) => Dialogs.DarkTitleBar(this);
    }
}
