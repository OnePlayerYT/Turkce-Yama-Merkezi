using LoreTR.App.Services;

namespace LoreTR.App.ViewModels;

/// <summary>Sıkça sorulan bir soru ve cevabı; tıklayınca açılıp kapanır.</summary>
public sealed class FaqItem : Observable
{
    public required string Question { get; init; }
    public required string Answer { get; init; }
    private bool _open;
    public bool IsOpen { get => _open; set => Set(ref _open, value); }
}

public sealed class FaqGroup
{
    public required string Title { get; init; }
    public required string Icon { get; init; }
    public required List<FaqItem> Items { get; init; }
}

/// <summary>
/// Bir sıkça sorulan sorular listesi. Programın genel SSS'si (<see cref="FaqContent.General"/>) ile her oyunun kendi SSS'si
/// (ör. <see cref="FaqContent.EldenRing"/>) ayrı örneklerdir ve birbirine karışmaz.
/// </summary>
public sealed class FaqViewModel : Observable
{
    public IReadOnlyList<FaqGroup> Groups { get; }
    public Command ToggleCommand { get; }
    public Command ExpandAllCommand { get; }
    public int QuestionCount => Groups.Sum(g => g.Items.Count);

    public FaqViewModel(IReadOnlyList<FaqGroup> groups)
    {
        Groups = groups;
        ToggleCommand = new Command(p => { if (p is FaqItem i) i.IsOpen = !i.IsOpen; });
        ExpandAllCommand = new Command(() =>
        {
            bool open = !Groups.SelectMany(g => g.Items).All(i => i.IsOpen);
            foreach (var i in Groups.SelectMany(g => g.Items)) i.IsOpen = open;
        });
    }
}
