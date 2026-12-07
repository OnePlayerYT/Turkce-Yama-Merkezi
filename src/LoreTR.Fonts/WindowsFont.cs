using System.IO;
using System.Security.Cryptography;
using System.Windows.Media;
using LoreTR.GameData;
using WP = System.Windows.Point;

namespace LoreTR.Fonts;

/// <summary>
/// Windows yazı tipi motoruyla (WPF GlyphTypeface) okunan bir TTF/OTF/TTC yazı tipini oyunun GFX fontuna dönüştürür.
///
/// Yöntem:
///   1. Her karakterin dış hattı, oyunun em karesinde (20480 birim) ve hedef ölçekte alınır. Üst üste binen parçalar
///      (ör. Ş'nin çengeli) birleştirilir; oyun motoru tek-çift dolgu kullandığı için binişme delik olarak görünürdü.
///   2. Kübik eğriler (OTF/CFF ve WPF'nin TrueType çıktısı) ikinci derece eğrilere bölünür (SWF yalnızca bunu destekler).
///   3. Kontur yönleri oyunun kendi fontundaki gibi düzenlenir (dış hat bir yöne, delikler ters yöne).
///   4. Boyut: büyük harf yüksekliği oyunun fontuna eşitlenir; yazı tipi çok genişse metin taşmasın diye biraz
///      küçültülür. Satır ölçüleri (ascent/descent/leading) ve fontun adı değişmez; oyunun satır düzeni aynı kalır.
///   5. Harf aralığı (kerning) yazı tipinin 'kern' tablosundan alınır; yoksa eklenmez (oyunun ana fontunda da yok).
/// </summary>
public sealed class WindowsFont : IGameFont
{
    private readonly Func<GlyphTypeface> _open;

    public string Key { get; }
    public string Title { get; }

    /// <summary>Genişlik sınırı: yeni yazı tipinin ortalama küçük harf genişliği oyunun fontunu en çok bu oranda aşabilir.</summary>
    public const double MaxWidthRatio = 1.08;

    /// <summary>Eğri yaklaşıklığı (font birimi; em = 20480). 4 birim ≈ em'in %0,02'si.</summary>
    private const double Tol = 4.0;

    private WindowsFont(string key, string title, Func<GlyphTypeface> open) { Key = key; Title = title; _open = open; }

    public static WindowsFont FromSystem(string family)
    {
        var gt = FontCatalog.Installed(family) ?? throw new InvalidOperationException($"'{family}' yazı tipi bu bilgisayarda bulunamadı.");
        if (FontCatalog.Problem(gt) is { } p) throw new InvalidOperationException($"{family}: {p}");
        return new WindowsFont("system:" + family, family,
            () => FontCatalog.Installed(family) ?? throw new InvalidOperationException($"'{family}' yazı tipi bulunamadı."));
    }

    public static WindowsFont FromFile(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Yazı tipi dosyası bulunamadı: " + path);
        var gt = FontCatalog.FromFile(path);
        if (FontCatalog.Problem(gt) is { } p) throw new InvalidOperationException($"{Path.GetFileName(path)}: {p}");
        string sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))[..12];
        return new WindowsFont($"file:{Path.GetFileName(path)}:{sha}", FontCatalog.FamilyName(gt), () => FontCatalog.FromFile(path));
    }

    public List<string> ApplyTo(GfxFontFile target, double userScale, ISet<int>? onlyCodes = null)
    {
        var gt = _open();
        var map = gt.CharacterToGlyphMap;
        foreach (char c in TurkishGlyphDeriver.TurkishSpecific)
            if (!map.ContainsKey(c)) throw new InvalidOperationException($"{Title}: '{c}' harfi yok.");

        // Ölçek: büyük harf yüksekliği eşitlenir, genişlik sınırlanır
        double origCap = target['H'] is { Contours.Count: > 0 } h ? -h.Box().MinY : target.Ascent * 0.62;
        double newCap = -gt.GetGlyphOutline(map['H'], GfxFontFile.Em, GfxFontFile.Em).Bounds.Top;
        double s = origCap / newCap;
        string widthNote = "";
        var lower = "abcdefghijklmnopqrstuvwxyz".Where(c => target[c] != null && map.ContainsKey(c)).ToList();
        if (lower.Count > 0)
        {
            double origW = lower.Average(c => (double)target[c]!.Advance);
            double newW = lower.Average(c => gt.AdvanceWidths[map[c]]) * GfxFontFile.Em * s;
            if (newW > origW * MaxWidthRatio)
            {
                s *= origW * MaxWidthRatio / newW;
                widthNote = $", geniş harfli olduğu için %{100 * (1 - origW * MaxWidthRatio / newW):0} küçültüldü";
            }
        }
        double scale = s * userScale;
        double em = GfxFontFile.Em * scale;

        int changed = 0, kept = 0;
        var codes = target.Glyphs.Select(g => g.Code).Concat(TurkishGlyphDeriver.TurkishSpecific.Select(c => (int)c)).Distinct().ToList();
        foreach (int code in codes)
        {
            if (code < 0x20 || code == 0x7F) continue;
            if (onlyCodes != null && !onlyCodes.Contains(code)) continue;
            if (!map.TryGetValue(code, out ushort gi)) { kept++; continue; }
            target.SetGlyph(code, Outline(gt, gi, em), GfxFontFile.ClampShort(gt.AdvanceWidths[gi] * em));
            changed++;
        }

        // Eski kerning eski harf şekilleri içindir; yenisi yazı tipinin kendi tablosundan
        target.Kerning.Clear();
        int kern = 0;
        try { kern = KernTable.Read(gt, target, em, out var pairs); target.Kerning.AddRange(pairs); }
            catch { kern = 0; /* okunamayan kern tablosu: harf aralığı ayarsız kalır */ }

        return
        [
            $"{Title} → {target.Name}: ölçek {scale:0.000} (büyük harf yüksekliği oyunun fontuna eşitlendi{widthNote}" +
            (Math.Abs(userScale - 1) > 1e-9 ? $", kullanıcı boyutu %{userScale * 100:0}" : "") + ")",
            $"{changed} karakter dönüştürüldü, {kept} karakter yazı tipinde olmadığı için özgün kaldı",
            kern > 0 ? $"harf aralığı: {kern} çift (kern tablosu)" : "harf aralığı (kern) tablosu yok; harfler kendi genişlikleriyle dizilir",
        ];
    }

    // ---------------------------------------------------------------- dış hat

    internal static List<Contour> Outline(GlyphTypeface gt, ushort gi, double em)
    {
        Geometry geo = gt.GetGlyphOutline(gi, em, em);
        if (geo.IsEmpty()) return [];
        PathGeometry pg = geo.GetOutlinedPathGeometry(Tol / 4, ToleranceType.Absolute);
        var list = new List<Contour>();
        foreach (PathFigure fig in pg.Figures)
        {
            var b = new ContourBuilder(fig.StartPoint);
            foreach (PathSegment seg in fig.Segments)
            {
                switch (seg)
                {
                    case LineSegment l: b.Line(l.Point); break;
                    case PolyLineSegment pl: foreach (WP p in pl.Points) b.Line(p); break;
                    case BezierSegment bz: b.Cubic(bz.Point1, bz.Point2, bz.Point3); break;
                    case PolyBezierSegment pb: for (int i = 0; i + 2 < pb.Points.Count; i += 3) b.Cubic(pb.Points[i], pb.Points[i + 1], pb.Points[i + 2]); break;
                    case QuadraticBezierSegment q: b.Quad(q.Point1, q.Point2); break;
                    case PolyQuadraticBezierSegment pq: for (int i = 0; i + 1 < pq.Points.Count; i += 2) b.Quad(pq.Points[i], pq.Points[i + 1]); break;
                    case ArcSegment a: b.Line(a.Point); break; // yazı tipi dış hatlarında yay olmaz
                }
            }
            if (b.Close() is { } c) list.Add(c);
        }
        Orient(list);
        return list;
    }

    /// <summary>Oyunun fontundaki düzen: dış hat (iç içelik derinliği çift) pozitif alan, delik negatif alan (y aşağı).</summary>
    internal static void Orient(List<Contour> cs)
    {
        var polys = cs.Select(Flatten).ToList();
        for (int i = 0; i < cs.Count; i++)
        {
            var pt = polys[i][0];
            int depth = 0;
            for (int j = 0; j < cs.Count; j++) if (j != i && Inside(polys[j], pt)) depth++;
            bool wantPositive = depth % 2 == 0;
            if (Area(polys[i]) > 0 != wantPositive) cs[i] = Reverse(cs[i]);
        }
    }

    internal static double Area(List<P> poly)
    {
        double a = 0;
        for (int i = 0; i < poly.Count; i++) { P p = poly[i], q = poly[(i + 1) % poly.Count]; a += p.X * q.Y - q.X * p.Y; }
        return a / 2;
    }

    private static bool Inside(List<P> poly, P pt)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            P a = poly[i], b = poly[j];
            if ((a.Y > pt.Y) != (b.Y > pt.Y) && pt.X < (b.X - a.X) * (pt.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    internal static List<P> Flatten(Contour c)
    {
        var pts = new List<P> { c.Start };
        P cur = c.Start;
        foreach (Seg s in c.Segs)
        {
            if (s.Curve)
                for (int k = 1; k < 6; k++)
                {
                    double t = k / 6.0, u = 1 - t;
                    pts.Add(new P(u * u * cur.X + 2 * u * t * s.Ctrl.X + t * t * s.To.X, u * u * cur.Y + 2 * u * t * s.Ctrl.Y + t * t * s.To.Y));
                }
            pts.Add(s.To);
            cur = s.To;
        }
        return pts;
    }

    internal static Contour Reverse(Contour c)
    {
        var nodes = new List<P> { c.Start };
        nodes.AddRange(c.Segs.Select(s => s.To));
        var r = new Contour { Start = nodes[^1] };
        for (int i = c.Segs.Count - 1; i >= 0; i--) r.Segs.Add(new Seg(c.Segs[i].Curve, c.Segs[i].Ctrl, nodes[i]));
        return r;
    }

    /// <summary>Tam sayı koordinatlara yuvarlayarak kontur kurar; sıfır uzunluklu parçaları atar, kübikleri böler.</summary>
    private sealed class ContourBuilder(WP start)
    {
        private readonly Contour _c = new() { Start = Rnd(start) };
        private P _cur = Rnd(start);
        private P _exact = new(start.X, start.Y);

        private static P Rnd(WP p) => new(Math.Round(p.X), Math.Round(p.Y));
        private static P Rnd(P p) => new(Math.Round(p.X), Math.Round(p.Y));

        public void Line(WP to)
        {
            var t = Rnd(to);
            _exact = new P(to.X, to.Y);
            if (t == _cur) return;
            _c.Segs.Add(new Seg(false, default, t));
            _cur = t;
        }

        public void Quad(WP ctrl, WP to) => QuadP(new P(ctrl.X, ctrl.Y), new P(to.X, to.Y));

        private void QuadP(P ctrl, P to)
        {
            var t = Rnd(to); var k = Rnd(ctrl);
            _exact = to;
            if (t == _cur && k == _cur) return;
            if (k == _cur || k == t) { if (t != _cur) _c.Segs.Add(new Seg(false, default, t)); }
            else _c.Segs.Add(new Seg(true, k, t));
            _cur = t;
        }

        public void Cubic(WP p1, WP p2, WP p3)
        {
            P a = _exact, b = new(p1.X, p1.Y), c = new(p2.X, p2.Y), d = new(p3.X, p3.Y);
            double ex = d.X - 3 * c.X + 3 * b.X - a.X, ey = d.Y - 3 * c.Y + 3 * b.Y - a.Y;
            double err = Math.Sqrt(ex * ex + ey * ey) * Math.Sqrt(3) / 36;
            int n = Math.Clamp((int)Math.Ceiling(Math.Cbrt(err / Tol)), 1, 24);
            for (int i = 0; i < n; i++)
            {
                double t0 = (double)i / n, t1 = (double)(i + 1) / n, dt = t1 - t0;
                P q0 = Bez(a, b, c, d, t0), q3 = Bez(a, b, c, d, t1);
                P d0 = Der(a, b, c, d, t0), d1 = Der(a, b, c, d, t1);
                P c1 = new(q0.X + d0.X * dt / 3, q0.Y + d0.Y * dt / 3), c2 = new(q3.X - d1.X * dt / 3, q3.Y - d1.Y * dt / 3);
                P ctrl = new((3 * (c1.X + c2.X) - q0.X - q3.X) / 4, (3 * (c1.Y + c2.Y) - q0.Y - q3.Y) / 4);
                QuadP(ctrl, q3);
            }
            _exact = d;
        }

        private static P Bez(P a, P b, P c, P d, double t)
        {
            double u = 1 - t;
            return new(u * u * u * a.X + 3 * u * u * t * b.X + 3 * u * t * t * c.X + t * t * t * d.X,
                       u * u * u * a.Y + 3 * u * u * t * b.Y + 3 * u * t * t * c.Y + t * t * t * d.Y);
        }

        private static P Der(P a, P b, P c, P d, double t)
        {
            double u = 1 - t;
            return new(3 * u * u * (b.X - a.X) + 6 * u * t * (c.X - b.X) + 3 * t * t * (d.X - c.X),
                       3 * u * u * (b.Y - a.Y) + 6 * u * t * (c.Y - b.Y) + 3 * t * t * (d.Y - c.Y));
        }

        /// <summary>Konturu başlangıç noktasına kapatır; 3 parçadan az ya da alanı olmayan kontur atılır.</summary>
        public Contour? Close()
        {
            if (_cur != _c.Start) _c.Segs.Add(new Seg(false, default, _c.Start));
            if (_c.Segs.Count < 2) return null;
            if (Math.Abs(Area(Flatten(_c))) < 4) return null;
            return _c;
        }
    }
}
