using System.Text.RegularExpressions;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>Model karşılaştırması için kategori dengeli, tekrarlanabilir (sabit tohumlu) örnek küme.</summary>
internal static class Sampler
{
    private static readonly (string Cat, int N)[] Quotas =
    [
        ("npc_dialogue", 50), ("item_desc", 30), ("weapon_desc", 20), ("menu_ui", 25), ("armor_desc", 10),
        ("system_messages", 10), ("loading_tips", 10), ("tutorials", 10), ("dialogue_options", 10), ("skill_desc", 8),
        ("map_events", 5), ("item_names", 4), ("weapon_names", 3), ("place_names", 3), ("npc_names", 2),
    ];

    public static string PathOf(string root) => Path.Combine(root, "work", "pilot", "sample.jsonl");

    public static List<SourceEntry> Build(string root, SourceStore src, int total, int seed)
    {
        var rnd = new Random(seed);
        double scale = total / (double)Quotas.Sum(q => q.N);
        var result = new List<SourceEntry>();
        foreach (var (cat, n0) in Quotas)
        {
            int n = Math.Max(1, (int)Math.Round(n0 * scale));
            var pool = src.Entries.Where(e => e.Category == cat && e.Group != "dlc02" && !Junk(e.Src)).ToList();
            var a = pool.Where(e => e.Package == "A").OrderBy(_ => rnd.Next()).ToList();
            var b = pool.Where(e => e.Package == "B").OrderBy(_ => rnd.Next()).ToList();
            int nb = Math.Min(b.Count, (int)Math.Round(n * 0.2));
            result.AddRange(b.Take(nb));
            result.AddRange(a.Take(n - nb));
        }
        Jsonl.Write(PathOf(root), result);
        foreach (var g in result.GroupBy(e => e.Category))
            Console.WriteLine($"  {g.Key,-18} {g.Count(),3} (SotE: {g.Count(e => e.Package == "B")})");
        Console.WriteLine($"Örnek küme: {result.Count} kayıt → {PathOf(root)}");
        return result;
    }

    /// <summary>Geliştirici yer tutucusu ya da boş görünen kayıtlar.</summary>
    public static bool Junk(string s) =>
        string.IsNullOrWhiteSpace(s) || Regex.IsMatch(s.Trim(), @"^(\[.*\]|-+|\?+|%null%|ERROR|dummy)$", RegexOptions.IgnoreCase);
}
