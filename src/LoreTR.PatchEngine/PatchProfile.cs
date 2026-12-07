using System.Text.Json;
using LoreTR.Core;
using LoreTR.Translation;

namespace LoreTR.PatchEngine;

/// <summary>
/// Kurulum profili (ARCHITECTURE_PROPOSAL §3.3): hangi kategori Türkçe, hangi paket açık.
/// D-11 (2026-12-06 güncellemesi): Türkçe modda çevrilebilen adlar (yer, unvan, lakap) Türkçedir; Türkçe karşılığı olmayan kişi adları (Radagon, Renala) olduğu gibi kalır.
/// "Orijinal" seçilince eşya/silah/zırh/yetenek, bölge ve NPC ad tabloları İngilizce kalır.
/// </summary>
public sealed class PatchProfile
{
    public int Schema { get; set; } = 1;
    public string Name { get; set; } = "";
    public bool Builtin { get; set; }
    /// <summary>kategori → "tr" | "orig". Listede olmayan çevrilebilir kategori "tr" sayılır.</summary>
    public Dictionary<string, string> Categories { get; set; } = [];
    /// <summary>paket → "on" | "off" | "auto" (auto = SotE algılanırsa).</summary>
    public Dictionary<string, string> Packages { get; set; } = new() { ["er-base"] = "on", ["er-sote"] = "auto" };

    public bool IsTurkish(string category) =>
        LoreTR.Translation.Categories.Translatable(category) && Categories.GetValueOrDefault(category, "tr") == "tr";

    public bool PackageOn(string id, bool hasSote) => Packages.GetValueOrDefault(id, "auto") switch
    {
        "on" => id != "er-sote" || hasSote, // DLC yoksa SotE paketi açık yazsa bile uygulanmaz (metinler zaten yok/kullanılmaz)
        "off" => false,
        _ => id != "er-sote" || hasSote,
    };

    public static readonly string[] NameCategories = ["item_names", "weapon_names", "armor_names", "skill_names", "place_names", "npc_names"];

    /// <summary>Tam Türkçe: desteklenen her şey Türkçe (çevrilebilen adlar dahil).</summary>
    public static PatchProfile TamTurkce() => new() { Name = "Tam Türkçe", Builtin = true };

    /// <summary>Souls Klasik: eşya, silah, zırh, yetenek, bölge ve NPC ADLARI orijinal; diyalog, açıklama ve menüler Türkçe.</summary>
    public static PatchProfile SoulsKlasik() => new()
    {
        Name = "Souls Klasik", Builtin = true,
        Categories = NameCategories.ToDictionary(c => c, _ => "orig"),
    };

    public static PatchProfile FromName(string key) => key.ToLowerInvariant() switch
    {
        "tam" or "tam-turkce" or "tam türkçe" => TamTurkce(),
        "klasik" or "souls-klasik" or "souls klasik" => SoulsKlasik(),
        _ => throw new ArgumentException($"Bilinmeyen hazır profil: {key} (tam | klasik)"),
    };

    public static PatchProfile Load(string path) =>
        JsonSerializer.Deserialize<PatchProfile>(File.ReadAllText(path), Json.Pretty) ?? throw new InvalidDataException("Profil okunamadı");

    /// <summary>Dışa aktar (.loretr-profile.json). Hazır profil dışa aktarılınca "Kişisel" olur.</summary>
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json.Pretty));
    }

    public PatchProfile Clone(string? name = null) =>
        new() { Schema = Schema, Name = name ?? Name, Builtin = false, Categories = new(Categories), Packages = new(Packages) };
}
