using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LoreTR.App.Services;

/// <summary>
/// "Çeviri hatası bildir": oyuncunun oyunda gördüğü yanlış metinden, geliştiricinin kayıtta doğrudan bulabileceği bir rapor üretir.
/// Oyuncu kayıt anahtarını bilmez; bu yüzden yazdığı Türkçe metin yerel çeviri paketlerinde aranır ve eşleşen kayıtların anahtarı rapora eklenir.
/// Rapor yerel dosya olarak saklanır. Çevrimiçi gönderim yalnızca kullanıcı açıkça isterse yapılır. Oyun yolu/kullanıcı adı içermez.
/// </summary>
public static class ReportService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static string Norm(string s) => Regex.Replace(s.Replace("\r", ""), @"\s+", " ").Trim().ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));

    /// <summary>Yazılan metni paketlerde arar: eşleşen kayıtların (paket, anahtar, metin başı) listesi.</summary>
    public static List<(string Pack, string Key, string Text)> FindMatches(EngineService e, string wrongText, int max = 8)
    {
        var result = new List<(string, string, string)>();
        // Çok satırlı yapıştırmada en uzun satırı ara (satır sonları pakette farklı olabilir).
        string query = wrongText.Replace("\r", "").Split('\n').Select(Norm).OrderByDescending(l => l.Length).FirstOrDefault() ?? "";
        if (query.Length < 4) return result;
        foreach (var pack in e.Packs)
            foreach (var entry in pack.Entries.Values)
            {
                if (!Norm(entry.T).Contains(query, StringComparison.Ordinal)) continue;
                result.Add((pack.Info.Id, entry.K, entry.T.Replace('\n', ' ')[..Math.Min(90, entry.T.Replace('\n', ' ').Length)]));
                if (result.Count >= max) return result;
            }
        return result;
    }

    public static string Build(EngineService e, string wrongText, string where, string note)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Türkçe Yama Merkezi çeviri hatası raporu — {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"Türkçe Yama Merkezi {e.Version} · oyun sürümü {e.Game?.DisplayVersion ?? "?"} · DLC {(e.Game?.HasSote == true ? "var" : "yok")}");
        sb.AppendLine($"Paketler: {string.Join(", ", e.Packs.Select(p => $"{p.Info.Id} {p.Info.Version}"))}");
        sb.AppendLine($"Yama: {(e.Installed ? (e.Staleness() is { } s ? "kurulu ama güncel değil (" + s + ")" : "kurulu ve güncel") : "kurulu değil")} · {e.CurrentProfile().Name} · yazı tipi {e.Settings.FontKind} %{e.Settings.FontScale}");
        sb.AppendLine();
        sb.AppendLine("YANLIŞ GÖRÜNEN METİN:");
        sb.AppendLine(wrongText.Trim());
        sb.AppendLine();
        sb.AppendLine("NEREDE GÖRDÜM: " + (string.IsNullOrWhiteSpace(where) ? "(belirtilmedi)" : where.Trim()));
        sb.AppendLine("NOT / OLMASI GEREKEN: " + (string.IsNullOrWhiteSpace(note) ? "(belirtilmedi)" : note.Trim()));
        sb.AppendLine();
        var m = FindMatches(e, wrongText);
        if (m.Count == 0) sb.AppendLine("Paketlerde eşleşen kayıt bulunamadı (metin pakette yok, İngilizce kalmış ya da farklı yazılmış olabilir).");
        else
        {
            sb.AppendLine($"Paketlerde eşleşen kayıtlar ({m.Count}{(m.Count >= 8 ? "+" : "")}):");
            foreach (var (pack, key, text) in m) sb.AppendLine($"  [{pack}] {key} — {text}");
        }
        return EngineService.Mask(sb.ToString());
    }

    /// <summary>Raporu %LOCALAPPDATA%\LoreTR\reports klasörüne yazar; dosya yolunu döndürür.</summary>
    public static string Save(EngineService e, string report)
    {
        string dir = Path.Combine(e.Paths.Root, "reports");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, $"ceviri-hatasi-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        File.WriteAllText(file, report, new UTF8Encoding(true));
        return file;
    }

    /// <summary>Raporu Formspree gelen kutusuna iletir. Endpoint kimliği sır değildir; API anahtarı kullanılmaz.</summary>
    public static async Task SubmitAsync(string endpoint, string report, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.Host.Equals("formspree.io", StringComparison.OrdinalIgnoreCase) ||
            !uri.AbsolutePath.StartsWith("/f/", StringComparison.Ordinal) || uri.AbsolutePath.Length <= 3)
            throw new InvalidOperationException("Geri bildirim adresi geçersiz. Formspree adresi https://formspree.io/f/... biçiminde olmalı.");

        var payload = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["_subject"] = "Elden Ring çeviri hata bildirimi",
            ["message"] = report,
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Geri bildirim hizmeti gönderimi kabul etmedi (HTTP {(int)response.StatusCode}).");
    }
}
