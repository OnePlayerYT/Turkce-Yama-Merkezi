using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LoreTR.Core;

namespace LoreTR.Updates;

public sealed class UpdateOptions
{
    public required string ManifestUrl { get; init; }
    /// <summary>LoreTR kök klasörü (%LOCALAPPDATA%\LoreTR).</summary>
    public required string Root { get; init; }
    public required IReadOnlyList<PublicKey> TrustedKeys { get; init; }
    public IReadOnlyCollection<string> RevokedKeyIds { get; init; } = TrustedKeysStore.Revoked;
    public string AppVersion { get; init; } = "0.0.0";
    public HttpMessageHandler? Handler { get; init; }
    public Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.UtcNow;
    public const long MaxManifestBytes = 1 << 20, MaxSigBytes = 4096;
}

public sealed record PackUpdate(PackRelease Release, string? Installed, bool Newer, bool Compatible, string? Problem);
public sealed record ToolUpdate(ToolRelease Release, string? Installed, bool Newer);
public sealed record CheckResult(UpdateManifest Manifest, string SignedBy, List<PackUpdate> Packs, List<ToolUpdate> Tools, AppRelease? App, bool AppTooOld);

/// <summary>
/// Çeviri paketi ve araç güncelleme istemcisi (SECURITY_AND_UPDATE_PLAN §5.3). Doğrulama sırası:
/// 1) manifest + imza indirilir (boyut sınırlı), 2) imza HAM baytlar üzerinde, ayrıştırmadan önce doğrulanır,
/// 3) süre, 4) seq (geri sarma), 5) uygulama/oyun uyumu, 6) indirme boyutu sınırı, 7) SHA-256, 8) güvenli zip açma,
/// 9) hazırlık klasöründe doğrulama + atomik geçiş, önceki 2 sürüm saklanır. Bir adım başarısızsa kurulu durum korunur.
/// </summary>
public sealed class UpdateClient : IDisposable
{
    private readonly UpdateOptions _o;
    private readonly HttpClient _http;

    public UpdateClient(UpdateOptions o)
    {
        _o = o;
        _http = o.Handler != null ? new HttpClient(o.Handler, disposeHandler: false) : new HttpClient();
        _http.Timeout = TimeSpan.FromMinutes(5);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"LoreTR/{o.AppVersion}");
    }

    public string UpdatesDir => Path.Combine(_o.Root, "updates");
    public string PacksDir => Path.Combine(_o.Root, "packs");
    private string StatePath => Path.Combine(UpdatesDir, "state.json");

    public sealed class State
    {
        public long LastSeq { get; set; }
        public string? LastManifestSha256 { get; set; }
        public DateTimeOffset? LastCheck { get; set; }
    }

    public State LoadState() =>
        File.Exists(StatePath) ? JsonSerializer.Deserialize<State>(File.ReadAllText(StatePath), Json.Pretty) ?? new() : new();

    private void SaveState(State s)
    {
        Directory.CreateDirectory(UpdatesDir);
        string tmp = StatePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json.Pretty));
        File.Move(tmp, StatePath, true);
    }

    /// <summary>Yalnızca HTTPS; düz HTTP yalnızca bu bilgisayar (127.0.0.1/localhost) için, test amacıyla.</summary>
    public static void RequireSafeUrl(string url)
    {
        var u = new Uri(url);
        if (u.Scheme == Uri.UriSchemeHttps) return;
        if (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback) return;
        throw new InvalidOperationException($"Güvensiz adres reddedildi (yalnızca HTTPS): {url}");
    }

    private async Task<byte[]> GetLimitedAsync(string url, long max, CancellationToken ct)
    {
        RequireSafeUrl(url);
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (resp.StatusCode != HttpStatusCode.OK) throw new HttpRequestException($"{url}: HTTP {(int)resp.StatusCode}");
        RequireSafeUrl(resp.RequestMessage?.RequestUri?.ToString() ?? url); // yönlendirme sonrası da HTTPS
        if (resp.Content.Headers.ContentLength > max) throw new InvalidDataException($"{url}: izin verilen boyutu aşıyor");
        await using var s = await resp.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        byte[] buf = new byte[65536]; int r;
        while ((r = await s.ReadAsync(buf, ct)) > 0)
        {
            if (ms.Length + r > max) throw new InvalidDataException($"{url}: izin verilen boyutu aşıyor");
            ms.Write(buf, 0, r);
        }
        return ms.ToArray();
    }

    // ------------------------------------------------------------------------------------------- denetim
    public async Task<CheckResult> CheckAsync(IReadOnlyDictionary<string, string> installedPacks, IReadOnlyDictionary<string, string> installedTools,
        string? gameExeVersion, CancellationToken ct = default)
    {
        byte[] raw = await GetLimitedAsync(_o.ManifestUrl, UpdateOptions.MaxManifestBytes, ct);
        byte[] sigRaw = await GetLimitedAsync(_o.ManifestUrl + ".minisig", UpdateOptions.MaxSigBytes, ct);
        var (key, comment) = Minisign.Verify(raw, Encoding.UTF8.GetString(sigRaw), _o.TrustedKeys, _o.RevokedKeyIds); // ayrıştırmadan ÖNCE
        var m = JsonSerializer.Deserialize<UpdateManifest>(raw, Json.Pretty) ?? throw new InvalidDataException("Manifest okunamadı");
        if (m.SchemaVersion != 1) throw new InvalidDataException($"Desteklenmeyen manifest şeması: {m.SchemaVersion}");
        if (!comment.Contains($"seq:{m.Seq}")) throw new CryptographicException("İmzalı yorumdaki seq manifestle uyuşmuyor");
        if (m.RevokedKeys.Contains(key.KeyIdHex)) throw new CryptographicException("Manifest, kendi iptal listesindeki bir anahtarla imzalanmış");
        if (m.Expires <= _o.Now()) throw new InvalidDataException($"Manifestin süresi dolmuş ({m.Expires:yyyy-MM-dd}). Kurulu paketler çalışmaya devam eder.");
        var state = LoadState();
        string sha = Convert.ToHexString(SHA256.HashData(raw));
        if (m.Seq < state.LastSeq) throw new InvalidDataException($"Eski manifest reddedildi (seq {m.Seq} < son görülen {state.LastSeq}): geri sarma girişimi olabilir");
        if (m.Seq == state.LastSeq && state.LastManifestSha256 != null && state.LastManifestSha256 != sha)
            throw new InvalidDataException("Aynı seq ile farklı manifest reddedildi");
        state.LastSeq = m.Seq; state.LastManifestSha256 = sha; state.LastCheck = _o.Now();
        SaveState(state);
        Directory.CreateDirectory(UpdatesDir);
        File.WriteAllBytes(Path.Combine(UpdatesDir, "manifest.json"), raw);
        File.WriteAllBytes(Path.Combine(UpdatesDir, "manifest.json.minisig"), sigRaw);

        bool tooOld = SemVer.Compare(_o.AppVersion, m.MinAppVersion) < 0;
        var packs = m.Packs.Select(p =>
        {
            installedPacks.TryGetValue(p.Id, out string? inst);
            bool newer = inst == null || SemVer.Compare(p.Version, inst) > 0;
            string? problem = tooOld ? $"Bu paket LoreTR {m.MinAppVersion} ya da üstünü istiyor"
                : gameExeVersion != null && p.GameVersions.Count > 0 && !p.GameVersions.Contains(gameExeVersion) ? "Oyun sürümünüz için değil"
                : p.Requires.Select(r => (r, ok: installedPacks.TryGetValue(r.Key, out var v) && SemVer.Satisfies(v, r.Value)
                                                 || m.Packs.Any(x => x.Id == r.Key && SemVer.Satisfies(x.Version, r.Value))))
                            .Where(x => !x.ok).Select(x => $"{x.r.Key} {x.r.Value} gerekli").FirstOrDefault();
            return new PackUpdate(p, inst, newer, problem == null, problem);
        }).ToList();
        var tools = m.Tools.Select(t =>
        {
            installedTools.TryGetValue(t.Id, out string? inst);
            return new ToolUpdate(t, inst, inst == null || SemVer.Compare(t.Version, inst) > 0);
        }).ToList();
        if (m.App != null) m.App.IsNewerThanCurrent = SemVer.Compare(m.App.Version, _o.AppVersion) > 0;
        return new CheckResult(m, $"{key.Name} ({key.KeyIdHex})", packs, tools, m.App, tooOld);
    }

    /// <summary>Son doğrulanmış manifesti yerelden yeniden doğrulayarak okur (çevrimdışı me3 kurulumu için).</summary>
    public UpdateManifest? CachedManifest()
    {
        string mp = Path.Combine(UpdatesDir, "manifest.json"), sp = mp + ".minisig";
        if (!File.Exists(mp) || !File.Exists(sp)) return null;
        byte[] raw = File.ReadAllBytes(mp);
        Minisign.Verify(raw, File.ReadAllText(sp), _o.TrustedKeys, _o.RevokedKeyIds);
        return JsonSerializer.Deserialize<UpdateManifest>(raw, Json.Pretty);
    }

    // ------------------------------------------------------------------------------------------- indirme
    /// <summary>Boyut sınırlı indirme: geçici dosyaya; boyut ya da SHA-256 tutmazsa silinir ve istisna atılır.</summary>
    public async Task<string> DownloadVerifiedAsync(string url, long size, string sha256, string destFile, IProgress<double>? progress, CancellationToken ct)
    {
        RequireSafeUrl(url);
        Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
        string part = destFile + ".part";
        try
        {
            using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (resp.StatusCode != HttpStatusCode.OK) throw new HttpRequestException($"{url}: HTTP {(int)resp.StatusCode}");
            RequireSafeUrl(resp.RequestMessage?.RequestUri?.ToString() ?? url);
            if (resp.Content.Headers.ContentLength is long cl && cl != size) throw new InvalidDataException($"Beklenmeyen dosya boyutu ({cl} ≠ {size})");
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var s = await resp.Content.ReadAsStreamAsync(ct))
            await using (var f = File.Create(part))
            {
                byte[] buf = new byte[81920]; long n = 0; int r;
                while ((r = await s.ReadAsync(buf, ct)) > 0)
                {
                    n += r;
                    if (n > size) throw new InvalidDataException("İndirme manifestteki boyutu aştı; kesildi");
                    sha.AppendData(buf, 0, r);
                    await f.WriteAsync(buf.AsMemory(0, r), ct);
                    progress?.Report((double)n / size);
                }
                if (n != size) throw new InvalidDataException($"İndirme eksik kaldı ({n} / {size} bayt)");
            }
            string got = Convert.ToHexString(sha.GetHashAndReset());
            if (!got.Equals(sha256, StringComparison.OrdinalIgnoreCase)) throw new CryptographicException("SHA-256 uyuşmuyor: dosya değiştirilmiş ya da bozuk");
            File.Move(part, destFile, true);
            return destFile;
        }
        finally { if (File.Exists(part)) File.Delete(part); }
    }

    // ------------------------------------------------------------------------------------------- paket kurulumu
    /// <summary>Paketi indirir, doğrular ve packs\&lt;id&gt; klasörüne atomik olarak yerleştirir. Önceki 2 sürüm saklanır.</summary>
    public async Task<string> InstallPackAsync(PackUpdate u, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!u.Compatible) throw new InvalidOperationException($"{u.Release.Id} kurulamaz: {u.Problem}");
        var p = u.Release;
        if (!System.Text.RegularExpressions.Regex.IsMatch(p.Id, "^[a-z0-9-]{1,40}$")) throw new InvalidDataException("Geçersiz paket kimliği");
        string tmpDir = Path.Combine(UpdatesDir, "tmp");
        string zip = await DownloadVerifiedAsync(p.Url, p.Size, p.Sha256, Path.Combine(tmpDir, $"{p.Id}-{p.Version}.zip"), progress, ct);
        string staging = Path.Combine(PacksDir, ".staging", $"{p.Id}-{Guid.NewGuid():N}");
        try
        {
            SafeZip.Extract(zip, staging, SafeZip.PackExtensions, maxTotalBytes: 256L << 20);
            ValidatePack(staging, p);
            string target = Path.Combine(PacksDir, p.Id);
            string prevRoot = Path.Combine(PacksDir, ".previous");
            Directory.CreateDirectory(prevRoot);
            if (Directory.Exists(target))
            {
                string oldVer = ReadPackVersion(target) ?? "eski";
                string keep = Path.Combine(prevRoot, $"{p.Id}-{oldVer}-{DateTime.Now:yyyyMMddHHmmss}");
                Directory.Move(target, keep);
            }
            Directory.Move(staging, target);
            foreach (string old in Directory.GetDirectories(prevRoot, p.Id + "-*").OrderByDescending(Directory.GetCreationTimeUtc).Skip(2))
                Directory.Delete(old, true);
            return target;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            if (File.Exists(zip)) File.Delete(zip);
        }
    }

    /// <summary>Hazırlık klasöründeki paketi doğrular: kimlik/sürüm manifestle aynı, kayıt sayısı tutarlı, her satır geçerli JSON.</summary>
    public static void ValidatePack(string dir, PackRelease expected)
    {
        string pj = Path.Combine(dir, "pack.json"), ej = Path.Combine(dir, "entries.jsonl");
        if (!File.Exists(pj) || !File.Exists(ej)) throw new InvalidDataException("Pakette pack.json ya da entries.jsonl yok");
        using var doc = JsonDocument.Parse(File.ReadAllText(pj));
        string id = doc.RootElement.GetProperty("id").GetString() ?? "", ver = doc.RootElement.GetProperty("version").GetString() ?? "";
        if (id != expected.Id || ver != expected.Version) throw new InvalidDataException($"Paket kimliği/sürümü manifestle uyuşmuyor ({id} {ver})");
        int count = doc.RootElement.TryGetProperty("count", out var c) ? c.GetInt32() : -1;
        int n = 0;
        foreach (string line in File.ReadLines(ej))
        {
            if (line.Length == 0) continue;
            using var e = JsonDocument.Parse(line);
            if (!e.RootElement.TryGetProperty("k", out _) || !e.RootElement.TryGetProperty("t", out _)) throw new InvalidDataException("Geçersiz paket kaydı");
            n++;
        }
        if (count >= 0 && count != n) throw new InvalidDataException($"Kayıt sayısı tutarsız ({n} ≠ {count})");
    }

    private static string? ReadPackVersion(string dir)
    {
        try { using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "pack.json"))); return d.RootElement.GetProperty("version").GetString(); }
        catch { return null; }
    }

    // ------------------------------------------------------------------------------------------- araç (me3)
    /// <summary>
    /// Aracı resmî kaynaktan indirir (SHA-256 imzalı manifestte sabit), güvenli açar ve hedef klasörü atomik değiştirir.
    /// Hedefte VERSION dosyası tutulur.
    /// </summary>
    public async Task<string> InstallToolAsync(ToolRelease t, string destDir, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        string tmpDir = Path.Combine(UpdatesDir, "tmp");
        string zip = await DownloadVerifiedAsync(t.Url, t.Size, t.Sha256, Path.Combine(tmpDir, $"{t.Id}-{t.Version}.zip"), progress, ct);
        string staging = destDir + ".staging";
        try
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            SafeZip.Extract(zip, staging, SafeZip.ToolExtensions, maxTotalBytes: 256L << 20);
            if (!File.Exists(Path.Combine(staging, t.Exe.Replace('/', Path.DirectorySeparatorChar)))) throw new InvalidDataException($"Zip içinde {t.Exe} yok");
            File.WriteAllText(Path.Combine(staging, "VERSION"), t.Version);
            string old = destDir + ".old";
            if (Directory.Exists(old)) Directory.Delete(old, true);
            if (Directory.Exists(destDir)) Directory.Move(destDir, old);
            Directory.Move(staging, destDir);
            if (Directory.Exists(old)) Directory.Delete(old, true);
            return destDir;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            if (File.Exists(zip)) File.Delete(zip);
        }
    }

    public static string? InstalledToolVersion(string destDir) =>
        File.Exists(Path.Combine(destDir, "VERSION")) ? File.ReadAllText(Path.Combine(destDir, "VERSION")).Trim() : null;

    public void Dispose() => _http.Dispose();
}
