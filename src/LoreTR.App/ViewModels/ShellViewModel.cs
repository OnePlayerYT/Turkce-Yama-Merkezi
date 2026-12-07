using System.Collections.ObjectModel;
using System.Windows.Media;
using LoreTR.App.Services;

namespace LoreTR.App.ViewModels;

/// <summary>Ana sayfadaki özet kutucuğu (değer + etiket).</summary>
public sealed record Stat(string Value, string Label);

/// <summary>Bir oyunun kartı: afiş + yama durumu özeti. Durum, oyunun kendi modelinden okunur.</summary>
public sealed class GameCard : Observable
{
    public GameDef Def { get; }
    public MainViewModel Vm { get; }
    public ImageSource? Poster { get; }
    public ImageSource? Hero => Vm.Hero;

    public GameCard(GameDef def, MainViewModel vm)
    {
        Def = def; Vm = vm;
        Poster = vm.Poster;
        Vm.PropertyChanged += (_, _) => RaiseAll();
    }

    private bool _active;
    /// <summary>Sol menüde bu oyunun sayfası açık mı.</summary>
    public bool IsActive { get => _active; set => Set(ref _active, value); }

    public string Title => Def.Title;
    public string Tagline => Def.Tagline;

    /// <summary>missing | none | stale | ok | loading — renk ve rozet buna göre.</summary>
    public string State => Vm.IsLoading ? "loading" : Vm.PatchState;

    public string StatusTitle => State switch
    {
        "loading" => "Denetleniyor…",
        "missing" => "Oyun bulunamadı",
        "none" => "Türkçe yama kurulu değil",
        "stale" => "Yama güncel değil",
        _ => "Türkçe yama kurulu",
    };

    public string StatusDetail => State switch
    {
        "loading" => "",
        "missing" => "Steam kütüphanenizde bulunamadı. Oyun sayfasından klasörü seçebilirsiniz.",
        _ => Vm.PatchDetail,
    };

    public string GameLine => Vm.GameFound ? Vm.GameTitle : Def.Tagline;

    /// <summary>Ana sayfadaki hızlı işlem düğmesinin yazısı (oyun sayfasındaki ana düğmeyle aynı).</summary>
    public string ActionText => Vm.PrimaryText;
    public string ActionIcon => Vm.PrimaryIcon;

    /// <summary>Ana sayfadaki özet kutucukları; hepsi gerçek motor durumundan gelir.</summary>
    public IReadOnlyList<Stat> Stats
    {
        get
        {
            var e = Vm.Engine;
            var m = Vm.Installed ? e.ActiveManifest() : null;
            int total = m?.TurkishTotal ?? e.Packs.Sum(p => p.Entries.Count);
            return
            [
                new(total > 0 ? $"{total:N0}" : "—", m != null ? "Türkçe metin" : "Pakette çevrilmiş metin"),
                new(Vm.GameFound ? e.Game!.DisplayVersion : "—", "Oyun sürümü"),
                new(Vm.NamesTurkish ? "Türkçe" : "Orijinal", "Eşya ve silah adları"),
                new(Vm.SelectedFont is { Kind: "game" } or null ? "Oyunun fontu" : m?.FontTitle ?? Vm.SelectedFont!.Title, "Yazı tipi"),
            ];
        }
    }
}

/// <summary>Ana sayfa: öne çıkan oyun, özet, oyun kartları, kısa kullanım adımları.</summary>
public sealed class HomeViewModel : Observable
{
    public ObservableCollection<GameCard> Games { get; } = [];
    public GameCard? Featured => Games.FirstOrDefault();
    public Command OpenCommand { get; }
    /// <summary>Hızlı işlem: oyun sayfasını açar ve ana düğmenin işini başlatır (ilerleme o sayfada görünür).</summary>
    public Command ActionCommand { get; }

    public HomeViewModel(Action<GameCard> open)
    {
        OpenCommand = new Command(p => { if (p is GameCard c) open(c); });
        ActionCommand = new Command(p =>
        {
            if (p is not GameCard c) return;
            open(c);
            if (c.Vm.PrimaryCommand.CanExecute(null)) c.Vm.PrimaryCommand.Execute(null);
        });
    }
}

/// <summary>
/// Uygulama kabuğu: solda sabit menü (Ana Sayfa, Sıkça Sorulan Sorular, oyunlar), ortada geçerli sayfa.
/// Yeni bir oyun eklemek = yeni bir GameCard (kendi görünüm modeliyle) eklemek.
/// </summary>
public sealed class ShellViewModel : Observable
{
    private readonly Stack<object> _history = new();
    public HomeViewModel Home { get; }
    public FaqViewModel Faq { get; } = new(FaqContent.General());
    public string Version { get; }

    public ShellViewModel(MainViewModel elden)
    {
        Home = new HomeViewModel(Open);
        Home.Games.Add(new GameCard(GameCatalog.EldenRing, elden));
        Version = "v" + elden.Version.TrimStart('v');
        _page = Home;
        foreach (var g in Home.Games)
            g.Vm.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(MainViewModel.IsBusy) or "") Raise(nameof(CanNavigate)); };
        BackCommand = new Command(Back, () => CanNavigate && _history.Count > 0);
        HomeCommand = new Command(GoHome, () => CanNavigate);
        FaqCommand = new Command(OpenFaq, () => CanNavigate);
        AboutCommand = new Command(() => elden.AboutCommand.Execute(null));
        ReportCommand = new Command(() => elden.ReportCommand.Execute(null));
        Sync();
    }

    private object _page;
    /// <summary>Şu anki sayfa: <see cref="HomeViewModel"/>, <see cref="FaqViewModel"/> ya da bir oyunun <see cref="MainViewModel"/>'i.</summary>
    public object Page
    {
        get => _page;
        private set { if (!ReferenceEquals(_page, value)) { _page = value; Raise(); Sync(); } }
    }

    public bool OnHome => ReferenceEquals(Page, Home);
    public bool OnFaq => ReferenceEquals(Page, Faq);
    public GameCard? CurrentGame => Home.Games.FirstOrDefault(g => ReferenceEquals(g.Vm, Page));

    private void Sync()
    {
        foreach (var g in Home.Games) g.IsActive = ReferenceEquals(g.Vm, Page);
        Raise(nameof(OnHome)); Raise(nameof(OnFaq)); Raise(nameof(CurrentGame));
    }

    /// <summary>Bir oyunda işlem sürerken sayfa değiştirilemez.</summary>
    public bool CanNavigate => !Home.Games.Any(g => g.Vm.IsBusy);

    public Command BackCommand { get; }
    public Command HomeCommand { get; }
    public Command FaqCommand { get; }
    public Command AboutCommand { get; }
    public Command ReportCommand { get; }

    private void Go(object target)
    {
        if (!CanNavigate || ReferenceEquals(Page, target)) return;
        _history.Push(Page);
        Page = target;
    }

    public void Open(GameCard card) => Go(card.Vm);
    public void OpenFaq() => Go(Faq);

    public void Back()
    {
        if (!CanNavigate || _history.Count == 0) return;
        Page = _history.Pop();
    }

    public void GoHome()
    {
        if (!CanNavigate) return;
        _history.Clear();
        Page = Home;
    }
}
