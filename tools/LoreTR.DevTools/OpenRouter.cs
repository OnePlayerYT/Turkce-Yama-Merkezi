using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LoreTR.Core;

namespace LoreTR.DevTools;

/// <summary>
/// OpenRouter istemcisi (OpenAI uyumlu /chat/completions). Anahtar YALNIZCA OPENROUTER_API_KEY ortam değişkeninden
/// okunur; hiçbir yere yazılmaz ve günlüğe basılmaz. Yalnızca istemleri saklamayan/eğitimde kullanmayan sağlayıcılar
/// istenir (provider.data_collection = "deny").
/// </summary>
internal sealed class OpenRouter : IDisposable
{
    private readonly HttpClient _http;

    /// <param name="ReasoningTokens">Çıkış tokenlarının "düşünme" (görünmeyen akıl yürütme) kısmı; ücrete dahildir.</param>
    /// <param name="FinishReason">"stop" normal; "length" = max_tokens doldu (yanıt yarım/boş olabilir).</param>
    public sealed record Result(string Content, int PromptTokens, int CompletionTokens, decimal? Cost, string? Provider,
        int ReasoningTokens = 0, string? FinishReason = null);

    public static string? ApiKey =>
        Environment.GetEnvironmentVariable("OPENROUTER_API_KEY")
        ?? (OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("OPENROUTER_API_KEY", EnvironmentVariableTarget.User) : null);

    public OpenRouter(string apiKey)
    {
        _http = new HttpClient { BaseAddress = new Uri("https://openrouter.ai/api/v1/"), Timeout = TimeSpan.FromMinutes(6) };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        _http.DefaultRequestHeaders.Add("X-Title", "LoreTR DevTools");
    }

    /// <param name="allowDataCollection">Yalnızca ücretsiz (:free) modeller için, kullanıcının açık bayrağıyla true olur.</param>
    /// <param name="reasoningEffort">null = modelin varsayılanı; "none" düşünmeyi kapatır; "minimal|low|medium|high" sınırlar.</param>
    /// <param name="jsonMode">true: response_format = json_object (sağlayıcı geçerli JSON üretmeye zorlanır; tırnak
    /// kaçışı hatalı yanıtlar böylece önlenir).</param>
    public async Task<Result> Chat(string model, string system, string user, bool allowDataCollection = false,
        string? reasoningEffort = null, CancellationToken ct = default, bool jsonMode = false)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = model,
            ["temperature"] = 0.3,
            ["max_tokens"] = 16000,
            ["messages"] = new object[] { new { role = "system", content = system }, new { role = "user", content = user } },
            ["provider"] = new { data_collection = allowDataCollection ? "allow" : "deny" },
            ["usage"] = new { include = true },
        };
        if (reasoningEffort != null) body["reasoning"] = new { effort = reasoningEffort };
        if (jsonMode) body["response_format"] = new { type = "json_object" };
        for (int attempt = 1; ; attempt++)
        {
            HttpResponseMessage resp;
            try { resp = await _http.PostAsJsonAsync("chat/completions", body, ct); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && attempt < 5)
            { await Task.Delay(TimeSpan.FromSeconds(3 * Math.Pow(2, attempt)), ct); continue; }

            string text = await resp.Content.ReadAsStringAsync(ct);
            if (resp.StatusCode == (HttpStatusCode)429 || (int)resp.StatusCode >= 500)
            {
                if (attempt >= 5) throw new HttpRequestException($"OpenRouter {(int)resp.StatusCode}: {Trim(text)}");
                await Task.Delay(TimeSpan.FromSeconds(3 * Math.Pow(2, attempt)), ct);
                continue;
            }
            if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"OpenRouter {(int)resp.StatusCode}: {Trim(text)}");

            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var err)) throw new HttpRequestException("OpenRouter hata: " + Trim(err.ToString()));
            var choice = root.GetProperty("choices")[0];
            var message = choice.GetProperty("message");
            string content = message.TryGetProperty("content", out var cn) && cn.ValueKind == JsonValueKind.String ? cn.GetString()! : "";
            string? finish = choice.TryGetProperty("finish_reason", out var fr) && fr.ValueKind == JsonValueKind.String ? fr.GetString() : null;
            int pt = 0, cpt = 0, rt = 0; decimal? cost = null;
            if (root.TryGetProperty("usage", out var u))
            {
                if (u.TryGetProperty("prompt_tokens", out var a)) pt = a.GetInt32();
                if (u.TryGetProperty("completion_tokens", out var b)) cpt = b.GetInt32();
                if (u.TryGetProperty("cost", out var c) && c.ValueKind == JsonValueKind.Number) cost = c.GetDecimal();
                if (u.TryGetProperty("completion_tokens_details", out var d) && d.ValueKind == JsonValueKind.Object &&
                    d.TryGetProperty("reasoning_tokens", out var r) && r.ValueKind == JsonValueKind.Number) rt = r.GetInt32();
            }
            string? provider = root.TryGetProperty("provider", out var p) ? p.GetString() : null;
            return new Result(content, pt, cpt, cost, provider, rt, finish);
        }
    }

    /// <summary>Herkese açık model listesi ve fiyatlar (anahtar gerekmez); work/cache altında önbelleğe alınır.</summary>
    public static async Task<Dictionary<string, (decimal In, decimal Out)>> Prices(string root)
    {
        string cache = Path.Combine(root, "work", "cache", "openrouter-models.json");
        if (!File.Exists(cache) || File.GetLastWriteTimeUtc(cache) < DateTime.UtcNow.AddDays(-1))
        {
            using var http = new HttpClient();
            http.DefaultRequestHeaders.Add("User-Agent", "LoreTR-DevTools");
            Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
            File.WriteAllText(cache, await http.GetStringAsync("https://openrouter.ai/api/v1/models"));
        }
        using var doc = JsonDocument.Parse(File.ReadAllText(cache));
        var result = new Dictionary<string, (decimal, decimal)>();
        foreach (var m in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            var pr = m.GetProperty("pricing");
            if (decimal.TryParse(pr.GetProperty("prompt").GetString(), System.Globalization.CultureInfo.InvariantCulture, out decimal pi) &&
                decimal.TryParse(pr.GetProperty("completion").GetString(), System.Globalization.CultureInfo.InvariantCulture, out decimal po))
                result[m.GetProperty("id").GetString()!] = (pi, po);
        }
        return result;
    }

    private static string Trim(string s) => s.Length > 400 ? s[..400] + "…" : s;

    public void Dispose() => _http.Dispose();
}
