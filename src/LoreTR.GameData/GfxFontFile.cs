using System.Text;

namespace LoreTR.GameData;

/// <summary>Nokta (font birimi; SWF'de y aşağı doğru artar, taban çizgisi y=0).</summary>
public readonly record struct P(double X, double Y);

/// <summary>Bir kontur parçası: düz çizgi ya da ikinci derece (quadratic) eğri; mutlak koordinat.</summary>
public readonly record struct Seg(bool Curve, P Ctrl, P To);

public sealed class Contour
{
    public P Start;
    public List<Seg> Segs = [];

    public Contour Clone() => new() { Start = Start, Segs = [.. Segs] };

    public IEnumerable<P> Points()
    {
        yield return Start;
        foreach (Seg s in Segs) { if (s.Curve) yield return s.Ctrl; yield return s.To; }
    }

    public (double MinX, double MinY, double MaxX, double MaxY) Box()
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (P p in Points()) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
        return (x0, y0, x1, y1);
    }

    public Contour Map(Func<P, P> f) =>
        new() { Start = f(Start), Segs = Segs.Select(s => new Seg(s.Curve, f(s.Ctrl), f(s.To))).ToList() };
}

public sealed class Glyph
{
    public int Code;
    public List<Contour> Contours = [];
    public short Advance;
    public (int XMin, int XMax, int YMin, int YMax) Bounds;

    public (double MinX, double MinY, double MaxX, double MaxY) Box()
    {
        if (Contours.Count == 0) return (0, 0, 0, 0);
        var b = Contours.Select(c => c.Box()).ToList();
        return (b.Min(x => x.MinX), b.Min(x => x.MinY), b.Max(x => x.MaxX), b.Max(x => x.MaxY));
    }

    public void RecomputeBounds()
    {
        var (x0, y0, x1, y1) = Box();
        Bounds = ((int)Math.Floor(x0), (int)Math.Ceiling(x1), (int)Math.Floor(y0), (int)Math.Ceiling(y1));
    }
}

/// <summary>
/// Scaleform GFX font dosyası (Elden Ring font/*/font.gfx). Yalnızca DefineFont3 (etiket 75) çözülür;
/// diğer etiketler bayt bayt korunur. SWF 10 belgesindeki DefineFont3 / SHAPE / RECT düzenine göre yazıldı.
/// </summary>
public sealed class GfxFontFile
{
    private byte[] _header = [];                 // "GFX" + sürüm + uzunluk + çerçeve RECT + hız + kare sayısı
    private readonly List<(int Code, byte[] Raw)> _tags = [];
    private int _fontTagIndex = -1;

    public ushort FontId;
    public byte Flags, Lang;
    public byte[] NameBytes = [];
    public ushort Ascent, Descent;
    public short Leading;
    public List<Glyph> Glyphs = [];
    public List<(ushort A, ushort B, short Adj)> Kerning = [];

    public string Name => Encoding.UTF8.GetString(NameBytes).TrimEnd('\0');
    private bool WideOffsets => (Flags & 0x08) != 0;
    private bool WideCodes => (Flags & 0x04) != 0;
    private bool HasLayout => (Flags & 0x80) != 0;

    public Glyph? this[char c] => Glyphs.FirstOrDefault(g => g.Code == c);

    /// <summary>DefineFont3 em karesi: 1024 birim × 20.</summary>
    public const double Em = 20480.0;

    /// <summary>Kodun glifini değiştirir; fontta yoksa ekler.</summary>
    public Glyph SetGlyph(int code, List<Contour> contours, short advance)
    {
        var g = Glyphs.FirstOrDefault(x => x.Code == code);
        if (g == null) { g = new Glyph { Code = code }; Glyphs.Add(g); }
        g.Contours = contours;
        g.Advance = advance;
        g.RecomputeBounds();
        return g;
    }

    /// <summary>
    /// Bütün glifleri (şekil, ilerleme, kerning) aynı oranda büyütür/küçültür. Satır ölçüleri (ascent, descent,
    /// leading) değişmez; böylece oyunun satır düzeni aynı kalır.
    /// </summary>
    public void ScaleGlyphs(double s)
    {
        if (Math.Abs(s - 1) < 1e-9) return;
        foreach (var g in Glyphs)
        {
            g.Contours = g.Contours.Select(c => c.Map(p => new P(p.X * s, p.Y * s))).ToList();
            g.Advance = ClampShort(g.Advance * s);
            if (g.Contours.Count > 0) g.RecomputeBounds();
        }
        Kerning = Kerning.Select(k => (k.A, k.B, ClampShort(k.Adj * s))).ToList();
    }

    public static short ClampShort(double v) => (short)Math.Clamp(Math.Round(v, MidpointRounding.AwayFromZero), short.MinValue, short.MaxValue);

    public static GfxFontFile Load(byte[] b)
    {
        if (b[0] != 'G' || b[1] != 'F' || b[2] != 'X')
            throw new InvalidDataException("Sıkıştırmasız GFX bekleniyordu");
        var f = new GfxFontFile();
        int nbits = b[8] >> 3;
        int p = 8 + (5 + 4 * nbits + 7) / 8 + 4;
        f._header = b[..p];
        while (p < b.Length)
        {
            ushort h = BitConverter.ToUInt16(b, p);
            int code = h >> 6, len = h & 0x3F, hdr = 2;
            if (len == 0x3F) { len = BitConverter.ToInt32(b, p + 2); hdr = 6; }
            f._tags.Add((code, b[p..(p + hdr + len)]));
            if (code == 75)
            {
                if (f._fontTagIndex >= 0) throw new InvalidDataException("Birden fazla DefineFont3");
                f._fontTagIndex = f._tags.Count - 1;
                f.ParseDefineFont3(b[(p + hdr)..(p + hdr + len)]);
            }
            p += hdr + len;
            if (code == 0) break;
        }
        if (f._fontTagIndex < 0) throw new InvalidDataException("DefineFont3 bulunamadı");
        return f;
    }

    private void ParseDefineFont3(byte[] d)
    {
        FontId = BitConverter.ToUInt16(d, 0);
        Flags = d[2]; Lang = d[3];
        int nl = d[4];
        NameBytes = d[5..(5 + nl)];
        int q = 5 + nl;
        int n = BitConverter.ToUInt16(d, q); q += 2;
        int osz = WideOffsets ? 4 : 2;
        int Off(int i) => WideOffsets ? BitConverter.ToInt32(d, q + i * osz) : BitConverter.ToUInt16(d, q + i * osz);
        int codeTableOffset = Off(n);
        Glyphs = new List<Glyph>(n);
        for (int i = 0; i < n; i++)
        {
            int start = q + Off(i), end = q + (i + 1 < n ? Off(i + 1) : codeTableOffset);
            Glyphs.Add(new Glyph { Contours = DecodeShape(d, start, end) });
        }
        int ct = q + codeTableOffset;
        for (int i = 0; i < n; i++)
            Glyphs[i].Code = WideCodes ? BitConverter.ToUInt16(d, ct + 2 * i) : d[ct + i];
        int r = ct + n * (WideCodes ? 2 : 1);
        if (!HasLayout) return;
        Ascent = BitConverter.ToUInt16(d, r); Descent = BitConverter.ToUInt16(d, r + 2); Leading = BitConverter.ToInt16(d, r + 4);
        r += 6;
        for (int i = 0; i < n; i++) Glyphs[i].Advance = BitConverter.ToInt16(d, r + 2 * i);
        var br = new SwfBitReader(d, r + 2 * n);
        for (int i = 0; i < n; i++)
        {
            int nb = (int)br.UB(5);
            int x0 = br.SB(nb), x1 = br.SB(nb), y0 = br.SB(nb), y1 = br.SB(nb);
            br.Align();
            Glyphs[i].Bounds = (x0, x1, y0, y1);
        }
        r = br.BytePos;
        int kc = BitConverter.ToUInt16(d, r); r += 2;
        for (int i = 0; i < kc; i++)
        {
            if (WideCodes) { Kerning.Add((BitConverter.ToUInt16(d, r), BitConverter.ToUInt16(d, r + 2), BitConverter.ToInt16(d, r + 4))); r += 6; }
            else { Kerning.Add((d[r], d[r + 1], BitConverter.ToInt16(d, r + 2))); r += 4; }
        }
        if (r != d.Length) throw new InvalidDataException($"DefineFont3 sonunda {d.Length - r} bayt artık");
    }

    public byte[] Save()
    {
        Glyphs.Sort((a, b) => a.Code.CompareTo(b.Code));
        byte[] font = BuildDefineFont3();
        using var ms = new MemoryStream();
        ms.Write(_header);
        for (int i = 0; i < _tags.Count; i++)
        {
            if (i == _fontTagIndex)
            {
                ms.Write(BitConverter.GetBytes((ushort)((75 << 6) | 0x3F)));
                ms.Write(BitConverter.GetBytes(font.Length));
                ms.Write(font);
            }
            else ms.Write(_tags[i].Raw);
        }
        byte[] outBytes = ms.ToArray();
        BitConverter.GetBytes((uint)outBytes.Length).CopyTo(outBytes, 4);   // GFX başlığındaki dosya uzunluğu
        return outBytes;
    }

    private byte[] BuildDefineFont3()
    {
        int n = Glyphs.Count;
        var shapes = Glyphs.Select(g => EncodeShape(g.Contours)).ToList();
        using var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(FontId); w.Write(Flags); w.Write(Lang); w.Write((byte)NameBytes.Length); w.Write(NameBytes);
        w.Write((ushort)n);
        int osz = WideOffsets ? 4 : 2;
        int offset = (n + 1) * osz;
        var offs = new List<int>();
        foreach (byte[] s in shapes) { offs.Add(offset); offset += s.Length; }
        offs.Add(offset); // kod tablosu ofseti
        foreach (int o in offs)
        {
            if (WideOffsets) w.Write(o);
            else if (o > ushort.MaxValue) throw new InvalidDataException("Ofset 16 bite sığmıyor");
            else w.Write((ushort)o);
        }
        foreach (byte[] s in shapes) w.Write(s);
        foreach (Glyph g in Glyphs) { if (WideCodes) w.Write((ushort)g.Code); else w.Write((byte)g.Code); }
        if (HasLayout)
        {
            w.Write(Ascent); w.Write(Descent); w.Write(Leading);
            foreach (Glyph g in Glyphs) w.Write(g.Advance);
            var bw = new SwfBitWriter();
            foreach (Glyph g in Glyphs)
            {
                var (x0, x1, y0, y1) = g.Bounds;
                int nb = SwfBitWriter.SignedBits(x0, x1, y0, y1);
                bw.UB((uint)nb, 5); bw.SB(x0, nb); bw.SB(x1, nb); bw.SB(y0, nb); bw.SB(y1, nb);
                bw.Align();
            }
            w.Write(bw.ToArray());
            w.Write((ushort)Kerning.Count);
            foreach (var (a, b, adj) in Kerning)
            {
                if (WideCodes) { w.Write(a); w.Write(b); } else { w.Write((byte)a); w.Write((byte)b); }
                w.Write(adj);
            }
        }
        w.Flush();
        return ms.ToArray();
    }

    // ---------------- SHAPE kodlama / çözme ----------------

    private static List<Contour> DecodeShape(byte[] d, int start, int end)
    {
        var contours = new List<Contour>();
        if (end - start <= 0) return contours;
        var br = new SwfBitReader(d, start);
        int nFill = (int)br.UB(4), nLine = (int)br.UB(4);
        Contour? cur = null;
        double x = 0, y = 0;
        while (true)
        {
            if (br.UB(1) == 0)
            {
                uint ns = br.UB(1), ls = br.UB(1), f1 = br.UB(1), f0 = br.UB(1), mv = br.UB(1);
                if ((ns | ls | f1 | f0 | mv) == 0) break;
                if (ns != 0) throw new InvalidDataException("Glifte yeni stil kaydı beklenmiyordu");
                if (mv != 0)
                {
                    int nb = (int)br.UB(5);
                    x = br.SB(nb); y = br.SB(nb);
                    cur = new Contour { Start = new P(x, y) };
                    contours.Add(cur);
                }
                if (f0 != 0) br.UB(nFill);
                if (f1 != 0) br.UB(nFill);
                if (ls != 0) br.UB(nLine);
            }
            else
            {
                if (cur == null) { cur = new Contour { Start = new P(0, 0) }; contours.Add(cur); }
                bool straight = br.UB(1) != 0;
                int nb = (int)br.UB(4) + 2;
                if (straight)
                {
                    int dx, dy;
                    if (br.UB(1) != 0) { dx = br.SB(nb); dy = br.SB(nb); }
                    else if (br.UB(1) != 0) { dx = 0; dy = br.SB(nb); }
                    else { dx = br.SB(nb); dy = 0; }
                    x += dx; y += dy;
                    cur.Segs.Add(new Seg(false, default, new P(x, y)));
                }
                else
                {
                    int cdx = br.SB(nb), cdy = br.SB(nb), adx = br.SB(nb), ady = br.SB(nb);
                    var c = new P(x + cdx, y + cdy);
                    x = c.X + adx; y = c.Y + ady;
                    cur.Segs.Add(new Seg(true, c, new P(x, y)));
                }
            }
        }
        return contours;
    }

    private static byte[] EncodeShape(List<Contour> contours)
    {
        var w = new SwfBitWriter();
        w.UB(1, 4); w.UB(0, 4);              // NumFillBits = 1, NumLineBits = 0
        int x = 0, y = 0;
        for (int i = 0; i < contours.Count; i++)
        {
            Contour c = contours[i];
            int sx = R(c.Start.X), sy = R(c.Start.Y);
            w.UB(0, 1);                       // stil değişikliği kaydı
            w.UB(0, 1); w.UB(0, 1); w.UB(0, 1); // yeni stil yok, çizgi yok, FillStyle1 yok
            w.UB(i == 0 ? 1u : 0u, 1);        // FillStyle0 (yalnız ilk konturda)
            w.UB(1, 1);                       // MoveTo
            int mb = SwfBitWriter.SignedBits(sx, sy);
            w.UB((uint)mb, 5); w.SB(sx, mb); w.SB(sy, mb);
            if (i == 0) w.UB(1, 1);           // FillStyle0 = 1
            x = sx; y = sy;
            foreach (Seg s in c.Segs)
            {
                int tx = R(s.To.X), ty = R(s.To.Y);
                if (!s.Curve)
                {
                    int dx = tx - x, dy = ty - y;
                    int nb = Math.Max(2, SwfBitWriter.SignedBits(dx, dy));
                    w.UB(1, 1); w.UB(1, 1); w.UB((uint)(nb - 2), 4);
                    if (dx != 0 && dy != 0) { w.UB(1, 1); w.SB(dx, nb); w.SB(dy, nb); }
                    else if (dx == 0) { w.UB(0, 1); w.UB(1, 1); w.SB(dy, nb); }
                    else { w.UB(0, 1); w.UB(0, 1); w.SB(dx, nb); }
                }
                else
                {
                    int cx = R(s.Ctrl.X), cy = R(s.Ctrl.Y);
                    int cdx = cx - x, cdy = cy - y, adx = tx - cx, ady = ty - cy;
                    int nb = Math.Max(2, SwfBitWriter.SignedBits(cdx, cdy, adx, ady));
                    w.UB(1, 1); w.UB(0, 1); w.UB((uint)(nb - 2), 4);
                    w.SB(cdx, nb); w.SB(cdy, nb); w.SB(adx, nb); w.SB(ady, nb);
                }
                x = tx; y = ty;
            }
        }
        w.UB(0, 1); w.UB(0, 5);               // EndShapeRecord
        return w.ToArray();
    }

    private static int R(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);
}

public sealed class SwfBitReader(byte[] data, int pos)
{
    private int _pos = pos, _bit;

    public int BytePos => _bit == 0 ? _pos : _pos + 1;

    public uint UB(int n)
    {
        uint v = 0;
        for (int i = 0; i < n; i++)
        {
            v = (v << 1) | (uint)((data[_pos] >> (7 - _bit)) & 1);
            if (++_bit == 8) { _bit = 0; _pos++; }
        }
        return v;
    }

    public int SB(int n)
    {
        if (n == 0) return 0;
        long v = UB(n);
        if ((v & (1L << (n - 1))) != 0) v -= 1L << n;
        return (int)v;
    }

    public void Align() { if (_bit != 0) { _bit = 0; _pos++; } }
}

public sealed class SwfBitWriter
{
    private readonly List<byte> _buf = [];
    private int _cur, _bit;

    public void UB(uint v, int n)
    {
        for (int i = n - 1; i >= 0; i--)
        {
            _cur = (_cur << 1) | (int)((v >> i) & 1);
            if (++_bit == 8) { _buf.Add((byte)_cur); _cur = 0; _bit = 0; }
        }
    }

    public void SB(int v, int n) => UB((uint)(v & (int)((1L << n) - 1)), n);

    public void Align()
    {
        if (_bit == 0) return;
        _cur <<= 8 - _bit;
        _buf.Add((byte)_cur);
        _cur = 0; _bit = 0;
    }

    public byte[] ToArray() { Align(); return [.. _buf]; }

    /// <summary>Verilen değerlerin hepsini işaretli olarak tutacak en az bit sayısı (en az 1).</summary>
    public static int SignedBits(params int[] values)
    {
        int n = 1;
        foreach (int v in values)
            while (v < -(1L << (n - 1)) || v > (1L << (n - 1)) - 1) n++;
        return n;
    }
}
