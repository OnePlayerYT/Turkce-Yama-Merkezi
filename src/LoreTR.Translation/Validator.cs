using System.Text.RegularExpressions;

namespace LoreTR.Translation;

public enum Severity { Kritik, Uyari, Bilgi }

public sealed record Issue(Severity Level, string Code, string Message)
{
    public override string ToString() => $"[{Level}] {Code}: {Message}";
}

/// <summary>
/// Çeviri metni doğrulayıcı (docs/ARCHITECTURE_PROPOSAL.md §4.4). Hem geliştirici hattında hem oyuncu tarafında
/// derleme sırasında çalışır. Kritik sorunlu kayıt oyuna YAZILMAZ; orijinal kalır.
/// </summary>
public static partial class Validator
{
    [GeneratedRegex(@"<\?[^>]*?\?>")] public static partial Regex PlaceholderRx();
    [GeneratedRegex(@"<(?!\?)[^<>\r\n]{1,80}>")] private static partial Regex StageRx();

    public static List<Issue> Check(string source, string? translation, string category,
        IReadOnlyDictionary<string, GlossaryEntry> glossary, ISet<int>? charset)
    {
        var issues = new List<Issue>();
        if (string.IsNullOrWhiteSpace(translation))
        {
            if (!string.IsNullOrWhiteSpace(source)) issues.Add(new(Severity.Kritik, "bos", "Çeviri boş"));
            return issues;
        }

        // 1) Yer tutucular birebir
        var ps = PlaceholderRx().Matches(source).Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var pt = PlaceholderRx().Matches(translation).Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal).ToList();
        if (!ps.SequenceEqual(pt))
            issues.Add(new(Severity.Kritik, "yer_tutucu", $"Kaynak [{string.Join(" ", ps)}] ≠ çeviri [{string.Join(" ", pt)}]"));

        // 2) Terim belirteçleri
        if (TermTokens.HasMalformed(translation)) issues.Add(new(Severity.Kritik, "bozuk_belirtec", "Kapanmamış ya da hatalı {{…}}"));
        foreach (var t in TermTokens.Find(translation))
        {
            if (!glossary.ContainsKey(t.Id)) issues.Add(new(Severity.Kritik, "bilinmeyen_terim", t.Id));
            if (TurkishSuffix.Parse(t.CaseCode) == null) issues.Add(new(Severity.Kritik, "hal_kodu", $"{t.Id}|{t.CaseCode}"));
        }
        if (issues.Any(i => i.Level == Severity.Kritik && i.Code is "bilinmeyen_terim" or "hal_kodu" or "bozuk_belirtec"))
            return issues;

        // 3) Her iki profil biçimiyle çöz ve karakter kümesini denetle
        string trForm = TermTokens.Render(translation, glossary, _ => true);
        string enForm = TermTokens.Render(translation, glossary, _ => false);
        if (charset != null)
        {
            var bad = (trForm + enForm).Where(ch => ch != '\n' && ch != '\r' && !charset.Contains(ch)).Distinct().ToList();
            if (bad.Count > 0) issues.Add(new(Severity.Kritik, "font_disi", "Fontta olmayan karakter: " + string.Concat(bad)));
        }

        // 4) Sahne yönergeleri <…>
        int ss = StageRx().Matches(source).Count, st = StageRx().Matches(translation).Count;
        if (ss != st) issues.Add(new(Severity.Uyari, "sahne_yonergesi", $"Kaynakta {ss}, çeviride {st} adet <…>"));

        // 5) Satır sonları
        int ns = source.Count(c => c == '\n'), nt = translation.Count(c => c == '\n');
        if (ns != nt) issues.Add(new(Severity.Uyari, "satir_sonu", $"Kaynakta {ns}, çeviride {nt} satır sonu"));

        // 6) Uzunluk oranı (Türkçe biçimle)
        if (source.Length >= 12)
        {
            double r = (double)trForm.Length / source.Length;
            double max = category.EndsWith("_names") || category == "menu_ui" ? 1.8 : 1.6;
            if (r > max) issues.Add(new(Severity.Uyari, "uzun", $"Çeviri kaynağın {r:0.00} katı (eşik {max})"));
            if (r < 0.4) issues.Add(new(Severity.Uyari, "kisa", $"Çeviri kaynağın {r:0.00} katı"));
        }

        // 7) Tamamen büyük harfli kaynak
        if (source.Any(char.IsLetter) && source.Where(char.IsLetter).All(char.IsUpper) && source.Count(char.IsLetter) >= 3)
            if (trForm != TurkishSuffix.Upper(trForm))
                issues.Add(new(Severity.Uyari, "buyuk_harf", "Kaynak büyük harfli; çeviri Türkçe kurala göre büyük harf olmalı (i→İ)"));

        // 8) Yüzde, boşluklar, çevrilmemiş metin
        if (source.Count(c => c == '%') != translation.Count(c => c == '%'))
            issues.Add(new(Severity.Uyari, "yuzde", "% sayısı farklı"));
        if (translation.Contains("  ")) issues.Add(new(Severity.Bilgi, "cift_bosluk", "Çift boşluk"));
        if (translation != translation.Trim() && source == source.Trim()) issues.Add(new(Severity.Bilgi, "kenar_bosluk", "Baş/son boşluk"));
        if (translation == source && source.Count(char.IsLetter) > 3 && !category.EndsWith("_names"))
            issues.Add(new(Severity.Uyari, "cevrilmemis", "Çeviri kaynakla aynı"));

        // 9) Sözlükte belirteçli olması gereken terim düz yazılmış mı? (yalnızca Token = true girdiler; D-11 sonrası
        //    özel isimler belirteçsiz yazılır, bu denetim eski belirteçli akış içindir)
        foreach (GlossaryEntry g in glossary.Values)
        {
            if (!g.Token || g.En.Length < 4) continue;
            if (source.Contains(g.En, StringComparison.Ordinal) && !TermTokens.Find(translation).Any(t => t.Id == g.Id))
                issues.Add(new(Severity.Uyari, "belirtec_eksik", $"Kaynakta '{g.En}' var ama {{{{T:{g.Id}}}}} kullanılmamış"));
        }

        // 10) D-11: Özel isimler ÇEVRİLMEZ. Kaynakta geçen her "isim" çeviride İngilizce yazımıyla bulunmalı.
        //     Sabit karşılıklı terimler ("terim") verilen Türkçeyle yazılmalı (uyarı).
        foreach (GlossaryEntry g in TermMatcher.MatchNames(source, glossary))
            if (!TermMatcher.NamePreserved(enForm, g.En))
                issues.Add(new(Severity.Kritik, "ozel_isim_kayip", $"'{g.En}' çeviride İngilizce yazımıyla yok (çevrilmiş ya da düşmüş)"));
        foreach (GlossaryEntry g in TermMatcher.Match(source, glossary).Concat(TermMatcher.MatchMechanics(source, glossary)).Distinct())
            if (g.Kind == "terim" && !string.IsNullOrEmpty(g.Tr) && !TermMatcher.TermUsed(trForm, g.Tr))
                issues.Add(new(Severity.Uyari, "terim_farkli", $"'{g.En}' için sabit karşılık '{g.Tr}' kullanılmamış"));
        return issues;
    }
}
