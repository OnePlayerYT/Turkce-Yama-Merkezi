using System.Text;
using LoreTR.Core;
using LoreTR.DevTools;
using LoreTR.Translation;

// loretr-dev — LoreTR geliştirici araçları (oyunculara dağıtılmaz).
Console.OutputEncoding = Encoding.UTF8;
var opt = new Dictionary<string, string>();
for (int i = 1; i < args.Length; i++)
    if (args[i].StartsWith("--")) opt[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
string root = FindRoot();
string Get(string k, string def) => opt.TryGetValue(k, out string? v) ? v : def;

try
{
    switch (args.FirstOrDefault())
    {
        case "extract-source":
            SourceStore.Extract(root, Get("game", DefaultGameDir()));
            break;

        case "delta":
            Delta.Run(root, Get("game", DefaultGameDir()));
            break;

        case "delta-merge":
            Delta.Merge(Path.GetFullPath(Path.Combine(root, Get("new", ""))), Path.GetFullPath(Path.Combine(root, Get("run", ""))));
            break;

        case "glossary-candidates":
            GlossaryBuilder.Build(root, SourceStore.Load(root));
            break;

        case "glossary-propose":
            await GlossaryProposer.Run(root, SourceStore.Load(root), Get("model", "anthropic/claude-opus-5.5"),
                int.Parse(Get("top", "300")), opt.ContainsKey("sample"), int.Parse(Get("batch", "40")));
            break;

        case "sample":
            Sampler.Build(root, SourceStore.Load(root), int.Parse(Get("n", "200")), int.Parse(Get("seed", "42")));
            break;

        case "estimate":
        {
            var src = SourceStore.Load(root);
            var prices = await OpenRouter.Prices(root);
            var scope = Get("scope", "all") == "sample"
                ? Jsonl.Read<SourceEntry>(Sampler.PathOf(root))
                : src.Entries.Where(e => Categories.Translatable(e.Category) && e.Group != "dlc02" && !Sampler.Junk(e.Src)).ToList();
            Console.WriteLine($"Kapsam: {scope.Count} kayıt, {scope.Sum(e => e.Src.Length):N0} karakter");
            foreach (string m in Get("models", "anthropic/claude-sonnet-5.5").Split(','))
                await Translator.Run(root, src, scope, m.Trim(), dryRun: true, int.Parse(Get("batch", "40")), prices, writePrompts: false);
            Console.WriteLine("Not: Tahmindir (≈3,2 karakter/token giriş, ≈2,6 karakter/token Türkçe çıkış). Toplu (batch) fiyatlar yaklaşık yarıdır.");
            break;
        }

        case "translate":
        case "compare":
        {
            var src = SourceStore.Load(root);
            var prices = await OpenRouter.Prices(root);
            // --scope all: oyunun tüm çevrilecek metni (D-11: NPC ve bölge isim tabloları hariç, onlar orijinal kalır)
            var input = Get("scope", "") == "all"
                ? src.Entries.Where(e => Categories.Translatable(e.Category) && e.Group != "dlc02" && !Sampler.Junk(e.Src) &&
                                         !string.IsNullOrWhiteSpace(e.Src) && !Categories.KeepOriginal.Contains(e.Category)).ToList()
                : Jsonl.Read<SourceEntry>(Get("input", Sampler.PathOf(root)));
            var only = Get("only-categories", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
            var skip = Get("skip-categories", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
            input = input.Where(e => (only.Count == 0 || only.Contains(e.Category)) && !skip.Contains(e.Category)).ToList();
            bool dry = opt.ContainsKey("dry-run");
            var models = (args[0] == "translate" ? Get("model", "") : Get("models", "")).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            if (models.Count == 0) throw new ArgumentException("--model (translate) ya da --models a,b,c (compare) gerekli");
            var summary = new StringBuilder("| Model | Giriş token | Çıkış token | (düşünme) | Maliyet $ | Kritik sorunlu | Eksik |\n|---|---|---|---|---|---|---|\n");
            bool allowData = opt.ContainsKey("allow-data-collection");
            bool IsFree(string m) => Translator.Spec(m).Model.EndsWith(":free");
            if (!dry && !allowData && models.Any(IsFree))
                throw new ArgumentException("Ücretsiz (:free) modeller istemleri saklayabilir/eğitimde kullanabilir. Bilerek kullanmak için --allow-data-collection ekleyin.");
            foreach (string m in models)
            {
                var t = await Translator.Run(root, src, input, m, prices, new Translator.Options
                {
                    DryRun = dry, BatchSize = int.Parse(Get("batch", "40")), AllowDataCollection = allowData && IsFree(m),
                    OutDir = Get("out", "") is { Length: > 0 } od ? Path.GetFullPath(Path.Combine(root, od)) : null,
                    Parallel = int.Parse(Get("parallel", "1")),
                    MaxCost = Get("max-cost", "") is { Length: > 0 } mcs ? decimal.Parse(mcs, System.Globalization.CultureInfo.InvariantCulture) : null,
                    Repair = !opt.ContainsKey("no-repair"),
                    RedoCritical = opt.ContainsKey("redo-critical"),
                    JsonMode = opt.ContainsKey("json-mode"),
                    RedoQa = Get("redo-qa", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(),
                });
                summary.AppendLine($"| {m} | {t.PromptTokens:N0} | {t.CompletionTokens:N0} | {(dry ? "-" : t.ReasoningTokens.ToString("N0"))} | {t.Cost:0.000} | {(dry ? "-" : t.Critical)} | {(dry ? "-" : t.Missing)} |");
            }
            Console.WriteLine(summary);
            if (args[0] == "compare" && !dry)
                Console.WriteLine("Kör değerlendirme sayfası: " + ReviewPage.Build(root, src, input, models, int.Parse(Get("seed", "7"))));
            break;
        }

        case "review":
        {
            var models = Get("models", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            Console.WriteLine("Kör değerlendirme sayfası: " + ReviewPage.Build(root, SourceStore.Load(root), Jsonl.Read<SourceEntry>(Sampler.PathOf(root)), models, int.Parse(Get("seed", "7"))));
            break;
        }

        case "judge":
        {
            // Çeviri denetçisi: --run <jsonl> [--sample N | --all] [--model m] [--batch 20] [--parallel 4] [--max-cost 0.5]
            // [--dry-run] [--only-categories a,b] [--name pilot]; --apply <judge.jsonl> --min-onem 2 düzeltmeleri yazar.
            var jsrc = SourceStore.Load(root);
            string jrun = Path.GetFullPath(Path.Combine(root, Get("run", "")));
            if (Get("apply", "") is { Length: > 0 } ap)
            {
                Judge.Apply(root, jsrc, jrun, Path.GetFullPath(Path.Combine(root, ap)), int.Parse(Get("min-onem", "2")));
                break;
            }
            await Judge.Run(root, jsrc, jrun, Get("model", "openai/gpt-6-luna@none"), int.Parse(Get("sample", "300")), int.Parse(Get("seed", "11")),
                int.Parse(Get("batch", "20")), int.Parse(Get("parallel", "4")),
                Get("max-cost", "") is { Length: > 0 } jm ? decimal.Parse(jm, System.Globalization.CultureInfo.InvariantCulture) : null,
                opt.ContainsKey("dry-run"), opt.ContainsKey("all"), Get("name", "pilot"),
                Get("only-categories", "") is { Length: > 0 } oc ? oc : null);
            break;
        }

        case "glossary-classify":
            await GlossaryClassifier.Run(root, SourceStore.Load(root), Get("model", "openai/gpt-6-luna@none"), int.Parse(Get("batch", "60")), opt.ContainsKey("force"));
            break;

        case "revalidate":
        {
            // Mevcut sözlük ve doğrulayıcıyla bir çeviri dosyasının QA alanlarını yeniden hesaplar (çeviri değişmez).
            var src = SourceStore.Load(root);
            var glossary = GlossaryBuilder.Load(root);
            var charset = src.Charset(root);
            string runPath = Path.GetFullPath(Path.Combine(root, Get("run", "")));
            var byK = src.Entries.ToDictionary(e => e.K);
            var rows = Jsonl.Read<TranslationEntry>(runPath);
            var codes = new Dictionary<string, int>();
            foreach (var t in rows)
            {
                if (!byK.TryGetValue(t.K, out var e)) continue;
                var iss = Validator.Check(e.Src, string.IsNullOrEmpty(t.T) ? null : t.T, e.Category, glossary, charset);
                t.Qa = iss.Count == 0 ? null : iss.Select(i => $"{i.Level}:{i.Code}").ToList();
                foreach (var i in iss) codes[$"{i.Level}:{i.Code}"] = codes.GetValueOrDefault($"{i.Level}:{i.Code}") + 1;
            }
            Jsonl.Write(runPath, rows.OrderBy(x => x.K, StringComparer.Ordinal));
            Console.WriteLine($"{rows.Count} kayıt yeniden doğrulandı. " + string.Join(", ", codes.OrderByDescending(c => c.Value).Select(c => $"{c.Key} {c.Value}")));
            Console.WriteLine($"Kritik sorunlu kayıt: {rows.Count(t => (t.Qa ?? []).Any(q => q.StartsWith("Kritik")))}");
            break;
        }

        case "keys-init":
            Signing.Init(root);
            break;

        case "keys-export":
        {
            string pw = Environment.GetEnvironmentVariable("LORETR_KEY_PASSWORD") ?? throw new ArgumentException("Parolayı LORETR_KEY_PASSWORD ortam değişkeniyle verin (sohbete yazmayın).");
            Signing.Export(Get("name", "backup"), Get("out", ""), pw);
            break;
        }

        case "release":
            Signing.Release(root, Path.GetFullPath(Path.Combine(root, Get("out", "work/release/dist"))), Get("base-url", ""),
                int.Parse(Get("days", "365")), opt.TryGetValue("seq", out var sq) ? long.Parse(sq) : null, opt.GetValueOrDefault("app-version"),
                Path.Combine(root, "translations", "eldenring", "release-notes.json"),
                opt.TryGetValue("app-installer", out var ai) ? Path.GetFullPath(ai) : null);
            break;

        case "update-e2e":
        {
            // Uçtan uca: gömülü (gerçek) anahtarlarla imzalı manifesti denetle, paketleri ve me3'ü geçici bir LoreTR köküne kur.
            string tmpRoot = Path.GetFullPath(Get("root", Path.Combine(Path.GetTempPath(), "loretr-e2e")));
            using var c = new LoreTR.Updates.UpdateClient(new LoreTR.Updates.UpdateOptions
            {
                ManifestUrl = Get("url", ""), Root = tmpRoot, TrustedKeys = LoreTR.Updates.TrustedKeysStore.All, AppVersion = Get("app", "0.6.0"),
            });
            var r = await c.CheckAsync(new Dictionary<string, string>(), new Dictionary<string, string>(), "2.7.2.0");
            Console.WriteLine($"İmza geçerli ({r.SignedBy}); seq {r.Manifest.Seq}; geçerlilik {r.Manifest.Expires:yyyy-MM-dd}");
            foreach (var u in r.Packs)
            {
                string d = await c.InstallPackAsync(u);
                var pk = LoreTR.PatchEngine.TranslationPack.Load(d);
                Console.WriteLine($"  paket {u.Release.Id} {u.Release.Version}: {u.Release.Size:N0} B indirildi, SHA-256 ve içerik doğrulandı, {pk.Entries.Count:N0} kayıt → {d}");
            }
            if (opt.ContainsKey("me3"))
            {
                var t = r.Tools.First(x => x.Release.Id == "me3").Release;
                string d = await c.InstallToolAsync(t, Path.Combine(tmpRoot, "tools", "me3"));
                Console.WriteLine($"  me3 {t.Version}: {t.Size:N0} B resmî kaynaktan indirildi, SHA-256 doğrulandı → {d} (VERSION {LoreTR.Updates.UpdateClient.InstalledToolVersion(d)})");
            }
            var again = await c.CheckAsync(r.Packs.ToDictionary(p => p.Release.Id, p => p.Release.Version), new Dictionary<string, string>(), "2.7.2.0");
            Console.WriteLine($"Yeniden denetim: {again.Packs.Count(p => p.Newer)} yeni paket (beklenen 0)");
            break;
        }

        case "verify-manifest":
        {
            string dir = Path.GetFullPath(Path.Combine(root, Get("dir", "work/release/dist")));
            var (signer, comment) = LoreTR.Updates.Minisign.Verify(File.ReadAllBytes(Path.Combine(dir, "manifest.json")),
                File.ReadAllText(Path.Combine(dir, "manifest.json.minisig")), LoreTR.Updates.TrustedKeysStore.All);
            Console.WriteLine($"İmza geçerli: {signer.Name} ({signer.KeyIdHex}); güvenilir yorum: {comment}");
            break;
        }

        case "apply-fixes":
        {
            // translations/eldenring/manual-fixes.json: kaynağı tam eşleşen kayıtlara elle düzeltmeyi yazar (status = incelendi).
            var src = SourceStore.Load(root);
            var byK = src.Entries.ToDictionary(e => e.K);
            string runPath = Path.GetFullPath(Path.Combine(root, Get("run", "")));
            var rows = Jsonl.Read<TranslationEntry>(runPath);
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "translations", "eldenring", "manual-fixes.json")));
            int n = 0;
            foreach (var f in doc.RootElement.GetProperty("fixes").EnumerateArray())
            {
                string s = f.GetProperty("src").GetString()!, tr = f.GetProperty("tr").GetString()!;
                string? cat = f.TryGetProperty("cat", out var c) ? c.GetString() : null;
                foreach (var t in rows.Where(t => byK.TryGetValue(t.K, out var e) && e.Src == s && (cat == null || e.Category == cat)))
                {
                    t.T = tr; t.Status = TranslationStatus.Reviewed; t.Qa = null; t.Note = "elle düzeltme (manual-fixes.json)"; n++;
                }
            }
            Jsonl.Write(runPath, rows.OrderBy(x => x.K, StringComparer.Ordinal));
            Console.WriteLine($"Elle düzeltme uygulanan kayıt: {n}");
            break;
        }

        case "names-tr":
        {
            // Türkçe modda çevrilebilen özel adları Türkçeleştirir (docs/isim-karar-*.tsv). --dry ile yalnızca rapor üretir.
            string runPath = Path.GetFullPath(Path.Combine(root, Get("run", "")));
            var maps = Get("map", "docs/isim-karar-1-kavramlar.tsv,docs/isim-karar-2-yerler.tsv,docs/isim-karar-3-npc.tsv")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(m => Path.GetFullPath(Path.Combine(root, m))).ToArray();
            NameTr.Run(root, runPath, maps, opt.ContainsKey("dry"));
            break;
        }

        case "make-pack":
        {
            // Çeviri çıktısından oyuncuya dağıtılacak paketleri üretir (er-base = A, er-sote = B). İngilizce metin YOK.
            // Kritik sorunlu ya da boş kayıtlar pakete girmez (oyunda orijinal kalır).
            var src = SourceStore.Load(root);
            var byK = src.Entries.ToDictionary(e => e.K);
            var rows = Jsonl.Read<TranslationEntry>(Path.GetFullPath(Path.Combine(root, Get("run", ""))));
            string outDir = Path.GetFullPath(Path.Combine(root, Get("out", "translations/eldenring/packs")));
            string fp = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(SourceStore.Dir(root), "fingerprint.json")))
                .RootElement.GetProperty("exeFileVersion").GetString()!;
            string version = Get("version", "0.1.0");
            int skipped = 0;
            foreach (var (id, pk) in new[] { ("er-base", "A"), ("er-sote", "B") })
            {
                var entries = new Dictionary<string, LoreTR.PatchEngine.PackEntry>();
                foreach (var t in rows)
                {
                    if (!byK.TryGetValue(t.K, out var e) || e.Package != pk) continue;
                    if (string.IsNullOrWhiteSpace(t.T) || (t.Qa ?? []).Any(q => q.StartsWith("Kritik"))) { skipped++; continue; }
                    entries[t.K] = new LoreTR.PatchEngine.PackEntry { K = t.K, H = t.H, T = t.T, S = t.Status };
                }
                var pack = new LoreTR.PatchEngine.TranslationPack
                {
                    Info = new LoreTR.PatchEngine.PackInfo
                    {
                        Id = id, Version = version, GameVersions = [fp], Model = rows.FirstOrDefault()?.By ?? "",
                        Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                    },
                    Entries = entries,
                };
                pack.Save(Path.Combine(outDir, id));
                Console.WriteLine($"{id} {version}: {entries.Count:N0} kayıt → {Path.Combine(outDir, id)}");
            }
            Console.WriteLine($"Pakete alınmayan (boş/kritik): {skipped}");
            break;
        }

        case "glossary-fill-names":
            GlossaryClassifier.FillFromNames(root, SourceStore.Load(root), Path.GetFullPath(Path.Combine(root, Get("run", ""))));
            break;

        case "key-status":
            Console.WriteLine(OpenRouter.ApiKey is { Length: > 8 } k ? $"OPENROUTER_API_KEY tanımlı (…{k[^4..]})" : "OPENROUTER_API_KEY tanımlı değil");
            break;

        default:
            Console.WriteLine("""
loretr-dev <komut> [seçenekler]
  extract-source      [--game <Game klasörü>]      Kaynak metinleri oyundan çıkar (work/source/eldenring)
  glossary-candidates                              Terim adaylarını çıkar (translations/eldenring/glossary.json)
  glossary-propose    [--model m] [--top 300] [--sample]  Terim önerileri (TR, okunuş) — aday olarak kalır
  sample              [--n 200] [--seed 42]        Pilot örnek küme (work/pilot/sample.jsonl)
  estimate            --models a,b [--scope all|sample]   Maliyet tahmini (istek gönderilmez)
  translate           --model m [--input f] [--dry-run]   Çeviri (taslak) — OPENROUTER_API_KEY gerekir
                      model@none|minimal|low|medium|high   Düşünme ayarı (yoksa modelin varsayılanı; ücrete dahildir)
  compare             --models a,b,c [--dry-run]           Çok model + kör değerlendirme sayfası
                      [--allow-data-collection]            Ücretsiz (:free) modellere izin ver (metin saklanabilir)
                      [--scope all] [--only-categories a,b] [--skip-categories a,b]
                      [--out work/full/out] [--parallel 6] [--max-cost 1.3] [--no-repair]
  review              --models a,b,c                       Değerlendirme sayfasını yeniden üret
  glossary-classify   [--model m] [--force]                Sözlük sınıfları (D-11): isim (çevrilmez) / terim / cikar
  glossary-fill-names --run <isim çevirisi jsonl>          Eşya/silah adlarının Türkçesini terimlere aktar
  key-status                                       Anahtar tanımlı mı (değeri göstermez)
""");
            break;
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("HATA: " + ex.Message);
    return 1;
}

static string FindRoot()
{
    var d = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (d != null && !File.Exists(Path.Combine(d.FullName, "LoreTR.sln"))) d = d.Parent;
    return d?.FullName ?? throw new InvalidOperationException("LoreTR.sln bulunamadı; depo kökünden çalıştırın");
}

static string DefaultGameDir() => @"D:\SteamLibrary\steamapps\common\ELDEN RING\Game";
