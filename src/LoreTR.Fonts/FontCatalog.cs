using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using LoreTR.GameData;
using WpfFonts = System.Windows.Media.Fonts;

namespace LoreTR.Fonts;

/// <summary>Seçilebilecek yazı tipleri: Windows'ta kurulu olup Türkçe harfleri tam olanlar ve kullanıcının seçtiği dosyalar.</summary>
public static class FontCatalog
{
    /// <summary>Oyun metni için en az gereken karakterler. Biri eksikse yazı tipi listelenmez.</summary>
    public const string Required =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789" + "ÇĞİÖŞÜçğıöşü" + ".,:;!?'\"()-+/%";

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Windows'ta kurulu, Türkçe harfleri tam ve lisansı dönüştürmeye izin veren yazı tipi aileleri (alfabetik).</summary>
    public static List<string> SystemFamilies()
    {
        var names = new SortedSet<string>(StringComparer.Create(Tr, ignoreCase: true));
        foreach (FontFamily fam in WpfFonts.SystemFontFamilies)
        {
            string name = fam.Source;
            if (name.StartsWith('@') || name.StartsWith("Global ", StringComparison.Ordinal)) continue;
            try
            {
                if (Regular(fam) is { } gt && Problem(gt) == null) names.Add(name);
            }
            catch { /* bozuk ya da okunamayan yazı tipi listelenmez */ }
        }
        return [.. names];
    }

    /// <summary>Ailenin normal (düz, normal kalınlık) yüzü; yoksa en yakını.</summary>
    public static GlyphTypeface? Regular(FontFamily fam) =>
        new Typeface(fam, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var gt) ? gt : null;

    public static GlyphTypeface? Installed(string family) =>
        WpfFonts.SystemFontFamilies.FirstOrDefault(f => string.Equals(f.Source, family, StringComparison.OrdinalIgnoreCase)) is { } fam
            ? Regular(fam) : null;

    /// <summary>Dosyadan yazı tipi (.ttf, .otf; .ttc ise ilk yüz).</summary>
    public static GlyphTypeface FromFile(string path) =>
        new(new Uri(Path.GetFullPath(path), UriKind.Absolute));

    public static string FamilyName(GlyphTypeface gt) =>
        gt.Win32FamilyNames.TryGetValue(CultureInfo.GetCultureInfo("en-US"), out string? n) ? n
        : gt.FamilyNames.Values.FirstOrDefault() ?? "Yazı tipi";

    /// <summary>Bu yazı tipi oyunda kullanılamıyorsa nedeni; kullanılabiliyorsa null.</summary>
    public static string? Problem(GlyphTypeface gt)
    {
        if (gt.Symbol) return "Simge yazı tipi; harf içermiyor.";
        if (gt.EmbeddingRights is FontEmbeddingRight.RestrictedLicense)
            return "Bu yazı tipinin lisansı başka bir biçime dönüştürülmesine izin vermiyor.";
        var missing = Required.Where(c => !gt.CharacterToGlyphMap.ContainsKey(c)).Distinct().ToList();
        if (missing.Count > 0) return "Eksik harfler: " + string.Concat(missing.Take(12));
        return null;
    }
}
