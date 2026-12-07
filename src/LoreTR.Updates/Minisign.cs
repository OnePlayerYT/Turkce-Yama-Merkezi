using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace LoreTR.Updates;

/// <summary>Ed25519 açık anahtarı + minisign anahtar kimliği (8 bayt).</summary>
public sealed record PublicKey(byte[] KeyId, byte[] Key, string Name)
{
    /// <summary>minisign'in gösterdiği biçim: küçük-endian uint64'ün onaltılık yazımı.</summary>
    public string KeyIdHex => Convert.ToHexString(KeyId.Reverse().ToArray());

    /// <summary>minisign açık anahtar satırı: base64("Ed" ‖ anahtar kimliği ‖ anahtar).</summary>
    public string ToBase64() => Convert.ToBase64String([.. "Ed"u8.ToArray(), .. KeyId, .. Key]);

    public static PublicKey FromBase64(string b64, string name = "")
    {
        byte[] raw = Convert.FromBase64String(b64.Trim());
        if (raw.Length != 42 || raw[0] != (byte)'E' || raw[1] != (byte)'d') throw new FormatException("Geçersiz minisign açık anahtarı");
        return new PublicKey(raw[2..10], raw[10..42], name);
    }

    public string ToFile() => $"untrusted comment: LoreTR {Name} public key {KeyIdHex}\n{ToBase64()}\n";
}

public sealed record SecretKey(byte[] KeyId, byte[] Seed, byte[] Public);

/// <summary>
/// minisign uyumlu imza (https://jedisct1.github.io/minisign/): Ed25519, BLAKE2b-512 ön özetli ("ED") imza ve
/// imzalı "güvenilir yorum". LoreTR geliştirici araçları bu biçimde imzalar; istemci yalnızca doğrular.
/// Resmî minisign aracıyla üretilen imzalar da bu sınıfla doğrulanabilir [DOĞRULANMADI: gerçek minisign çıktısıyla
/// karşılıklı test yapılmadı; biçim belgeye göre uygulandı].
/// </summary>
public static class Minisign
{
    public sealed record Signature(string Algorithm, byte[] KeyId, byte[] Sig, string TrustedComment, byte[] GlobalSig);

    public static SecretKey Generate()
    {
        var gen = new Ed25519KeyPairGenerator();
        gen.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var pair = gen.GenerateKeyPair();
        byte[] seed = ((Ed25519PrivateKeyParameters)pair.Private).GetEncoded();
        byte[] pub = ((Ed25519PublicKeyParameters)pair.Public).GetEncoded();
        return new SecretKey(RandomNumberGenerator.GetBytes(8), seed, pub);
    }

    public static PublicKey PublicOf(SecretKey k, string name) => new(k.KeyId, k.Public, name);

    private static byte[] Blake2b512(byte[] data)
    {
        var d = new Blake2bDigest(512);
        d.BlockUpdate(data, 0, data.Length);
        byte[] o = new byte[64];
        d.DoFinal(o, 0);
        return o;
    }

    private static byte[] Ed25519Sign(byte[] seed, byte[] msg)
    {
        var s = new Ed25519Signer();
        s.Init(true, new Ed25519PrivateKeyParameters(seed, 0));
        s.BlockUpdate(msg, 0, msg.Length);
        return s.GenerateSignature();
    }

    private static bool Ed25519Verify(byte[] pub, byte[] msg, byte[] sig)
    {
        var v = new Ed25519Signer();
        v.Init(false, new Ed25519PublicKeyParameters(pub, 0));
        v.BlockUpdate(msg, 0, msg.Length);
        return v.VerifySignature(sig);
    }

    /// <summary>Dosyayı imzalar ve .minisig metnini döndürür (ön özetli "ED" kipi).</summary>
    public static string Sign(SecretKey k, byte[] data, string trustedComment)
    {
        if (trustedComment.Contains('\n') || trustedComment.Contains('\r')) throw new ArgumentException("Güvenilir yorum tek satır olmalı");
        byte[] sig = Ed25519Sign(k.Seed, Blake2b512(data));
        byte[] global = Ed25519Sign(k.Seed, [.. sig, .. Encoding.UTF8.GetBytes(trustedComment)]);
        string line1 = Convert.ToBase64String([.. "ED"u8.ToArray(), .. k.KeyId, .. sig]);
        return $"untrusted comment: LoreTR imzası (minisign biçimi)\n{line1}\ntrusted comment: {trustedComment}\n{Convert.ToBase64String(global)}\n";
    }

    public static Signature Parse(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 4 || !lines[0].StartsWith("untrusted comment:") || !lines[2].StartsWith("trusted comment: "))
            throw new FormatException("Geçersiz imza dosyası");
        byte[] raw = Convert.FromBase64String(lines[1].Trim());
        if (raw.Length != 74) throw new FormatException("Geçersiz imza uzunluğu");
        string alg = Encoding.ASCII.GetString(raw, 0, 2);
        if (alg is not ("ED" or "Ed")) throw new FormatException("Bilinmeyen imza algoritması: " + alg);
        byte[] global = Convert.FromBase64String(lines[3].Trim());
        if (global.Length != 64) throw new FormatException("Geçersiz genel imza");
        return new Signature(alg, raw[2..10], raw[10..74], lines[2]["trusted comment: ".Length..], global);
    }

    /// <summary>
    /// Doğrular: anahtar kimliği güvenilen listede (ve iptal listesinde değil) olmalı; dosya imzası ve güvenilir yorum
    /// imzası geçerli olmalı. Başarılıysa imzalayan anahtar ve güvenilir yorum döner; değilse istisna.
    /// </summary>
    public static (PublicKey Key, string TrustedComment) Verify(byte[] data, string sigText, IReadOnlyList<PublicKey> trusted,
        IReadOnlyCollection<string>? revokedKeyIds = null)
    {
        var s = Parse(sigText);
        var key = trusted.FirstOrDefault(k => k.KeyId.AsSpan().SequenceEqual(s.KeyId))
                  ?? throw new CryptographicException("İmza tanınmayan bir anahtarla atılmış");
        if (revokedKeyIds?.Contains(key.KeyIdHex) == true) throw new CryptographicException("İmza iptal edilmiş bir anahtarla atılmış");
        byte[] msg = s.Algorithm == "ED" ? Blake2b512(data) : data;
        if (!Ed25519Verify(key.Key, msg, s.Sig)) throw new CryptographicException("İmza geçersiz: dosya değiştirilmiş ya da imza başka dosyanın");
        if (!Ed25519Verify(key.Key, [.. s.Sig, .. Encoding.UTF8.GetBytes(s.TrustedComment)], s.GlobalSig))
            throw new CryptographicException("Güvenilir yorum imzası geçersiz");
        return (key, s.TrustedComment);
    }
}
