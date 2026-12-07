using System.Text;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>
/// Oyun güncellemesi sonrası "fark" hattı: oyunun yeni metinlerini okur, eski kaynakla karşılaştırır ve yalnızca YENİ ya da DEĞİŞEN
/// kayıtları çevrilecek liste olarak çıkarır. Tüm oyunu yeniden çevirmek gerekmez.
///   1) loretr-dev delta            → work/delta/&lt;zaman&gt;/needs-translation.jsonl + rapor.md (kaynak önbelleği de yenilenir)
///   2) loretr-dev translate --input … --out …   (mevcut çeviri hattı, yalnızca bu liste)
///   3) loretr-dev delta-merge --new … --run …   → yeni çeviriler ana çeviri dosyasına işlenir
///   4) judge / apply-fixes / make-pack --version …  (her zamanki adımlar)
/// </summary>
internal static class Delta
{
    /// <summary>Çevrilecek kayıt mı? ('translate --scope all' ile aynı ölçüt.)</summary>
    public static bool Translatable(SourceEntry e) =>
        Categories.Translatable(e.Category) && e.Group != "dlc02" && !Sampler.Junk(e.Src) &&
        !string.IsNullOrWhiteSpace(e.Src) && !Categories.KeepOriginal.Contains(e.Category);

    public sealed record Diff(List<SourceEntry> Added, List<SourceEntry> Changed, List<SourceEntry> Removed, int IgnoredAddedOrChanged);

    /// <summary>Eski ve yeni kaynak arasındaki fark (saf işlev; testlenebilir).</summary>
    public static Diff Compare(IReadOnlyList<SourceEntry> before, IReadOnlyList<SourceEntry> after)
    {
        var old = before.ToDictionary(e => e.K);
        var now = after.ToDictionary(e => e.K);
        var added = new List<SourceEntry>(); var changed = new List<SourceEntry>(); int ignored = 0;
        foreach (var e in after)
        {
            bool isNew = !old.TryGetValue(e.K, out var o);
            if (!isNew && o!.H == e.H) continue;
            if (!Translatable(e)) { ignored++; continue; }
            (isNew ? added : changed).Add(e);
        }
        var removed = before.Where(e => !now.ContainsKey(e.K) && Translatable(e)).ToList();
        return new Diff(added, changed, removed, ignored);
    }

    public static void Run(string root, string gameDir)
    {
        var before = SourceStore.Load(root);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string dir = Path.Combine(root, "work", "delta", stamp);
        Directory.CreateDirectory(dir);
        File.Copy(Path.Combine(SourceStore.Dir(root), "source.jsonl"), Path.Combine(dir, "source-before.jsonl"));
        SourceStore.Extract(root, gameDir);   // yeni oyun metni artık geçerli kaynak
        var after = SourceStore.Load(root);

        var d = Compare(before.Entries, after.Entries);
        var needs = d.Added.Concat(d.Changed).OrderBy(e => e.K, StringComparer.Ordinal).ToList();
        string needsPath = Path.Combine(dir, "needs-translation.jsonl");
        Jsonl.Write(needsPath, needs);

        var sb = new StringBuilder();
        sb.AppendLine($"# Oyun güncellemesi farkı ({stamp})\n");
        sb.AppendLine($"- Yeni kayıt: **{d.Added.Count:N0}**, değişen kaynak metin: **{d.Changed.Count:N0}** → çevrilecek toplam **{needs.Count:N0}**");
        sb.AppendLine($"- Kaldırılan kayıt: {d.Removed.Count:N0} (pakette kullanılmaz, işlem gerekmez)");
        sb.AppendLine($"- Çevrilmeyen yeni/değişen kayıt (ToS, isim tabloları, yer tutucu…): {d.IgnoredAddedOrChanged:N0}\n");
        sb.AppendLine("## Kategoriye göre\n\n| Kategori | Yeni | Değişen |\n|---|---|---|");
        foreach (var g in needs.GroupBy(e => e.Category).OrderByDescending(g => g.Count()))
            sb.AppendLine($"| {g.Key} | {g.Count(e => d.Added.Contains(e))} | {g.Count(e => d.Changed.Contains(e))} |");
        sb.AppendLine("\n## Örnekler (ilk 25)\n");
        foreach (var e in needs.Take(25)) sb.AppendLine($"- `{e.K}` ({e.Category}): {e.Src.Replace('\n', ' ')[..Math.Min(90, e.Src.Replace('\n', ' ').Length)]}");
        sb.AppendLine($"\n## Sonraki adımlar\n\n```\nloretr-dev translate --input work/delta/{stamp}/needs-translation.jsonl --model openai/gpt-6-luna@none --json-mode --parallel 4 --out work/delta/{stamp}/out\n" +
                      $"loretr-dev delta-merge --new work/delta/{stamp}/out/openai_gpt-6-luna@none.jsonl --run work/full/out/openai_gpt-6-luna@none.jsonl\n" +
                      "loretr-dev apply-fixes --run work/full/out/openai_gpt-6-luna@none.jsonl\nloretr-dev make-pack --run work/full/out/openai_gpt-6-luna@none.jsonl --version <yeni-sürüm>\n```");
        File.WriteAllText(Path.Combine(dir, "rapor.md"), sb.ToString(), new UTF8Encoding(false));

        Console.WriteLine($"Yeni {d.Added.Count:N0} · değişen {d.Changed.Count:N0} · kaldırılan {d.Removed.Count:N0} · çevrilmeyecek {d.IgnoredAddedOrChanged:N0}");
        Console.WriteLine($"Çevrilecek liste: {needsPath}");
        Console.WriteLine($"Rapor: {Path.Combine(dir, "rapor.md")}");
    }

    /// <summary>Yeni çevirileri ana çeviri dosyasına (anahtara göre) işler: var olanı değiştirir, olmayanı ekler.</summary>
    public static void Merge(string newPath, string runPath)
    {
        var main = Jsonl.Read<TranslationEntry>(runPath).ToDictionary(t => t.K);
        int replaced = 0, added = 0;
        foreach (var t in Jsonl.Read<TranslationEntry>(newPath))
        {
            if (string.IsNullOrWhiteSpace(t.T)) continue;
            if (main.ContainsKey(t.K)) replaced++; else added++;
            main[t.K] = t;
        }
        File.Copy(runPath, runPath + ".delta-oncesi.bak", overwrite: true);
        Jsonl.Write(runPath, main.Values.OrderBy(t => t.K, StringComparer.Ordinal));
        Console.WriteLine($"Birleştirildi: {replaced:N0} güncellendi, {added:N0} eklendi → {runPath} (yedek: .delta-oncesi.bak)");
    }
}
