using System.Text;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>
/// Terim sözlüğü için ÖNERİ üretir: Türkçe karşılık, İngilizce okunuş (ek uyumu için), iyelik/özel isim bilgisi.
/// Öneriler "aday" durumunda kalır; kesin kararı insan verir (STYLE_GUIDE §4). Onaylı girdilere dokunulmaz.
/// </summary>
internal static class GlossaryProposer
{
    private const string System = """
Sen, ELDEN RING evrenini çok iyi bilen bir Türkçe oyun yerelleştirme terminoloğusun. Verilen her terim için öneri üret:
- tr: Türkçe karşılık önerisi. Özel kişi adları (Ranni, Malenia, Messmer gibi) genellikle ÇEVRİLMEZ; tr alanına aynen yaz ve
  cevrilmez=true yap. Yer adları, unvanlar, hizipler ve kavramlar anlamlı ve atmosfere uygun Türkçeye çevrilebilir
  (ör. "Roundtable Hold" → "Yuvarlak Masa Kalesi" gibi). Atmosferi koru; komik ya da modern kaçan karşılık verme.
- en_okunus: İngilizce biçimin Türkçe harflerle okunuşu (Türkçe ek uyumu bunun son sesine göre seçilecek),
  ör. "Limgrave" → "limgreyv", "Caelid" → "keylid", "Stormveil Castle" → "stormveyl kasıl".
- tr_ozel_isim: Türkçe biçim özel isim mi (ek alırken kesme işareti alır mı)?
- tr_iyelik: Türkçe biçim iyelik ekiyle mi bitiyor (ör. "… Kalesi", "… Ağacı" → true; ek alırken "Kalesi'ne" olur)?
- not: kısa gerekçe ya da dikkat edilecek nokta (isteğe bağlı).
Yalnızca geçerli JSON döndür:
{"items":[{"id":"…","tr":"…","en_okunus":"…","tr_ozel_isim":true,"tr_iyelik":false,"cevrilmez":false,"not":"…"}]}
""";

    public static async Task Run(string root, SourceStore src, string model, int top, bool onlySample, int batchSize)
    {
        var glossary = GlossaryBuilder.Load(root);
        IEnumerable<GlossaryEntry> pick = glossary.Values.Where(g => g.Status == "aday" && string.IsNullOrEmpty(g.EnOkunus));
        if (onlySample)
        {
            var sample = Jsonl.Read<SourceEntry>(Sampler.PathOf(root));
            var used = Prompts.TermsFor(sample, glossary, int.MaxValue).Select(g => g.Id).ToHashSet();
            pick = pick.Where(g => used.Contains(g.Id));
        }
        var list = pick.OrderByDescending(g => g.Occurrences).Take(top).ToList();
        Console.WriteLine($"Öneri istenecek terim: {list.Count} (model {model})");
        if (list.Count == 0) return;

        var texts = src.Entries.Where(e => Categories.Translatable(e.Category) && !e.Category.EndsWith("_names")).ToList();
        using var client = new OpenRouter(OpenRouter.ApiKey ?? throw new InvalidOperationException("OPENROUTER_API_KEY tanımlı değil"));
        int n = 0, skipped = 0;
        decimal total = 0;
        foreach (GlossaryEntry[] batch in list.Chunk(batchSize))
        {
            await Process(batch);
            n += batch.Length;
            Save(root, glossary.Values);
            Console.WriteLine($"  {n}/{list.Count} terim, toplam maliyet ≈ ${total:0.0000}{(skipped > 0 ? $", atlanan {skipped}" : "")}");
        }

        // Bozuk/yarım JSON gelirse partiyi ikiye bölerek yeniden dener; 4 terimden küçükse atlar.
        async Task Process(GlossaryEntry[] batch)
        {
            var payload = batch.Select(g => new
            {
                id = g.Id, en = g.En, kategori = g.Category,
                ornekler = texts.Where(e => Prompts.ContainsWord(e.Src, g.En)).Take(2).Select(e => e.Src.Length > 240 ? e.Src[..240] + "…" : e.Src),
            });
            string user = "Terimler:\n" + JsonSerializer.Serialize(payload, Json.Pretty);
            var r = await client.Chat(model, System, user);
            total += r.Cost ?? 0;
            JsonDocument? doc = null;
            try
            {
                int a = r.Content.IndexOf('{'), b = r.Content.LastIndexOf('}');
                if (a >= 0 && b > a) doc = JsonDocument.Parse(r.Content[a..(b + 1)]);
            }
            catch (JsonException) { }
            if (doc == null || !doc.RootElement.TryGetProperty("items", out _))
            {
                if (batch.Length >= 4)
                {
                    Console.WriteLine($"  bozuk yanıt ({batch.Length} terim) → ikiye bölünüp yeniden deneniyor");
                    int h = batch.Length / 2;
                    await Process(batch[..h]);
                    await Process(batch[h..]);
                }
                else { skipped += batch.Length; Console.WriteLine($"  atlandı: {string.Join(", ", batch.Select(g => g.Id))}"); }
                return;
            }
            using var _d = doc;
            foreach (var it in doc.RootElement.GetProperty("items").EnumerateArray())
            {
                if (!glossary.TryGetValue(it.GetProperty("id").GetString() ?? "", out GlossaryEntry? g) || g.Status != "aday") continue;
                bool keep = it.TryGetProperty("cevrilmez", out var cv) && cv.ValueKind == JsonValueKind.True;
                g.Tr = it.TryGetProperty("tr", out var tr) ? tr.GetString() : null;
                g.EnOkunus = it.TryGetProperty("en_okunus", out var ok) ? ok.GetString() : null;
                g.TrOzelIsim = !it.TryGetProperty("tr_ozel_isim", out var oz) || oz.ValueKind != JsonValueKind.False;
                g.TrIyelik = it.TryGetProperty("tr_iyelik", out var iy) && iy.ValueKind == JsonValueKind.True;
                string note = it.TryGetProperty("not", out var nt) ? nt.GetString() ?? "" : "";
                g.Note = $"ÖNERİ ({model}){(keep ? ", çevrilmez önerisi" : "")}: {note}".TrimEnd(' ', ':');
            }
        }
    }

    public static void Save(string root, IEnumerable<GlossaryEntry> entries) =>
        File.WriteAllText(GlossaryBuilder.PathOf(root),
            JsonSerializer.Serialize(entries.OrderBy(g => g.Category).ThenByDescending(g => g.Occurrences).ThenBy(g => g.En, StringComparer.Ordinal).ToList(), Json.Pretty));
}
