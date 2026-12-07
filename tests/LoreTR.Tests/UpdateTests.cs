using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LoreTR.Core;
using LoreTR.Updates;

/// <summary>
/// Güncelleme kanalı testleri (Aşama 6, SECURITY §5.3): imza, süre, seq, boyut, SHA-256, zip slip, çalıştırılabilir
/// dosya, yarım indirme. Süreç içi küçük bir HTTP sunucusu (127.0.0.1) ve geçici test anahtarı kullanılır;
/// gerçek LoreTR anahtarları ve internet kullanılmaz.
/// </summary>
internal static class UpdateTests
{
    /// <summary>En basit statik HTTP sunucusu: yol → bayt; "kes" kipi yanıtı yarıda keser.</summary>
    private sealed class MiniServer : IDisposable
    {
        private readonly TcpListener _l = new(IPAddress.Loopback, 0);
        public readonly Dictionary<string, byte[]> Files = [];
        public readonly HashSet<string> Truncate = [];
        public string Base => $"http://127.0.0.1:{((IPEndPoint)_l.LocalEndpoint).Port}/";
        private readonly CancellationTokenSource _cts = new();
        public MiniServer() { _l.Start(); _ = Loop(); }
        private async Task Loop()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient c;
                try { c = await _l.AcceptTcpClientAsync(_cts.Token); } catch { return; }
                _ = Task.Run(async () =>
                {
                    using (c)
                    {
                        var s = c.GetStream();
                        var r = new StreamReader(s, Encoding.ASCII, false, 1024, leaveOpen: true);
                        string? first = await r.ReadLineAsync();
                        while (!string.IsNullOrEmpty(await r.ReadLineAsync())) { }
                        string path = first?.Split(' ')[1].TrimStart('/') ?? "";
                        if (!Files.TryGetValue(path, out var body))
                        {
                            await s.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
                            return;
                        }
                        await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
                        await s.WriteAsync(Truncate.Contains(path) ? body.AsMemory(0, body.Length / 2) : body);
                    }
                });
            }
        }
        public void Dispose() { _cts.Cancel(); _l.Stop(); }
    }

    private static byte[] PackZip(string id, string version, int count, Action<ZipArchive>? extra = null)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string name, string text) { using var w = new StreamWriter(z.CreateEntry(name).Open()); w.Write(text); }
            Add("pack.json", JsonSerializer.Serialize(new { id, version, game = "eldenring", gameVersions = new[] { "2.7.2.0" }, count }));
            Add("entries.jsonl", string.Concat(Enumerable.Range(0, count).Select(i => $"{{\"k\":\"menu_dlc02/X/{i}\",\"h\":\"0\",\"t\":\"Deneme {i}\"}}\n")));
            extra?.Invoke(z);
        }
        return ms.ToArray();
    }

    private static (byte[] Raw, string Sig) Manifest(SecretKey k, long seq, DateTimeOffset expires, string baseUrl, params (string Id, string Ver, byte[] Zip, long? FakeSize, string? FakeSha)[] packs)
    {
        var m = new UpdateManifest
        {
            Seq = seq, IssuedAt = DateTimeOffset.UtcNow, Expires = expires, MinAppVersion = "0.6.0",
            Packs = packs.Select(p => new PackRelease
            {
                Id = p.Id, Version = p.Ver, Title = p.Id, Url = $"{baseUrl}{p.Id}-{p.Ver}.zip", Size = p.FakeSize ?? p.Zip.Length,
                Sha256 = p.FakeSha ?? Convert.ToHexString(SHA256.HashData(p.Zip)), GameVersions = ["2.7.2.0"],
            }).ToList(),
        };
        byte[] raw = JsonSerializer.SerializeToUtf8Bytes(m, Json.Pretty);
        return (raw, Minisign.Sign(k, raw, $"timestamp:0\tfile:manifest.json\tseq:{seq}"));
    }

    public static void Run(Action<bool, string> True)
    {
        Console.WriteLine("Güncelleme kanalı: imza, saldırı senaryoları, yerel sunucuyla uçtan uca");

        // --- minisign
        var key = Minisign.Generate();
        var pub = Minisign.PublicOf(key, "test");
        var other = Minisign.PublicOf(Minisign.Generate(), "yabancı");
        byte[] data = "LoreTR manifest"u8.ToArray();
        string sig = Minisign.Sign(key, data, "timestamp:1\tfile:x\tseq:1");
        True(Minisign.Verify(data, sig, [pub]).TrustedComment.Contains("seq:1"), "minisign imza doğrulanır");
        True(Throws(() => Minisign.Verify("LoreTR manifesT"u8.ToArray(), sig, [pub])), "değiştirilmiş dosya reddedilir");
        True(Throws(() => Minisign.Verify(data, sig, [other])), "tanınmayan anahtar reddedilir");
        True(Throws(() => Minisign.Verify(data, sig.Replace("seq:1", "seq:9"), [pub])), "güvenilir yorum değişirse reddedilir");
        True(Throws(() => Minisign.Verify(data, sig, [pub], [pub.KeyIdHex])), "iptal edilmiş anahtar reddedilir");
        True(PublicKey.FromBase64(pub.ToBase64()).KeyIdHex == pub.KeyIdHex && pub.ToBase64().StartsWith("RW"), "açık anahtar minisign biçiminde (RW…)");
        True(SemVer.Compare("1.4.0", "1.4.0-taslak") > 0 && SemVer.Compare("0.1.10", "0.1.9") > 0 && SemVer.Satisfies("1.4.2", ">=1.4.0"), "sürüm karşılaştırma");
        True(Throws(() => UpdateClient.RequireSafeUrl("http://example.com/m.json")) && !Throws(() => UpdateClient.RequireSafeUrl("https://example.com/m.json")),
             "HTTPS dışı (yerel olmayan) adres reddedilir");

        // --- uçtan uca, yerel sunucu
        string root = Path.Combine(Path.GetTempPath(), "loretr-upd-" + Guid.NewGuid().ToString("N")[..8]);
        using var srv = new MiniServer();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        UpdateClient Client() => new(new UpdateOptions
        {
            ManifestUrl = srv.Base + "manifest.json", Root = root, TrustedKeys = [pub], RevokedKeyIds = [], AppVersion = "0.6.0", Now = () => now,
        });
        void Publish((byte[] Raw, string Sig) m) { srv.Files["manifest.json"] = m.Raw; srv.Files["manifest.json.minisig"] = Encoding.UTF8.GetBytes(m.Sig); }
        var noTools = new Dictionary<string, string>();
        try
        {
            byte[] z1 = PackZip("er-base", "1.0.0", 3);
            srv.Files["er-base-1.0.0.zip"] = z1;
            var m1 = Manifest(key, 1, now.AddDays(30), srv.Base, ("er-base", "1.0.0", z1, null, null));
            Publish(m1);
            using (var c = Client())
            {
                var r = c.CheckAsync(new Dictionary<string, string>(), noTools, "2.7.2.0").GetAwaiter().GetResult();
                True(r.Packs.Single().Newer && r.Packs.Single().Compatible, "denetim: yeni paket bulundu");
                c.InstallPackAsync(r.Packs.Single()).GetAwaiter().GetResult();
                True(File.ReadAllText(Path.Combine(root, "packs", "er-base", "pack.json")).Contains("1.0.0"), "paket indirildi, doğrulandı ve kuruldu");
            }

            // Yeni sürüm: önceki sürüm saklanır
            byte[] z2 = PackZip("er-base", "1.0.1", 4);
            srv.Files["er-base-1.0.1.zip"] = z2;
            Publish(Manifest(key, 2, now.AddDays(30), srv.Base, ("er-base", "1.0.1", z2, null, null)));
            using (var c = Client())
            {
                var r = c.CheckAsync(new Dictionary<string, string> { ["er-base"] = "1.0.0" }, noTools, "2.7.2.0").GetAwaiter().GetResult();
                c.InstallPackAsync(r.Packs.Single()).GetAwaiter().GetResult();
                True(File.ReadAllText(Path.Combine(root, "packs", "er-base", "pack.json")).Contains("1.0.1")
                     && Directory.GetDirectories(Path.Combine(root, "packs", ".previous"), "er-base-1.0.0-*").Length == 1, "güncelleme kuruldu, önceki sürüm saklandı");
            }

            string Installed() => File.ReadAllText(Path.Combine(root, "packs", "er-base", "pack.json"));
            bool CheckFails() { using var c = Client(); return Throws(() => c.CheckAsync(new Dictionary<string, string>(), noTools, "2.7.2.0").GetAwaiter().GetResult()); }

            Publish(m1);
            True(CheckFails(), "geri sarma: eski seq'li (ama geçerli imzalı) manifest reddedilir");

            Publish(Manifest(key, 3, now.AddDays(-1), srv.Base, ("er-base", "1.0.1", z2, null, null)));
            True(CheckFails(), "dondurma: süresi dolmuş manifest reddedilir");

            var good = Manifest(key, 4, now.AddDays(30), srv.Base, ("er-base", "1.0.1", z2, null, null));
            srv.Files["manifest.json"] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(good.Raw).Replace("1.0.1", "9.9.9"));
            srv.Files["manifest.json.minisig"] = Encoding.UTF8.GetBytes(good.Sig);
            True(CheckFails(), "değiştirilmiş manifest (imza tutmuyor) reddedilir");

            var foreign = Minisign.Generate();
            Publish(Manifest(foreign, 5, now.AddDays(30), srv.Base, ("er-base", "1.0.1", z2, null, null)));
            True(CheckFails(), "başka anahtarla imzalanmış manifest reddedilir");

            // İndirme saldırıları: manifest geçerli, dosya kötü
            bool InstallFails(byte[] zip, long? fakeSize, string? fakeSha, string ver, bool truncate = false)
            {
                string name = $"er-base-{ver}.zip";
                srv.Files[name] = zip;
                if (truncate) srv.Truncate.Add(name);
                Publish(Manifest(key, ++seqCounter, now.AddDays(30), srv.Base, ("er-base", ver, zip, fakeSize, fakeSha)));
                using var c = Client();
                var r = c.CheckAsync(new Dictionary<string, string> { ["er-base"] = "1.0.1" }, noTools, "2.7.2.0").GetAwaiter().GetResult();
                return Throws(() => c.InstallPackAsync(r.Packs.Single()).GetAwaiter().GetResult());
            }
            byte[] z3 = PackZip("er-base", "1.0.2", 5);
            True(InstallFails(z3, null, new string('A', 64), "1.0.2") && Installed().Contains("1.0.1"), "SHA-256 uyuşmazlığı reddedilir, kurulu sürüm korunur");
            True(InstallFails(z3, z3.Length - 10, Convert.ToHexString(SHA256.HashData(z3)), "1.0.2"), "manifestten büyük dosya (sonsuz veri) kesilir");
            byte[] slip = PackZip("er-base", "1.0.3", 1, z => { using var w = new StreamWriter(z.CreateEntry("../kacis.txt").Open()); w.Write("x"); });
            True(InstallFails(slip, null, null, "1.0.3") && !File.Exists(Path.Combine(root, "packs", "kacis.txt")), "zip slip (../) reddedilir");
            byte[] exe = PackZip("er-base", "1.0.4", 1, z => { using var w = z.CreateEntry("kotu.exe").Open(); w.Write([0x4D, 0x5A]); });
            True(InstallFails(exe, null, null, "1.0.4"), "pakette çalıştırılabilir dosya reddedilir");
            byte[] z5 = PackZip("er-base", "1.0.5", 2);
            True(InstallFails(z5, null, null, "1.0.5", truncate: true) && !Directory.EnumerateFiles(Path.Combine(root, "updates", "tmp")).Any(),
                 "yarıda kesilen indirme reddedilir, yarım dosya kalmaz");
            byte[] wrongId = PackZip("er-sote", "1.0.6", 1);
            True(InstallFails(wrongId, null, null, "1.0.6"), "manifestle uyuşmayan paket kimliği reddedilir");
            True(Installed().Contains("1.0.1") && !Directory.Exists(Path.Combine(root, "packs", ".staging")) || Directory.GetDirectories(Path.Combine(root, "packs", ".staging")).Length == 0,
                 "bütün saldırılardan sonra kurulu paket sağlam, hazırlık klasörü temiz");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    private static long seqCounter = 10;

    private static bool Throws(Action a)
    {
        try { a(); return false; }
        catch { return true; }
    }
}
