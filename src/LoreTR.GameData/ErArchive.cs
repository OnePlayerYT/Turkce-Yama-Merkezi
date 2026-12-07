using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.OpenSsl;
using SoulsFormats;

namespace LoreTR.GameData;

/// <summary>
/// Elden Ring'in şifreli arşivlerinden (ör. Data0.bhd + Data0.bdt) SALT-OKUNUR dosya okuma.
/// BHD başlığı RSA açık anahtarıyla çözülür, dosyalar 64 bit yol özetiyle bulunur.
/// </summary>
public sealed class ErArchive : IDisposable
{
    private readonly FileStream _bdt;
    private readonly Dictionary<ulong, BHD5.FileHeader> _index = new();

    public string Name { get; }
    public int FileCount => _index.Count;

    /// <param name="gameDir">Oyunun "Game" klasörü.</param>
    /// <param name="name">Arşiv adı: "Data0", "DLC", "sd/sd" …</param>
    public ErArchive(string gameDir, string name)
    {
        Name = name;
        string basePath = Path.Combine(gameDir, name.Replace('/', Path.DirectorySeparatorChar));
        byte[] encrypted = File.ReadAllBytes(basePath + ".bhd");
        byte[] decrypted = DecryptRsa(encrypted, ArchiveKeys.EldenRing[name]);
        BHD5 bhd = BHD5.Read(decrypted, BHD5.Game.EldenRing);
        foreach (BHD5.FileHeader fh in bhd.Buckets.SelectMany(b => b))
            _index.TryAdd(fh.FileNameHash, fh);
        // Yalnızca okuma kipinde açılır; oyun dosyasına asla yazılmaz.
        _bdt = new FileStream(basePath + ".bdt", FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    /// <summary>Elden Ring yol özeti: küçük harf, '/' ayırıcı, başta '/', 64 bit, çarpan 0x85.</summary>
    public static ulong PathHash(string path)
    {
        string s = path.Trim().Replace('\\', '/').ToLowerInvariant();
        if (!s.StartsWith('/')) s = "/" + s;
        ulong h = 0;
        foreach (char c in s) h = unchecked(h * 0x85UL + c);
        return h;
    }

    public bool Contains(string path) => _index.ContainsKey(PathHash(path));

    public byte[]? TryRead(string path)
    {
        if (!_index.TryGetValue(PathHash(path), out BHD5.FileHeader? fh)) return null;
        byte[] bytes = fh.ReadFile(_bdt);
        if (fh.UnpaddedFileSize > 0 && fh.UnpaddedFileSize < bytes.Length)
            Array.Resize(ref bytes, (int)fh.UnpaddedFileSize);
        return bytes;
    }

    /// <summary>
    /// FromSoftware'in BHD şifrelemesi: 256 baytlık bloklar, açık anahtarla "ham" RSA; her çıktı bloğu
    /// 255 bayta soldan sıfırla tamamlanır (UXM / Smithbox ile aynı yöntem).
    /// </summary>
    private static byte[] DecryptRsa(byte[] input, string pem)
    {
        var key = (AsymmetricKeyParameter)new PemReader(new StringReader(pem)).ReadObject();
        var engine = new RsaEngine();
        engine.Init(false, key);
        int inSize = engine.GetInputBlockSize();
        int outSize = engine.GetOutputBlockSize();
        if (input.Length % inSize != 0)
            throw new InvalidDataException($"BHD boyutu {inSize} baytın katı değil: {input.Length}");

        int blocks = input.Length / inSize;
        byte[] output = new byte[blocks * outSize];
        Parallel.For(0, blocks, () => { var e = new RsaEngine(); e.Init(false, key); return e; },
            (i, _, e) =>
            {
                byte[] block = e.ProcessBlock(input, i * inSize, inSize);
                Buffer.BlockCopy(block, 0, output, i * outSize + (outSize - block.Length), block.Length);
                return e;
            },
            _ => { });
        return output;
    }

    public void Dispose() => _bdt.Dispose();
}
