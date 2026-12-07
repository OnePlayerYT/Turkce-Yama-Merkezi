using System.Text;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>
/// Çeviri denetçisi: ikinci bir yapay zekâ, "kaynak + çeviri" çiftlerini okuyup anlam/akıcılık/İngilizce kalan/terim/ton
/// sorunlarını işaretler. Çeviriyi DEĞİŞTİRMEZ (apply verilmedikçe); yalnızca rapor üretir. İnsan incelemesinin yerini
/// tutmaz, onu birkaç yüz kayda indirir: önce örneklemle hata oranı ölçülür, sonra karar verilir.
/// </summary>
internal static class Judge
{
    public sealed class Verdict
    {
        public string K { get; set; } = "";
        public string V { get; set; } = "ok";          // ok | duzelt
        public string Tur { get; set; } = "";          // anlam | akicilik | ingilizce | terim | ton
        public int Onem { get; set; }                   // 1 küçük, 2 belirgin, 3 anlam bozuk / yanıltıcı
        public string Neden { get; set; } = "";
        public string Oneri { get; set; } = "";
        public string Cat { get; set; } = "";
    }

    private static string SystemPrompt(string root)
    {
        var terms = new StringBuilder();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "translations", "eldenring", "mechanics.json")));
            foreach (var t in doc.RootElement.GetProperty("terms").EnumerateArray())
                terms.Append(t.GetProperty("en").GetString()).Append('=').Append(t.GetProperty("tr").GetString()).Append("; ");
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException) { }
        return $$"""
Sen Elden Ring'in Türkçe yerelleştirmesini denetleyen titiz bir editörsün. Her kayıtta İngilizce kaynak (en) ve
yapay zekâ çevirisi (tr) var. Çeviriyi oyun içinde okuyacak bir oyuncu gibi değerlendir.

Proje kuralları (bunlara uyan çeviriyi SUÇLAMA):
- Özel isimler çevrilmez, İngilizce kalır ve Türkçe ek alır ("Roundtable Hold'a", "Erdtree'nin"). Kişi, boss, yer,
  hizip, unvan adları İngilizce kalmalıdır. İngilizce kalan özel isim hata DEĞİLDİR. Kullanıcı mesajındaki
  "ozel_isimler_INGILIZCE_KALIR" listesi bu kayıtlardaki isimlerdir: bunları Türkçeleştirmeyi ÖNERME, İngilizce kalmalarını
  "ingilizce" sorunu sayma. Eşya adlarındaki kişi/hizip adı (Clayman's, Cleanrot Knight, Great Rune, Nox gibi) da kalır.
  "sabit_terimler" bu kayıtlardaki sabit karşılıklardır; çeviri bunlara uymalıdır.
  Kayıtlar "kayitlar" listesindedir.
- <?...?> ve %... gibi yer tutucular ve satır sonları aynen korunur.
- Sabit mekanik terimler: {{terms}}
- Ton: kasvetli, eski, yüksek fantastik; ama anlaşılır Türkçe. Kelimesi kelimesine çeviri zorunlu değil.

İşaretlenecek gerçek sorunlar (tur):
- "anlam": yanlış, eksik ya da kaynakta olmayan bir şey eklenmiş (uydurma satır dahil). Olumsuzlama, sayı, ad, nesne hataları.
- "akicilik": Türkçe dilbilgisi hatası, kırık cümle, yanlış ek, doğal olmayan makine çevirisi.
- "ingilizce": özel isim olmayan, çevrilmesi gereken sözcük ya da cümle İngilizce kalmış.
- "terim": sabit terim yanlış ya da aynı kavram tutarsız çevrilmiş.
- "ton": oyunun havasına açıkça aykırı (aşırı resmî ya da günlük konuşma dili).
Önem: 1 = küçük, 2 = oyuncunun fark edeceği, 3 = anlamı bozan ya da yanıltan.
Mükemmeliyetçi olma: kabul edilebilir üslup farklarına "ok" de. Emin değilsen "ok" de.

Yanıt YALNIZCA geçerli JSON: {"items":[{"id":1,"v":"ok"},{"id":2,"v":"duzelt","tur":"anlam","onem":3,"neden":"kısa Türkçe açıklama","oneri":"düzeltilmiş TAM Türkçe metin"}]}
"ok" kayıtlar için yalnızca id ve v yaz. "oneri" düzeltilmiş çevirinin tamamıdır; yer tutucuları ve satır sonlarını korur.
""";
    }

    public static string Dir(string root) => Path.Combine(root, "work", "judge");

    public static async Task Run(string root, SourceStore src, string runPath, string model, int sample, int seed, int batchSize,
        int parallel, decimal? maxCost, bool dry, bool all, string outName, string? only)
    {
        var tr = Jsonl.Read<TranslationEntry>(runPath).Where(t => !string.IsNullOrEmpty(t.T)).ToDictionary(t => t.K);
        var byK = src.Entries.ToDictionary(e => e.K);
        var pool = tr.Values.Where(t => byK.ContainsKey(t.K)).Select(t => (E: byK[t.K], T: t))
            .Where(p => only == null || only.Split(',').Contains(p.E.Category)).ToList();
        if (!all)
        {
            // Kayıt sayısıyla orantılı rastgele örnek (her kategoriden en az birkaç tane)
            var rnd = new Random(seed);
            var picked = new List<(SourceEntry E, TranslationEntry T)>();
            foreach (var g in pool.GroupBy(p => p.E.Category))
            {
                int n = Math.Max(Math.Min(g.Count(), 4), (int)Math.Round(sample * (double)g.Count() / pool.Count));
                picked.AddRange(g.OrderBy(_ => rnd.Next()).Take(n));
            }
            pool = picked;
        }
        var items = pool.OrderBy(p => p.E.Category, StringComparer.Ordinal).ThenBy(p => p.E.Fmg, StringComparer.Ordinal).ThenBy(p => p.E.Id).ToList();
        var batches = new List<List<(SourceEntry E, TranslationEntry T)>>();
        var cur = new List<(SourceEntry E, TranslationEntry T)>(); int chars = 0;
        foreach (var it in items)
        {
            int len = it.E.Src.Length + it.T.T.Length;
            if (cur.Count > 0 && (cur.Count >= batchSize || chars + len > 9000)) { batches.Add(cur); cur = []; chars = 0; }
            cur.Add(it); chars += len;
        }
        if (cur.Count > 0) batches.Add(cur);

        var (modelId, reasoning) = Translator.Spec(model);
        string sys = SystemPrompt(root);
        var glossary = GlossaryBuilder.Load(root);
        var prices = await OpenRouter.Prices(root);
        var price = prices.GetValueOrDefault(modelId);
        int estIn = batches.Sum(b => (sys.Length + b.Sum(x => x.E.Src.Length + x.T.T.Length + 60)) * 10 / 32);
        int estOut = items.Count * 12;
        Console.WriteLine($"{items.Count} kayıt, {batches.Count} parti. Tahmin: giriş ≈{estIn:N0} token, çıkış ≈{estOut:N0} token, maliyet ≈ ${estIn * price.In + estOut * price.Out:0.000}");
        if (dry) return;

        string outPath = Path.Combine(Dir(root), outName + ".jsonl");
        var verdicts = new Dictionary<string, Verdict>();
        if (File.Exists(outPath)) foreach (var v in Jsonl.Read<Verdict>(outPath)) verdicts[v.K] = v;
        var gate = new object(); decimal cost = 0; int done = 0, stopped = 0;
        using var client = new OpenRouter(OpenRouter.ApiKey ?? throw new InvalidOperationException("OPENROUTER_API_KEY yok"));
        using var sem = new SemaphoreSlim(Math.Max(1, parallel));
        var jsonOpt = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        await Task.WhenAll(batches.Select(async batch =>
        {
            await sem.WaitAsync();
            try
            {
                List<(SourceEntry E, TranslationEntry T)> todo;
                lock (gate)
                {
                    if (maxCost is { } cap && cost >= cap) { stopped++; return; }
                    todo = batch.Where(x => !verdicts.ContainsKey(x.E.K)).ToList();
                }
                if (todo.Count == 0) return;
                var terms = Prompts.TermsFor(todo.Select(x => x.E).ToList(), glossary).ToList();
                var payload = new
                {
                    ozel_isimler_INGILIZCE_KALIR = terms.Where(g => g.Kind == "isim").Select(g => g.En).ToList(),
                    sabit_terimler = terms.Where(g => g.Kind == "terim" && !string.IsNullOrEmpty(g.Tr)).ToDictionary(g => g.En, g => g.Tr),
                    kayitlar = todo.Select((x, i) => new { id = i + 1, cat = x.E.Category, en = x.E.Src, tr = x.T.T }).ToList(),
                };
                var r = await client.Chat(modelId, sys, JsonSerializer.Serialize(payload, jsonOpt), false, reasoning, jsonMode: true);
                var got = Parse(r.Content, todo);
                lock (gate)
                {
                    cost += r.Cost ?? (r.PromptTokens * price.In + r.CompletionTokens * price.Out);
                    foreach (var v in got) verdicts[v.K] = v;
                    done++;
                    if (done % 10 == 0)
                    {
                        Jsonl.Write(outPath, verdicts.Values.OrderBy(v => v.K, StringComparer.Ordinal));
                        Console.WriteLine($"  {done}/{batches.Count} parti, ${cost:0.000}");
                    }
                }
            }
            finally { sem.Release(); }
        }));
        Jsonl.Write(outPath, verdicts.Values.OrderBy(v => v.K, StringComparer.Ordinal));
        Console.WriteLine($"Bitti: gerçek maliyet ≈ ${cost:0.000}" + (stopped > 0 ? $" — HARCAMA TAVANINDA durdu, {stopped} parti gönderilmedi" : ""));
        Report(root, src, runPath, outPath, outName);
    }

    private static List<Verdict> Parse(string content, List<(SourceEntry E, TranslationEntry T)> todo)
    {
        var list = new List<Verdict>();
        int a = content.IndexOf('{'), b = content.LastIndexOf('}');
        if (a < 0 || b <= a) return list;
        try
        {
            using var doc = JsonDocument.Parse(content[a..(b + 1)]);
            foreach (var it in doc.RootElement.GetProperty("items").EnumerateArray())
            {
                if (!it.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out int id) || id < 1 || id > todo.Count) continue;
                string S(string n) => it.TryGetProperty(n, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "";
                int onem = it.TryGetProperty("onem", out var o) && o.TryGetInt32(out int oi) ? oi : 0;
                list.Add(new Verdict
                {
                    K = todo[id - 1].E.K, Cat = todo[id - 1].E.Category, V = S("v") == "duzelt" ? "duzelt" : "ok",
                    Tur = S("tur"), Onem = onem, Neden = S("neden"), Oneri = S("oneri"),
                });
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
        return list;
    }

    public static void Report(string root, SourceStore src, string runPath, string outPath, string outName)
    {
        var vs = Jsonl.Read<Verdict>(outPath);
        var tr = Jsonl.Read<TranslationEntry>(runPath).ToDictionary(t => t.K);
        var byK = src.Entries.ToDictionary(e => e.K);
        var sb = new StringBuilder();
        int bad = vs.Count(v => v.V == "duzelt");
        sb.AppendLine($"# Çeviri denetimi — {outName}\n");
        sb.AppendLine($"Denetlenen: **{vs.Count}** kayıt · sorun işaretlenen: **{bad}** (%{100.0 * bad / Math.Max(1, vs.Count):0.0}) · önem 3: **{vs.Count(v => v.Onem >= 3)}** · önem 2: **{vs.Count(v => v.Onem == 2)}**\n");
        sb.AppendLine("| Kategori | Denetlenen | Sorunlu | Oran | Önem 3 |\n|---|---|---|---|---|");
        foreach (var g in vs.GroupBy(v => v.Cat).OrderBy(g => g.Key, StringComparer.Ordinal))
            sb.AppendLine($"| {g.Key} | {g.Count()} | {g.Count(v => v.V == "duzelt")} | %{100.0 * g.Count(v => v.V == "duzelt") / g.Count():0.0} | {g.Count(v => v.Onem >= 3)} |");
        sb.AppendLine("\n| Sorun türü | Sayı |\n|---|---|");
        foreach (var g in vs.Where(v => v.V == "duzelt").GroupBy(v => v.Tur).OrderByDescending(g => g.Count()))
            sb.AppendLine($"| {g.Key} | {g.Count()} |");
        sb.AppendLine("\n## Örnekler (önce önem 3, sonra 2)\n");
        foreach (var v in vs.Where(v => v.V == "duzelt" && v.Onem >= 2).OrderByDescending(v => v.Onem).ThenBy(v => v.K, StringComparer.Ordinal).Take(60))
        {
            sb.AppendLine($"### {v.K} · {v.Tur} · önem {v.Onem}");
            sb.AppendLine($"- **Kaynak:** {Flat(byK[v.K].Src)}\n- **Çeviri:** {Flat(tr[v.K].T)}\n- **Neden:** {v.Neden}\n- **Öneri:** {Flat(v.Oneri)}\n");
        }
        File.WriteAllText(Path.Combine(Dir(root), outName + ".md"), sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine("Rapor: " + Path.Combine(Dir(root), outName + ".md"));
    }

    private static string Flat(string s) => s.Replace("\n", " ⏎ ");

    /// <summary>Önem ≥ minOnem olan önerileri, doğrulayıcıdan kritik sorunsuz geçenlerle çeviri dosyasına yazar (durum: taslak kalır).</summary>
    public static void Apply(string root, SourceStore src, string runPath, string judgePath, int minOnem)
    {
        var glossary = GlossaryBuilder.Load(root);
        var charset = src.Charset(root);
        var byK = src.Entries.ToDictionary(e => e.K);
        var rows = Jsonl.Read<TranslationEntry>(runPath);
        var vs = Jsonl.Read<Verdict>(judgePath).Where(v => v.V == "duzelt" && v.Onem >= minOnem && !string.IsNullOrWhiteSpace(v.Oneri)).ToDictionary(v => v.K);
        int applied = 0, rejected = 0;
        foreach (var t in rows)
        {
            if (!vs.TryGetValue(t.K, out var v) || !byK.TryGetValue(t.K, out var e)) continue;
            int before = Validator.Check(e.Src, t.T, e.Category, glossary, charset).Count(i => i.Level == Severity.Kritik);
            var iss = Validator.Check(e.Src, v.Oneri, e.Category, glossary, charset);
            if (iss.Count(i => i.Level == Severity.Kritik) > before) { rejected++; continue; }
            t.T = v.Oneri;
            t.Note = $"denetçi düzeltmesi ({v.Tur}, önem {v.Onem}): {v.Neden}";
            t.Qa = iss.Count == 0 ? null : iss.Select(i => $"{i.Level}:{i.Code}").ToList();
            applied++;
        }
        Jsonl.Write(runPath, rows.OrderBy(x => x.K, StringComparer.Ordinal));
        Console.WriteLine($"Uygulanan düzeltme: {applied}; doğrulayıcıdan geçmediği için reddedilen: {rejected}");
    }
}
