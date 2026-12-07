using System.Text;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.DevTools;

/// <summary>
/// Toplu çeviri: kayıtları kategori/FMG'ye göre partilere böler, bağlam ve ilgili sözlük girdileriyle istem kurar,
/// OpenRouter'a gönderir, yanıtı doğrular ve "taslak" olarak yazar.
/// - Yanıtlar önbelleğe alınır (aynı istek iki kez ödenmez); iş yarıda kalırsa kaldığı yerden devam eder.
/// - Dönmeyen kayıtlar yeniden istenir; kritik sorunlu kayıtlar bir kez "duzelt" notuyla onarılır.
/// - Paralel partiler ve harcama tavanı (maxCost) desteklenir.
/// </summary>
internal static class Translator
{
    public static string OutPath(string root, string model, string? outDir = null) =>
        Path.Combine(outDir ?? Path.Combine(root, "work", "pilot", "out"), Safe(model) + ".jsonl");
    public static string Safe(string model) => model.Replace('/', '_').Replace(':', '_');

    /// <summary>"saglayici/model@none" → (model kimliği, düşünme ayarı). '@' yoksa modelin varsayılan düşünme ayarı kullanılır.</summary>
    public static (string Model, string? Reasoning) Spec(string spec)
    {
        int at = spec.LastIndexOf('@');
        if (at < 0) return (spec, null);
        string effort = spec[(at + 1)..];
        if (effort is not ("none" or "minimal" or "low" or "medium" or "high"))
            throw new ArgumentException($"Bilinmeyen düşünme ayarı '@{effort}' (none|minimal|low|medium|high)");
        return (spec[..at], effort);
    }

    public sealed record Totals(int Entries, int Batches, int PromptTokens, int CompletionTokens, decimal Cost, int Critical, int Missing,
        int ReasoningTokens = 0, int Retries = 0, int Repaired = 0, bool Stopped = false);

    public sealed class Options
    {
        public bool DryRun { get; init; }
        public int BatchSize { get; init; } = 40;
        public bool WritePrompts { get; init; } = true;
        public bool AllowDataCollection { get; init; }
        public string? OutDir { get; init; }
        public int Parallel { get; init; } = 1;
        public decimal? MaxCost { get; init; }
        public bool Repair { get; init; } = true;
        /// <summary>Kritik sorunlu (ama dolu) kayıtları da yeniden çevir.</summary>
        public bool RedoCritical { get; init; }
        /// <summary>Tüm isteklerde response_format = json_object.</summary>
        public bool JsonMode { get; init; }
        /// <summary>Bu QA kodlarından birini taşıyan kayıtları yeniden çevir (ör. "terim_farkli").</summary>
        public IReadOnlySet<string> RedoQa { get; init; } = new HashSet<string>();
    }

    public static Task<Totals> Run(string root, SourceStore src, List<SourceEntry> input, string model, bool dryRun, int batchSize,
        Dictionary<string, (decimal In, decimal Out)> prices, bool writePrompts = true, bool allowDataCollection = false) =>
        Run(root, src, input, model, prices, new Options
        {
            DryRun = dryRun, BatchSize = batchSize, WritePrompts = writePrompts, AllowDataCollection = allowDataCollection,
        });

    public static async Task<Totals> Run(string root, SourceStore src, List<SourceEntry> input, string model,
        Dictionary<string, (decimal In, decimal Out)> prices, Options o)
    {
        var (modelId, reasoning) = Spec(model);
        bool dryRun = o.DryRun;
        var glossary = GlossaryBuilder.Load(root);
        var charset = src.Charset(root);
        string outPath = OutPath(root, model, o.OutDir);
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        var results = File.Exists(outPath) ? Jsonl.Read<TranslationEntry>(outPath).ToDictionary(t => t.K) : [];
        bool Redo(TranslationEntry t) => (t.Qa ?? []).Any(q =>
            o.RedoCritical && q.StartsWith("Kritik") || o.RedoQa.Any(c => q.EndsWith(":" + c, StringComparison.Ordinal)));
        var todoAll = input.Where(e => !(results.TryGetValue(e.K, out var t) && t.H == e.H && !string.IsNullOrWhiteSpace(t.T) && !Redo(t))).ToList();
        // Çeviri belleği: aynı kategoride aynı kaynak metin bir kez çevrilir, kopyalarına uygulanır.
        var dupGroups = todoAll.GroupBy(e => (e.Category, e.H)).ToList();
        var todo = dupGroups.Select(g => g.First()).ToList();
        var copies = dupGroups.Where(g => g.Count() > 1).ToDictionary(g => g.First().K, g => g.Skip(1).ToList());
        var batches = todo.GroupBy(e => (e.Category, e.Fmg))
            .SelectMany(g => g.Key.Category == "npc_dialogue" ? PackBlocks(g.OrderBy(e => e.Id), o.BatchSize) : g.Chunk(o.BatchSize)).ToList();
        Console.WriteLine($"[{model}] {input.Count} kayıt, {todoAll.Count} yapılacak ({todo.Count} benzersiz, {todoAll.Count - todo.Count} çeviri belleğinden), " +
                          $"{batches.Count} parti{(dryRun ? " (KURU ÇALIŞMA: istek gönderilmez)" : $", paralel {o.Parallel}")}" +
                          (o.MaxCost is { } mc ? $", harcama tavanı ${mc:0.00}" : ""));

        using OpenRouter? client = dryRun ? null : new OpenRouter(OpenRouter.ApiKey ?? throw new InvalidOperationException(
            "OPENROUTER_API_KEY tanımlı değil. Anahtarı kendi PowerShell pencerenizde tanımlayın (sohbete yazmayın)."));
        prices.TryGetValue(modelId, out var price);
        int pt = 0, ct = 0, rt = 0, crit = 0, missing = 0, n = 0, retries = 0, repaired = 0, sinceWrite = 0;
        decimal cost = 0;
        bool stopped = false;
        var gate = new object();

        if (dryRun)
        {
            foreach (SourceEntry[] batch in batches)
            {
                n++;
                var terms = Prompts.TermsFor(batch, glossary).ToList();
                string user = Prompts.User(batch, terms, src);
                if (o.WritePrompts)
                {
                    string pdir = Path.Combine(root, "work", "pilot", "prompts", Safe(model));
                    Directory.CreateDirectory(pdir);
                    File.WriteAllText(Path.Combine(pdir, $"batch-{n:000}.txt"), "### SYSTEM\n" + Prompts.System + "\n### USER\n" + user);
                }
                int estIn = (Prompts.System.Length + user.Length) * 10 / 32;          // ≈ 3,2 karakter/token
                int estOut = batch.Sum(e => e.Src.Length + e.K.Length + 12) * 10 / 26; // Türkçe ≈ 2,6 karakter/token
                pt += estIn; ct += estOut; cost += estIn * price.In + estOut * price.Out;
            }
        }
        else
        {
            using var sem = new SemaphoreSlim(Math.Max(1, o.Parallel));
            var tasks = batches.Select(async batch =>
            {
                await sem.WaitAsync();
                try
                {
                    lock (gate) { if (o.MaxCost is { } cap && cost >= cap) { stopped = true; return; } }
                    await DoBatch(batch);
                }
                finally { sem.Release(); }
            }).ToList();
            await Task.WhenAll(tasks);
            lock (gate) Jsonl.Write(outPath, results.Values.OrderBy(x => x.K, StringComparer.Ordinal));
        }

        var totals = new Totals(input.Count, batches.Count, pt, ct, cost, crit, missing, rt, retries, repaired, stopped);
        Console.WriteLine($"[{model}] {(dryRun ? "TAHMİN" : "GERÇEK")}: giriş {pt:N0} token, çıkış {ct:N0} token" +
                          (dryRun ? "" : $" (düşünme {rt:N0})") + $", maliyet ≈ ${cost:0.000}" +
                          (dryRun ? "" : $", kritik sorunlu {crit}, eksik {missing}, yeniden istek {retries}, onarılan {repaired}") +
                          (stopped ? " — HARCAMA TAVANINA ULAŞILDI, kalan partiler gönderilmedi" : ""));
        return totals;

        async Task DoBatch(SourceEntry[] batch)
        {
            var (map, provider) = await Fetch(batch, 0, null);
            var issues = batch.ToDictionary(e => e.K, e => Validator.Check(e.Src, map.GetValueOrDefault(e.K), e.Category, glossary, charset));

            // Onarım turu: kritik sorunlu (ama dönmüş) kayıtları hata açıklamasıyla bir kez daha iste.
            var bad = batch.Where(e => map.ContainsKey(e.K) && issues[e.K].Any(i => i.Level == Severity.Kritik)).ToArray();
            int fixedHere = 0;
            if (o.Repair && bad.Length > 0)
            {
                var notes = bad.ToDictionary(e => e.K, e => "Önceki çevirideki hata: " +
                    string.Join("; ", issues[e.K].Where(i => i.Level == Severity.Kritik).Select(i => i.Message)) +
                    ". Önceki çeviri: " + map[e.K]);
                var (map2, _) = await Fetch(bad, 2, notes);
                foreach (SourceEntry e in bad)
                {
                    if (!map2.TryGetValue(e.K, out string? t2)) continue;
                    var iss2 = Validator.Check(e.Src, t2, e.Category, glossary, charset);
                    if (iss2.Count(i => i.Level == Severity.Kritik) < issues[e.K].Count(i => i.Level == Severity.Kritik))
                    { map[e.K] = t2; issues[e.K] = iss2; fixedHere++; }
                }
            }

            lock (gate)
            {
                n++;
                repaired += fixedHere;
                foreach (SourceEntry e in batch)
                {
                    map.TryGetValue(e.K, out string? t);
                    if (t == null) missing++;
                    if (issues[e.K].Any(i => i.Level == Severity.Kritik)) crit++;
                    var entry = new TranslationEntry
                    {
                        K = e.K, H = e.H, T = t ?? "", Status = TranslationStatus.Draft, By = model,
                        Qa = issues[e.K].Count == 0 ? null : issues[e.K].Select(i => $"{i.Level}:{i.Code}").ToList(),
                        Note = t == null ? "model bu kaydı döndürmedi" : null,
                        Ts = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                    };
                    results[e.K] = entry;
                    if (t != null && copies.TryGetValue(e.K, out var dups))
                        foreach (SourceEntry d in dups)
                            results[d.K] = new TranslationEntry
                            {
                                K = d.K, H = d.H, T = entry.T, Status = entry.Status, By = entry.By, Qa = entry.Qa,
                                Note = $"çeviri belleği: {e.K}", Ts = entry.Ts,
                            };
                }
                // Dosyayı her partide değil, aralıklarla yaz (önbellek sayesinde yarıda kalan iş ücretsiz yeniden kurulur).
                if (++sinceWrite >= Math.Max(1, 4 * o.Parallel) || batches.Count < 60)
                {
                    Jsonl.Write(outPath, results.Values.OrderBy(x => x.K, StringComparer.Ordinal));
                    sinceWrite = 0;
                }
                Console.WriteLine($"  parti {n}/{batches.Count}: {batch.Length} kayıt, {map.Count} yanıt" +
                                  (fixedHere > 0 ? $", onarılan {fixedHere}/{bad.Length}" : bad.Length > 0 ? $", kritik {bad.Length}" : "") +
                                  (provider != null ? $", sağlayıcı {provider}" : "") + $", toplam ${cost:0.000}");
            }
        }

        // Bir partiyi önbellekten ya da API'den alır. Boş/bozuk yanıt önbelleğe YAZILMAZ (tekrar denenebilsin diye).
        // Dönmeyen kayıtlar en fazla iki tur, büyükse ikiye bölünerek yeniden istenir (depth 2 = yeniden deneme yok).
        async Task<(Dictionary<string, string> Map, string? Provider)> Fetch(SourceEntry[] part, int depth, IReadOnlyDictionary<string, string>? fix)
        {
            var terms = Prompts.TermsFor(part, glossary).ToList();
            string user = Prompts.User(part, terms, src, fix);
            // Düşünme ayarı yoksa anahtar eskisiyle aynı kalır (önceki önbellek geçerli).
            string cacheKey = TextHash.Sha256Hex(Encoding.UTF8.GetBytes(modelId + "\n" + (reasoning == null ? "" : $"reasoning={reasoning}\n") +
                                                                        Prompts.Version + "\n" + Prompts.System + "\n" + user));
            string cachePath = Path.Combine(root, "work", "cache", "openrouter", cacheKey + ".json");
            OpenRouter.Result? r = null;
            Dictionary<string, string> got = [];
            if (File.Exists(cachePath))
            {
                r = JsonSerializer.Deserialize<OpenRouter.Result>(File.ReadAllText(cachePath))!;
                got = ParseItems(r.Content);
                if (got.Count == 0) r = null; // eski sürümden kalmış boş yanıt: yok say
            }
            if (r == null)
            {
                if (depth > 0) Interlocked.Increment(ref retries);
                // İlk deneme normal; yeniden denemelerde (ya da JsonMode açıkken) JSON modu: bozuk JSON'lu yanıtlar için
                r = await client!.Chat(modelId, Prompts.System, user, o.AllowDataCollection, reasoning, jsonMode: o.JsonMode || depth > 0);
                lock (gate)
                {
                    pt += r.PromptTokens; ct += r.CompletionTokens; rt += r.ReasoningTokens;
                    cost += r.Cost ?? (r.PromptTokens * price.In + r.CompletionTokens * price.Out);
                }
                got = ParseItems(r.Content);
                if (got.Count > 0)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
                    File.WriteAllText(cachePath, JsonSerializer.Serialize(r));
                }
                else
                {
                    // Tanı için: çözülemeyen yanıtı ayrı klasöre yaz (önbellek sayılmaz)
                    string fdir = Path.Combine(root, "work", "cache", "openrouter-failed");
                    Directory.CreateDirectory(fdir);
                    File.WriteAllText(Path.Combine(fdir, cacheKey + ".txt"), $"finish={r.FinishReason} provider={r.Provider}\n{r.Content}");
                }
            }
            var keys = part.Select(e => e.K).ToHashSet();
            var map = got.Where(kv => keys.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
            var rest = part.Where(e => !map.ContainsKey(e.K)).ToArray();
            if (rest.Length > 0 && depth < 2)
            {
                lock (gate)
                    Console.WriteLine($"    {rest.Length}/{part.Length} kayıt dönmedi" + (r.FinishReason is { } f and not "stop" ? $" (bitiş: {f})" : "") +
                                      (rest.Length >= 4 ? " → ikiye bölünüp yeniden isteniyor" : " → yeniden isteniyor"));
                int h = rest.Length / 2;
                var pieces = rest.Length >= 4 ? new[] { rest[..h], rest[h..] } : new[] { rest };
                foreach (var piece in pieces)
                    foreach (var kv in (await Fetch(piece, depth + 1, fix)).Map) map[kv.Key] = kv.Value;
            }
            return (map, r.Provider);
        }
    }

    /// <summary>Diyalogları konuşma bloğu (ID/1000) bütünlüğünü bozmadan partilere doldurur (R-29).</summary>
    private static IEnumerable<SourceEntry[]> PackBlocks(IEnumerable<SourceEntry> items, int size)
    {
        var cur = new List<SourceEntry>();
        foreach (var block in items.GroupBy(e => e.Id / 1000))
        {
            var b = block.ToList();
            if (cur.Count > 0 && cur.Count + b.Count > size) { yield return cur.ToArray(); cur = []; }
            cur.AddRange(b);
            if (cur.Count >= size) { yield return cur.ToArray(); cur = []; }
        }
        if (cur.Count > 0) yield return cur.ToArray();
    }

    /// <summary>Model yanıtından {"items":[{"k","t"}]} çıkarır; kod bloğu çitlerini ve fazladan metni tolere eder.</summary>
    public static Dictionary<string, string> ParseItems(string content)
    {
        var map = new Dictionary<string, string>();
        int a = content.IndexOf('{'), b = content.LastIndexOf('}');
        if (a < 0 || b <= a) return map;
        try
        {
            using var doc = JsonDocument.Parse(content[a..(b + 1)]);
            if (!doc.RootElement.TryGetProperty("items", out var items)) return map;
            foreach (var it in items.EnumerateArray())
                if (it.TryGetProperty("k", out var k) && it.TryGetProperty("t", out var t) && k.GetString() is { } ks)
                    map[ks] = t.GetString() ?? "";
        }
        catch (JsonException) { }
        return map;
    }
}
