using System.Diagnostics;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.GameData;
using LoreTR.GameDetection;
using LoreTR.Translation;
using SoulsFormats;

namespace LoreTR.PatchEngine;

public sealed class BuildOptions
{
    /// <summary>Taslak (insan incelemesinden geçmemiş) çevirileri de yaz. Ürün sürümünde kapalı; test için açık.</summary>
    public bool AllowDrafts { get; init; }
    /// <summary>Türkçe harfleri oyuncunun fontundan türet (font/eu_std, font/eu_map).</summary>
    public bool Fonts { get; init; } = true;
    /// <summary>Oyunun fontu yerine kullanılacak yazı tipi; null = oyunun kendi fontu (Türkçe harfler türetilir).</summary>
    public IGameFont? Font { get; init; }
    /// <summary>Yazı boyutu çarpanı (1 = oyundaki büyüklük). Satır aralığı değişmez.</summary>
    public double FontScale { get; init; } = 1.0;

    /// <summary>Kurulu derlemenin hangi yazı tipi seçimiyle yapıldığını gösteren anahtar.</summary>
    public string FontKey => FontKeyOf(Font?.Key, FontScale);
    public static string FontKeyOf(string? fontKey, double scale) => $"{fontKey ?? "game"}@{Math.Round(scale * 100):0}";
}

public sealed class CategoryCount
{
    public int Turkish { get; set; }
    public int Original { get; set; }      // profil gereği orijinal
    public int Untranslated { get; set; }  // pakette yok
    public int Outdated { get; set; }      // kaynak özeti uyuşmuyor (oyun güncellemesi)
    public int Rejected { get; set; }      // oyuncu tarafı doğrulamada kritik hata
    public int Draft { get; set; }         // taslak olduğu için yazılmadı (AllowDrafts kapalıyken)
}

public sealed class BuildManifest
{
    public string Created { get; set; } = "";
    public string Profile { get; set; } = "";
    public bool AllowDrafts { get; set; }
    public string ExeVersion { get; set; } = "";
    public string? BuildId { get; set; }
    public bool HasSote { get; set; }
    /// <summary>Orijinal ad modunda, başka metinlerde geçen eşya/silah/zırh/yetenek adı atıfları İngilizce adına döndürüldü (sayı).</summary>
    public int NameRefsRewritten { get; set; }
    /// <summary>Oyun sürümü çeviri paketinin doğruladığı sürümlerden farklıydı (güncelleme sonrası ilk derleme).</summary>
    public bool UnverifiedVersion { get; set; }
    public Dictionary<string, string> OriginalSha256 { get; set; } = [];
    public Dictionary<string, string> Packs { get; set; } = [];
    public Dictionary<string, CategoryCount> Categories { get; set; } = [];
    /// <summary>mod klasörüne göre yol → SHA-256</summary>
    public Dictionary<string, string> Files { get; set; } = [];
    public List<string> FontLog { get; set; } = [];
    /// <summary>Yazı tipi seçimi (ör. "game@100", "system:Georgia@95"). Eski derlemelerde yok = oyunun fontu.</summary>
    public string? FontKey { get; set; }
    public string? FontTitle { get; set; }
    public int TurkishTotal => Categories.Values.Sum(c => c.Turkish);
    /// <summary>Oyun güncellemesiyle değişen ya da yeni gelen, çevirisi olmadığı için İngilizce kalan metin sayısı.</summary>
    public int EnglishLeft => Categories.Values.Sum(c => c.Outdated + c.Untranslated);
}

/// <summary>
/// Yerel derleme (ARCHITECTURE_PROPOSAL §4.1). Oyuncunun KENDİ orijinal msgbnd ve font dosyalarını şifreli Data0
/// arşivinden okur, seçili kategorilere paketteki Türkçe metni yazar, Türkçe harfleri fonta ekler ve sonucu
/// LoreTR klasöründe yeni bir derleme klasörüne koyar. Oyun klasörüne yazmaz.
/// Geri düşme ilkesi (§4.2): kaynak özeti uyuşmayan, taslak (izin yoksa) ya da doğrulamadan geçemeyen kayıt
/// İngilizce orijinal kalır.
/// </summary>
public static class PatchBuilder
{
    public static readonly string[] FontNames = ["eu_std", "eu_map"];

    public static (string BuildDir, BuildManifest Manifest) Build(GameInstall game, IReadOnlyList<TranslationPack> packs,
        PatchProfile profile, string buildsRoot, BuildOptions opts, Action<string>? log = null)
    {
        log ??= _ => { };
        var sw = Stopwatch.StartNew();
        // Oyun güncellemesine dayanıklılık: önce yapı denetimi (dosya adları/arşiv düzeni). Bozulduysa derlenmez.
        var layout = GameLayout.Check(game);
        if (layout.Count > 0)
            throw new InvalidOperationException("Oyun güncellenmiş ve yapısı değişmiş; yama bu sürümle henüz çalışmıyor. " +
                                                "Orijinal oyun etkilenmez. Ayrıntı: " + layout[0]);
        // Sürüm paketin doğruladığı sürümlerden farklıysa DERLEME YİNE YAPILIR: kaynak metni değişen kayıtlar zaten
        // özetten (hash) anlaşılıp İngilizce bırakılır; yeni kayıtlar da İngilizce kalır. Yalnızca not düşülür.
        var unverified = packs.Where(p => p.Info.GameVersions.Count > 0 && !p.Info.GameVersions.Contains(game.ExeVersion)).Select(p => p.Info.Id).ToList();
        if (unverified.Count > 0)
            log($"Oyun sürümü {game.DisplayVersion} (exe {game.ExeVersion}) henüz doğrulanmadı ({string.Join(", ", unverified)}); değişen metinler İngilizce kalır.");

        // 1) Oku (salt-okunur)
        var containers = MsgData.ReadOriginalContainers(game.GameDir);
        var charset = MsgData.GameCharset(game.GameDir);
        var noGlossary = new Dictionary<string, GlossaryEntry>();
        log($"Orijinal metin kapsayıcıları okundu ({sw.ElapsedMilliseconds} ms)");

        var active = packs.Where(p => profile.PackageOn(p.Info.Id, game.HasSote)).ToList();
        var lookup = new Dictionary<string, PackEntry>();
        foreach (var p in active) foreach (var e in p.Entries.Values) lookup[e.K] = e;

        var man = new BuildManifest
        {
            Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Profile = profile.Name, AllowDrafts = opts.AllowDrafts,
            ExeVersion = game.ExeVersion, BuildId = game.BuildId, HasSote = game.HasSote,
            OriginalSha256 = containers.ToDictionary(kv => kv.Key, kv => TextHash.Sha256Hex(kv.Value)),
            Packs = active.ToDictionary(p => p.Info.Id, p => p.Info.Version),
            UnverifiedVersion = unverified.Count > 0,
        };

        // 2) Hazırlık klasörü (yarım derleme asla "etkin" olmaz)
        Directory.CreateDirectory(buildsRoot);
        foreach (string stale in Directory.GetDirectories(buildsRoot, "*.tmp")) Directory.Delete(stale, true); // yarım kalmış eski derleme
        string name = $"{game.ExeVersion}-{DateTime.Now:yyyyMMdd-HHmmss}";
        string final = Path.Combine(buildsRoot, name);
        string staging = final + ".tmp";
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        string mod = Path.Combine(staging, "mod");

        // 2b) Orijinal ad modu: adlar İngilizce kalıyorsa başka metinlerdeki ad atıfları da İngilizce olmalı (ör. "Grave Glovewort"
        //     envanterde İngilizce, açıklamada Türkçe görünmesin). İngilizce ↔ Türkçe ad çiftleri paketten ve oyunun özgün metninden çıkarılır.
        var origNameCats = PatchProfile.NameCategories.Where(cn => !profile.IsTurkish(cn)).ToHashSet();
        NameReferenceRewriter? rewriter = null;
        if (origNameCats.Count > 0)
        {
            var namePairs = new List<(string, string)>();
            foreach (var (c, bytes) in containers)
                foreach (BinderFile f in BND4.Read(bytes).Files)
                {
                    string fn = f.Name.Replace('\\', '/').Split('/').Last();
                    if (!origNameCats.Contains(Categories.CategoryOf(fn)) || Categories.Split(fn).Group == "dlc02") continue;
                    if (!profile.PackageOn(Categories.PackageOf(fn) == "B" ? "er-sote" : "er-base", game.HasSote)) continue;
                    string stemN = Path.GetFileNameWithoutExtension(fn);
                    foreach (FMG.Entry e in FMG.Read(f.Bytes).Entries)
                    {
                        if (string.IsNullOrEmpty(e.Text) || !lookup.TryGetValue($"{c}/{stemN}/{e.ID}", out var t) || string.IsNullOrEmpty(t.T)) continue;
                        if (t.H != TextHash.Of(e.Text) || (!opts.AllowDrafts && !TranslationStatus.Shippable(t.S))) continue;
                        namePairs.Add((e.Text, t.T));
                    }
                }
            rewriter = new NameReferenceRewriter(namePairs);
            log($"Orijinal ad modu: {rewriter.PairCount:N0} eşya/silah/zırh/yetenek adı için metin içi atıflar İngilizce adına döndürülecek");
        }

        // 3) Uygula ve yaz
        int sampleLog = 0;
        // Günlüğe yazılan örnek atıf sayısı (varsayılan 25; inceleme için LORETR_REF_SAMPLES ile artırılır)
        int refSamples = int.TryParse(Environment.GetEnvironmentVariable("LORETR_REF_SAMPLES"), out int rs) ? rs : 25;
        static string Flat(string s) => s.Replace("\r", "").Replace('\n', '⏎');
        var applied = new Dictionary<string, int>();
        foreach (var (c, bytes) in containers)
        {
            BND4 bnd = BND4.Read(bytes);
            int changed = 0;
            foreach (BinderFile f in bnd.Files)
            {
                string fmgName = f.Name.Replace('\\', '/').Split('/').Last();
                string stem = Path.GetFileNameWithoutExtension(fmgName);
                string cat = Categories.CategoryOf(fmgName);
                string group = Categories.Split(fmgName).Group;
                string pkg = Categories.PackageOf(fmgName) == "B" ? "er-sote" : "er-base";
                var cc = man.Categories.TryGetValue(cat, out var x) ? x : man.Categories[cat] = new CategoryCount();
                FMG fmg = FMG.Read(f.Bytes);
                bool turkish = profile.IsTurkish(cat) && group != "dlc02" && profile.PackageOn(pkg, game.HasSote);
                bool rewriteNames = rewriter != null && turkish;   // ad kategorileri zaten orijinal; diğer Türkçe metinlerde atıflar döndürülür
                int n = 0;
                foreach (FMG.Entry e in fmg.Entries)
                {
                    if (string.IsNullOrEmpty(e.Text)) continue;
                    if (!turkish) { if (Categories.Translatable(cat)) cc.Original++; continue; }
                    if (!lookup.TryGetValue($"{c}/{stem}/{e.ID}", out var t) || string.IsNullOrEmpty(t.T))
                    {
                        // geliştirici yer tutucuları oyunda görünmez, sayılmaz; paket dışı kalan kişi/yer adları (Radagon, Limgrave) bilerek orijinaldir
                        if (!Categories.IsPlaceholderText(e.Text) && cat is not ("place_names" or "npc_names")) cc.Untranslated++;
                        continue;
                    }
                    if (t.H != TextHash.Of(e.Text)) { cc.Outdated++; continue; }
                    if (!opts.AllowDrafts && !TranslationStatus.Shippable(t.S)) { cc.Draft++; continue; }
                    if (Validator.Check(e.Text, t.T, cat, noGlossary, charset).Any(i => i.Level == Severity.Kritik)) { cc.Rejected++; continue; }
                    cc.Turkish++;
                    string finalText = t.T;
                    if (rewriteNames)
                    {
                        finalText = rewriter!.Rewrite(e.Text, t.T, out int refs);
                        man.NameRefsRewritten += refs;
                        if (refs > 0 && sampleLog < refSamples) { sampleLog++; log($"  atıf {c}/{stem}/{e.ID}: {Flat(t.T)}  →  {Flat(finalText)}"); }
                    }
                    if (e.Text == finalText) continue; // ör. tamamen özel isimden oluşan kayıt (D-11): Türkçesi İngilizcesiyle aynı
                    e.Text = finalText;
                    n++;
                }
                if (n > 0) { f.Bytes = fmg.Write(); changed += n; }
            }
            applied[c] = changed;
            string outPath = Path.Combine(mod, MsgData.ContainerPath(c).Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            bnd.Write(outPath, bnd.Compression); // özgün sıkıştırma (DCX_KRAK, oyuncunun Oodle'ı) — Aşama 2'de oyunda doğrulandı
            log($"{c}: {changed} kayıt Türkçe yazıldı ({bnd.Compression.Type})");
        }

        // 4) Fontlar: Türkçe harfleri oyuncunun kendi fontundan türet ya da seçilen yazı tipine dönüştür
        if (opts.Fonts)
        {
            using var data0 = new ErArchive(game.GameDir, "Data0");
            byte[] donorBytes = data0.TryRead("font/eu_std/font.gfx") ?? throw new InvalidDataException("eu_std fontu okunamadı");
            var donor = GfxFontFile.Load(donorBytes);
            foreach (string fn in FontNames)
            {
                byte[] orig = data0.TryRead($"font/{fn}/font.gfx") ?? throw new InvalidDataException($"{fn} fontu okunamadı");
                var f = GfxFontFile.Load(orig);
                int before = f.Glyphs.Count;
                List<string> flog;
                if (opts.Font == null)
                {
                    flog = TurkishGlyphDeriver.Derive(f, fn == "eu_map" ? donor : null);
                    if (Math.Abs(opts.FontScale - 1) > 1e-9) { f.ScaleGlyphs(opts.FontScale); flog.Add($"boyut %{opts.FontScale * 100:0}"); }
                }
                else flog = opts.Font.ApplyTo(f, opts.FontScale);
                man.FontLog.AddRange(flog.Select(l => $"{fn}: {l}"));
                byte[] outBytes = f.Save();
                var check = GfxFontFile.Load(outBytes);
                if (check.Name != f.Name) throw new InvalidDataException($"{fn}: font adı değişti");
                if (check.Glyphs.Count != before + TurkishGlyphDeriver.TurkishSpecific.Length)
                    throw new InvalidDataException($"{fn}: glif sayısı beklenen değil ({check.Glyphs.Count})");
                foreach (char ch in TurkishGlyphDeriver.TurkishSpecific)
                    if (check[ch] is not { Contours.Count: > 0 }) throw new InvalidDataException($"{fn}: '{ch}' harfi oluşturulamadı");
                string dest = Path.Combine(mod, "font", fn, "font.gfx");
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.WriteAllBytes(dest, outBytes);
            }
            man.FontKey = opts.FontKey;
            man.FontTitle = opts.Font?.Title ?? "Oyunun kendi fontu";
            log(opts.Font == null ? "Fontlar: ı İ Ğ ğ Ş ş türetildi (eu_std, eu_map)" : $"Fontlar: {opts.Font.Title} oyunun font biçimine dönüştürüldü (eu_std, eu_map)");
        }

        // 5) Doğrula: yeniden oku; FMG/ID yapısı aynı, değişen kayıt sayısı = uygulanan
        foreach (var (c, bytes) in containers)
        {
            string outPath = Path.Combine(mod, MsgData.ContainerPath(c).Replace('/', Path.DirectorySeparatorChar));
            BND4 a = BND4.Read(bytes), b = BND4.Read(outPath);
            if (a.Files.Count != b.Files.Count) throw new InvalidDataException($"{c}: FMG sayısı değişti");
            int diffs = 0;
            for (int i = 0; i < a.Files.Count; i++)
            {
                if (a.Files[i].ID != b.Files[i].ID || a.Files[i].Name != b.Files[i].Name) throw new InvalidDataException($"{c}: FMG kimliği değişti");
                var ea = FMG.Read(a.Files[i].Bytes).Entries; var eb = FMG.Read(b.Files[i].Bytes).Entries;
                if (!ea.Select(e => e.ID).SequenceEqual(eb.Select(e => e.ID))) throw new InvalidDataException($"{c}/{a.Files[i].Name}: kayıt ID'leri değişti");
                diffs += ea.Zip(eb).Count(p => p.First.Text != p.Second.Text);
            }
            if (diffs != applied[c]) throw new InvalidDataException($"{c}: değişen kayıt {diffs}, beklenen {applied[c]}");
        }
        foreach (string file in Directory.EnumerateFiles(mod, "*", SearchOption.AllDirectories))
            man.Files[Path.GetRelativePath(mod, file).Replace('\\', '/')] = TextHash.Sha256Hex(File.ReadAllBytes(file));
        File.WriteAllText(Path.Combine(staging, "build.json"), JsonSerializer.Serialize(man, Json.Pretty));

        // 6) Atomik geçiş: hazırlık klasörü tamamlanınca adlandırılır
        Directory.Move(staging, final);
        if (rewriter != null) log($"Orijinal ad modu: {man.NameRefsRewritten:N0} metin içi ad atıfı İngilizce adına döndürüldü");
        log($"Derleme tamam: {man.TurkishTotal:N0} kayıt Türkçe, {sw.Elapsed.TotalSeconds:0.0} sn → {final}");
        return (final, man);
    }
}
