using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LoreTR.Core;

/// <summary>Kaynak metin özeti: değişiklik tespiti için (güvenlik amaçlı değildir). SHA-256'nın ilk 16 hex hanesi.</summary>
public static class TextHash
{
    public static string Of(string? text) =>
        text == null ? "" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n"))))[..16].ToLowerInvariant();

    public static string Sha256Hex(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
}

public static class Json
{
    /// <summary>Tek satır, Türkçe karakterler kaçışsız, boş alanlar yazılmaz (JSONL için).</summary>
    public static readonly JsonSerializerOptions Line = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static readonly JsonSerializerOptions Pretty = new(Line) { WriteIndented = true };
}

/// <summary>JSON Lines: her satır bir kayıt. Çeviri verisinin satır satır gözden geçirilebilmesi (diff) için seçildi.</summary>
public static class Jsonl
{
    public static List<T> Read<T>(string path) =>
        File.ReadLines(path, Encoding.UTF8).Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<T>(l, Json.Line)!).ToList();

    public static void Write<T>(string path, IEnumerable<T> items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".tmp";
        using (var w = new StreamWriter(tmp, false, new UTF8Encoding(false)) { NewLine = "\n" })
            foreach (T item in items) w.WriteLine(JsonSerializer.Serialize(item, Json.Line));
        File.Move(tmp, path, overwrite: true);   // atomik değişim
    }
}
