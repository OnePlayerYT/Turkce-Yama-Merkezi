using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.Updates;

namespace LoreTR.DevTools;

/// <summary>
/// YALNIZCA GELİŞTİRİCİ: imza anahtarları ve yayın hazırlığı (SECURITY §5–§6).
/// Gizli anahtarlar depoda değil, %USERPROFILE%\.loretr-keys\ altında Windows DPAPI ile (yalnızca bu Windows
/// kullanıcısının açabileceği biçimde) şifreli tutulur. Çevrimdışı yedek için `keys-export` parolalı dışa aktarır.
/// </summary>
internal static class Signing
{
    public static string KeyDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".loretr-keys");

    private sealed record StoredKey(string Name, string KeyId, string Seed, string Public);

    // ---------------------------------------------------------------- DPAPI (crypt32)
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Size; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptProtectData(ref Blob input, string? desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr p);

    private static byte[] Dpapi(byte[] data, bool protect)
    {
        var h = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var inp = new Blob { Size = data.Length, Data = h.AddrOfPinnedObject() };
            bool ok = protect ? CryptProtectData(ref inp, "LoreTR signing key", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var o)
                              : CryptUnprotectData(ref inp, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out o);
            if (!ok) throw new CryptographicException("DPAPI işlemi başarısız: " + Marshal.GetLastWin32Error());
            byte[] r = new byte[o.Size];
            Marshal.Copy(o.Data, r, 0, o.Size);
            LocalFree(o.Data);
            return r;
        }
        finally { h.Free(); }
    }

    private static string KeyPath(string name) => Path.Combine(KeyDir, $"loretr-{name}.key");

    public static SecretKey LoadSecret(string name)
    {
        string p = KeyPath(name);
        if (!File.Exists(p)) throw new FileNotFoundException($"İmza anahtarı yok: {p} (önce keys-init)");
        var k = JsonSerializer.Deserialize<StoredKey>(Dpapi(File.ReadAllBytes(p), protect: false))!;
        return new SecretKey(Convert.FromHexString(k.KeyId), Convert.FromBase64String(k.Seed), Convert.FromBase64String(k.Public));
    }

    /// <summary>Etkin ve yedek anahtar çiftini üretir; mevcutsa ASLA üzerine yazmaz. Açık anahtarları uygulamaya gömer.</summary>
    public static void Init(string root)
    {
        Directory.CreateDirectory(KeyDir);
        var pubs = new List<PublicKey>();
        foreach (string name in new[] { "primary", "backup" })
        {
            if (File.Exists(KeyPath(name)))
            {
                var s = LoadSecret(name);
                pubs.Add(Minisign.PublicOf(s, name));
                Console.WriteLine($"{name}: zaten var, korunuyor ({pubs[^1].KeyIdHex})");
                continue;
            }
            var k = Minisign.Generate();
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(new StoredKey(name, Convert.ToHexString(k.KeyId), Convert.ToBase64String(k.Seed), Convert.ToBase64String(k.Public)));
            File.WriteAllBytes(KeyPath(name), Dpapi(json, protect: true));
            pubs.Add(Minisign.PublicOf(k, name));
            Console.WriteLine($"{name}: üretildi ({pubs[^1].KeyIdHex}) → {KeyPath(name)} (DPAPI ile şifreli)");
        }
        string keysDir = Path.Combine(root, "keys");
        Directory.CreateDirectory(keysDir);
        foreach (var p in pubs) File.WriteAllText(Path.Combine(keysDir, $"loretr-{p.Name}.pub"), p.ToFile());
        var sb = new StringBuilder("// Bu dosya `loretr-dev keys-init` ile üretilir. Elle değiştirmeyin.\nnamespace LoreTR.Updates;\n\npublic static partial class TrustedKeysStore\n{\n    private static readonly PublicKey[] Keys =\n    [\n");
        foreach (var p in pubs) sb.AppendLine($"        PublicKey.FromBase64(\"{p.ToBase64()}\", \"{p.Name}\"), // {p.KeyIdHex}");
        sb.AppendLine("    ];\n}");
        File.WriteAllText(Path.Combine(root, "src", "LoreTR.Updates", "TrustedKeys.Generated.cs"), sb.ToString());
        Console.WriteLine("Açık anahtarlar: keys/*.pub ve src/LoreTR.Updates/TrustedKeys.Generated.cs (uygulamayı yeniden derleyin).");
    }

    /// <summary>Çevrimdışı yedek: gizli anahtarı parolayla (PBKDF2-SHA256 600k + AES-GCM) dışa aktarır.</summary>
    public static void Export(string name, string outFile, string password)
    {
        if (password.Length < 12) throw new ArgumentException("Parola en az 12 karakter olmalı");
        var k = LoadSecret(name);
        byte[] salt = RandomNumberGenerator.GetBytes(16), nonce = RandomNumberGenerator.GetBytes(12);
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(password, salt, 600_000, HashAlgorithmName.SHA256, 32);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(new StoredKey(name, Convert.ToHexString(k.KeyId), Convert.ToBase64String(k.Seed), Convert.ToBase64String(k.Public)));
        byte[] cipher = new byte[plain.Length], tag = new byte[16];
        using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
        File.WriteAllText(outFile, JsonSerializer.Serialize(new { format = "loretr-key-v1", kdf = "pbkdf2-sha256-600000", salt = Convert.ToBase64String(salt),
            nonce = Convert.ToBase64String(nonce), tag = Convert.ToBase64String(tag), data = Convert.ToBase64String(cipher) }, Json.Pretty));
        Console.WriteLine($"{name} anahtarı parolalı olarak dışa aktarıldı: {outFile}. Bu dosyayı ve parolayı ayrı, çevrimdışı yerlerde saklayın.");
    }

    // ---------------------------------------------------------------- yayın
    /// <summary>me3 resmî sürümü (GitHub API'deki varlık özeti, 2026-11-09'da okundu).</summary>
    public static ToolRelease Me3 => new()
    {
        Id = "me3", Version = "0.13.0", Exe = "bin/me3.exe", License = "Apache-2.0 OR MIT",
        Url = "https://github.com/garyttierney/me3/releases/download/v0.13.0/me3-windows-amd64.zip",
        Size = 7402971, Sha256 = "A8B693C574106F20532AB1E8B58B2452F37370679B938A884FE75F87F9B68C2B",
    };

    /// <summary>
    /// Yayın klasörü hazırlar: paket zipleri (belirlenimci), manifest.json (seq artar, ~30 gün geçerli) ve
    /// manifest.json.minisig (etkin anahtarla). Klasör olduğu gibi GitHub Pages/Releases'e (ya da test için yerel
    /// sunucuya) konur.
    /// </summary>
    public static void Release(string root, string outDir, string baseUrl, int days, long? seq, string? appVersion, string notesFile, string? appInstaller = null)
    {
        if (!baseUrl.EndsWith('/')) baseUrl += "/";
        UpdateClient.RequireSafeUrl(baseUrl);
        Directory.CreateDirectory(outDir);
        string packsDir = Path.Combine(root, "translations", "eldenring", "packs");
        var notes = File.Exists(notesFile) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(notesFile)) ?? [] : [];
        var prev = File.Exists(Path.Combine(outDir, "manifest.json"))
            ? JsonSerializer.Deserialize<UpdateManifest>(File.ReadAllText(Path.Combine(outDir, "manifest.json")), Json.Pretty) : null;
        var m = new UpdateManifest
        {
            Seq = seq ?? (prev?.Seq ?? 0) + 1,
            IssuedAt = DateTimeOffset.UtcNow, Expires = DateTimeOffset.UtcNow.AddDays(days),
            MinAppVersion = "0.6.0",
            KnownGameVersions = [new() { ExeFileVersion = "2.7.2.0", ExeSha256 = "F9118FEA2CFD8FA3901E8060BFADB1552CB2471771DED8A5B662C4E298FFB328", Label = "App 1.17.2 / Regulation 1.17.3" }],
            Tools = [Me3],
        };
        string? baseVersion = null;
        string basePj = Path.Combine(packsDir, "er-base", "pack.json");
        if (File.Exists(basePj)) { using var bj = JsonDocument.Parse(File.ReadAllText(basePj)); baseVersion = bj.RootElement.GetProperty("version").GetString(); }
        foreach (string d in Directory.GetDirectories(packsDir).Where(d => File.Exists(Path.Combine(d, "pack.json"))).OrderBy(d => d))
        {
            using var pj = JsonDocument.Parse(File.ReadAllText(Path.Combine(d, "pack.json")));
            string id = pj.RootElement.GetProperty("id").GetString()!, ver = pj.RootElement.GetProperty("version").GetString()!;
            string zip = Path.Combine(outDir, $"loretr-{id}-{ver}.zip");
            SafeZip.CreateDeterministic(d, zip);
            byte[] bytes = File.ReadAllBytes(zip);
            m.Packs.Add(new PackRelease
            {
                Id = id, Version = ver, Title = id == "er-sote" ? "Shadow of the Erdtree" : "Elden Ring — Ana Oyun",
                Changelog = notes.GetValueOrDefault(id, ""), Url = baseUrl + Path.GetFileName(zip), Size = bytes.Length,
                Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),
                GameVersions = pj.RootElement.GetProperty("gameVersions").EnumerateArray().Select(x => x.GetString()!).ToList(),
                // SotE paketi, aynı yayındaki ana oyun paketinin TAM sürümünü (ön sürüm etiketi dahil) ister
                Requires = id == "er-sote" && baseVersion != null ? new() { ["er-base"] = ">=" + baseVersion } : [],
            });
            Console.WriteLine($"  {Path.GetFileName(zip)}: {bytes.Length:N0} B");
        }
        if (appVersion != null)
        {
            m.App = new AppRelease { Version = appVersion, Notes = notes.GetValueOrDefault("app", "") };
            if (appInstaller != null)
            {
                // Program güncellemesi: kurulum dosyası yayın klasörüne alınır; boyutu ve SHA-256'sı imzalı manifestte sabitlenir.
                string setupName = $"TurkceYamaMerkezi-Kurulum-{appVersion}.exe";
                File.Copy(appInstaller, Path.Combine(outDir, setupName), overwrite: true);
                byte[] sb = File.ReadAllBytes(Path.Combine(outDir, setupName));
                m.App.Url = baseUrl + setupName; m.App.Size = sb.Length;
                m.App.Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(sb));
                Console.WriteLine($"  {setupName}: {sb.Length:N0} B");
            }
        }
        // Manifestte olmayan eski paket/kurulum dosyaları yayın klasöründe kalmasın (yanlışlıkla yüklenmesin)
        var keep = m.Packs.Select(p => Path.GetFileName(p.Url)).Concat(m.App?.Url is { Length: > 0 } au ? new[] { Path.GetFileName(au) } : Array.Empty<string>()).ToHashSet();
        foreach (string f in Directory.GetFiles(outDir, "loretr-*.zip").Concat(Directory.GetFiles(outDir, "TurkceYamaMerkezi-Kurulum-*.exe")))
            if (!keep.Contains(Path.GetFileName(f))) File.Delete(f);
        byte[] raw = JsonSerializer.SerializeToUtf8Bytes(m, Json.Pretty);
        File.WriteAllBytes(Path.Combine(outDir, "manifest.json"), raw);
        var key = LoadSecret("primary");
        File.WriteAllText(Path.Combine(outDir, "manifest.json.minisig"),
            Minisign.Sign(key, raw, $"timestamp:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}\tfile:manifest.json\tseq:{m.Seq}"));
        Console.WriteLine($"manifest.json (seq {m.Seq}, {m.Expires:yyyy-MM-dd} tarihine kadar geçerli) imzalandı: {Minisign.PublicOf(key, "primary").KeyIdHex}");
    }
}
