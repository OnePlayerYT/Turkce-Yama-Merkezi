using System.Windows.Media;
using LoreTR.Fonts;
using LoreTR.GameData;
using LoreTR.PatchEngine;

/// <summary>
/// Yazı tipi seçimi (0.7): Windows yazı tiplerini oyunun GFX fontuna dönüştürme. Oyunun özgün fontu yerelde
/// (prototype/work/original) yoksa ilgili testler atlanır.
/// </summary>
internal static class FontTests
{
    public static void Run(Action<bool, string> True)
    {
        Console.WriteLine("Yazı tipi: kontur yönü, eğri dönüşümü, ölçek, anahtar");

        // Kontur yönü: dış hat pozitif, delik negatif alan (y aşağı) — verilen yön ne olursa olsun
        Contour Square(double x0, double y0, double x1, double y1, bool cw) => cw
            ? new Contour { Start = new P(x0, y0), Segs = [new(false, default, new P(x1, y0)), new(false, default, new P(x1, y1)), new(false, default, new P(x0, y1)), new(false, default, new P(x0, y0))] }
            : new Contour { Start = new P(x0, y0), Segs = [new(false, default, new P(x0, y1)), new(false, default, new P(x1, y1)), new(false, default, new P(x1, y0)), new(false, default, new P(x0, y0))] };
        var cs = new List<Contour> { Square(0, 0, 100, 100, cw: false), Square(30, 30, 70, 70, cw: false), Square(40, 40, 60, 60, cw: true) };
        WindowsFont.Orient(cs);
        var areas = cs.Select(c => WindowsFont.Area(WindowsFont.Flatten(c))).ToList();
        True(areas[0] > 0 && areas[1] < 0 && areas[2] > 0, "kontur yönü: dış +, delik −, delik içindeki ada +");
        var rev = WindowsFont.Reverse(WindowsFont.Reverse(cs[0]));
        True(rev.Start == cs[0].Start && rev.Segs.SequenceEqual(cs[0].Segs), "ters çevirme iki kez uygulanınca aynı kontur");

        True(BuildOptions.FontKeyOf(null, 1.0) == "game@100" && BuildOptions.FontKeyOf("system:Georgia", 0.95) == "system:Georgia@95", "yazı tipi anahtarı");

        // Eğri dönüşümü: dönüştürülmüş konturların alanı WPF'nin kendi dış hat alanıyla uyuşur (kübik → ikinci derece)
        var georgia = FontCatalog.Installed("Georgia");
        if (georgia == null) { Console.WriteLine("  (Georgia yok: dönüşüm testleri atlandı)"); return; }
        True(FontCatalog.Problem(georgia) == null, "Georgia Türkçe harfleri tam, lisansı uygun");
        double worst = 0;
        foreach (char ch in "OğŞ&@Rs8")
        {
            ushort gi = georgia.CharacterToGlyphMap[ch];
            double wpf = georgia.GetGlyphOutline(gi, GfxFontFile.Em, GfxFontFile.Em).GetArea(0.5, ToleranceType.Absolute);
            var contours = WindowsFont.Outline(georgia, gi, GfxFontFile.Em);
            double ours = Math.Abs(contours.Sum(c => FineArea(c)));
            worst = Math.Max(worst, Math.Abs(ours - wpf) / wpf);
        }
        True(worst < 0.004, $"eğri dönüşümü: alan farkı en çok %{worst * 100:0.00} (sınır %0,4)");
        var sym = System.Windows.Media.Fonts.SystemFontFamilies.FirstOrDefault(f => f.Source is "Webdings" or "Wingdings" or "Segoe MDL2 Assets");
        if (sym != null && FontCatalog.Regular(sym) is { } sg) True(FontCatalog.Problem(sg) != null, $"simge yazı tipi ({sym.Source}) listelenmez");

        string fontPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "prototype", "work", "original", "font", "eu_std", "font.gfx");
        if (!File.Exists(fontPath)) { Console.WriteLine("  (oyun fontu yok: dönüştürme testleri atlandı)"); return; }
        Console.WriteLine("Yazı tipi: oyunun fontuna dönüştürme (yerel oyun dosyasıyla)");
        byte[] orig = File.ReadAllBytes(fontPath);
        var o = GfxFontFile.Load(orig);
        double origCap = -o['H']!.Box().MinY;

        var f = GfxFontFile.Load(orig);
        var log = WindowsFont.FromSystem("Georgia").ApplyTo(f, 1.0);
        var re = GfxFontFile.Load(f.Save());
        True(re.Name == o.Name && re.Ascent == o.Ascent && re.Descent == o.Descent && re.Leading == o.Leading && re.Flags == o.Flags,
             "dönüştürülen font: ad, satır ölçüleri ve bayraklar korunur");
        True(re.Glyphs.Count == o.Glyphs.Count + 6 && TurkishGlyphDeriver.TurkishSpecific.All(c => re[c] is { Contours.Count: > 0 }),
             "Türkçe 6 harf eklendi, başka glif kaybolmadı");
        True(Math.Abs(-re['H']!.Box().MinY - origCap) <= 2, "büyük harf yüksekliği oyunun fontuna eşit");
        True(re['ã'] != null && re['あ']!.Contours.Count == o['あ']!.Contours.Count, "yazı tipinde olmayan karakter (Japonca) özgün kalır");
        True(f.Glyphs.Zip(re.Glyphs).All(p => p.First.Contours.Count == p.Second.Contours.Count && p.First.Advance == p.Second.Advance),
             "kaydet → oku gidiş-dönüşü aynı");
        True(log.Count == 3 && log[0].Contains("Georgia"), "dönüştürme günlüğü");

        // Genişlik sınırı: geniş bir yazı tipi metni taşırmasın diye küçültülür
        if (FontCatalog.Installed("Verdana") != null)
        {
            var v = GfxFontFile.Load(orig);
            WindowsFont.FromSystem("Verdana").ApplyTo(v, 1.0);
            string lower = "abcdefghijklmnopqrstuvwxyz";
            double ow = lower.Average(c => (double)o[c]!.Advance), nw = lower.Average(c => (double)v[c]!.Advance);
            True(nw <= ow * WindowsFont.MaxWidthRatio * 1.002 && -v['H']!.Box().MinY < origCap, $"geniş yazı tipi (Verdana) küçültüldü: genişlik oranı {nw / ow:0.000}");
        }

        // Kullanıcı boyutu
        var s90 = GfxFontFile.Load(orig);
        WindowsFont.FromSystem("Georgia").ApplyTo(s90, 0.9);
        True(Math.Abs(-s90['H']!.Box().MinY - origCap * 0.9) <= 3, "boyut %90: büyük harf yüksekliği 0,9 katı");
        var g90 = GfxFontFile.Load(orig);
        TurkishGlyphDeriver.Derive(g90, null);
        g90.ScaleGlyphs(0.9);
        True(Math.Abs(-g90['H']!.Box().MinY - origCap * 0.9) <= 1 && g90['H']!.Advance == (short)Math.Round(o['H']!.Advance * 0.9, MidpointRounding.AwayFromZero)
             && g90.Ascent == o.Ascent, "oyunun fontu %90: şekil ve genişlik küçülür, satır ölçüsü aynı");

        // Önizleme: yalnızca istenen karakterler dönüştürülür
        var pv = GfxFontFile.Load(orig);
        WindowsFont.FromSystem("Georgia").ApplyTo(pv, 1.0, new HashSet<int> { 'A', 'ğ' });
        True(pv['ğ'] != null && pv['B']!.Advance == o['B']!.Advance && pv['A']!.Advance != o['A']!.Advance, "önizleme kipi yalnız istenen harfleri dönüştürür");
    }

    /// <summary>İkinci derece eğrileri ince örnekleyerek alan (test için).</summary>
    private static double FineArea(Contour c)
    {
        var pts = new List<P> { c.Start };
        P cur = c.Start;
        foreach (Seg s in c.Segs)
        {
            if (s.Curve)
                for (int k = 1; k < 32; k++)
                {
                    double t = k / 32.0, u = 1 - t;
                    pts.Add(new P(u * u * cur.X + 2 * u * t * s.Ctrl.X + t * t * s.To.X, u * u * cur.Y + 2 * u * t * s.Ctrl.Y + t * t * s.To.Y));
                }
            pts.Add(s.To);
            cur = s.To;
        }
        return WindowsFont.Area(pts);
    }
}
