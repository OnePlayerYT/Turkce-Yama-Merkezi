using System.Text.RegularExpressions;

namespace LoreTR.Translation;

/// <summary>
/// Çeviri metnindeki terim belirteçleri: {{T:kimlik}} ya da {{T:kimlik|hal}}. Derleme anında profile göre terimin
/// Türkçe ya da İngilizce biçimi yazılır ve Türkçe ek, o biçimin okunuşuna göre üretilir.
/// </summary>
public static partial class TermTokens
{
    [GeneratedRegex(@"\{\{T:([a-z0-9_.\-]+)(?:\|([a-z]+))?\}\}")]
    public static partial Regex TokenRx();

    [GeneratedRegex(@"\{\{|\}\}")]
    private static partial Regex BraceRx();

    public sealed record Token(string Id, string? CaseCode, int Index, int Length);

    public static List<Token> Find(string text) =>
        TokenRx().Matches(text).Select(m => new Token(m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : null, m.Index, m.Length)).ToList();

    /// <summary>Belirteç dışında kalan "{{" ya da "}}" var mı (bozuk belirteç)?</summary>
    public static bool HasMalformed(string text) => BraceRx().IsMatch(TokenRx().Replace(text, ""));

    /// <summary>Belirteçleri çözer. turkish(g): terim Türkçe mi yazılsın.</summary>
    public static string Render(string text, IReadOnlyDictionary<string, GlossaryEntry> glossary, Func<GlossaryEntry, bool> turkish)
    {
        return TokenRx().Replace(text, m =>
        {
            if (!glossary.TryGetValue(m.Groups[1].Value, out GlossaryEntry? g))
                throw new KeyNotFoundException($"Bilinmeyen terim: {m.Groups[1].Value}");
            TurkishCase c = TurkishSuffix.Parse(m.Groups[2].Success ? m.Groups[2].Value : null)
                            ?? throw new FormatException($"Bilinmeyen hal kodu: {m.Groups[2].Value}");
            bool useTr = turkish(g) && !string.IsNullOrEmpty(g.Tr) && g.Status != "çevrilmez";
            if (useTr)
                return TurkishSuffix.Inflect(g.Tr!, g.Tr!, g.TrOzelIsim, c, g.TrKok, g.TrIyelik);
            return TurkishSuffix.Inflect(g.En, g.EnOkunus ?? g.En, properNoun: true, c);
        });
    }
}
