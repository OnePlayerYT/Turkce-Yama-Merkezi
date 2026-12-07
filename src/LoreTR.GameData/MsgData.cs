using System.Diagnostics;
using LoreTR.Core;
using SoulsFormats;

namespace LoreTR.GameData;

/// <summary>FMG içindeki tek bir metin kaydı (orijinal oyun verisi).</summary>
public sealed record FmgRecord(string Container, string FmgFile, int FmgId, int Id, string? Text);

/// <summary>Oyunun kurulu sürümünün parmak izi.</summary>
public sealed record GameFingerprint(string ExeFileVersion, string ExeSha256, Dictionary<string, string> ContainerSha256);

/// <summary>
/// Oyuncunun kurulumundaki orijinal metin kapsayıcılarını (msg/engus/*_dlc02.msgbnd.dcx) şifreli Data0 arşivinden
/// SALT-OKUNUR olarak okur. Oodle, oyuncunun oyun klasöründeki DLL'den yüklenir.
/// </summary>
public static class MsgData
{
    public static readonly string[] Containers = ["item_dlc02", "menu_dlc02"];

    public static string ContainerPath(string container, string lang = "engus") => $"msg/{lang}/{container}.msgbnd.dcx";

    public static Dictionary<string, byte[]> ReadOriginalContainers(string gameDir)
    {
        if (!File.Exists(Path.Combine(gameDir, "eldenring.exe")))
            throw new ArgumentException($"Bu klasörde eldenring.exe yok: {gameDir}");
        if (!Oodle.SearchPaths.Contains(gameDir)) Oodle.SearchPaths.Add(gameDir);
        using var data0 = new ErArchive(gameDir, "Data0");
        var result = new Dictionary<string, byte[]>();
        foreach (string c in Containers)
            result[c] = data0.TryRead(ContainerPath(c)) ?? throw new InvalidDataException($"Arşivde yok: {ContainerPath(c)}");
        return result;
    }

    public static IEnumerable<FmgRecord> Records(string container, byte[] msgbnd)
    {
        BND4 bnd = BND4.Read(msgbnd);
        foreach (BinderFile f in bnd.Files)
        {
            string name = f.Name.Replace('\\', '/').Split('/').Last();
            FMG fmg = FMG.Read(f.Bytes);
            foreach (FMG.Entry e in fmg.Entries)
                yield return new FmgRecord(container, name, f.ID, e.ID, e.Text);
        }
    }

    public static GameFingerprint Fingerprint(string gameDir, Dictionary<string, byte[]> containers)
    {
        string exe = Path.Combine(gameDir, "eldenring.exe");
        return new GameFingerprint(
            FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "?",
            TextHash.Sha256Hex(File.ReadAllBytes(exe)),
            containers.ToDictionary(kv => kv.Key, kv => TextHash.Sha256Hex(kv.Value)));
    }

    /// <summary>Oyunun gövde fontundaki karakter kümesi + LoreTR'nin türettiği 6 Türkçe harf.</summary>
    public static HashSet<int> GameCharset(string gameDir)
    {
        if (!Oodle.SearchPaths.Contains(gameDir)) Oodle.SearchPaths.Add(gameDir);
        using var data0 = new ErArchive(gameDir, "Data0");
        byte[] font = data0.TryRead("font/eu_std/font.gfx") ?? throw new InvalidDataException("eu_std fontu okunamadı");
        var set = GfxFontFile.Load(font).Glyphs.Where(g => g.Contours.Count > 0 || g.Code == ' ').Select(g => g.Code).ToHashSet();
        foreach (char c in "ĞğİıŞş") set.Add(c);
        return set;
    }
}
