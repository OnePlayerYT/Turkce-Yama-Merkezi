using System.IO;
using System.Windows.Media;
using LoreTR.GameData;

namespace LoreTR.Fonts;

/// <summary>
/// OpenType 'kern' tablosundan (sürüm 0, biçim 0, yatay) harf aralığı çiftlerini okur. GPOS tabanlı kerning
/// okunmaz; o durumda yazı tipi aralık ayarsız kullanılır (oyunun ana fontunda da kerning yoktur).
/// </summary>
internal static class KernTable
{
    private const int MaxPairs = 20000;

    public static int Read(GlyphTypeface gt, GfxFontFile target, double em, out List<(ushort A, ushort B, short Adj)> pairs)
    {
        pairs = [];
        byte[] d;
        using (Stream s = gt.GetFontStream())
        using (var ms = new MemoryStream()) { s.CopyTo(ms); d = ms.ToArray(); }

        int font = 0;
        if (Tag(d, 0) == "ttcf")
        {
            int face = int.TryParse(gt.FontUri.Fragment.TrimStart('#'), out int f) ? f : 0;
            font = (int)U32(d, 12 + 4 * face);
        }
        int numTables = U16(d, font + 4), head = -1, kern = -1;
        for (int i = 0; i < numTables; i++)
        {
            int rec = font + 12 + 16 * i;
            string tag = Tag(d, rec);
            if (tag == "head") head = (int)U32(d, rec + 8);
            else if (tag == "kern") kern = (int)U32(d, rec + 8);
        }
        if (head < 0 || kern < 0 || U16(d, kern) != 0) return 0;
        int upem = U16(d, head + 18);

        var codes = target.Glyphs.Select(g => g.Code).Where(Kernable).ToHashSet();
        var byGlyph = new Dictionary<ushort, List<ushort>>();
        foreach (var (code, gi) in gt.CharacterToGlyphMap)
            if (codes.Contains(code)) (byGlyph.TryGetValue(gi, out var l) ? l : byGlyph[gi] = []).Add((ushort)code);

        var result = new Dictionary<(ushort, ushort), short>();
        int n = U16(d, kern + 2), p = kern + 4;
        for (int t = 0; t < n && p + 6 <= d.Length; t++)
        {
            int cov = U16(d, p + 4), format = cov >> 8;
            bool horizontal = (cov & 1) != 0, minimum = (cov & 2) != 0, cross = (cov & 4) != 0;
            int len = U16(d, p + 2);
            if (format == 0)
            {
                int nPairs = U16(d, p + 6), q = p + 14;
                len = 14 + 6 * nPairs; // uzunluk alanı büyük tablolarda 16 bite sığmayabilir
                if (horizontal && !minimum && !cross)
                    for (int k = 0; k < nPairs && q + 6 <= d.Length; k++, q += 6)
                    {
                        if (!byGlyph.TryGetValue((ushort)U16(d, q), out var left) || !byGlyph.TryGetValue((ushort)U16(d, q + 2), out var right)) continue;
                        short adj = GfxFontFile.ClampShort((short)U16(d, q + 4) * em / upem);
                        if (adj == 0) continue;
                        foreach (ushort a in left) foreach (ushort b in right) result[(a, b)] = adj;
                    }
            }
            p += Math.Max(len, 6);
        }
        pairs = result.Take(MaxPairs).Select(kv => (kv.Key.Item1, kv.Key.Item2, kv.Value)).ToList();
        return pairs.Count;
    }

    private static bool Kernable(int c) => (c >= 0x20 && c < 0x250) || (c >= 0x2010 && c <= 0x203A);
    private static int U16(byte[] d, int p) => (d[p] << 8) | d[p + 1];
    private static uint U32(byte[] d, int p) => (uint)((d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3]);
    private static string Tag(byte[] d, int p) => System.Text.Encoding.ASCII.GetString(d, p, 4);
}
