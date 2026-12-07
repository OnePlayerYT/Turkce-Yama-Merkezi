namespace LoreTR.Updates;

/// <summary>
/// Uygulamaya gömülü güvenilen açık anahtarlar (SECURITY §6): bir etkin anahtar + bir çevrimdışı yedek anahtar.
/// Bu dosya `loretr-dev keys-init` ile üretilir; gizli anahtarlar depoda ASLA bulunmaz.
/// </summary>
public static partial class TrustedKeysStore
{
    public static IReadOnlyList<PublicKey> All => Keys;
    /// <summary>İptal edilmiş anahtar kimlikleri (anahtar ele geçirilirse uygulama güncellemesiyle eklenir).</summary>
    public static readonly IReadOnlyCollection<string> Revoked = [];
}
