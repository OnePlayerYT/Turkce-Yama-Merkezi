namespace LoreTR.Translation;

public enum Support { Full, Partial, Unsupported, Never }

public sealed record CategoryInfo(string Id, string Label, Support Support, string Note);

/// <summary>
/// FMG → LoreTR kategorisi eşlemesi. Kaynak: docs/GAME_FILE_STRUCTURE.md §6 (Aşama 2'de gerçek veriyle doğrulandı).
/// </summary>
public static class Categories
{
    public static readonly IReadOnlyList<CategoryInfo> All =
    [
        new("npc_dialogue", "NPC diyalogları", Support.Full, "TalkMsg"),
        new("dialogue_options", "Diyalog seçenekleri ve olaylar", Support.Full, "EventTextForTalk, GR_Dialogues"),
        new("menu_ui", "Menü ve arayüz", Support.Full, "GR_MenuText, GR_LineHelp, GR_KeyGuide, ActionButtonText"),
        new("system_messages", "Sistem ve ağ mesajları", Support.Full, "GR_System_Message_win64, NetworkMessage"),
        new("map_events", "Harita olay metinleri", Support.Full, "EventTextForMap"),
        new("loading_tips", "Yükleme ekranı ipuçları", Support.Full, "LoadingTitle, LoadingText"),
        new("tutorials", "Öğreticiler", Support.Full, "TutorialTitle, TutorialBody"),
        new("subtitles", "Video altyazıları", Support.Full, "MovieSubtitle (1 kayıt)"),
        new("item_names", "Eşya isimleri", Support.Full, "GoodsName, AccessoryName, GemName (büyüler GoodsName içinde)"),
        new("item_desc", "Eşya açıklamaları", Support.Full, "Goods*/Accessory*/Gem* açıklamaları"),
        new("weapon_names", "Silah isimleri", Support.Full, "WeaponName"),
        new("weapon_desc", "Silah açıklamaları", Support.Full, "WeaponInfo, WeaponCaption, WeaponEffect"),
        new("armor_names", "Zırh isimleri", Support.Full, "ProtectorName"),
        new("armor_desc", "Zırh açıklamaları", Support.Full, "ProtectorInfo, ProtectorCaption"),
        new("skill_names", "Yetenek isimleri", Support.Full, "ArtsName"),
        new("skill_desc", "Yetenek açıklamaları", Support.Full, "ArtsCaption"),
        new("place_names", "Bölge isimleri", Support.Full, "PlaceName"),
        new("npc_names", "Karakter ve NPC isimleri", Support.Full, "NpcName"),
        new("spell_names", "Büyü isimleri", Support.Partial, "GoodsName içinde; ID listesi gerekir"),
        new("player_messages", "Oyuncu mesajları", Support.Partial, "BloodMsg — şablon birleştirme riski"),
        new("quest_story", "Görev ve hikâye metinleri", Support.Unsupported, "Ayrı tablo yok"),
        new("tos", "Kullanım koşulları", Support.Never, "Hukuki metin, çevrilmez"),
        new("technical", "Teknik", Support.Never, "TextEmbedImageName_win64"),
    ];

    private static readonly Dictionary<string, string> FmgToCategory = new()
    {
        ["TalkMsg"] = "npc_dialogue",
        ["EventTextForTalk"] = "dialogue_options", ["GR_Dialogues"] = "dialogue_options",
        ["GR_MenuText"] = "menu_ui", ["GR_LineHelp"] = "menu_ui", ["GR_KeyGuide"] = "menu_ui", ["ActionButtonText"] = "menu_ui",
        ["GR_System_Message_win64"] = "system_messages", ["NetworkMessage"] = "system_messages",
        ["EventTextForMap"] = "map_events",
        ["LoadingTitle"] = "loading_tips", ["LoadingText"] = "loading_tips",
        ["TutorialTitle"] = "tutorials", ["TutorialBody"] = "tutorials",
        ["MovieSubtitle"] = "subtitles",
        ["BloodMsg"] = "player_messages",
        ["GoodsName"] = "item_names", ["AccessoryName"] = "item_names", ["GemName"] = "item_names", ["MagicName"] = "item_names",
        ["GoodsInfo"] = "item_desc", ["GoodsCaption"] = "item_desc", ["GoodsInfo2"] = "item_desc", ["GoodsDialog"] = "item_desc",
        ["AccessoryInfo"] = "item_desc", ["AccessoryCaption"] = "item_desc", ["GemInfo"] = "item_desc", ["GemCaption"] = "item_desc",
        ["GemEffect"] = "item_desc", ["MagicInfo"] = "item_desc", ["MagicCaption"] = "item_desc",
        ["WeaponName"] = "weapon_names",
        ["WeaponInfo"] = "weapon_desc", ["WeaponCaption"] = "weapon_desc", ["WeaponEffect"] = "weapon_desc",
        ["ProtectorName"] = "armor_names",
        ["ProtectorInfo"] = "armor_desc", ["ProtectorCaption"] = "armor_desc",
        ["ArtsName"] = "skill_names", ["ArtsCaption"] = "skill_desc",
        ["PlaceName"] = "place_names", ["NpcName"] = "npc_names",
        ["ToS_win64"] = "tos", ["TextEmbedImageName_win64"] = "technical",
    };

    /// <summary>"TalkMsg_dlc01.fmg" → ("TalkMsg", "dlc01").</summary>
    public static (string Stem, string Group) Split(string fmgFile)
    {
        string stem = fmgFile.EndsWith(".fmg", StringComparison.OrdinalIgnoreCase) ? fmgFile[..^4] : fmgFile;
        if (stem.EndsWith("_dlc01")) return (stem[..^6], "dlc01");
        if (stem.EndsWith("_dlc02")) return (stem[..^6], "dlc02");
        return (stem, "base");
    }

    public static string CategoryOf(string fmgFile) =>
        FmgToCategory.TryGetValue(Split(fmgFile).Stem, out string? c) ? c : "technical";

    /// <summary>A = ana oyun (taban + yer tutucu _dlc02), B = Shadow of the Erdtree (_dlc01).</summary>
    public static string PackageOf(string fmgFile) => Split(fmgFile).Group == "dlc01" ? "B" : "A";

    public static CategoryInfo Info(string id) => All.First(c => c.Id == id);

    /// <summary>
    /// DECISIONS D-11: kişi/NPC ve bölge isimleri hiç çevrilmez; bu tablolar orijinal (İngilizce) kalır ve çeviri
    /// hattına gönderilmez. Diğer metinlerin içinde geçen isimler de İngilizce yazılır (yalnızca Türkçe ek alır).
    /// </summary>
    public static readonly IReadOnlySet<string> KeepOriginal = new HashSet<string> { "npc_names", "place_names" };

    /// <summary>Geliştirici yer tutucusu ("[ERROR]", "---", "%null%" …): oyunda görünmez, çevrilmez, oranlara katılmaz.</summary>
    public static bool IsPlaceholderText(string s) =>
        string.IsNullOrWhiteSpace(s) || System.Text.RegularExpressions.Regex.IsMatch(s.Trim(), @"^(\[.*\]|\[ERROR\].*|-+|\?+|%null%|ERROR|(DLC )?dummy)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Bu kategori çeviri hattına girer mi?</summary>
    public static bool Translatable(string id) => Info(id).Support is Support.Full or Support.Partial && id != "player_messages";
}
