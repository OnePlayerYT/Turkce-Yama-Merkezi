using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>
/// Terim sözlüğü ADAYLARINI çıkarır. Kararları (TR biçimi, okunuş, çevrilmez) insan verir; bu araç yalnızca aday
/// listesini ve hangi terimin başka metinlerde ne sıklıkla geçtiğini hazırlar. Onaylanmış girdilere dokunmaz.
/// </summary>
internal static partial class GlossaryBuilder
{
    public static string PathOf(string root) => Path.Combine(root, "translations", "eldenring", "glossary.json");

    private static readonly Dictionary<string, string> NameStems = new()
    {
        ["NpcName"] = "npc", ["PlaceName"] = "place", ["WeaponName"] = "weapon", ["ProtectorName"] = "armor",
        ["GoodsName"] = "item", ["AccessoryName"] = "talisman", ["GemName"] = "ash", ["ArtsName"] = "skill",
    };

    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        "I","The","A","An","You","It","This","That","He","She","We","They","My","Your","His","Her","Our","Their","Its","But","And","Or",
        "If","When","What","Why","How","Who","Where","Then","So","Now","Yes","No","Oh","Ah","Hm","Hmm","Well","Please","Thank","Thanks",
        "There","Here","Is","Are","Was","Be","Do","Did","Have","Has","Not","Let","Can","Will","Would","Should","Could","Might","Must",
        "May","Shall","Such","These","Those","All","Each","Every","Some","Any","One","Once","Even","Still","Very","Just","As","At","In",
        "On","Of","To","For","With","By","From","Into","Upon","Only","Ever","Never","Perhaps","Indeed","Alas","Forgive","Hah","Heh","Ha",
        "Allow","Use","Hold","Press","Select","Increases","Reduces","Raises","Boosts","Restores","Greatly","Slightly","Note","Item",
        "Attack","Skill","Weapon","Equip","Rune","Runes","Lord","Lady","Sir","Dear","Mother","Father","Master","Good","Great","Very",
    };

    [GeneratedRegex(@"[\p{L}\p{N}'’\-]+")] private static partial Regex WordRx();

    public static void Build(string root, SourceStore src)
    {
        // 1) İsim dışı metinlerdeki büyük harfle başlayan n-gramlar (1–8 kelime) ve küçük harfli kelime sayıları
        var texts = src.Entries.Where(e => Categories.Translatable(e.Category) && !e.Category.EndsWith("_names") && e.Group != "dlc02").ToList();
        var ngram = new Dictionary<string, int>(StringComparer.Ordinal);
        var mid = new Dictionary<string, int>(StringComparer.Ordinal);     // cümle ortasında geçenler
        var lower = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (SourceEntry e in texts)
        {
            var ms = WordRx().Matches(e.Src);
            string[] w = ms.Select(m => m.Value).ToArray();
            for (int i = 0; i < w.Length; i++)
            {
                if (char.IsLower(w[i][0])) { lower[w[i]] = lower.GetValueOrDefault(w[i]) + 1; continue; }
                if (!char.IsUpper(w[i][0])) continue;
                bool sentenceStart = SentenceStart(e.Src, ms[i].Index);
                var sb = new StringBuilder();
                for (int n = 0; n < 8 && i + n < w.Length; n++)
                {
                    if (n > 0) sb.Append(' ');
                    sb.Append(w[i + n]);
                    string key = sb.ToString();
                    ngram[key] = ngram.GetValueOrDefault(key) + 1;
                    if (!sentenceStart) mid[key] = mid.GetValueOrDefault(key) + 1;
                }
            }
        }
        int Occ(string en) => ngram.GetValueOrDefault(string.Join(" ", WordRx().Matches(en).Select(m => m.Value)));
        bool CommonWord(string en) =>                                         // tek kelimelik cins isim (ör. "Greatsword")
            !en.Contains(' ') && lower.GetValueOrDefault(en.ToLowerInvariant()) * 4 >= Math.Max(1, ngram.GetValueOrDefault(en));

        // 2) İsim tablolarından adaylar
        var cand = new Dictionary<string, GlossaryEntry>(StringComparer.Ordinal);
        foreach (SourceEntry e in src.Entries.Where(e => e.Group != "dlc02"))
        {
            var (stem, _) = Categories.Split(e.Fmg);
            if (!NameStems.TryGetValue(stem, out string? cat)) continue;
            string en = e.Src.Trim();
            if (en.Length < 3 || en.StartsWith('[') || en.Contains('\n')) continue;
            int occ = Occ(en);
            bool proper = cat is "npc" or "place";
            if (!proper && occ == 0) continue;            // başka metinde geçmeyen eşya adı: belirteç gerekmez
            if (!proper && CommonWord(en)) continue;      // metinlerde cins isim olarak geçiyor
            if (!cand.TryGetValue(en, out GlossaryEntry? g))
            {
                g = new GlossaryEntry { En = en, Category = cat, Occurrences = occ, Token = true, TrOzelIsim = proper, Status = "aday" };
                cand[en] = g;
            }
            if (g.Sources.Count < 5) g.Sources.Add(e.K);
        }

        // 3) Evrene özgü terimler (isim tablosunda olmayan, metinlerde CÜMLE ORTASINDA büyük harfle sık geçen adlar)
        var lore = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, count) in mid)
        {
            string[] w = key.Split(' ');
            if (cand.ContainsKey(key) || w.Any(x => x.Contains('\'') || x.Contains('’'))) continue;
            bool ok;
            if (w.Length == 1)
                ok = count >= 12 && key.Length >= 4 && !Stop.Contains(key)
                     && count >= 4 * lower.GetValueOrDefault(key.ToLowerInvariant());   // çoğunlukla büyük harfle yazılıyor
            else
                ok = count >= 6 && w.Length <= 4 && !Stop.Contains(w[0]) && char.IsUpper(w[^1][0])
                     && w.All(x => char.IsUpper(x[0]) || x is "of" or "the" or "and");
            if (ok) lore[key] = count;
        }
        // Daha uzun bir terimin içinde geçenleri ele (ör. "Raya" → "Raya Lucaria", "Between" → "Lands Between")
        var longer = lore.Keys.Concat(cand.Keys).ToList();
        foreach (var (key, count) in lore)
        {
            bool covered = longer.Any(l => l.Length > key.Length && (" " + l + " ").Contains(" " + key + " ")
                                           && (lore.TryGetValue(l, out int lc) ? lc : mid.GetValueOrDefault(l)) >= 0.8 * count);
            if (!covered) cand[key] = new GlossaryEntry { En = key, Category = "lore", Occurrences = ngram[key], Token = true, TrOzelIsim = true, Status = "aday" };
        }

        // 4) Mevcut sözlükle birleştir (insan kararları korunur)
        string path = PathOf(root);
        var existing = File.Exists(path) ? JsonSerializer.Deserialize<List<GlossaryEntry>>(File.ReadAllText(path), Json.Pretty)! : [];
        var byEn = existing.ToDictionary(g => g.En, StringComparer.Ordinal);
        var ids = existing.Select(g => g.Id).ToHashSet();
        int added = 0;
        foreach (GlossaryEntry g in cand.Values.OrderByDescending(g => g.Occurrences))
        {
            if (byEn.TryGetValue(g.En, out GlossaryEntry? old))
            {
                old.Occurrences = g.Occurrences;
                if (old.Status == "aday") old.Sources = g.Sources;
                continue;
            }
            string id = $"{g.Category}.{Slug(g.En)}";
            for (int n = 2; ids.Contains(id); n++) id = $"{g.Category}.{Slug(g.En)}_{n}";
            g.Id = id; ids.Add(id);
            existing.Add(g); added++;
        }
        existing = existing.OrderBy(g => g.Category).ThenByDescending(g => g.Occurrences).ThenBy(g => g.En, StringComparer.Ordinal).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(existing, Json.Pretty));

        var rep = new StringBuilder("# Terim sözlüğü adayları\n\n| Kategori | Aday | Başka metinlerde geçen |\n|---|---|---|\n");
        foreach (var grp in existing.GroupBy(g => g.Category).OrderBy(g => g.Key))
            rep.AppendLine($"| {grp.Key} | {grp.Count()} | {grp.Count(g => g.Occurrences > 0)} |");
        rep.AppendLine("\n## En sık geçen 60 terim (önce bunlara karar verilmeli)\n");
        foreach (GlossaryEntry g in existing.OrderByDescending(g => g.Occurrences).Take(60))
            rep.AppendLine($"- `{g.Id}` — {g.En} × {g.Occurrences}");
        File.WriteAllText(Path.Combine(SourceStore.Dir(root), "glossary-report.md"), rep.ToString());
        Console.WriteLine(rep.ToString());
        Console.WriteLine($"Sözlük: {path} — toplam {existing.Count} girdi, {added} yeni aday");
    }

    /// <summary>Kelime cümle başında mı (metin başı, . ! ? : satır sonu ya da açılış tırnağından sonra)?</summary>
    private static bool SentenceStart(string s, int idx)
    {
        int j = idx - 1;
        while (j >= 0 && s[j] == ' ') j--;
        return j < 0 || ".!?:\n\"“‘(—-…".Contains(s[j]);
    }

    public static Dictionary<string, GlossaryEntry> Load(string root)
    {
        string path = PathOf(root);
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<List<GlossaryEntry>>(File.ReadAllText(path), Json.Pretty)!.ToDictionary(g => g.Id);
    }

    public static string Slug(string s)
    {
        string d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (char c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            char l = char.ToLowerInvariant(c);
            sb.Append(l is >= 'a' and <= 'z' or >= '0' and <= '9' ? l : '_');
        }
        return Regex.Replace(sb.ToString(), "_+", "_").Trim('_');
    }
}
