using System.Text;
using System.Text.RegularExpressions;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>
/// "isim-tr": Türkçe modda çevrilebilen özel adları (yer, unvan, lakap) Türkçeleştirir.
/// Girdi: docs/isim-karar-*.tsv ("İngilizce ⇥ Türkçe"). Mevcut Türkçe metinlerdeki İngilizce adı yeni karşılığıyla değiştirir
/// ve Türkçe ekleri yeniden üretir (Land of Reeds'in → Sazlık Diyarı'nın). PlaceName/NpcName tablolarında değişen kayıtlar pakete yeni satır olarak eklenir.
/// </summary>
internal static class NameTr
{
    public static Dictionary<string, string> LoadMap(IEnumerable<string> files)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string f in files)
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var p = line.Split('\t');
                if (p.Length != 2 || p[0].Trim().Length == 0 || p[1].Trim().Length == 0) throw new InvalidDataException($"{f}: bozuk satır: {line}");
                map[p[0].Trim()] = p[1].Trim();   // sonraki dosya öncekini ezer
            }
        return map;
    }

    public sealed class Replacer
    {
        private readonly Dictionary<string, string> _map;
        private readonly Regex _rx;
        public int Count;
        public readonly Dictionary<string, int> PerPhrase = new();
        public readonly List<string> Unhandled = [];

        public Replacer(Dictionary<string, string> map)
        {
            _map = map;
            string alt = string.Join("|", map.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape));
            _rx = new Regex($@"(?<![\p{{L}}\p{{N}}])({alt})(?:['’]([\p{{L}}]+))?(?![\p{{L}}])", RegexOptions.CultureInvariant);
        }

        public string Apply(string text) => _rx.Replace(text, m =>
        {
            string en = m.Groups[1].Value, tr = _map[en];
            Count++; PerPhrase[en] = PerPhrase.GetValueOrDefault(en) + 1;
            if (!m.Groups[2].Success) return tr;
            string suffix = m.Groups[2].Value;
            var (plural, c) = InferCase(suffix);
            if (c == null)
            {
                // Bilinmeyen ek (daki, li, tir, dı, 's ...): ünlüleri ve d/t'yi yeni sözcüğün okunuşuna uydur, ekin kendisini koru
                Unhandled.Add($"{en}'{suffix}");
                bool isPl = Regex.IsMatch(suffix, "^(ler|lar)");
                string rest = isPl ? suffix[3..] : suffix;
                if (rest == "s") return TurkishSuffix.Inflect(tr, tr, true, TurkishCase.Ilgi, null, Possessive(tr));
                if (!isPl && Regex.IsMatch(rest, "^(nd|d|t)[ae]ki$"))   // Sığınağı'ndaki, Ara Topraklar'daki
                    return TurkishSuffix.Inflect(tr, tr, true, TurkishCase.Bulunma, null, Possessive(tr)) + "ki";
                return isPl ? Pluralize(tr) + Reharmonize(rest, tr) : tr + "'" + Reharmonize(rest, tr);
            }
            if (!plural) return TurkishSuffix.Inflect(tr, tr, properNoun: true, c.Value, null, Possessive(tr));
            string pl = Pluralize(tr);
            return c.Value == TurkishCase.Yalin ? pl : TurkishSuffix.Inflect(pl, pl, properNoun: false, c.Value);
        });

        /// <summary>Eski ekten hâli çıkarır (ör. "nın" → Ilgi, "ya" → Yonelme).</summary>
        public static (bool Plural, TurkishCase? C) InferCase(string s)
        {
            bool plural = false;
            if (Regex.IsMatch(s, "^(ler|lar)")) { plural = true; s = s[3..]; }
            TurkishCase? c = s switch
            {
                "" => TurkishCase.Yalin,
                _ when Regex.IsMatch(s, "^n?[ıiuü]n$") => TurkishCase.Ilgi,
                _ when Regex.IsMatch(s, "^[yn]?[ae]$") => TurkishCase.Yonelme,
                _ when Regex.IsMatch(s, "^[yn]?[ıiuü]$") => TurkishCase.Belirtme,
                _ when Regex.IsMatch(s, "^(nd|d|t)[ae]$") => TurkishCase.Bulunma,
                _ when Regex.IsMatch(s, "^(nd|d|t)[ae]n$") => TurkishCase.Ayrilma,
                _ when Regex.IsMatch(s, "^[yn]?l[ae]$") => TurkishCase.Vasita,
                _ => null,
            };
            return (plural, c);
        }

        /// <summary>Son sözcük iyelik ekli mi (Kalesi, Diyarı)? Öyleyse hal eki zamir n'si alır (Kalesi'ne).</summary>
        public static bool Possessive(string phrase)
        {
            string last = phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1].ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
            if (Regex.IsMatch(last, "(si|sı|su|sü)$")) return true;
            if (phrase.Contains(' ') && Regex.IsMatch(last, @"[^aeıioöuü][ıiuü]$") && !Regex.IsMatch(last, "(li|lı|lu|lü|siz|sız|suz|süz)$")) return true;
            return false;
        }

        /// <summary>Eki yeni sözcüğün ünlü uyumuna ve son ünsüzüne göre uyarlar (d↔t, a↔e, ı/i/u/ü).</summary>
        private static string Reharmonize(string suffix, string word)
        {
            var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            string w = new string(word.ToLower(tr).Where(char.IsLetter).ToArray());
            char lv = w.LastOrDefault(ch => "aeıioöuü".Contains(ch)); if (lv == '\0') lv = 'e';
            bool back = "aıou".Contains(lv), rounded = "oöuü".Contains(lv);
            char a = back ? 'a' : 'e', i = back ? (rounded ? 'u' : 'ı') : (rounded ? 'ü' : 'i');
            bool hard = "fstkçşhp".Contains(w[^1]);
            bool endsVowel = "aeıioöuü".Contains(w[^1]);
            if (endsVowel && Regex.IsMatch(suffix, "^[ıiuü]m[ıiuü]z")) suffix = suffix[1..];            // Lordumuz (iyelik): ünlü düşer
            else if (endsVowel && suffix.Length > 0 && "ıiuü".Contains(suffix[0])) suffix = "y" + suffix;   // Lekeli'yim, Lekeli'yiz (bildirme eki): kaynaştırma y
            else if (!endsVowel && suffix.StartsWith("y") && suffix.Length > 1 && "ıiuüae".Contains(suffix[1])) suffix = suffix[1..];
            var sb = new StringBuilder();
            for (int k = 0; k < suffix.Length; k++)
            {
                char ch = suffix[k];
                if (ch is 'a' or 'e') sb.Append(a);
                else if (ch is 'ı' or 'i' or 'u' or 'ü') sb.Append(i);
                else if (k == 0 && ch is 'd' or 't') sb.Append(hard ? 't' : 'd');
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        private static string Pluralize(string w)
        {
            string l = w.ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
            char lv = l.LastOrDefault(ch => "aeıioöuü".Contains(ch));
            return w + ("aıou".Contains(lv) ? "lar" : "ler");
        }
    }

    public static void Run(string root, string runPath, string[] mapFiles, bool dry)
    {
        var map = LoadMap(mapFiles);
        var rep = new Replacer(map);
        var src = SourceStore.Load(root);
        var byK = src.Entries.ToDictionary(e => e.K);
        var rows = Jsonl.Read<TranslationEntry>(runPath);
        Console.WriteLine($"Karşılık sayısı: {map.Count}; çeviri satırı: {rows.Count}");

        // 1) Mevcut Türkçe metinlerde adları değiştir
        int changed = 0; var samples = new List<string>();
        var rnd = new Random(7);
        foreach (var t in rows)
        {
            string after = rep.Apply(t.T);
            if (after == t.T) continue;
            changed++;
            if (rnd.Next(60) == 0 && samples.Count < 120) samples.Add($"[{t.K}]\n  ÖNCE: {Flat(t.T)}\n  SONRA: {Flat(after)}");
            if (!dry) { t.T = after; t.Note = (t.Note == null ? "" : t.Note + "; ") + "isim-tr"; }
        }
        Console.WriteLine($"Metni değişen kayıt: {changed} ({rep.Count} yer değiştirme)");

        // 2) PlaceName / NpcName tabloları: değişen kayıtlar yeni satır olur
        var have = rows.Select(r => r.K).ToHashSet();
        var added = new List<TranslationEntry>(); var unchangedMulti = new List<string>();
        foreach (var e in src.Entries.Where(e => e.Category is "place_names" or "npc_names" && e.Group != "dlc02" && !string.IsNullOrWhiteSpace(e.Src) && !have.Contains(e.K)))
        {
            bool exact = map.TryGetValue(e.Src.Trim(), out string? ex); string tr = exact ? ex! : rep.Apply(e.Src);
            if (tr == e.Src) { if (e.Src.Contains(' ')) unchangedMulti.Add($"{e.Category}: {e.Src}"); continue; }
            if (!exact && Regex.IsMatch(tr, @"\b(the|of|and|Old|Young|Lady|Lord|Knight|Church|Cathedral|Gate|Tower|House|Great|Giant|Royal|Black|White|Red|Night|King|Queen|Prince|Princess|Sir|Master|Elder|Keeper|Hunter)\b")) { unchangedMulti.Add($"YARIM: {e.Src} => {tr}"); continue; }
            added.Add(new TranslationEntry { K = e.K, H = e.H, T = tr, Status = TranslationStatus.Draft, By = "isim-tr", Note = "isim-tr (docs/isim-karar-*.tsv)", Ts = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") });
        }
        Console.WriteLine($"Yeni ad satırı (PlaceName/NpcName): {added.Count}; değişmeyen çok sözcüklü ad: {unchangedMulti.Count}");
        if (rep.Unhandled.Count > 0) Console.WriteLine($"Eki çözülemeyen: {rep.Unhandled.Count} → {string.Join(", ", rep.Unhandled.Distinct().Take(15))}");

        string rep1 = Path.Combine(root, "work", "isim-tr");
        Directory.CreateDirectory(rep1);
        File.WriteAllText(Path.Combine(rep1, "ornekler.txt"), string.Join("\n\n", samples), new UTF8Encoding(false));
        File.WriteAllLines(Path.Combine(rep1, "degismeyen-adlar.txt"), unchangedMulti.Distinct().OrderBy(x => x), new UTF8Encoding(false));
        File.WriteAllLines(Path.Combine(rep1, "yeni-adlar.txt"), added.Select(a => $"{byK[a.K].Src}  =>  {a.T}"), new UTF8Encoding(false));
        File.WriteAllLines(Path.Combine(rep1, "kullanilan.txt"), rep.PerPhrase.OrderByDescending(x => x.Value).Select(x => $"{x.Value}\t{x.Key} => {map[x.Key]}"), new UTF8Encoding(false));

        if (dry) { Console.WriteLine("(deneme: dosya yazılmadı; raporlar work/isim-tr/)"); return; }
        string bak = runPath + ".isim-oncesi.bak";
        if (!File.Exists(bak)) File.Copy(runPath, bak);
        rows.AddRange(added);
        Jsonl.Write(runPath, rows.OrderBy(x => x.K, StringComparer.Ordinal));
        Console.WriteLine($"Yazıldı: {runPath} (yedek: {Path.GetFileName(bak)})");
    }

    private static string Flat(string s) => s.Replace("\r", "").Replace('\n', '⏎');
}
