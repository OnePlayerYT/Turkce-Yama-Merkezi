using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.GameDetection;

namespace LoreTR.PatchEngine;

/// <summary>Kurulum durumu (ARCHITECTURE_PROPOSAL §3.4).</summary>
public sealed class InstallState
{
    public string? ActiveBuild { get; set; }
    public string? PreviousBuild { get; set; }
    public string? Profile { get; set; }
    public string? Me3Profile { get; set; }
    public string? Launcher { get; set; }
    public string? DesktopShortcut { get; set; }
    public string? Baseline { get; set; }
    public string? GameDir { get; set; }
    public string? InstalledAt { get; set; }
}

/// <summary>
/// Kurulum, kaldırma ve geri dönüş (SECURITY_AND_UPDATE_PLAN §1–§3). Yazılan her şey LoreTR kökünde ya da (isteğe
/// bağlı) masaüstü kısayolundadır. Oyun klasörüne, asıl kayda (ER0000.sl2) ve kullanıcının diğer modlarına dokunmaz.
/// </summary>
public sealed class Installer
{
    private readonly LoreTrPaths _p;
    public Installer(LoreTrPaths paths) => _p = paths;

    public InstallState LoadState() =>
        File.Exists(_p.State) ? JsonSerializer.Deserialize<InstallState>(File.ReadAllText(_p.State), Json.Pretty) ?? new() : new();

    private void SaveState(InstallState s)
    {
        Directory.CreateDirectory(_p.Root);
        AtomicWrite(_p.State, JsonSerializer.Serialize(s, Json.Pretty));
    }

    /// <summary>me3'ü (taşınabilir, imzalı) LoreTR araç klasörüne kopyalar; zaten varsa dokunmaz.</summary>
    public string EnsureMe3(string? sourceDir)
    {
        if (File.Exists(_p.Me3Exe)) return _p.Me3Exe;
        if (sourceDir == null || !File.Exists(Path.Combine(sourceDir, "bin", "me3.exe")))
            throw new FileNotFoundException("me3 bulunamadı. --me3 ile me3 klasörünü (bin\\me3.exe içeren) gösterin.");
        foreach (string f in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            string dest = Path.Combine(_p.Me3Dir, Path.GetRelativePath(sourceDir, f));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest, overwrite: false);
        }
        return _p.Me3Exe;
    }

    /// <summary>me3 profili: çevrimdışı (me3 varsayılanı), oyunun kendi kaydı (ER0000.sl2), tek paket = derlemenin mod klasörü.</summary>
    public static string Me3ProfileText(string modDir) =>
        $"""
        profileVersion = "v1"
        # LoreTR — Elden Ring Türkçe. Bu dosyayı LoreTR yazar; elle değiştirmeyin.
        # Oyun ÇEVRİMDIŞI başlar (me3 varsayılanı). Kayıt dosyası oyunun kendisidir (ER0000.sl2); Steam Bulut ile
        # başka bilgisayarlarda da aynı kayıt kullanılır.

        [[supports]]
        game = "eldenring"

        [[packages]]
        id = "loretr-tr"
        path = "{TomlEscape(modDir)}"
        """ + "\n";

    private static string TomlEscape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

    public sealed record InstallResult(InstallState State, List<string> Log);

    /// <summary>
    /// Etkinleştir: me3 profilini yeni derlemeye yönlendir (atomik), ilk kurulumda oyun klasörünün
    /// taban görüntüsünü al, başlatıcı ve kısayol oluştur. Önceki derleme geri dönüş için saklanır.
    /// </summary>
    public InstallResult Activate(GameInstall game, string buildDir, string profileName, bool desktopShortcut, string? playExe = null)
    {
        var log = new List<string>();
        if (!File.Exists(_p.Me3Exe)) throw new FileNotFoundException("me3 kurulmamış (EnsureMe3)");
        string mod = Path.Combine(buildDir, "mod");
        if (!Directory.Exists(mod) || !File.Exists(Path.Combine(buildDir, "build.json"))) throw new DirectoryNotFoundException("Geçersiz derleme: " + buildDir);
        var s = LoadState();

        if (s.Baseline == null)
        {
            s.Baseline = GameSnapshot.Take(game.GameDir, _p.Baselines);
            log.Add($"Oyun klasörünün taban görüntüsü: {s.Baseline}");
        }

        AtomicWrite(_p.Me3Profile, Me3ProfileText(mod));
        log.Add($"me3 profili → {mod}");
        AtomicWrite(_p.Launcher,
            "@echo off\r\nchcp 65001 >nul\r\necho LoreTR: Elden Ring Turkce baslatiliyor (CEVRIMDISI).\r\n" +
            $"\"{_p.Me3Exe}\" launch -p \"{_p.Me3Profile}\"\r\n");
        if (desktopShortcut)
        {
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Elden Ring Türkçe (Yama Merkezi).lnk");
            // Uygulama yolu biliniyorsa kısayol onu "--play" ile açar: oyun güncellenince yama kendini yeniler, sonra oyun açılır.
            // Yoksa doğrudan me3 (eski davranış).
            string icon = Path.Combine(game.GameDir, "eldenring.exe");
            if (playExe != null && File.Exists(playExe))
                CreateShortcut(lnk, playExe, "--play", icon, "Elden Ring'i Türkçe Yama Merkezi ile çevrimdışı başlatır (oyun güncellenmişse yamayı yeniler)");
            else
                CreateShortcut(lnk, _p.Me3Exe, $"launch -p \"{_p.Me3Profile}\"", icon, "Elden Ring'i Türkçe Yama Merkezi ile çevrimdışı başlatır");
            s.DesktopShortcut = lnk;
            log.Add($"Masaüstü kısayolu: {lnk}");
        }

        if (s.ActiveBuild != null && !string.Equals(s.ActiveBuild, buildDir, StringComparison.OrdinalIgnoreCase)) s.PreviousBuild = s.ActiveBuild;
        s.ActiveBuild = buildDir; s.Profile = profileName; s.Me3Profile = _p.Me3Profile; s.Launcher = _p.Launcher;
        s.GameDir = game.GameDir; s.InstalledAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        SaveState(s);
        PruneBuilds(keep: [s.ActiveBuild, s.PreviousBuild]);
        return new InstallResult(s, log);
    }

    /// <summary>Önceki derlemeye dön (paket ya da profil değişikliği beğenilmediyse).</summary>
    public InstallState Rollback()
    {
        var s = LoadState();
        if (s.PreviousBuild == null || !Directory.Exists(s.PreviousBuild)) throw new InvalidOperationException("Dönülecek önceki derleme yok.");
        AtomicWrite(_p.Me3Profile, Me3ProfileText(Path.Combine(s.PreviousBuild, "mod")));
        (s.ActiveBuild, s.PreviousBuild) = (s.PreviousBuild, s.ActiveBuild);
        SaveState(s);
        return s;
    }

    /// <summary>
    /// Kaldır: me3 profili, başlatıcı, kısayol, derlemeler, durum ve me3 kopyası silinir. Oyun klasörü ve kayıt dosyası
    /// (ER0000.sl2) hiç değişmediği için onlara dokunulacak bir şey yoktur.
    /// </summary>
    public static bool GameRunning() =>
        new[] { "eldenring", "me3-launcher" }.Any(n => Process.GetProcessesByName(n).Length > 0);

    public List<string> Uninstall(GameInstall? game)
    {
        // Oyun açıkken me3 dosyaları kilitlidir; yarım kaldırma olmasın diye baştan reddedilir.
        if (GameRunning()) throw new InvalidOperationException("Oyun hâlâ açık. Önce oyunu kapatın (Sistem → Masaüstüne Dön), sonra tekrar deneyin.");
        var log = new List<string>();
        var s = LoadState();
        void Try(string what, Action act)
        {
            try { act(); log.Add("silindi: " + what); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.Add($"SİLİNEMEDİ: {what} ({ex.Message}) — oyunu kapatıp kaldırmayı tekrarlayın"); }
        }
        foreach (string f in new[] { _p.Me3Profile, _p.Launcher, s.DesktopShortcut ?? "" }.Where(File.Exists)) Try(f, () => File.Delete(f));
        foreach (string d in new[] { _p.Builds, _p.Me3Dir }.Where(Directory.Exists)) Try(d, () => Directory.Delete(d, true));
        // Durum dosyası en son: bir şey silinemediyse kayıt kalsın ki kaldırma tekrarlanabilsin
        if (File.Exists(_p.State) && !log.Any(l => l.StartsWith("SİLİNEMEDİ"))) Try(_p.State, () => File.Delete(_p.State));
        foreach (string d in new[] { Path.Combine(_p.Root, "builds"), _p.Tools, _p.Profiles, _p.Logs }.Where(Directory.Exists))
            if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
        return log;
    }

    /// <summary>"Türkçe Oyna": me3 ile çevrimdışı başlatma.</summary>
    public Process Launch(GameInstall game)
    {
        var s = LoadState();
        if (s.Me3Profile == null || !File.Exists(s.Me3Profile) || !File.Exists(_p.Me3Exe)) throw new InvalidOperationException("Türkçe yama kurulu değil.");
        if (GameRunning()) throw new InvalidOperationException("Oyun zaten açık.");
        return Process.Start(new ProcessStartInfo(_p.Me3Exe, ["launch", "-p", s.Me3Profile]) { UseShellExecute = false, CreateNoWindow = true })
               ?? throw new InvalidOperationException("me3 başlatılamadı.");
    }

    private void PruneBuilds(string?[] keep)
    {
        if (!Directory.Exists(_p.Builds)) return;
        var k = keep.Where(x => x != null).Select(x => Path.GetFullPath(x!)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string d in Directory.GetDirectories(_p.Builds))
            if (!k.Contains(Path.GetFullPath(d)) && !d.EndsWith(".tmp")) Directory.Delete(d, true);
    }

    public static void AtomicWrite(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, content, new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    private static void CreateShortcut(string lnk, string target, string args, string icon, string description)
    {
        // WScript.Shell COM nesnesi (Windows yerleşik); ek bağımlılık yok.
        string ps = "$s=(New-Object -ComObject WScript.Shell).CreateShortcut($env:LNK);$s.TargetPath=$env:TGT;$s.Arguments=$env:ARGS;" +
                    "$s.IconLocation=$env:ICO;$s.Description=$env:DESC;$s.WorkingDirectory=(Split-Path $env:TGT);$s.Save()";
        var psi = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", ps])
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        psi.Environment["LNK"] = lnk; psi.Environment["TGT"] = target; psi.Environment["ARGS"] = args;
        psi.Environment["ICO"] = icon; psi.Environment["DESC"] = description;
        using var p = Process.Start(psi)!;
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0 || !File.Exists(lnk)) throw new IOException("Kısayol oluşturulamadı: " + err);
    }
}
