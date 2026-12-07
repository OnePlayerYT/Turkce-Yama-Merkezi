using System.Diagnostics;
using LoreTR.GameDetection;
using LoreTR.PatchEngine;

// LoreTR komut satırı (Aşama 4). Aşama 5'teki masaüstü arayüzü aynı PatchEngine kütüphanesini kullanacak.
Console.OutputEncoding = System.Text.Encoding.UTF8;
var opt = new Dictionary<string, string>();
for (int i = 1; i < args.Length; i++)
    if (args[i].StartsWith("--")) opt[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
string Get(string k, string d) => opt.TryGetValue(k, out var v) ? v : d;
var paths = new LoreTrPaths(opt.GetValueOrDefault("root"));
var installer = new Installer(paths);

try
{
    switch (args.FirstOrDefault())
    {
        case "detect":
        {
            var g = Detect();
            Console.WriteLine($"Oyun klasörü : {g.GameDir}");
            Console.WriteLine($"Sürüm        : exe {g.ExeVersion}, Steam build {g.BuildId ?? "?"}, dil {g.SteamLanguage ?? "?"}");
            Console.WriteLine($"SotE (DLC)   : {(g.HasSote ? "KURULU" : "yok")} — {string.Join("; ", g.SoteEvidence)}");
            Console.WriteLine($"Kayıt klasörü: {GameDetector.SaveDir(g) ?? "(bulunamadı)"}");
            if (g.OtherMods.Count > 0) Console.WriteLine($"Diğer modlar : {string.Join(", ", g.OtherMods)} (LoreTR bunlara dokunmaz)");
            if (g.OldPatchRemnants.Count > 0)
                Console.WriteLine($"Eski TR yaması kalıntıları: {string.Join(", ", g.OldPatchRemnants)} — LoreTR silmez; LoreTR kendi profiliyle çalışır, " +
                                  "bunlar etkilemez. İsterseniz eski yamanın kendi kaldırıcısını kullanın.");
            foreach (string w in g.Warnings) Console.WriteLine("UYARI: " + w);
            break;
        }

        case "build":
        case "install":
        {
            var g = Detect();
            var profile = LoadProfile();
            var packs = LoadPacks();
            Console.WriteLine($"Profil: {profile.Name} · paketler: {string.Join(", ", packs.Select(p => $"{p.Info.Id} {p.Info.Version} ({p.Entries.Count:N0})"))}" +
                              $" · SotE {(g.HasSote ? "var" : "yok")}");
            var (dir, man) = PatchBuilder.Build(g, packs, profile, paths.Builds, new BuildOptions
            {
                AllowDrafts = opt.ContainsKey("allow-drafts"),
            }, Console.WriteLine);
            Console.WriteLine("Kategori                Türkçe  Orijinal  Çevrilmemiş  Güncelleme  Reddedilen  Taslak");
            foreach (var (c, n) in man.Categories.Where(kv => kv.Value.Turkish + kv.Value.Original + kv.Value.Untranslated + kv.Value.Outdated + kv.Value.Rejected + kv.Value.Draft > 0).OrderBy(kv => kv.Key))
                Console.WriteLine($"{c,-22} {n.Turkish,7:N0} {n.Original,9:N0} {n.Untranslated,12:N0} {n.Outdated,11:N0} {n.Rejected,11:N0} {n.Draft,7:N0}");
            if (args[0] == "install")
            {
                installer.EnsureMe3(opt.GetValueOrDefault("me3"));
                var r = installer.Activate(g, dir, profile.Name, desktopShortcut: !opt.ContainsKey("no-shortcut"));
                foreach (string l in r.Log) Console.WriteLine(l);
                Console.WriteLine($"KURULDU. Başlatmak için: \"{paths.Launcher}\"" + (r.State.DesktopShortcut != null ? " ya da masaüstündeki kısayol." : ""));
            }
            break;
        }

        case "launch":
        {
            var s = installer.LoadState();
            if (s.Me3Profile == null || !File.Exists(s.Me3Profile)) throw new InvalidOperationException("LoreTR kurulu değil (önce install).");
            var p = Process.Start(new ProcessStartInfo(paths.Me3Exe, ["launch", "-p", s.Me3Profile]) { UseShellExecute = false });
            Console.WriteLine($"me3 başlatıldı (pid {p?.Id}); oyun çevrimdışı açılacak.");
            break;
        }

        case "status":
        {
            var s = installer.LoadState();
            if (s.ActiveBuild == null) { Console.WriteLine("LoreTR kurulu değil."); break; }
            Console.WriteLine($"Etkin derleme : {s.ActiveBuild}\nÖnceki       : {s.PreviousBuild ?? "-"}\nProfil       : {s.Profile}\n" +
                              $"me3 profili  : {s.Me3Profile}\nTaban görüntü: {s.Baseline ?? "-"}\nKurulum      : {s.InstalledAt}");
            break;
        }

        case "rollback":
            Console.WriteLine("Etkin derleme artık: " + installer.Rollback().ActiveBuild);
            break;

        case "verify":
        {
            var s = installer.LoadState();
            string baseline = Get("baseline", s.Baseline ?? "");
            if (baseline == "" || !File.Exists(baseline)) throw new InvalidOperationException("Taban görüntü yok (--baseline).");
            var (changed, noise) = GameSnapshot.Compare(baseline, Get("game", s.GameDir ?? Detect().GameDir));
            Console.WriteLine(changed.Count == 0 ? "Oyun klasörü taban görüntüyle AYNI (LoreTR hiçbir oyun dosyasını değiştirmedi)."
                                                  : $"FARK VAR ({changed.Count}):\n  " + string.Join("\n  ", changed));
            if (noise.Count > 0) Console.WriteLine($"Oyunun kendi günlük/çökme dosyaları ({noise.Count}, ölçüt dışı): {string.Join(", ", noise.Take(5))}");
            if (changed.Count > 0) return 2;
            break;
        }

        case "uninstall":
        {
            GameInstall? g = null;
            try { g = Detect(); } catch { /* oyun kaldırılmış olabilir */ }
            foreach (string l in installer.Uninstall(g)) Console.WriteLine(l);
            Console.WriteLine("LoreTR kaldırıldı. Oyunu Steam'den normal başlatabilirsiniz (çevrimiçi, İngilizce).");
            break;
        }

        case "profile-export":
        {
            var p = LoadProfile().Clone(Get("name", "Kişisel"));
            p.Save(Get("out", Path.Combine(paths.Profiles, p.Name + ".loretr-profile.json")));
            Console.WriteLine("Profil yazıldı.");
            break;
        }

        default:
            Console.WriteLine("""
loretr <komut> [seçenekler]
  detect                                   Oyunu, sürümü, DLC'yi, kayıt klasörünü ve diğer modları göster
  build   [--profile tam|klasik|<dosya>] [--allow-drafts]   Yerel derleme (oyun dosyalarına dokunmaz)
  install [aynı seçenekler] [--me3 <me3 klasörü>] [--no-shortcut]   Derle + etkinleştir + kayıt yedeği + kısayol
  launch                                   Türkçe oyunu başlat (çevrimdışı, ayrı kayıt)
  status | rollback | verify | uninstall
  profile-export --profile klasik --name "Benim" [--out dosya]
Ortak: --game <Game klasörü>  --root <LoreTR klasörü>  --packs <paket klasörü>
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

GameInstall Detect()
{
    string why;
    var g = opt.TryGetValue("game", out var gd) ? GameDetector.FromFolder(gd, out why) : GameDetector.Detect(out why);
    return g ?? throw new InvalidOperationException(why);
}

PatchProfile LoadProfile()
{
    string p = Get("profile", "tam");
    return File.Exists(p) ? PatchProfile.Load(p) : PatchProfile.FromName(p);
}

List<TranslationPack> LoadPacks()
{
    string dir = Get("packs", "");
    if (dir == "")
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "translations", "eldenring", "packs"))) { dir = Path.Combine(d.FullName, "translations", "eldenring", "packs"); break; }
    if (dir == "" || !Directory.Exists(dir)) throw new DirectoryNotFoundException("Çeviri paketleri bulunamadı (--packs).");
    return Directory.GetDirectories(dir).Where(d => File.Exists(Path.Combine(d, "pack.json"))).Select(TranslationPack.Load).ToList();
}
