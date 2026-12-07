using System.Text;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.GameData;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>
/// Özel kaynak önbelleği: geliştiricinin kendi oyunundan okunan İngilizce metinler (work/source/eldenring/).
/// Bu klasör .gitignore'dadır; FromSoftware metni depoya ya da pakete girmez.
/// </summary>
internal sealed class SourceStore
{
    public List<SourceEntry> Entries { get; }
    public Dictionary<string, SourceEntry> ByKey { get; }
    private readonly Dictionary<(string Container, string Fmg), List<SourceEntry>> _byFmg;

    private SourceStore(List<SourceEntry> entries)
    {
        Entries = entries;
        ByKey = entries.ToDictionary(e => e.K);
        _byFmg = entries.GroupBy(e => (e.Container, e.Fmg)).ToDictionary(g => g.Key, g => g.OrderBy(e => e.Id).ToList());
    }

    public static string Dir(string root) => Path.Combine(root, "work", "source", "eldenring");

    public static SourceStore Load(string root)
    {
        string p = Path.Combine(Dir(root), "source.jsonl");
        if (!File.Exists(p)) throw new FileNotFoundException("Önce 'extract-source' çalıştırın", p);
        return new SourceStore(Jsonl.Read<SourceEntry>(p));
    }

    public static void Extract(string root, string gameDir)
    {
        var containers = MsgData.ReadOriginalContainers(gameDir);
        var entries = new List<SourceEntry>();
        foreach (var (c, bytes) in containers)
            foreach (FmgRecord r in MsgData.Records(c, bytes))
            {
                if (string.IsNullOrEmpty(r.Text)) continue;
                var (stem, group) = Categories.Split(r.FmgFile);
                entries.Add(new SourceEntry
                {
                    K = $"{c}/{stem}{(group == "base" ? "" : "_" + group)}/{r.Id}",
                    Container = c, Fmg = r.FmgFile, FmgId = r.FmgId, Id = r.Id, Group = group,
                    Package = Categories.PackageOf(r.FmgFile), Category = Categories.CategoryOf(r.FmgFile),
                    H = TextHash.Of(r.Text), Src = r.Text,
                });
            }
        string dir = Dir(root);
        Jsonl.Write(Path.Combine(dir, "source.jsonl"), entries);
        File.WriteAllText(Path.Combine(dir, "fingerprint.json"), JsonSerializer.Serialize(MsgData.Fingerprint(gameDir, containers), Json.Pretty));
        var charset = MsgData.GameCharset(gameDir);
        File.WriteAllText(Path.Combine(dir, "charset.txt"), string.Join(",", charset.OrderBy(x => x)));

        var sb = new StringBuilder("# Kaynak istatistikleri\n\n| Kategori | Paket | Kayıt | Karakter | Çevrilebilir |\n|---|---|---|---|---|\n");
        foreach (var g in entries.GroupBy(e => (e.Category, e.Package)).OrderBy(g => g.Key.Category).ThenBy(g => g.Key.Package))
            sb.AppendLine($"| {g.Key.Category} | {g.Key.Package} | {g.Count()} | {g.Sum(e => e.Src.Length)} | {(Categories.Translatable(g.Key.Category) ? "evet" : "hayır")} |");
        var tr = entries.Where(e => Categories.Translatable(e.Category) && e.Group != "dlc02").ToList();
        sb.AppendLine($"\n**Çevrilecek toplam:** {tr.Count} kayıt, {tr.Sum(e => e.Src.Length)} karakter " +
                      $"(A: {tr.Count(e => e.Package == "A")}, B: {tr.Count(e => e.Package == "B")})");
        File.WriteAllText(Path.Combine(dir, "stats.md"), sb.ToString());
        Console.WriteLine(sb.ToString());
        Console.WriteLine($"Yazıldı: {dir} (source.jsonl, fingerprint.json, charset.txt, stats.md)");
    }

    public HashSet<int> Charset(string root) =>
        File.ReadAllText(Path.Combine(Dir(root), "charset.txt")).Split(',').Select(int.Parse).ToHashSet();

    // ---------------- Bağlam ----------------

    private static readonly Dictionary<string, string> NameFmgFor = new()
    {
        ["Goods"] = "GoodsName", ["Weapon"] = "WeaponName", ["Protector"] = "ProtectorName",
        ["Accessory"] = "AccessoryName", ["Gem"] = "GemName", ["Arts"] = "ArtsName", ["Magic"] = "MagicName",
    };

    /// <summary>Çevirmene (insan ya da model) verilecek bağlam: önceki/sonraki replikler, eşya adı, başlık.</summary>
    public Dictionary<string, object> Context(SourceEntry e)
    {
        var ctx = new Dictionary<string, object>();
        var (stem, group) = Categories.Split(e.Fmg);
        string sfx = group == "base" ? "" : "_" + group;

        if (stem == "TalkMsg" && _byFmg.TryGetValue((e.Container, e.Fmg), out var talk))
        {
            int block = e.Id / 1000;
            var same = talk.Where(t => t.Id / 1000 == block).ToList();
            int i = same.FindIndex(t => t.Id == e.Id);
            var prev = same.Take(i).TakeLast(3).Select(t => t.Src).ToList();
            var next = same.Skip(i + 1).Take(2).Select(t => t.Src).ToList();
            if (prev.Count > 0) ctx["onceki_replikler"] = prev;
            if (next.Count > 0) ctx["sonraki_replikler"] = next;
            ctx["konusma_blogu"] = block;
        }

        foreach (var (prefix, nameStem) in NameFmgFor)
        {
            if (!stem.StartsWith(prefix) || stem == nameStem) continue;
            if (ByKey.TryGetValue($"{e.Container}/{nameStem}{sfx}/{e.Id}", out var name)) ctx["esya_adi"] = name.Src;
            break;
        }

        if (stem is "LoadingText" or "TutorialBody")
        {
            string titleStem = stem == "LoadingText" ? "LoadingTitle" : "TutorialTitle";
            if (ByKey.TryGetValue($"{e.Container}/{titleStem}{sfx}/{e.Id}", out var title)) ctx["baslik"] = title.Src;
        }
        return ctx;
    }
}
