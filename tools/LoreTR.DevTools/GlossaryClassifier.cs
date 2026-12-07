using System.Text;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>
/// Sözlüğü DECISIONS D-11'e göre sınıflandırır:
///   isim  = özel isim, ÇEVRİLMEZ (kişi, NPC, yer, hizip, soy, unvanlı karakter, benzersiz varlık);
///   terim = sabit Türkçe karşılıkla çevrilir (mekanik, eşya, büyü, malzeme …);
///   cikar = terim değil (genel sözcük, parça, büyük harfli başlık) → istemlere girmez.
/// Kurallar: npc/place → isim; weapon/armor/talisman/skill → terim (Türkçesi isim tablolarının çevirisinden gelir);
/// tamamı büyük harf → cikar; lore/item → model önerisi. translations/eldenring/mechanics.json ve
/// glossary-overrides.json (insan kararları) her zaman önceliklidir. Daha önce sınıflandırılmış girdiye dokunmaz
/// (force hariç).
/// </summary>
internal static class GlossaryClassifier
{
    private const string System = """
Sen ELDEN RING evrenini çok iyi bilen bir Türkçe yerelleştirme terminoloğusun. Proje kuralı: oyunun ÖZEL İSİMLERİ
hiç çevrilmez (İngilizce kalır); diğer terimler sabit bir Türkçe karşılıkla çevrilir. Her terimi sınıflandır:
- "isim": kişi/NPC/boss adı, yer/bölge adı, hizip, tarikat, soy, ırk adı (Albinaurics, Omen), unvanlı karakter adı,
  bir karakterin adını taşıyan ruh külü (ör. "Black Knife Tiche"), benzersiz evren varlığı/kavramı (Erdtree,
  Elden Ring, Elden Lord, Golden Order, Lands Between, Tarnished, Two Fingers, Great Rune, Shattering, Scadutree).
- "terim": sıradan eşya, tüketilebilir, malzeme, büyü/yakarı adı, oyun mekaniği, sıradan nesne (ör. "Bell Bearing",
  "Flask of Crimson Tears", "Glintstone Pebble", "Crystal Burst"). Bunlar için "tr" alanına atmosferi koruyan,
  oyunda tutarlı kullanılabilecek kısa bir Türkçe karşılık yaz. Karşılığın içinde özel isim geçiyorsa onu İngilizce
  bırak ("Marika's Hammer" → "Marika'nın Çekici").
- "cikar": tek başına anlamı olmayan parça ya da sıradan İngilizce sözcük ("Finger", "Maiden", "Queen", "Monks",
  "Elden" tek başına), büyük harfli ekran başlığı, cümle parçası. "kucuk_harf" sayısı yüksekse sözcük metinlerde
  sıradan kelime olarak da kullanılıyordur; bu "cikar" lehine bir işarettir.
Yalnızca geçerli JSON döndür: {"items":[{"id":"…","sinif":"isim|terim|cikar","tr":"(yalnızca terim için)","not":"(kısa)"}]}
""";

    public static string OverridesPath(string root) => Path.Combine(root, "translations", "eldenring", "glossary-overrides.json");
    public static string MechanicsPath(string root) => Path.Combine(root, "translations", "eldenring", "mechanics.json");

    public static async Task Run(string root, SourceStore src, string model, int batchSize, bool force)
    {
        var glossary = GlossaryBuilder.Load(root);
        var texts = src.Entries.Where(e => Categories.Translatable(e.Category) && !e.Category.EndsWith("_names") && e.Group != "dlc02")
            .Select(e => e.Src).ToList();

        foreach (GlossaryEntry g in glossary.Values) g.Token = false; // D-11: belirteçsiz akış

        // 1) Kurallar
        int ruled = 0;
        foreach (GlossaryEntry g in glossary.Values.Where(g => force || g.Kind == null))
        {
            string? kind = g.En.Any(char.IsLetter) && !g.En.Any(char.IsLower) ? "cikar"
                : g.Category is "npc" or "place" ? "isim"
                : g.Category is "weapon" or "armor" or "talisman" or "skill" ? "terim"
                : null;
            if (kind != null) { g.Kind = kind; ruled++; }
        }

        // 2) Model: lore / item
        var ask = glossary.Values.Where(g => g.Kind == null || force && g.Category is "lore" or "item")
            .Where(g => g.Category is "lore" or "item").OrderByDescending(g => g.Occurrences).ToList();
        Console.WriteLine($"Kural ile sınıflanan: {ruled}; modele sorulacak (lore/item): {ask.Count} ({model})");
        decimal cost = 0;
        if (ask.Count > 0)
        {
            using var client = new OpenRouter(OpenRouter.ApiKey ?? throw new InvalidOperationException("OPENROUTER_API_KEY tanımlı değil"));
            var (modelId, reasoning) = Translator.Spec(model);
            int done = 0;
            foreach (GlossaryEntry[] batch in ask.Chunk(batchSize))
            {
                var payload = batch.Select(g => new
                {
                    id = g.Id, en = g.En, kategori = g.Category, gecis = g.Occurrences,
                    kucuk_harf = texts.Count(t => t.Contains(" " + g.En.ToLowerInvariant() + " ", StringComparison.Ordinal)),
                    ornekler = texts.Where(t => Prompts.ContainsWord(t, g.En)).Take(2).Select(t => t.Length > 200 ? t[..200] + "…" : t),
                });
                string user = "Terimler:\n" + JsonSerializer.Serialize(payload, Json.Pretty);
                string cacheKey = TextHash.Sha256Hex(Encoding.UTF8.GetBytes("classify-v1\n" + model + "\n" + System + "\n" + user));
                string cachePath = Path.Combine(root, "work", "cache", "openrouter", cacheKey + ".json");
                OpenRouter.Result r;
                if (File.Exists(cachePath)) r = JsonSerializer.Deserialize<OpenRouter.Result>(File.ReadAllText(cachePath))!;
                else
                {
                    r = await client.Chat(modelId, System, user, false, reasoning);
                    cost += r.Cost ?? 0;
                    if (r.Content.Contains("\"items\"")) { Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!); File.WriteAllText(cachePath, JsonSerializer.Serialize(r)); }
                }
                int a = r.Content.IndexOf('{'), b = r.Content.LastIndexOf('}');
                try
                {
                    using var doc = JsonDocument.Parse(r.Content[a..(b + 1)]);
                    foreach (var it in doc.RootElement.GetProperty("items").EnumerateArray())
                    {
                        if (!glossary.TryGetValue(it.GetProperty("id").GetString() ?? "", out var g)) continue;
                        string sinif = it.TryGetProperty("sinif", out var s) ? s.GetString() ?? "" : "";
                        if (sinif is not ("isim" or "terim" or "cikar")) continue;
                        g.Kind = sinif;
                        g.Tr = sinif == "terim" && it.TryGetProperty("tr", out var tr) ? tr.GetString() : sinif == "isim" ? g.En : null;
                        string not = it.TryGetProperty("not", out var nt) ? nt.GetString() ?? "" : "";
                        g.Note = $"SINIF ÖNERİSİ ({model}): {sinif}{(not.Length > 0 ? " — " + not : "")}";
                    }
                }
                catch (Exception ex) when (ex is JsonException or ArgumentOutOfRangeException or KeyNotFoundException or InvalidOperationException)
                { Console.WriteLine($"  bozuk yanıt, {batch.Length} terim atlandı (yeniden çalıştırınca tekrar denenir)"); }
                done += batch.Length;
                Console.WriteLine($"  {done}/{ask.Count}, maliyet ≈ ${cost:0.0000}");
            }
        }

        // 3) İsimlerin Türkçe biçimi İngilizcesidir (D-11)
        foreach (GlossaryEntry g in glossary.Values.Where(g => g.Kind == "isim")) { g.Tr = g.En; g.Status = "çevrilmez"; }

        // 4) Mekanik listesi ve insan kararları (öncelikli)
        int mech = ApplyMechanics(root, glossary);
        int ov = ApplyOverrides(root, glossary);
        int san = Sanitize(glossary);
        if (san > 0) Console.WriteLine($"İçinde özel isim çevrilmiş {san} terim önerisinin Türkçesi silindi (model isimleri koruyarak çevirecek).");
        // Eşya/silah/zırh/yetenek tablosunda adı olan terimlerin Türkçesi o tablonun çevirisinden gelecek
        // (glossary-fill-names); model önerisi şimdiden istemlere girerse isim tablosuyla çelişebilir.
        var nameSources = src.Entries.Where(e => e.Category.EndsWith("_names") && !Categories.KeepOriginal.Contains(e.Category))
            .Select(e => e.Src).ToHashSet(StringComparer.Ordinal);
        int cleared = 0;
        foreach (GlossaryEntry g in glossary.Values.Where(g => g.Kind == "terim" && g.Category is not ("mekanik" or "stat") &&
                                                             g.Note?.StartsWith("İNCELEME") != true && !string.IsNullOrEmpty(g.Tr) && nameSources.Contains(g.En)))
        { g.Tr = null; cleared++; }
        Console.WriteLine($"İsim tablosundan gelecek {cleared} terimin model önerisi beklemeye alındı.");
        GlossaryProposer.Save(root, glossary.Values);
        var byKind = glossary.Values.GroupBy(g => g.Kind ?? "(yok)").ToDictionary(g => g.Key, g => g.Count());
        Console.WriteLine($"Mekanik listesinden {mech}, insan kararlarından {ov} girdi uygulandı. Sınıflar: " +
                          string.Join(", ", byKind.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")) + $". Model maliyeti ≈ ${cost:0.0000}");
    }

    public static int ApplyMechanics(string root, Dictionary<string, GlossaryEntry> glossary)
    {
        if (!File.Exists(MechanicsPath(root))) return 0;
        using var doc = JsonDocument.Parse(File.ReadAllText(MechanicsPath(root)));
        int n = 0;
        foreach (var t in doc.RootElement.GetProperty("terms").EnumerateArray())
        {
            string en = t.GetProperty("en").GetString()!, tr = t.GetProperty("tr").GetString()!, cat = t.GetProperty("cat").GetString()!;
            // Aynı İngilizce biçimli mevcut girdi varsa onu güncelle (çift kayıt olmasın)
            var g = glossary.Values.FirstOrDefault(x => string.Equals(x.En, en, cat == "stat" ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase));
            if (g == null)
            {
                string id = "mek." + GlossaryBuilder.Slug(en);
                for (int k = 2; glossary.ContainsKey(id); k++) id = $"mek.{GlossaryBuilder.Slug(en)}_{k}";
                g = new GlossaryEntry { Id = id, En = en };
                glossary[id] = g;
            }
            g.Kind = "terim"; g.Tr = tr; g.Category = cat; g.Token = false; g.Status = "aday";
            g.Note = "LoreTR mekanik listesi (mechanics.json)";
            n++;
        }
        return n;
    }

    /// <summary>glossary-overrides.json: {"id": {"kind": "isim|terim|cikar", "tr": "…"}} — insan kararları.</summary>
    public static int ApplyOverrides(string root, Dictionary<string, GlossaryEntry> glossary)
    {
        if (!File.Exists(OverridesPath(root))) return 0;
        using var doc = JsonDocument.Parse(File.ReadAllText(OverridesPath(root)));
        int n = 0;
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            if (p.Name.StartsWith('_')) continue;
            // Sözlükte olmayan girdi "en" alanıyla yeni olarak eklenebilir (aday çıkarıcının kaçırdığı terimler)
            if (!glossary.TryGetValue(p.Name, out var g))
            {
                if (!p.Value.TryGetProperty("en", out var enp)) continue;
                g = new GlossaryEntry
                {
                    Id = p.Name, En = enp.GetString()!, Token = false,
                    Category = p.Value.TryGetProperty("cat", out var cp) ? cp.GetString()! : "lore",
                };
                glossary[p.Name] = g;
            }
            if (p.Value.TryGetProperty("kind", out var k)) g.Kind = k.GetString();
            if (p.Value.TryGetProperty("tr", out var tr)) g.Tr = tr.GetString();
            if (g.Kind == "isim") { g.Tr = g.En; g.Status = "çevrilmez"; }
            else { g.Status = "aday"; if (g.Kind == "cikar") g.Tr = null; }
            g.Note = "İNCELEME (insan/LoreTR kararı): " + (p.Value.TryGetProperty("not", out var nt) ? nt.GetString() : g.Kind);
            n++;
        }
        return n;
    }

    /// <summary>
    /// D-11 güvencesi: bir terimin Türkçe önerisi, içindeki özel ismi çevirmişse ("Redmane Greatsword" →
    /// "Kızyeleli Büyük Kılıç") öneri silinir; aksi hâlde istemdeki "sabit karşılık" isim kuralıyla çelişirdi.
    /// </summary>
    public static int Sanitize(Dictionary<string, GlossaryEntry> glossary)
    {
        var names = glossary.Values.Where(g => g.Kind == "isim").ToDictionary(g => g.Id);
        int n = 0;
        foreach (GlossaryEntry g in glossary.Values.Where(g => g.Kind == "terim" && !string.IsNullOrEmpty(g.Tr)))
        {
            var inside = TermMatcher.Match(g.En, names);
            var lost = inside.Where(x => !TermMatcher.NamePreserved(g.Tr!, x.En)).Select(x => x.En).ToList();
            if (lost.Count == 0) continue;
            g.Note = $"{g.Note} | TR önerisi '{g.Tr}' silindi: içindeki özel isim çevrilmiş ({string.Join(", ", lost)})";
            g.Tr = null;
            n++;
        }
        return n;
    }

    /// <summary>
    /// İsim tablolarının (eşya/silah/zırh/yetenek) çevirisinden "terim" girdilerinin Türkçesini doldurur; böylece
    /// açıklamalarda geçen eşya adı envanterdeki adla aynı olur. Mekanik listesi ve insan kararları ezilmez.
    /// </summary>
    public static void FillFromNames(string root, SourceStore src, string runFile)
    {
        var glossary = GlossaryBuilder.Load(root);
        var run = Jsonl.Read<TranslationEntry>(runFile).Where(t => !string.IsNullOrWhiteSpace(t.T) &&
            !(t.Qa ?? []).Any(q => q.StartsWith("Kritik"))).ToDictionary(t => t.K, t => t.T);
        var byEn = src.Entries.Where(e => e.Category.EndsWith("_names") && run.ContainsKey(e.K))
            .GroupBy(e => e.Src).ToDictionary(g => g.Key, g => g.Select(e => run[e.K]).GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key);
        var allNameSources = src.Entries.Where(e => e.Category.EndsWith("_names") && !Categories.KeepOriginal.Contains(e.Category))
            .Select(e => e.Src).ToHashSet(StringComparer.Ordinal);
        int n = 0, cleared = 0;
        foreach (GlossaryEntry g in glossary.Values.Where(g => g.Kind == "terim" && g.Category is not ("mekanik" or "stat")))
        {
            if (g.Note?.StartsWith("İNCELEME") == true) continue;
            if (byEn.TryGetValue(g.En, out string? tr)) { g.Tr = tr; n++; }
            // İsim tablosunda var ama çevirisi kritik sorunlu/eksik: eski (olası hatalı) karşılığı istemlere sokma
            else if (allNameSources.Contains(g.En) && g.Tr != null) { g.Tr = null; cleared++; }
        }
        int san = Sanitize(glossary);
        GlossaryProposer.Save(root, glossary.Values);
        Console.WriteLine($"İsim tablolarından Türkçesi doldurulan terim: {n}; çevirisi sorunlu olduğu için boşaltılan: {cleared}; " +
                          $"içinde özel isim çevrilmiş olduğu için silinen: {san}");
    }
}
