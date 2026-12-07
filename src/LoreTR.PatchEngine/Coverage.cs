using LoreTR.Core;
using LoreTR.GameData;
using LoreTR.GameDetection;
using LoreTR.Translation;

namespace LoreTR.PatchEngine;

/// <summary>
/// Kategori başına çeviri kapsamı: oyuncunun KENDİ oyun dosyalarındaki kayıtlarla paketteki çevirilerin
/// karşılaştırması (arayüzdeki yüzdeler buradan gelir; tahmin değil). Geliştirici yer tutucuları ("[ERROR]")
/// ve kullanılmayan _dlc02 kuklaları sayılmaz.
/// </summary>
public static class Coverage
{
    public sealed record Row(string Category, int Total, int Translated, int Outdated, int Reviewed, int Base, int Sote)
    {
        public double Percent => Total == 0 ? 0 : 100.0 * Translated / Total;
    }

    public static Dictionary<string, Row> Compute(GameInstall game, IReadOnlyList<TranslationPack> packs)
    {
        var lookup = new Dictionary<string, PackEntry>();
        foreach (var p in packs) foreach (var e in p.Entries.Values) lookup[e.K] = e;
        var acc = new Dictionary<string, int[]>(); // total, translated, outdated, reviewed, base, sote
        foreach (var (c, bytes) in MsgData.ReadOriginalContainers(game.GameDir))
            foreach (var r in MsgData.Records(c, bytes))
            {
                if (string.IsNullOrWhiteSpace(r.Text) || Categories.IsPlaceholderText(r.Text)) continue;
                var (stem, group) = Categories.Split(r.FmgFile);
                if (group == "dlc02") continue;
                string cat = Categories.CategoryOf(r.FmgFile);
                var a = acc.TryGetValue(cat, out var x) ? x : acc[cat] = new int[6];
                a[0]++;
                if (group == "dlc01") a[5]++; else a[4]++;
                if (!lookup.TryGetValue($"{c}/{Path.GetFileNameWithoutExtension(r.FmgFile)}/{r.Id}", out var t) || string.IsNullOrEmpty(t.T)) continue;
                if (t.H != TextHash.Of(r.Text)) { a[2]++; continue; }
                a[1]++;
                if (TranslationStatus.Shippable(t.S)) a[3]++;
            }
        return acc.ToDictionary(kv => kv.Key, kv => new Row(kv.Key, kv.Value[0], kv.Value[1], kv.Value[2], kv.Value[3], kv.Value[4], kv.Value[5]));
    }
}
