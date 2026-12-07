using System.Globalization;
using System.Runtime.CompilerServices;

namespace LoreTR.Translation;

/// <summary>
/// Bir metinde geçen sözlük girdilerini bulur (DECISIONS D-11). En uzun eşleşme önce gelir ve eşleşen bölüm
/// maskelenir; böylece "Bloody Finger Hunter Yura" bulunduğunda içindeki "Bloody Finger" ayrıca sayılmaz.
/// Özel isimler büyük/küçük harfe duyarlı, mekanik terimler (Category = "mekanik") duyarsız eşleşir.
/// </summary>
public static class TermMatcher
{
    private static readonly ConditionalWeakTable<object, List<GlossaryEntry>> Sorted = new();
    private static readonly ConditionalWeakTable<object, List<GlossaryEntry>> SortedNames = new();

    public static bool Active(GlossaryEntry g) => g.Kind is "isim" or "terim" && g.En.Length >= 2;

    /// <summary>Tüm etkin girdiler (isim + terim), en uzun önce, maskeli.</summary>
    public static List<GlossaryEntry> Match(string text, IReadOnlyDictionary<string, GlossaryEntry> glossary) =>
        MatchIn(text, Sorted.GetValue(glossary, _ => glossary.Values.Where(Active)
            .OrderByDescending(g => g.En.Length).ThenBy(g => g.Id, StringComparer.Ordinal).ToList()));

    /// <summary>
    /// Yalnızca özel isimler. Terimler bu taramada maskelemez: "Nomadic Merchant's Bell Bearing" (terim) içindeki
    /// "Nomadic Merchant" (isim) de bulunur ve korunması denetlenir.
    /// </summary>
    public static List<GlossaryEntry> MatchNames(string text, IReadOnlyDictionary<string, GlossaryEntry> glossary) =>
        MatchIn(text, SortedNames.GetValue(glossary, _ => glossary.Values.Where(g => Active(g) && g.Kind == "isim")
            .OrderByDescending(g => g.En.Length).ThenBy(g => g.Id, StringComparer.Ordinal).ToList()));

    private static readonly ConditionalWeakTable<object, List<GlossaryEntry>> SortedMech = new();

    /// <summary>
    /// Yalnızca mekanik/stat terimleri; daha uzun eşya adları bunları maskelemez ("Mushroom-Seller's Bell Bearing"
    /// içindeki "Bell Bearing" = "Çan Nişanı" da istemde gösterilir ve denetlenir).
    /// </summary>
    public static List<GlossaryEntry> MatchMechanics(string text, IReadOnlyDictionary<string, GlossaryEntry> glossary) =>
        MatchIn(text, SortedMech.GetValue(glossary, _ => glossary.Values.Where(g => Active(g) && g.Kind == "terim" && g.Category is "mekanik" or "stat")
            .OrderByDescending(g => g.En.Length).ThenBy(g => g.Id, StringComparer.Ordinal).ToList()));

    private static List<GlossaryEntry> MatchIn(string text, List<GlossaryEntry> list)
    {
        var found = new List<GlossaryEntry>();
        if (string.IsNullOrEmpty(text) || list.Count == 0) return found;
        char[] buf = text.ToCharArray();
        string cur = text;
        bool dirty = false;
        foreach (GlossaryEntry g in list)
        {
            var cmp = g.Category == "mekanik" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!text.Contains(g.En, cmp)) continue; // hızlı ön eleme (çoğu girdi burada düşer)
            if (dirty) { cur = new string(buf); dirty = false; }
            bool hit = false;
            int i = 0;
            while ((i = cur.IndexOf(g.En, i, cmp)) >= 0)
            {
                int end = i + g.En.Length;
                if (WordAt(cur, i, end))
                {
                    hit = true; dirty = true;
                    for (int j = i; j < end; j++) buf[j] = '\u0001'; // maskele: daha kısa terimler burada eşleşmesin
                }
                i = end;
            }
            if (hit) found.Add(g);
        }
        return found;
    }

    /// <summary>Kelime sınırı; sağda İngilizce çoğul "s" ya da iyelik "'s" olabilir.</summary>
    public static bool WordAt(string text, int start, int end)
    {
        bool left = start == 0 || !char.IsLetterOrDigit(text[start - 1]);
        bool right = end >= text.Length || !char.IsLetterOrDigit(text[end]) ||
                     text[end] == 's' && (end + 1 >= text.Length || !char.IsLetter(text[end + 1]));
        return left && right;
    }

    /// <summary>
    /// Özel isim çeviride İngilizce yazımıyla korunmuş mu? Virgülle ayrılmış unvan parçaları ve "'s" iyeliği ayrı ayrı
    /// aranır ("Miquella's Haligtree" → "Miquella'nın Haligtree'si" geçerli). Sondaki çoğul "s" düşebilir
    /// ("Albinaurics" → "Albinauric'ler").
    /// </summary>
    public static bool NamePreserved(string translation, string en)
    {
        foreach (string raw in en.Split([", ", "'s "], StringSplitOptions.RemoveEmptyEntries))
        {
            string part = raw.EndsWith("'s") ? raw[..^2] : raw;
            if (part.Length == 0) continue;
            if (translation.Contains(part, StringComparison.Ordinal)) continue;
            if (part.Length > 4 && part.EndsWith('s') && translation.Contains(part[..^1], StringComparison.Ordinal)) continue;
            return false;
        }
        return true;
    }

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Sabit Türkçe karşılık kullanılmış mı? Ek ve yumuşama için son kelimenin son harfi esnek tutulur.</summary>
    public static bool TermUsed(string translation, string tr)
    {
        string t = translation.ToLower(Tr);
        string[] words = tr.ToLower(Tr).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        string last = words[^1];
        string lastStem = last.Length > 3 ? last[..^1] : last;
        string head = string.Join(' ', words[..^1]);
        string probe = head.Length > 0 ? head + " " + lastStem : lastStem;
        return t.Contains(probe, StringComparison.Ordinal);
    }
}
