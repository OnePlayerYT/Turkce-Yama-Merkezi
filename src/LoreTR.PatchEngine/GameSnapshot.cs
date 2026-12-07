using System.Text.Json;
using LoreTR.Core;

namespace LoreTR.PatchEngine;

/// <summary>
/// Oyun klasörünün taban görüntüsü (T-10, T-20): her dosyanın yolu, boyutu, değişme zamanı; 8 MB'den küçük
/// dosyalar için SHA-256 (kullanıcının mod dosyaları, yapılandırmalar, DLL'ler dahil). Büyük dosyalar (arşivler,
/// videolar, ses) boyut + zamanla karşılaştırılır. Yalnızca okur.
/// </summary>
public static class GameSnapshot
{
    public sealed record Item(string Path, long Size, long MTime, string? Sha256);

    private const long HashLimit = 8L * 1024 * 1024;

    public static List<Item> Scan(string gameDir) =>
        Directory.EnumerateFiles(gameDir, "*", SearchOption.AllDirectories)
            .Select(f => new FileInfo(f))
            .Select(fi => new Item(System.IO.Path.GetRelativePath(gameDir, fi.FullName), fi.Length, fi.LastWriteTimeUtc.Ticks,
                fi.Length <= HashLimit ? TextHash.Sha256Hex(File.ReadAllBytes(fi.FullName)) : null))
            .OrderBy(i => i.Path, StringComparer.OrdinalIgnoreCase).ToList();

    public static string Take(string gameDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string path = System.IO.Path.Combine(outDir, $"game-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(Scan(gameDir), Json.Pretty));
        return path;
    }

    /// <summary>
    /// Taban görüntüyle karşılaştırır. Oyunun kendisinin yazdığı günlük/çökme dosyaları (crashdumps, *.log, imgui.ini)
    /// ayrı listelenir; asıl ölçüt diğer dosyalardır.
    /// </summary>
    public static (List<string> Changed, List<string> Noise) Compare(string baselinePath, string gameDir)
    {
        var before = JsonSerializer.Deserialize<List<Item>>(File.ReadAllText(baselinePath), Json.Pretty)!
            .ToDictionary(i => i.Path, StringComparer.OrdinalIgnoreCase);
        var now = Scan(gameDir).ToDictionary(i => i.Path, StringComparer.OrdinalIgnoreCase);
        var changed = new List<string>();
        foreach (var (p, b) in before)
        {
            if (!now.TryGetValue(p, out var n)) changed.Add("silinmiş: " + p);
            else if (b.Size != n.Size || (b.Sha256 != null ? b.Sha256 != n.Sha256 : b.MTime != n.MTime)) changed.Add("değişmiş: " + p);
        }
        changed.AddRange(now.Keys.Where(p => !before.ContainsKey(p)).Select(p => "yeni: " + p));
        static bool IsNoise(string s) =>
            s.Contains("crashdumps", StringComparison.OrdinalIgnoreCase) || s.EndsWith(".log", StringComparison.OrdinalIgnoreCase) ||
            s.EndsWith("imgui.ini", StringComparison.OrdinalIgnoreCase);
        return (changed.Where(c => !IsNoise(c)).ToList(), changed.Where(IsNoise).ToList());
    }
}
