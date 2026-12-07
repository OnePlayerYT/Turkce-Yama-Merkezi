namespace LoreTR.GameData;

/// <summary>
/// Oyuncunun kendi fontuna Türkçeye özgü 6 harfi (ı İ Ğ ğ Ş ş), YİNE O FONTUN parçalarından türeterek ekler.
/// Hiçbir font dosyası dağıtılmaz; işlem oyuncunun bilgisayarında, oyuncunun dosyasıyla yapılır.
///
/// Kurallar (Aşama 2b):
///   ı = i − nokta
///   İ = I + Ż'nin noktası (yoksa Ü'nün bir noktası); noktanın dikey konumu kaynaktaki gibi korunur
///   Ğ/ğ = G/g + breve (Й/й'den; fontta yoksa bağışçı fonttan). Genişlik fontun Š/š caron'una göre ölçeklenir,
///         dikey konum caron'un oturduğu yere hizalanır (Latin aksanlarıyla tutarlılık)
///   Ş/ş = S/s + '¸' çengeli; kaynaktaki dikey konum korunur, harfin altına çakışmasız kırpılır,
///         yatay kayma fontun kendi Ç/ç tasarımından ölçülür
/// Kerning çiftleri temel harften yeni harfe kopyalanır.
/// </summary>
public static class TurkishGlyphDeriver
{
    /// <summary>Oyunun Avrupa fontlarında bulunmayan, LoreTR'nin türettiği Türkçe harfler.</summary>
    public const string TurkishSpecific = "ĞğİıŞş";

    private const double BreveToCaronWidth = 1.05;

    public static List<string> Derive(GfxFontFile f, GfxFontFile? breveDonor)
    {
        var log = new List<string>();
        foreach (char c in TurkishSpecific)
            if (f[c] is { Contours.Count: > 0 }) throw new InvalidOperationException($"{f.Name}: '{c}' zaten var");

        // ı = i − nokta
        Glyph i = Need(f, 'i');
        var dots = AboveContours(i.Contours);
        var stem = i.Contours.Except(dots).Select(c => c.Clone()).ToList();
        Add(f, 'ı', stem, i.Advance);
        log.Add($"ı ← i ({dots.Count} nokta konturu çıkarıldı)");

        // İ = I + nokta
        Glyph I = Need(f, 'I');
        Contour dot;
        string dotSrc;
        if (f['Ż'] is { Contours.Count: > 0 } zdot && f['Z'] is { Contours.Count: > 0 } zz)
        { dot = AccentAbove(zdot, zz).OrderBy(c => c.Box().MinX).First(); dotSrc = "Ż"; }
        else
        { dot = AccentAbove(Need(f, 'Ü'), Need(f, 'U')).OrderBy(c => c.Box().MinX).First(); dotSrc = "Ü (tek nokta)"; }
        Add(f, 'İ', [.. I.Contours.Select(c => c.Clone()), CenterX(dot, CenterOf(I.Box()))], I.Advance);
        log.Add($"İ ← I + {dotSrc} noktası");

        // Ğ ğ = G g + breve
        GfxFontFile donor = HasBreve(f) ? f : breveDonor ?? throw new InvalidOperationException($"{f.Name}: breve kaynağı yok");
        foreach (var (target, cyr, cyrBase, caronSrc, caronBase, upper) in new[]
                 { ('Ğ', 'Й', 'И', 'Š', 'S', true), ('ğ', 'й', 'и', 'š', 's', false) })
        {
            char baseCh = upper ? 'G' : 'g';
            Glyph g = Need(f, baseCh);
            var breve = AccentAbove(Need(donor, cyr), Need(donor, cyrBase));
            var caron = AccentAbove(Need(f, caronSrc), Need(f, caronBase));
            var bb = BoxOf(breve); var cb = BoxOf(caron);
            double scale = (cb.MaxX - cb.MinX) * BreveToCaronWidth / (bb.MaxX - bb.MinX);
            double bcx = (bb.MinX + bb.MaxX) / 2, bcy = (bb.MinY + bb.MaxY) / 2;
            var scaled = breve.Select(c => c.Map(p => new P(bcx + (p.X - bcx) * scale, bcy + (p.Y - bcy) * scale))).ToList();
            var sb = BoxOf(scaled);
            double cx = upper ? CenterOf(g.Box()) : BowlCenter(g);
            double dx = cx - (sb.MinX + sb.MaxX) / 2, dy = cb.MaxY - sb.MaxY;   // breve tabanı = caron tabanı
            var placed = scaled.Select(c => c.Map(p => new P(p.X + dx, p.Y + dy))).ToList();

            // Çakışma önleme: aksanın altında harfin bir parçası (ör. Caslon g'nin kulağı) yükseliyorsa,
            // aksanı o parçanın üstüne, fontun caron boşluğu kadar mesafeyle kaldır.
            double gap = Need(f, caronBase).Box().MinY - cb.MaxY;
            var pb = BoxOf(placed);
            double skyline = g.Contours.SelectMany(c => c.Points())
                .Where(p => p.X >= pb.MinX - 200 && p.X <= pb.MaxX + 200).Select(p => p.Y).DefaultIfEmpty(0).Min();
            string lifted = "";
            if (pb.MaxY > skyline - gap)
            {
                double lift = pb.MaxY - (skyline - gap);
                placed = placed.Select(c => c.Map(p => new P(p.X, p.Y - lift))).ToList();
                lifted = $", harf parçasıyla çakışmasın diye {lift:0} birim yukarı";
            }
            Add(f, target, [.. g.Contours.Select(c => c.Clone()), .. placed], g.Advance);
            log.Add($"{target} ← {baseCh} + breve({(donor == f ? "" : "bağışçı ")}{cyr}, ölçek {scale:0.000}, {caronSrc} hizası{lifted})");
        }

        // Ş ş = S s + çengel
        Glyph cedGlyph = Need(f, '¸');
        foreach (var (target, baseCh, cedComposite, cedBase) in new[] { ('Ş', 'S', 'Ç', 'C'), ('ş', 's', 'ç', 'c') })
        {
            Glyph s = Need(f, baseCh);
            var sBox = s.Box();
            double designOffset = CedillaOffset(Need(f, cedComposite), Need(f, cedBase));
            var ced = cedGlyph.Contours.Select(c => c.Clone()).ToList();
            var cb = BoxOf(ced);
            double dx = CenterOf(sBox) + designOffset - (cb.MinX + cb.MaxX) / 2;
            var moved = ced.Select(c => c.Map(p => new P(p.X + dx, p.Y))).ToList();
            double clipY = Math.Ceiling(sBox.MaxY);
            var clipped = moved.Select(c => ClipKeepBelow(c, clipY)).Where(c => c != null).Select(c => c!).ToList();
            Add(f, target, [.. s.Contours.Select(c => c.Clone()), .. clipped], s.Advance);
            log.Add($"{target} ← {baseCh} + '¸' (y≥{clipY} kırpıldı, Ç tasarım kayması {designOffset:0})");
        }

        // Kerning: temel harften kopyala
        var map = new Dictionary<int, int> { ['i'] = 'ı', ['I'] = 'İ', ['G'] = 'Ğ', ['g'] = 'ğ', ['S'] = 'Ş', ['s'] = 'ş' };
        var added = new List<(ushort, ushort, short)>();
        foreach (var (a, b, adj) in f.Kerning)
        {
            bool ma = map.TryGetValue(a, out int na), mb = map.TryGetValue(b, out int nbv);
            if (ma) added.Add(((ushort)na, b, adj));
            if (mb) added.Add((a, (ushort)nbv, adj));
            if (ma && mb) added.Add(((ushort)na, (ushort)nbv, adj));
        }
        f.Kerning.AddRange(added);
        log.Add($"kerning: {added.Count} çift eklendi (toplam {f.Kerning.Count})");
        return log;
    }

    // ---------------- yardımcılar ----------------

    private static Glyph Need(GfxFontFile f, char c) =>
        f[c] is { Contours.Count: > 0 } g ? g : throw new InvalidDataException($"{f.Name}: '{c}' glifi yok ya da boş");

    private static bool HasBreve(GfxFontFile f) =>
        f['Й'] is { Contours.Count: > 1 } && f['И'] is { Contours.Count: > 0 } && f['й'] is { Contours.Count: > 1 } && f['и'] is { Contours.Count: > 0 };

    private static void Add(GfxFontFile f, char code, List<Contour> contours, short advance)
    {
        var g = new Glyph { Code = code, Contours = contours, Advance = advance };
        g.RecomputeBounds();
        f.Glyphs.Add(g);
    }

    /// <summary>Diğer bütün konturların tamamen üstünde kalan konturlar (ör. i'nin noktası).</summary>
    private static List<Contour> AboveContours(List<Contour> cs) =>
        cs.Where(c => cs.Where(o => o != c).All(o => c.Box().MaxY < o.Box().MinY)).ToList();

    /// <summary>Bileşik harfte, temel harfin tepesinin tamamen üstünde kalan konturlar (aksan).</summary>
    private static List<Contour> AccentAbove(Glyph composite, Glyph baseGlyph)
    {
        double top = baseGlyph.Box().MinY;
        var acc = composite.Contours.Where(c => c.Box().MaxY < top).Select(c => c.Clone()).ToList();
        if (acc.Count == 0) throw new InvalidDataException($"U+{composite.Code:X4} içinde ayrı aksan konturu yok");
        return acc;
    }

    private static Contour CenterX(Contour c, double cx)
    {
        var b = c.Box();
        double dx = cx - (b.MinX + b.MaxX) / 2;
        return c.Map(p => new P(p.X + dx, p.Y));
    }

    private static double CenterOf((double MinX, double MinY, double MaxX, double MaxY) b) => (b.MinX + b.MaxX) / 2;

    private static (double MinX, double MinY, double MaxX, double MaxY) BoxOf(List<Contour> cs)
    {
        var b = cs.Select(c => c.Box()).ToList();
        return (b.Min(x => x.MinX), b.Min(x => x.MinY), b.Max(x => x.MaxX), b.Max(x => x.MaxY));
    }

    /// <summary>g için aksan ekseni: taban çizgisinin üstündeki en dar kontur (göbek boşluğu) ortası.</summary>
    private static double BowlCenter(Glyph g)
    {
        var bowl = g.Contours.Select(c => c.Box()).Where(b => b.MaxY <= 0).OrderBy(b => b.MaxX - b.MinX).FirstOrDefault();
        return bowl == default ? g.Advance / 2.0 : (bowl.MinX + bowl.MaxX) / 2;
    }

    /// <summary>Ç tasarımındaki çengelin, C'nin ortasına göre yatay kayması (tasarımcının tercihi).</summary>
    private static double CedillaOffset(Glyph composite, Glyph baseGlyph)
    {
        double bottom = baseGlyph.Box().MaxY + 100;
        var below = composite.Contours.SelectMany(c => c.Points()).Where(p => p.Y > bottom).ToList();
        if (below.Count == 0) return 0;
        return (below.Min(p => p.X) + below.Max(p => p.X)) / 2 - CenterOf(baseGlyph.Box());
    }

    /// <summary>Kapalı bir konturu y ≥ yc yarı düzlemine kırpar (eğriler tam bölünür, kesim çizgisi yatay kapatılır).</summary>
    internal static Contour? ClipKeepBelow(Contour c, double yc)
    {
        var pieces = new List<(P From, Seg Seg)>();
        P cur = c.Start;
        foreach (Seg s in c.Segs)
        {
            if (!s.Curve)
            {
                if ((cur.Y - yc) * (s.To.Y - yc) < 0)
                {
                    double t = (yc - cur.Y) / (s.To.Y - cur.Y);
                    var m = new P(cur.X + (s.To.X - cur.X) * t, yc);
                    pieces.Add((cur, new Seg(false, default, m)));
                    pieces.Add((m, s));
                }
                else pieces.Add((cur, s));
            }
            else
            {
                double a = cur.Y - 2 * s.Ctrl.Y + s.To.Y, b = 2 * (s.Ctrl.Y - cur.Y), cc = cur.Y - yc;
                var roots = new List<double>();
                if (Math.Abs(a) < 1e-9) { if (Math.Abs(b) > 1e-9) roots.Add(-cc / b); }
                else
                {
                    double disc = b * b - 4 * a * cc;
                    if (disc >= 0) { double sq = Math.Sqrt(disc); roots.Add((-b - sq) / (2 * a)); roots.Add((-b + sq) / (2 * a)); }
                }
                roots = roots.Where(t => t > 1e-6 && t < 1 - 1e-6).OrderBy(t => t).ToList();
                P p0 = cur, p1 = s.Ctrl, p2 = s.To;
                double consumed = 0;
                foreach (double tAbs in roots)
                {
                    double t = (tAbs - consumed) / (1 - consumed);
                    P q0 = Lerp(p0, p1, t), q1 = Lerp(p1, p2, t), r = Lerp(q0, q1, t);
                    r = r with { Y = yc };
                    pieces.Add((p0, new Seg(true, q0, r)));
                    p0 = r; p1 = q1; consumed = tAbs;
                }
                pieces.Add((p0, new Seg(true, p1, p2)));
            }
            cur = s.To;
        }

        bool Inside((P From, Seg Seg) pc)
        {
            P mid = pc.Seg.Curve
                ? new P(0.25 * pc.From.X + 0.5 * pc.Seg.Ctrl.X + 0.25 * pc.Seg.To.X, 0.25 * pc.From.Y + 0.5 * pc.Seg.Ctrl.Y + 0.25 * pc.Seg.To.Y)
                : new P((pc.From.X + pc.Seg.To.X) / 2, (pc.From.Y + pc.Seg.To.Y) / 2);
            return mid.Y >= yc - 1e-6;
        }

        var inside = pieces.Select(Inside).ToList();
        if (inside.All(x => x)) return c.Clone();
        if (inside.All(x => !x)) return null;
        int n = pieces.Count;
        int k = Enumerable.Range(0, n).First(j => inside[j] && !inside[(j - 1 + n) % n]);
        var res = new Contour { Start = pieces[k].From };
        bool outside = false;
        for (int j = 0; j < n; j++)
        {
            var (from, seg) = pieces[(k + j) % n];
            if (inside[(k + j) % n])
            {
                if (outside) { res.Segs.Add(new Seg(false, default, from)); outside = false; }
                res.Segs.Add(seg);
            }
            else outside = true;
        }
        if (outside) res.Segs.Add(new Seg(false, default, res.Start));
        return res;
    }

    private static P Lerp(P a, P b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}
