using System.Windows;
using System.Windows.Media;
using LoreTR.GameData;

namespace LoreTR.Fonts;

/// <summary>
/// Oyuna gidecek GFX fontundan örnek metin çizer: önizlemede görülen, oyuna yazılan glif şekillerinin kendisidir.
/// Tek-çift dolgu kullanılır (oyun motoru gibi); üst üste binen parçalar burada da delik olarak görünür.
/// Fontta olmayan karakter, oyundaki gibi içi boş kutu olarak çizilir.
/// </summary>
public static class GfxPreview
{
    public static Geometry Render(GfxFontFile f, IReadOnlyList<string> lines, double pxPerEm, double lineHeightEm = 1.32)
    {
        double s = pxPerEm / GfxFontFile.Em;
        var kern = new Dictionary<(int, int), short>();
        foreach (var (a, b, adj) in f.Kerning) kern[(a, b)] = adj;
        var glyphs = new Dictionary<int, Glyph>();
        foreach (var g in f.Glyphs) glyphs.TryAdd(g.Code, g);

        var geo = new StreamGeometry { FillRule = FillRule.EvenOdd };
        using (var ctx = geo.Open())
        {
            double baseline = pxPerEm * 0.95;
            foreach (string line in lines)
            {
                double x = 0;
                int prev = -1;
                foreach (char ch in line)
                {
                    if (prev >= 0 && kern.TryGetValue((prev, ch), out short k)) x += k * s;
                    prev = ch;
                    if (!glyphs.TryGetValue(ch, out var g))
                    {
                        double w = pxPerEm * 0.5, h = pxPerEm * 0.68, t = Math.Max(1, pxPerEm * 0.06);
                        Box(ctx, x + pxPerEm * 0.05, baseline - h, w, h);
                        Box(ctx, x + pxPerEm * 0.05 + t, baseline - h + t, w - 2 * t, h - 2 * t);
                        x += pxPerEm * 0.62;
                        continue;
                    }
                    foreach (Contour c in g.Contours)
                    {
                        ctx.BeginFigure(Pt(c.Start, x, baseline, s), true, true);
                        foreach (Seg seg in c.Segs)
                        {
                            if (seg.Curve) ctx.QuadraticBezierTo(Pt(seg.Ctrl, x, baseline, s), Pt(seg.To, x, baseline, s), true, false);
                            else ctx.LineTo(Pt(seg.To, x, baseline, s), true, false);
                        }
                    }
                    x += g.Advance * s;
                }
                baseline += pxPerEm * lineHeightEm;
            }
        }
        geo.Freeze();
        return geo;
    }

    private static Point Pt(P p, double ox, double oy, double s) => new(ox + p.X * s, oy + p.Y * s);

    private static void Box(StreamGeometryContext ctx, double x, double y, double w, double h)
    {
        ctx.BeginFigure(new Point(x, y), true, true);
        ctx.LineTo(new Point(x + w, y), true, false);
        ctx.LineTo(new Point(x + w, y + h), true, false);
        ctx.LineTo(new Point(x, y + h), true, false);
    }
}
