using LoreTR.Core;
using LoreTR.GameData;
using LoreTR.Translation;

// Bağımlılıksız test çalıştırıcısı. Kullanım: dotnet run --project tests/LoreTR.Tests
Console.OutputEncoding = System.Text.Encoding.UTF8;
int passed = 0, failed = 0;
void Eq<T>(T expected, T actual, string name)
{
    if (EqualityComparer<T>.Default.Equals(expected, actual)) passed++;
    else { failed++; Console.WriteLine($"  ✗ {name}: beklenen «{expected}», gelen «{actual}»"); }
}
void True(bool cond, string name) => Eq(true, cond, name);

// ---------------- Türkçe ekler ----------------
Console.WriteLine("Türkçe ek motoru");
Eq("ya", TurkishSuffix.For("ankara", TurkishCase.Yonelme), "Ankara'ya");
Eq("yı", TurkishSuffix.For("bursa", TurkishCase.Belirtme), "Bursa'yı");
Eq("da", TurkishSuffix.For("istanbul", TurkishCase.Bulunma), "İstanbul'da");
Eq("te", TurkishSuffix.For("paris", TurkishCase.Bulunma), "Paris'te (sert ünsüz)");
Eq("tan", TurkishSuffix.For("kars", TurkishCase.Ayrilma), "Kars'tan");
Eq("den", TurkishSuffix.For("göztepe", TurkishCase.Ayrilma), "Göztepe'den");
Eq("nın", TurkishSuffix.For("ankara", TurkishCase.Ilgi), "Ankara'nın");
Eq("nun", TurkishSuffix.For("ordu", TurkishCase.Ilgi), "Ordu'nun");
Eq("ün", TurkishSuffix.For("türk", TurkishCase.Ilgi), "Türk'ün");
Eq("yla", TurkishSuffix.For("renala", TurkishCase.Vasita), "Renala'yla");
Eq("Limgrave'e", TurkishSuffix.Inflect("Limgrave", "limgreyv", true, TurkishCase.Yonelme), "okunuşa göre: Limgrave'e");
Eq("Limgrave'de", TurkishSuffix.Inflect("Limgrave", "limgreyv", true, TurkishCase.Bulunma), "Limgrave'de");
Eq("Caelid'in", TurkishSuffix.Inflect("Caelid", "keylid", true, TurkishCase.Ilgi), "Caelid'in");
Eq("Stormveil Castle'a", TurkishSuffix.Inflect("Stormveil Castle", "stormveyl kasıl", true, TurkishCase.Yonelme), "Castle'a");
Eq("Fırtınaperde Kalesi'ne", TurkishSuffix.Inflect("Fırtınaperde Kalesi", "Fırtınaperde Kalesi", true, TurkishCase.Yonelme, null, true), "zamir n: Kalesi'ne");
Eq("Fırtınaperde Kalesi'nde", TurkishSuffix.Inflect("Fırtınaperde Kalesi", "Fırtınaperde Kalesi", true, TurkishCase.Bulunma, null, true), "Kalesi'nde");
Eq("Fırtınaperde Kalesi'nin", TurkishSuffix.Inflect("Fırtınaperde Kalesi", "Fırtınaperde Kalesi", true, TurkishCase.Ilgi, null, true), "Kalesi'nin");
Eq("Fırtınaperde Kalesi'yle", TurkishSuffix.Inflect("Fırtınaperde Kalesi", "Fırtınaperde Kalesi", true, TurkishCase.Vasita, null, true), "Kalesi'yle");
Eq("kitabı", TurkishSuffix.Inflect("kitap", "kitap", false, TurkishCase.Belirtme), "yumuşama: kitabı");
Eq("ağaca", TurkishSuffix.Inflect("ağaç", "ağaç", false, TurkishCase.Yonelme), "yumuşama: ağaca");
Eq("çiçeğin", TurkishSuffix.Inflect("çiçek", "çiçek", false, TurkishCase.Ilgi), "yumuşama: çiçeğin");
Eq("rengi", TurkishSuffix.Inflect("renk", "renk", false, TurkishCase.Belirtme, "reng"), "kök geçersiz kılma: rengi");
Eq("topu", TurkishSuffix.Inflect("top", "top", false, TurkishCase.Belirtme), "tek hece yumuşamaz: topu");
Eq("kitapta", TurkishSuffix.Inflect("kitap", "kitap", false, TurkishCase.Bulunma), "ünsüzle başlayan ek yumuşatmaz: kitapta");
Eq("ÖLDÜN", TurkishSuffix.Upper("öldün"), "büyük harf");
Eq("İSTANBUL", TurkishSuffix.Upper("istanbul"), "i → İ");
Eq("IĞDIR", TurkishSuffix.Upper("ığdır"), "ı → I");

// ---------------- Terim belirteçleri ----------------
Console.WriteLine("Terim belirteçleri");
var gl = new Dictionary<string, GlossaryEntry>
{
    ["place.limgrave"] = new() { Id = "place.limgrave", En = "Limgrave", EnOkunus = "limgreyv", Tr = "Limgrave", Category = "place" },
    ["place.stormveil"] = new() { Id = "place.stormveil", En = "Stormveil Castle", EnOkunus = "stormveyl kasıl", Tr = "Fırtınaperde Kalesi", TrIyelik = true, Category = "place" },
    ["npc.ranni"] = new() { Id = "npc.ranni", En = "Ranni", EnOkunus = "ranni", Status = "çevrilmez", Category = "npc" },
};
Eq("Fırtınaperde Kalesi'ne git.", TermTokens.Render("{{T:place.stormveil|yon}} git.", gl, _ => true), "TR profil");
Eq("Stormveil Castle'a git.", TermTokens.Render("{{T:place.stormveil|yon}} git.", gl, _ => false), "EN profil");
Eq("Ranni'nin kulesi", TermTokens.Render("{{T:npc.ranni|ilg}} kulesi", gl, _ => true), "çevrilmez terim");
True(TermTokens.HasMalformed("{{T:place.limgrave"), "bozuk belirteç");
True(!TermTokens.HasMalformed("{{T:place.limgrave|bul}} bekle"), "geçerli belirteç");

// ---------------- Doğrulayıcı ----------------
Console.WriteLine("Doğrulayıcı");
bool Has(List<Issue> l, string code) => l.Any(i => i.Code == code);
var ok = Validator.Check("Hold <?keyicon@24?> to aim.", "Nişan almak için <?keyicon@24?> basılı tutun.", "loading_tips", gl, null);
True(!ok.Any(i => i.Level == Severity.Kritik), "yer tutucu korunmuş: kritik yok");
True(Has(Validator.Check("Hold <?keyicon@24?> to aim.", "Nişan almak için basılı tutun.", "loading_tips", gl, null), "yer_tutucu"), "eksik yer tutucu yakalanır");
True(Has(Validator.Check("Go to Limgrave.", "{{T:place.yok|yon}} git.", "npc_dialogue", gl, null), "bilinmeyen_terim"), "bilinmeyen terim");
True(Has(Validator.Check("Go to Limgrave.", "Limgrave'e git.", "npc_dialogue", gl, null), "belirtec_eksik"), "belirteç kullanılmamış");
True(Has(Validator.Check("YOU DIED", "Öldün", "menu_ui", gl, null), "buyuk_harf"), "büyük harf uyarısı");
True(!Has(Validator.Check("YOU DIED", "ÖLDÜN", "menu_ui", gl, null), "buyuk_harf"), "doğru büyük harf");
True(Has(Validator.Check("<sobbing> Why...", "Neden...", "npc_dialogue", gl, null), "sahne_yonergesi"), "sahne yönergesi kaybı");
var charset = new HashSet<int>("abcdefghijklmnopqrstuvwxyzçğıöşüABCDEFGHIJKLMNOPQRSTUVWXYZÇĞİÖŞÜ .,'".Select(c => (int)c));
True(Has(Validator.Check("Hello", "Merhaba “dostum”", "npc_dialogue", gl, charset), "font_disi"), "fontta olmayan karakter");
True(Has(Validator.Check("Line one\nLine two", "Tek satır", "item_desc", gl, null), "satir_sonu"), "satır sonu farkı");

// ---------------- Kategoriler ve özet ----------------
// ---------------- D-11: özel isimler çevrilmez ----------------
Console.WriteLine("Özel isim korunumu (D-11)");
var g11 = new Dictionary<string, GlossaryEntry>
{
    ["lore.erdtree"] = new() { Id = "lore.erdtree", En = "Erdtree", Kind = "isim", Category = "lore", Token = false },
    ["npc.yura"] = new() { Id = "npc.yura", En = "Bloody Finger Hunter Yura", Kind = "isim", Category = "npc", Token = false },
    ["mek.bloody_finger"] = new() { Id = "mek.bloody_finger", En = "Bloody Finger", Kind = "terim", Tr = "Kanlı Parmak", Category = "mekanik", Token = false },
    ["mek.dex"] = new() { Id = "mek.dex", En = "Dexterity", Kind = "terim", Tr = "Çeviklik", Category = "stat", Token = false },
    ["x.finger"] = new() { Id = "x.finger", En = "Finger", Kind = "cikar", Category = "lore", Token = false },
};
Eq("npc.yura", string.Join(",", TermMatcher.Match("Bloody Finger Hunter Yura returned", g11).Select(g => g.Id)), "en uzun eşleşme kısa terimi maskeler");
Eq("mek.bloody_finger", string.Join(",", TermMatcher.Match("Use a bloody finger to invade.", g11).Select(g => g.Id)), "mekanik terim büyük/küçük harf duyarsız");
Eq(0, TermMatcher.Match("You have a nimble dexterity.", g11).Count, "stat terimi büyük harf duyarlı");
True(TermMatcher.NamePreserved("Erdtree'nin gölgesinde", "Erdtree"), "isim + ek korunmuş");
True(!TermMatcher.NamePreserved("Erdağacı'nın gölgesinde", "Erdtree"), "çevrilmiş isim yakalanır");
True(TermMatcher.NamePreserved("Miquella'nın Haligtree'si", "Miquella's Haligtree"), "'s iyeliği Türkçe ilgi ekine dönüşebilir");
True(TermMatcher.NamePreserved("Albinauric'ler", "Albinaurics"), "çoğul s düşebilir");
True(TermMatcher.TermUsed("Kanlı Parmağı kullanın", "Kanlı Parmak"), "sabit karşılık yumuşamayla");
True(Has(Validator.Check("The Erdtree burns.", "Erdağacı yanıyor.", "npc_dialogue", g11, null), "ozel_isim_kayip"), "isim çevrilirse kritik");
True(!Has(Validator.Check("The Erdtree burns.", "Erdtree yanıyor.", "npc_dialogue", g11, null), "ozel_isim_kayip"), "isim korunursa sorun yok");
True(Has(Validator.Check("Raises Dexterity", "Kuvveti artırır", "item_desc", g11, null), "terim_farkli"), "yanlış stat karşılığı uyarı");

Console.WriteLine("Kategoriler ve özet");
Eq(("TalkMsg", "dlc01"), Categories.Split("TalkMsg_dlc01.fmg"), "Split");
Eq("B", Categories.PackageOf("WeaponName_dlc01.fmg"), "SotE paketi");
Eq("A", Categories.PackageOf("WeaponName_dlc02.fmg"), "dlc02 yer tutucu A");
Eq("npc_dialogue", Categories.CategoryOf("TalkMsg_dlc01.fmg"), "kategori");
Eq("tos", Categories.CategoryOf("ToS_win64.fmg"), "ToS");
True(!Categories.Translatable("tos") && !Categories.Translatable("player_messages") && Categories.Translatable("item_desc"), "çevrilebilirlik");
Eq(TextHash.Of("a\r\nb"), TextHash.Of("a\nb"), "satır sonu normalize özet");

// ---------------- Orijinal ad modu: metin içi ad atıfları ----------------
Console.WriteLine("Ad atıfları (Orijinal ad modu)");
{
    var rw = new NameReferenceRewriter(new (string, string)[]
    {
        ("Grave Glovewort [1]", "Mezar Zambağı [1]"), ("Grave Glovewort [2]", "Mezar Zambağı [2]"),
        ("Torch", "Meşale"), ("Lion's Claw", "Aslan Pençesi"), ("Great Rune", "Büyük Rün"), ("Battle Hammer", "Savaş Çekici"),
        ("Rune Arc", "Rün Kemeri"), ("Rune Bow", "Rün Kemeri"),     // aynı Türkçe ad iki İngilizce ada denk: belirsiz, atlanır
    });
    string R(string en, string tr) => rw.Rewrite(en, tr, out _);
    Eq("rün ve Grave Glovewort harcayabilirsiniz", R("spend runes and Grave Gloveworts to strengthen", "rün ve Mezar Zambağı harcayabilirsiniz"), "çoğul İngilizce kaynak, tekil ad");
    Eq("Grave Glovewort'u ver", R("Offer Grave Glovewort [1]", "Mezar Zambağı'nı ver"), "ek: 'nı → 'u (İngilizce okunuşa göre)");
    Eq("Grave Glovewort [1] Sun", R("Offer Grave Glovewort [1]", "Mezar Zambağı [1] Sun"), "indeksli ad");
    Eq("mezar zambağı çiçekleri", R("picked grave glovewort flowers", "mezar zambağı çiçekleri"), "küçük harfli (sıradan) kullanım değişmez");
    Eq("bir savaş çekici", R("a battle hammer", "bir savaş çekici"), "kaynakta küçük harfli genel sözcük: Türkçesi aynen kalır");
    Eq("bir Battle Hammer bulun", R("Find a Battle Hammer", "bir Savaş Çekici bulun"), "büyük harfli ad atfı değişir");
    Eq("bir meşale yak", R("light a torch", "bir meşale yak"), "tek sözcüklü sıradan sözcük değişmez");
    Eq("Şimdi Torch'u bul", R("Now find the Torch", "Şimdi Meşale'yi bul"), "tek sözcüklü ad cümle ortasında büyük harfle değişir");
    Eq("Mezar Zambağı", R("A flower.", "Mezar Zambağı"), "İngilizce kaynakta ad yoksa değişmez");
    Eq("Rün Kemeri bul", R("Find a Rune Arc", "Rün Kemeri bul"), "belirsiz çift atlanır");
    Eq("Lion's Claw: Öne atıl", R("Lion's Claw: Leap forward", "Aslan Pençesi: Öne atıl"), "yetenek adı");
    Eq("Grave Glovewort'a", R("Grave Glovewort", "Mezar Zambağı'na"), "yönelme eki");
    Eq("Grave Glovewort'tan", R("Grave Glovewort", "Mezar Zambağı'ndan"), "ayrılma eki (sert ünsüz)");
    Eq("Mezar Zambağıyla", R("Grave Glovewort", "Mezar Zambağıyla"), "apostrofsuz çekimli biçime dokunulmaz");
    Eq("Grave Glovewort'taki", R("Grave Glovewort", "Mezar Zambağı'ndaki"), "ek + ki: 'ndaki → 'taki");
    Eq("Grave Glovewort'tandı", R("Grave Glovewort", "Mezar Zambağı'ndandı"), "ayrılma + hikâye: 'ndandı → 'tandı");
    Eq("Bloody Finger'iniz", new NameReferenceRewriter(new (string, string)[] { ("Bloody Finger", "Kanlı Parmak") }).Rewrite("Your Bloody Finger", "Kanlı Parmak'ınız", out _), "iyelik: 'ınız → 'iniz (okunuşa göre)");
    Eq("Iris of Grace'in ışığı", new NameReferenceRewriter(new (string, string)[] { ("Iris of Grace", "Lütuf İrisi") }).Rewrite("The light of Iris of Grace", "Lütuf İrisi'nin ışığı", out _), "sessiz e: Grace → ince ünlü (-in)");
    Eq("Işık yolu gösterir", R("Light shows the way", "Işık yolu gösterir"), "tek sözcüklü ad cümle başında değişmez");
    Eq("Dua: Light", new NameReferenceRewriter(new (string, string)[] { ("Light", "Işık") }).Rewrite("Prayer: Light", "Dua: Işık", out _), "tek sözcüklü ad iki nokta sonrasında değişir");
    Eq("Kollar", new NameReferenceRewriter(new (string, string)[] { ("Arms", "Kollar") }).Rewrite("Arms", "Kollar", out _), "tek başına etiket değişmez");
}

// ---------------- Font yazıcı (oyun dosyası varsa) ----------------
string fontPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "prototype", "work", "original", "font", "eu_std", "font.gfx");
if (File.Exists(fontPath))
{
    Console.WriteLine("Font gidiş-dönüş (yerel oyun dosyasıyla)");
    byte[] b = File.ReadAllBytes(fontPath);
    True(b.AsSpan().SequenceEqual(GfxFontFile.Load(b).Save()), "eu_std bayt bayt aynı");
}
else Console.WriteLine("  (font testi atlandı: yerel oyun dosyası yok)");

// ---------------- Yama motoru (Aşama 4) ----------------
Console.WriteLine("Yama motoru: profil, me3, algılama, taban görüntü, kayıt geri yükleme");
string tmp = Path.Combine(Path.GetTempPath(), "loretr-test-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(tmp);
try
{
    // T-08: profil dışa/içe aktarma gidiş-dönüşü
    var prof = LoreTR.PatchEngine.PatchProfile.SoulsKlasik().Clone("Benim Profilim");
    prof.Packages["er-sote"] = "off";
    string pf = Path.Combine(tmp, "Benim.loretr-profile.json");
    prof.Save(pf);
    var back = LoreTR.PatchEngine.PatchProfile.Load(pf);
    True(back.Name == "Benim Profilim" && !back.Builtin && back.Categories.SequenceEqual(prof.Categories) && back.Packages["er-sote"] == "off", "T-08 profil aynen geri gelir");
    True(!back.IsTurkish("item_names") && back.IsTurkish("item_desc"), "Souls Klasik: eşya adı orijinal, açıklama Türkçe");
    True(LoreTR.PatchEngine.PatchProfile.TamTurkce().IsTurkish("npc_names") && LoreTR.PatchEngine.PatchProfile.TamTurkce().IsTurkish("place_names") && !LoreTR.PatchEngine.PatchProfile.SoulsKlasik().IsTurkish("npc_names") && !LoreTR.PatchEngine.PatchProfile.SoulsKlasik().IsTurkish("place_names"), "D-11 (güncel): Türkçe modda NPC/bölge adları Türkçe, Orijinal modda İngilizce");
    True(!LoreTR.PatchEngine.PatchProfile.TamTurkce().PackageOn("er-sote", hasSote: false), "T-03: DLC yoksa SotE paketi uygulanmaz");

    // me3 profili: Türkçe karakterli yol doğru kaçışlanır (T-18'in yazım kısmı)
    string me3 = LoreTR.PatchEngine.Installer.Me3ProfileText(@"C:\Users\Çağrı\LoreTR\builds\x\mod");
    True(me3.Contains(@"path = ""C:\\Users\\Çağrı\\LoreTR\\builds\\x\\mod""") && !me3.Contains("savefile"), "me3 profili yol kaçışı; ayrı kayıt dosyası yok");

    // T-02: yanlış klasör reddedilir
    True(LoreTR.GameDetection.GameDetector.FromFolder(tmp, out string why) == null && why.Contains("eldenring.exe yok"), "T-02 boş klasör reddedilir");

    // Taban görüntü: değişiklik yakalanır, günlük dosyaları ölçüt dışı
    string fake = Path.Combine(tmp, "Game"); Directory.CreateDirectory(fake);
    File.WriteAllText(Path.Combine(fake, "config.toml"), "a=1");
    string bl = LoreTR.PatchEngine.GameSnapshot.Take(fake, Path.Combine(tmp, "bl"));
    True(LoreTR.PatchEngine.GameSnapshot.Compare(bl, fake).Changed.Count == 0, "taban görüntü: değişiklik yok");
    File.WriteAllText(Path.Combine(fake, "config.toml"), "a=2");
    File.WriteAllText(Path.Combine(fake, "x.log"), "log");
    var (chg, noise) = LoreTR.PatchEngine.GameSnapshot.Compare(bl, fake);
    True(chg.Count == 1 && chg[0].Contains("config.toml") && noise.Count == 1, "taban görüntü: değişen dosya yakalanır, günlük ayrı");

    // Gerçek oyunla derleme (oyun kuruluysa): T-03 / T-07 / T-14
    var game = LoreTR.GameDetection.GameDetector.Detect(out _);
    string packsDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "translations", "eldenring", "packs");
    if (game != null && Directory.Exists(packsDir))
    {
        Console.WriteLine("Yama motoru: gerçek oyun dosyalarıyla derleme");
        var packs = Directory.GetDirectories(packsDir).Select(LoreTR.PatchEngine.TranslationPack.Load).ToList();
        var opts = new LoreTR.PatchEngine.BuildOptions { AllowDrafts = true, Fonts = false };
        var (d1, m1) = LoreTR.PatchEngine.PatchBuilder.Build(game, packs, LoreTR.PatchEngine.PatchProfile.SoulsKlasik(), Path.Combine(tmp, "b1"), opts);
        True(m1.Categories["item_names"].Turkish == 0 && m1.Categories["item_desc"].Turkish > 0 && m1.Categories["npc_names"].Turkish == 0, "T-07 Souls Klasik: adlar orijinal, açıklamalar Türkçe");
        var (d2, m2) = LoreTR.PatchEngine.PatchBuilder.Build(game with { HasSote = false }, packs, LoreTR.PatchEngine.PatchProfile.TamTurkce(), Path.Combine(tmp, "b2"), opts);
        int baseCount = packs.First(p => p.Info.Id == "er-base").Entries.Count;
        True(!m2.Packs.ContainsKey("er-sote") && m2.TurkishTotal <= baseCount && m2.TurkishTotal > 0, "T-03 DLC yokken yalnız ana oyun paketi uygulanır");
        // Oyun güncellemesine dayanıklılık: bilinmeyen sürüm artık reddedilmez; değişen kaynak metin İngilizce kalır
        True(LoreTR.PatchEngine.GameLayout.Check(game).Count == 0, "oyun yapısı denetimi: gerçek oyun bilinen düzende");
        var edited = packs.Select(p => p).ToList();
        var basePack = edited.First(p => p.Info.Id == "er-base");
        foreach (var e in basePack.Entries.Values.Take(150)) e.H = "degisti"; // kaynak değişmiş gibi
        basePack.Info.GameVersions = ["9.9.9.9"];
        var (d3, m3) = LoreTR.PatchEngine.PatchBuilder.Build(game, edited, LoreTR.PatchEngine.PatchProfile.TamTurkce(), Path.Combine(tmp, "b3"), opts);
        True(m3.UnverifiedVersion && m3.Categories.Values.Sum(c => c.Outdated) >= 150 && m3.EnglishLeft >= 150 && m3.TurkishTotal > 20000,
             $"T-14 bilinmeyen sürümde derleme sürer: {m3.EnglishLeft} metin İngilizce kalır, geri kalan Türkçe");
        True(m1.EnglishLeft < 100, $"normal derlemede İngilizce kalan metin yok denecek kadar az ({m1.EnglishLeft}); yer tutucular sayılmaz");
        var fakeGame = game with { GameDir = Path.Combine(tmp, "Game") };
        True(LoreTR.PatchEngine.GameLayout.Check(fakeGame).Count > 0, "yapı denetimi: exe olmayan klasör sorun bildirir");
        True(File.Exists(Path.Combine(d1, "mod", "msg", "engus", "item_dlc02.msgbnd.dcx")) && !Directory.EnumerateDirectories(Path.Combine(tmp, "b1"), "*.tmp").Any(), "derleme atomik: hazırlık klasörü kalmaz");
    }
    else Console.WriteLine("  (gerçek oyun derleme testi atlandı: oyun ya da paket yok)");
}
finally { try { Directory.Delete(tmp, true); } catch { } }

UpdateTests.Run(True);
FontTests.Run(True);

Console.WriteLine(failed == 0 ? $"TÜM TESTLER GEÇTİ ({passed})" : $"BAŞARISIZ: {failed} / {passed + failed}");
return failed == 0 ? 0 : 1;
