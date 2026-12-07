namespace LoreTR.GameData;

/// <summary>
/// Oyunun fontunun yerine konacak bir yazı tipi (kullanıcının bilgisayarındaki TTF/OTF/TTC). Dönüştürme oyuncunun
/// bilgisayarında yapılır; hiçbir font dosyası dağıtılmaz. Uygulaması LoreTR.Fonts'ta (Windows yazı tipi motoru).
/// </summary>
public interface IGameFont
{
    /// <summary>Kurulu derlemenin bu seçimle yapılıp yapılmadığını anlamak için kararlı anahtar (ör. "system:Georgia").</summary>
    string Key { get; }

    /// <summary>Kullanıcıya gösterilen ad.</summary>
    string Title { get; }

    /// <summary>
    /// Hedef fonttaki (ör. eu_std) her karakterin şeklini ve genişliğini bu yazı tipinden alır; Türkçe harfleri ekler.
    /// Yazı tipinde bulunmayan karakterler (ör. Japonca) özgün haliyle kalır. Satır ölçüleri ve fontun adı değişmez.
    /// <paramref name="userScale"/> kullanıcının boyut ayarıdır (1 = oyundaki büyüklük).
    /// <paramref name="onlyCodes"/> verilirse yalnızca bu karakterler dönüştürülür (önizleme için hızlı yol).
    /// </summary>
    List<string> ApplyTo(GfxFontFile target, double userScale, ISet<int>? onlyCodes = null);
}
