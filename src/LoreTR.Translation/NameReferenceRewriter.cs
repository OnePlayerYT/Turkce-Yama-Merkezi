using System.Text.RegularExpressions;

namespace LoreTR.Translation;

/// <summary>
/// "Orijinal" ad modunda eşya, silah, zırh ve yetenek ADLARI İngilizce kalır; ama başka metinlerin (açıklama, öğretici, diyalog)
/// içinde geçen aynı adlar Türkçe çeviriyle kalırsa oyuncu hem "Grave Glovewort" hem "Mezar Zambağı" görür. Bu sınıf, bir metindeki
/// ad atıflarını İngilizce adına döndürür ve Türkçe hal ekini İngilizce adın okunuşuna göre yeniden üretir.
///
/// Güvenlik: bir ad yalnızca İNGİLİZCE kaynak metinde de geçiyorsa değiştirilir (ör. kaynakta "torch" varsa ve Türkçede "meşale" ise
/// ama ad "Torch" ise tek sözcüklü adlar yalnızca büyük harfli yazımda). Böylece sıradan sözcükler yanlışlıkla değişmez.
/// </summary>
public sealed class NameReferenceRewriter
{
    private sealed record Pair(string En, string Tr, bool Single, string Pron);

    private readonly Dictionary<string, List<Pair>> _byFirstWord = new(StringComparer.Ordinal);
    public int PairCount { get; }

    private static readonly Regex IndexRx = new(@"\s*(\[\d+\]|\+\d+)$", RegexOptions.Compiled);
    private static readonly Regex WordRx = new(@"[A-Za-z0-9']+", RegexOptions.Compiled);

    /// <summary>names: (orijinal İngilizce ad, Türkçe karşılığı) çiftleri.</summary>
    public NameReferenceRewriter(IEnumerable<(string En, string Tr)> names)
    {
        var tr2en = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        void Add(string en, string tr)
        {
            if (!Usable(en, tr)) return;
            if (!tr2en.TryGetValue(tr, out var set)) tr2en[tr] = set = new HashSet<string>(StringComparer.Ordinal);
            set.Add(en);
        }
        foreach (var (en0, tr0) in names)
        {
            string en = en0.Trim(), tr = tr0.Trim();
            Add(en, tr);
            string be = IndexRx.Replace(en, ""), bt = IndexRx.Replace(tr, "");
            if (be != en && bt != tr) Add(be, bt);     // "Mezar X [1]" → "Mezar X"
        }
        int n = 0;
        foreach (var (tr, ens) in tr2en)
        {
            if (ens.Count != 1) continue;               // aynı Türkçe ad birden çok İngilizce adı karşılıyorsa belirsiz: atla
            string en = ens.First();
            var pair = new Pair(en, tr, !en.Contains(' '), EnPronunciation(en));
            string first = WordRx.Match(en).Value.ToLowerInvariant();
            if (first.Length == 0) continue;
            if (!_byFirstWord.TryGetValue(first, out var list)) _byFirstWord[first] = list = [];
            list.Add(pair);
            n++;
        }
        PairCount = n;
    }

    private static bool Usable(string en, string tr)
    {
        if (en.Length < 4 || tr.Length < 4 || en == tr) return false;
        if (en.IndexOfAny(['\n', '<', '%', '{', '?']) >= 0 || tr.IndexOfAny(['\n', '<', '%', '{', '?']) >= 0) return false;
        return en.Any(char.IsLetter) && tr.Any(char.IsLetter);
    }

    /// <summary>İngilizce adın Türkçe okunuşuna yakın yazım (yalnızca ek ünlü uyumu için): sessiz e düşer, ea/ee → i, oo/ou → u, ai/ay → e.</summary>
    internal static string EnPronunciation(string en)
    {
        var m = Regex.Matches(en, "[A-Za-z]+");
        if (m.Count == 0) return "e";
        string w = m[^1].Value.ToLowerInvariant();
        if (Regex.IsMatch(w, "a[^aeiouy]e$")) w = w[..^3] + "e" + w[^2..];   // Grace, Blade, Cave: "ey" sesi → ince ünlü
        if (w.Length > 3 && w[^1] == 'e' && "aeiouy".IndexOf(w[^2]) < 0 && !w.EndsWith("le")) w = w[..^1];
        w = w.Replace("ea", "i").Replace("ee", "i").Replace("oo", "u").Replace("ou", "u").Replace("ai", "e").Replace("ay", "e");
        if (w.EndsWith('y')) w = w[..^1] + "i";
        return w;
    }

    private static readonly Regex YonRx = new("^[yn]?[ae]$", RegexOptions.Compiled);
    private static readonly Regex BelRx = new("^[yn]?[ıiuü]$", RegexOptions.Compiled);
    private static readonly Regex BulRx = new("^n?[dt][ae]$", RegexOptions.Compiled);
    private static readonly Regex AyrRx = new("^n?[dt][ae]n$", RegexOptions.Compiled);
    private static readonly Regex IlgRx = new("^n?[ıiuü]n$", RegexOptions.Compiled);
    private static readonly Regex VasRx = new("^y?l[ae]$", RegexOptions.Compiled);

    private static TurkishCase? Classify(string suffix)
    {
        string s = suffix.ToLower(TurkishSuffix.Tr);
        if (AyrRx.IsMatch(s)) return TurkishCase.Ayrilma;
        if (BulRx.IsMatch(s)) return TurkishCase.Bulunma;
        if (IlgRx.IsMatch(s)) return TurkishCase.Ilgi;
        if (YonRx.IsMatch(s)) return TurkishCase.Yonelme;
        if (BelRx.IsMatch(s)) return TurkishCase.Belirtme;
        if (VasRx.IsMatch(s)) return TurkishCase.Vasita;
        return null;
    }

    private static readonly Regex PossRx = new("^[ıiuü]([mn])[ıiuü]z$", RegexOptions.Compiled);
    private static readonly string[] Rests = ["ydı", "ydi", "ydu", "ydü", "dı", "di", "du", "dü", "tı", "ti", "tu", "tü", "ki"];
    private const string BackV = "aıou", RoundV = "oöuü", AllV = "aeıioöuü";

    private static char FourWay(string pron)
    {
        char v = pron.ToLower(TurkishSuffix.Tr).LastOrDefault(ch => AllV.Contains(ch));
        if (v == '\0') v = 'e';
        bool back = BackV.Contains(v), round = RoundV.Contains(v);
        return back ? (round ? 'u' : 'ı') : (round ? 'ü' : 'i');
    }

    /// <summary>Türkçe ek dizisini (apostroftan sonrası) İngilizce adın okunuşuna göre yeniden üretir. null = tanınmayan ek (olduğu gibi bırakılır).</summary>
    private static string? ConvertSuffix(string suffix, string pron)
    {
        if (Classify(suffix) is { } c0) return TurkishSuffix.For(pron, c0);
        string s = suffix.ToLower(TurkishSuffix.Tr);
        var pm = PossRx.Match(s);                                   // -ınız / -ımız (iyelik)
        if (pm.Success) { char v = FourWay(pron); return $"{v}{pm.Groups[1].Value}{v}z"; }
        foreach (string rest in Rests)                              // hal eki + ki / hikâye kipi: "-ndaki", "-ndandı"
            if (s.Length > rest.Length && s.EndsWith(rest, StringComparison.Ordinal) && Classify(s[..^rest.Length]) is { } c1)
            {
                string head = TurkishSuffix.For(pron, c1);
                if (rest == "ki") return head + "ki";
                char hv = FourWay(head);
                return head + new string(rest.Select(ch => "ıiuü".Contains(ch) ? hv : ch).ToArray());
            }
        return null;
    }

    /// <summary>Tek sözcüklü ad cümle başında ya da tek başına etiket olarak geçiyorsa (sıradan sözcük olma ihtimali yüksek) değiştirilmez.</summary>
    private static bool LooksGeneric(string text, Match m)
    {
        if (text.Trim() == m.Value) return true;                    // bütün metin = ad (menü etiketi vb.)
        string prefix = text[..m.Index];
        if (prefix.Length == 0 || prefix[^1] == '\n') return true;
        string t = prefix.TrimEnd(' ', '\t');
        return t.Length == 0 || t[^1] is '.' or '!' or '?';
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c);

    /// <summary>İngilizce kaynak metinde ad (tam sözcük sınırıyla; çoğul s/es/'s kabul) geçiyor mu?</summary>
    private static bool EnContains(string enSource, Pair p)
    {
        // Büyük/küçük harf BİREBİR eşleşir: kaynakta "a battle hammer" gibi küçük harfli sıradan kullanım ad sayılmaz
        // (ad atıfları İngilizce metinde de ad olarak, yani büyük harfle yazılır).
        const StringComparison cmp = StringComparison.Ordinal;
        int from = 0;
        while (from < enSource.Length)
        {
            int i = enSource.IndexOf(p.En, from, cmp);
            if (i < 0) return false;
            bool leftOk = i == 0 || !IsWordChar(enSource[i - 1]);
            int after = i + p.En.Length;
            bool rightOk = after >= enSource.Length || !IsWordChar(enSource[after]);
            if (!rightOk)
            {
                var rest = enSource.AsSpan(after);
                foreach (string pl in new[] { "es", "s", "'s", "’s" })
                    if (rest.StartsWith(pl, StringComparison.Ordinal) && (after + pl.Length >= enSource.Length || !IsWordChar(enSource[after + pl.Length]))) { rightOk = true; break; }
            }
            if (leftOk && rightOk) return true;
            from = i + 1;
        }
        return false;
    }

    /// <summary>trText içindeki ad atıflarını İngilizce adına çevirir. replaced: değişen atıf sayısı.</summary>
    public string Rewrite(string enSource, string trText, out int replaced)
    {
        replaced = 0;
        if (PairCount == 0 || string.IsNullOrEmpty(enSource) || string.IsNullOrEmpty(trText)) return trText;
        List<Pair>? cands = null;
        foreach (Match m in WordRx.Matches(enSource))
            if (_byFirstWord.TryGetValue(m.Value.ToLowerInvariant(), out var list)) (cands ??= []).AddRange(list);
        if (cands == null) return trText;
        string result = trText;
        foreach (var p in cands.Distinct().OrderByDescending(x => x.En.Length))
        {
            if (!EnContains(enSource, p)) continue;
            result = ReplaceTr(result, p, p.Tr, p.En, ref replaced);
        }
        return result;
    }

    private static string ReplaceTr(string text, Pair p, string trVariant, string enText, ref int replaced)
    {
        if (text.IndexOf(trVariant, StringComparison.Ordinal) < 0) return text;
        var rx = new Regex(@"(?<![\p{L}\p{N}])" + Regex.Escape(trVariant) + @"(?:['’](\p{L}+))?(?![\p{L}\p{N}])");
        int count = 0;
        string res = rx.Replace(text, m =>
        {
            if (p.Single && LooksGeneric(text, m)) return m.Value;
            count++;
            if (!m.Groups[1].Success) return enText;
            string suffix = m.Groups[1].Value;
            return enText + "'" + (ConvertSuffix(suffix, p.Pron) ?? suffix);
        });
        replaced += count;
        return res;
    }
}
