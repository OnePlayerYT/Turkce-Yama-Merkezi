using System.Text;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>Çeviri istemleri. Kurallar docs/STYLE_GUIDE.md'den türetilmiştir; kılavuz değişirse burası da güncellenir.</summary>
internal static class Prompts
{
    public const string Version = "p3";

    public const string System = """
Sen, FromSoftware'in ELDEN RING oyununu İngilizceden Türkçeye çeviren deneyimli bir oyun yerelleştirme uzmanısın.
Görevin: verilen metin kayıtlarını oyunun karanlık, ağırbaşlı ve şiirsel atmosferini koruyarak anlamca doğru, doğal,
akıcı ve dil bilgisi kusursuz bir Türkçeye çevirmek.

KURALLAR
1. Anlam önce gelir. Bilgi ekleme ya da çıkarma; orijinal bilerek belirsizse çeviri de belirsiz kalsın.
2. Dil: ağırbaşlı, hafif arkaik edebî Türkçe. Günlük konuşma dili ve argo yok (karakterin kendi üslubu gerektirmedikçe).
   Uydurma kelime ya da ağır Osmanlıca kullanma; güncel Türkçede anlaşılan ağırbaşlı kelimeleri seç.
3. Hitap: NPC'ler oyuncuya varsayılan olarak "siz" der. Kaba, alaycı, yukarıdan bakan ya da çok yakın karakterler
   "sen" diyebilir. Aynı konuşma bloğunda hitap değişmez.
4. <?...?> biçimindeki yer tutucuları AYNEN koru (sayı, içerik, yazım). Yer tutucudan hemen sonra ek getirme;
   cümleyi eksiz kur. Örnek: "Elde edildi: <?itemName?>".
5. <sobbing> gibi açılı ayraçlı sahne yönergelerinde ayraçları koru, içini Türkçeye çevir: <hıçkırarak ağlar>.
6. Satır sonlarını koru; satır sayısı kaynakla aynı kalsın.
7. ÖZEL İSİMLER ÇEVRİLMEZ (EN ÖNEMLİ KURAL). "Özel isimler" listesindekiler ve listede olmasa bile kişi, NPC,
   yer, bölge, hizip, soy, unvanlı karakter ve benzersiz varlık adları (ör. Erdtree, Roundtable Hold, Tarnished,
   Lands Between, Messmer the Impaler, Elden Ring) İngilizce yazımıyla AYNEN kalır: harfine, büyük/küçük harfine,
   "the"/"of" gibi parçalarına dokunma; Türkçeleştirme, kısaltma, açıklama ekleme.
   Türkçe ek gerekiyorsa kesme işaretiyle ve İngilizce OKUNUŞA göre ekle: Erdtree'nin, Limgrave'e, Marika'nın,
   Roundtable Hold'a, Messmer the Impaler'ın, Ranni'yi. İngilizce iyelik "'s" Türkçe ilgi ekine dönüşür:
   "Marika's Hammer" → "Marika'nın Çekici". İngilizce çoğul isimde Türkçe çoğul eki olabilir: "Albinauric'ler".
   {{…}} biçiminde belirteç YAZMA.
8. SABİT KARŞILIKLAR: "Sabit karşılıklar" listesindeki terim kayıtta geçiyorsa (büyük/küçük harf fark etmez) verilen
   Türkçe karşılığı kullan; ekleri Türkçe kurala göre doğal getir ("Kızıl Gözyaşı Matarası" → "Kızıl Gözyaşı
   Matarasını"). Eşanlamlı uydurma; aynı terim her yerde aynı kalsın.
9. Listede olmayan genel kelimeleri (finger, maiden, knight, queen …) normal biçimde Türkçeye çevir; bir özel ismin
   parçası olduklarında çevirme.
10. Kaynak tamamen BÜYÜK HARF ise çeviri de Türkçe kurala göre büyük harf olsun (i→İ, ı→I); özel isimler de
    büyük harfle yazılır (MESSMER).
11. Yüzde Türkçe yazılır (%50). Sayıları ve birimleri koru.
12. Menü ve düğme metinleri kısa ve net olsun (emir kipi ya da mastar: "Devam Et", "Kaydet").
13. Eşyaların kısa bilgi satırları yalın ve işlevsel; uzun açıklamaları şiirsel ve hikâye taşıyıcıdır.
14. "baglam" alanları yalnızca anlamak içindir; onları çevirme, çıktıya koyma.
15. Tırnak işareti olarak düz " ve ' kullan; süslü tırnak kullanma.
16. NPC replikleri bazen tek bir cümlenin ekranda art arda gösterilen PARÇALARIDIR (ör. bir kayıt "of the vow he made…"
    diye başlıyorsa önceki repliğin devamıdır). Bağlamdaki önceki/sonraki replikleri birlikte oku; Türkçe cümleyi
    aynı sayıda parçaya doğal biçimde dağıt. Her parça okunduğunda akış bozulmasın; gerekiyorsa Türkçe söz dizimine
    göre içeriği parçalar arasında yeniden düzenle ama anlamı kaybetme. Bağlamdaki replikleri bu kaydın çevirisine
    KOYMA; yalnızca bu kaydın payını yaz.
17. Bir kayıtta "duzelt" alanı varsa o kayıt önceki denemede hatalıydı: açıklanan hatayı gidererek yeniden çevir.

ÇIKTI
Yalnızca geçerli JSON döndür, başka hiçbir şey yazma:
{"items":[{"k":"<anahtar>","t":"<Türkçe çeviri>"}]}
Her kaydı verilen anahtarla tam olarak bir kez döndür.
""";

    /// <param name="fix">Onarım turu: kayıt anahtarı → önceki denemedeki hata açıklaması ("duzelt" alanı).</param>
    public static string User(IReadOnlyList<SourceEntry> batch, IEnumerable<GlossaryEntry> terms, SourceStore src,
        IReadOnlyDictionary<string, string>? fix = null)
    {
        var sb = new StringBuilder();
        string cat = batch[0].Category;
        sb.AppendLine($"Kategori: {Categories.Info(cat).Label} ({Categories.Split(batch[0].Fmg).Stem})");
        var t = terms.ToList();
        var names = t.Where(g => g.Kind == "isim").ToList();
        var fixedTerms = t.Where(g => g.Kind == "terim" && !string.IsNullOrEmpty(g.Tr)).ToList();
        if (names.Count > 0)
        {
            sb.AppendLine("Özel isimler (ÇEVİRME, İngilizce yazımıyla aynen yaz; gerekirse yalnızca kesmeyle Türkçe ek):");
            foreach (GlossaryEntry g in names) sb.AppendLine($"- {g.En}");
        }
        if (fixedTerms.Count > 0)
        {
            sb.AppendLine("Sabit karşılıklar (bu Türkçeyi kullan):");
            foreach (GlossaryEntry g in fixedTerms) sb.AppendLine($"- {g.En} = {g.Tr}");
        }
        if (names.Count == 0 && fixedTerms.Count == 0) sb.AppendLine("Özel isim/sabit karşılık listesi: (bu partide yok)");
        var items = batch.Select(e =>
        {
            var d = new Dictionary<string, object> { ["k"] = e.K, ["src"] = e.Src };
            var ctx = src.Context(e);
            if (ctx.Count > 0) d["baglam"] = ctx;
            if (fix != null && fix.TryGetValue(e.K, out string? why)) d["duzelt"] = why;
            return d;
        });
        sb.AppendLine("Kayıtlar:");
        sb.AppendLine(JsonSerializer.Serialize(items, Json.Pretty));
        return sb.ToString();
    }

    /// <summary>
    /// Partide geçen sözlük girdileri (D-11: özel isimler + sabit karşılıklar). En uzun eşleşme önce; uzun ismin içinde
    /// kalan kısa terimler ayrıca listelenmez.
    /// </summary>
    public static IEnumerable<GlossaryEntry> TermsFor(IEnumerable<SourceEntry> batch, IReadOnlyDictionary<string, GlossaryEntry> glossary, int max = 80) =>
        batch.SelectMany(e => TermMatcher.MatchNames(e.Src, glossary)
                .Concat(TermMatcher.Match(e.Src, glossary).Where(g => g.Kind == "terim"))
                .Concat(TermMatcher.MatchMechanics(e.Src, glossary)))
            .Distinct().OrderBy(g => g.Kind).ThenByDescending(g => g.En.Length).Take(max);

    public static bool ContainsWord(string text, string term)
    {
        int i = 0;
        while ((i = text.IndexOf(term, i, StringComparison.Ordinal)) >= 0)
        {
            bool left = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            int end = i + term.Length;
            bool right = end >= text.Length || !char.IsLetterOrDigit(text[end]) || text[end] == 's' && (end + 1 >= text.Length || !char.IsLetter(text[end + 1]));
            if (left && right) return true;
            i = end;
        }
        return false;
    }
}
