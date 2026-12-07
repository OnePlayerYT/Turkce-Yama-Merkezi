using System.IO.Compression;

namespace LoreTR.Updates;

/// <summary>
/// Güvenli zip açma (SECURITY §5.3 madde 8): her girdi yolu denetlenir (.., mutlak yol, sürücü harfi, ters bölü
/// kaçışları yasak), toplam açılmış boyut ve sıkıştırma oranı sınırlanır (zip bombası), izin verilen uzantılar dışında
/// dosya kabul edilmez. Çeviri paketleri YALNIZCA veri içerir; araç (me3) zipleri için çalıştırılabilir uzantılara
/// ayrıca izin verilir.
/// </summary>
public static class SafeZip
{
    public static readonly string[] PackExtensions = [".json", ".jsonl", ".md", ".txt"];
    public static readonly string[] ToolExtensions = [".exe", ".dll", ".pdb", ".txt", ".md", ".pdf", ".me3", ".bat", ".toml", ".json", "", ".ini"];

    public static List<string> Extract(string zipPath, string destDir, IReadOnlyCollection<string> allowedExtensions,
        long maxTotalBytes, int maxEntries = 2000, double maxRatio = 200)
    {
        var written = new List<string>();
        string root = Path.GetFullPath(destDir) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(zipPath);
        if (zip.Entries.Count > maxEntries) throw new InvalidDataException($"Zip çok fazla girdi içeriyor ({zip.Entries.Count})");
        long total = 0;
        foreach (var e in zip.Entries)
        {
            string name = e.FullName;
            if (name.Length == 0 || name.EndsWith('/')) continue; // klasör girdisi
            if (name.Contains('\\') || name.StartsWith('/') || name.Contains(':') || name.Split('/').Any(p => p is ".." or "." || p.Length == 0))
                throw new InvalidDataException($"Güvensiz zip yolu reddedildi: {name}");
            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (!allowedExtensions.Contains(ext)) throw new InvalidDataException($"İzin verilmeyen dosya türü reddedildi: {name}");
            string target = Path.GetFullPath(Path.Combine(destDir, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"Zip yolu klasör dışına çıkıyor: {name}");
            total += e.Length;
            if (total > maxTotalBytes) throw new InvalidDataException("Zip açılmış hâliyle izin verilen boyutu aşıyor");
            if (e.CompressedLength > 0 && (double)e.Length / e.CompressedLength > maxRatio) throw new InvalidDataException($"Şüpheli sıkıştırma oranı: {name}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (var src = e.Open())
            using (var dst = File.Create(target))
            {
                // Bildirilen boyuta güvenme: gerçekte yazılanı da say
                byte[] buf = new byte[81920];
                long n = 0; int r;
                while ((r = src.Read(buf, 0, buf.Length)) > 0)
                {
                    n += r;
                    if (n > e.Length) throw new InvalidDataException($"Zip girdisi bildirilen boyuttan büyük: {name}");
                    dst.Write(buf, 0, r);
                }
            }
            written.Add(target);
        }
        return written;
    }

    /// <summary>Belirlenimci zip (sabit tarih, sıralı girdiler): aynı içerik her zaman aynı SHA-256'yı verir.</summary>
    public static void CreateDeterministic(string sourceDir, string zipPath)
    {
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (string f in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
        {
            var e = zip.CreateEntry(Path.GetRelativePath(sourceDir, f).Replace('\\', '/'), CompressionLevel.SmallestSize);
            e.LastWriteTime = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using var dst = e.Open();
            using var src = File.OpenRead(f);
            src.CopyTo(dst);
        }
    }
}
