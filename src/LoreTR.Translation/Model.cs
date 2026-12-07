namespace LoreTR.Translation;

/// <summary>
/// Özel kaynak önbelleğindeki bir kayıt (İngilizce metin içerir; geliştiricinin kendi oyunundan okunur,
/// depoya ya da pakete ASLA girmez — work/ klasörü .gitignore'dadır).
/// </summary>
public sealed class SourceEntry
{
    /// <summary>Anahtar: "menu_dlc02/TalkMsg/312001000" (kapsayıcı/FMG kök adı/kayıt ID).</summary>
    public string K { get; set; } = "";
    public string Container { get; set; } = "";
    /// <summary>FMG dosya adı, ör. "TalkMsg_dlc01.fmg".</summary>
    public string Fmg { get; set; } = "";
    public int FmgId { get; set; }
    public int Id { get; set; }
    /// <summary>base / dlc01 / dlc02</summary>
    public string Group { get; set; } = "";
    /// <summary>A = ana oyun, B = Shadow of the Erdtree</summary>
    public string Package { get; set; } = "";
    public string Category { get; set; } = "";
    /// <summary>Kaynak metin özeti (TextHash).</summary>
    public string H { get; set; } = "";
    public string Src { get; set; } = "";
}

/// <summary>Depoda tutulan çeviri kaydı. İngilizce metin içermez; yalnızca kaynak özeti (H) vardır.</summary>
public sealed class TranslationEntry
{
    public string K { get; set; } = "";
    /// <summary>Çevrildiği kaynak metnin özeti. Oyun güncellenip kaynak değişirse eşleşmez → kayıt eskimiş sayılır.</summary>
    public string H { get; set; } = "";
    /// <summary>Türkçe metin (terim belirteçleriyle).</summary>
    public string T { get; set; } = "";
    public int V { get; set; } = 1;
    /// <summary>taslak / incelendi / onaylandı / reddedildi</summary>
    public string Status { get; set; } = TranslationStatus.Draft;
    /// <summary>test_edilmedi / oyunda_doğrulandı / sorun_var</summary>
    public string Test { get; set; } = "test_edilmedi";
    /// <summary>Üreten: model kimliği ya da "insan:&lt;ad&gt;".</summary>
    public string By { get; set; } = "";
    public List<string>? Qa { get; set; }
    public string? Note { get; set; }
    public string Ts { get; set; } = "";
}

public static class TranslationStatus
{
    public const string Draft = "taslak", Reviewed = "incelendi", Approved = "onaylandı", Rejected = "reddedildi";
    public static bool Shippable(string s) => s is Reviewed or Approved;
}

/// <summary>Terim sözlüğü girdisi (translations/eldenring/glossary.json).</summary>
public sealed class GlossaryEntry
{
    /// <summary>Kalıcı kimlik, ör. "place.limgrave". Belirteçlerde kullanılır: {{T:place.limgrave|yon}}</summary>
    public string Id { get; set; } = "";
    public string En { get; set; } = "";
    /// <summary>Türkçe biçim. Boşsa henüz karar verilmedi.</summary>
    public string? Tr { get; set; }
    /// <summary>İngilizce biçimin Türkçe harflerle okunuşu (ek uyumu için), ör. "limgreyv".</summary>
    public string? EnOkunus { get; set; }
    /// <summary>Türkçe biçimin ek alırken kullanılacak kökü (düzensiz yumuşama için), ör. "kitab".</summary>
    public string? TrKok { get; set; }
    /// <summary>Türkçe biçim özel isim mi (kesme işareti alır mı).</summary>
    public bool TrOzelIsim { get; set; } = true;
    /// <summary>Türkçe biçim iyelik ekiyle mi bitiyor (zamir n'si: "… Kalesi'ne").</summary>
    public bool TrIyelik { get; set; }
    /// <summary>Profil seçimine göre TR/EN değişebilen terim mi (belirteç zorunlu).</summary>
    public bool Token { get; set; } = true;
    /// <summary>place / npc / item / weapon / armor / skill / spell / lore …</summary>
    public string Category { get; set; } = "";
    /// <summary>aday / onaylı / çevrilmez</summary>
    public string Status { get; set; } = "aday";
    /// <summary>
    /// Sözlük sınıfı (DECISIONS D-11):
    /// "isim" = özel isim, ÇEVRİLMEZ (İngilizce yazımı aynen korunur, yalnızca Türkçe ek alır: "Erdtree'nin");
    /// "terim" = sabit Türkçe karşılıkla (Tr) çevrilir, tutarlılık için; "cikar" = terim değil (genel sözcük ya da
    /// gürültü), istemlere girmez. Boş = sınıflandırılmamış (istemlere girmez).
    /// </summary>
    public string? Kind { get; set; }
    public List<string> Sources { get; set; } = [];
    /// <summary>Diğer metinlerde (diyalog, açıklama) kaç kez geçtiği.</summary>
    public int Occurrences { get; set; }
    public string? Note { get; set; }
}

/// <summary>Profil: kategori → "tr" / "orig".</summary>
public sealed class Profile
{
    public string Name { get; set; } = "";
    public Dictionary<string, string> Categories { get; set; } = [];
    /// <summary>Terim kategorisi (place, npc …) Türkçe mi yazılsın.</summary>
    public Dictionary<string, bool> TermsTurkish { get; set; } = [];

    public bool TermTurkish(GlossaryEntry g) => TermsTurkish.TryGetValue(g.Category, out bool v) ? v : true;
}
