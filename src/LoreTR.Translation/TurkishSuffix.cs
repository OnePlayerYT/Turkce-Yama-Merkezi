using System.Globalization;

namespace LoreTR.Translation;

public enum TurkishCase { Yalin, Yonelme, Belirtme, Bulunma, Ayrilma, Ilgi, Vasita }

/// <summary>
/// Türkçe hal ekleri: büyük/küçük ünlü uyumu, kaynaştırma ünsüzleri (y, n) ve ünsüz benzeşmesi (d/t).
/// İngilizce özel isimler için ek, yazılışa göre değil OKUNUŞA göre seçilir (ör. Limgrave → "limgreyv" → Limgrave'e).
/// Özel isimlerde ünsüz yumuşaması yazıya geçirilmez (TDK); cins isimlerde çok heceli ve p/ç/t/k ile bitenler yumuşar.
/// </summary>
public static class TurkishSuffix
{
    public static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private const string Vowels = "aeıioöuü", Back = "aıou", Rounded = "oöuü", Voiceless = "fstkçşhp";

    public static string Code(TurkishCase c) => c switch
    {
        TurkishCase.Yonelme => "yon", TurkishCase.Belirtme => "bel", TurkishCase.Bulunma => "bul",
        TurkishCase.Ayrilma => "ayr", TurkishCase.Ilgi => "ilg", TurkishCase.Vasita => "vas", _ => "",
    };

    public static TurkishCase? Parse(string? code) => code switch
    {
        null or "" => TurkishCase.Yalin, "yon" => TurkishCase.Yonelme, "bel" => TurkishCase.Belirtme, "bul" => TurkishCase.Bulunma,
        "ayr" => TurkishCase.Ayrilma, "ilg" => TurkishCase.Ilgi, "vas" => TurkishCase.Vasita, _ => null,
    };

    /// <summary>
    /// Okunuşa göre eki üretir (kesme işareti olmadan). pronominalN: iyelik ekiyle biten tamlamalar
    /// ("Fırtınaperde Kalesi") zamir n'si alır → Kalesi'ne / Kalesi'ni / Kalesi'nde / Kalesi'nden / Kalesi'nin.
    /// </summary>
    public static string For(string pronunciation, TurkishCase c, bool pronominalN = false)
    {
        if (c == TurkishCase.Yalin) return "";
        if (pronominalN && c != TurkishCase.Vasita)
        {
            string p = new(pronunciation.Trim().ToLower(Tr).Where(char.IsLetter).ToArray());
            char lv = p.LastOrDefault(ch => Vowels.Contains(ch));
            if (lv == '\0') lv = 'e';
            bool bk = Back.Contains(lv), rd = Rounded.Contains(lv);
            char a = bk ? 'a' : 'e';
            char i = bk ? (rd ? 'u' : 'ı') : (rd ? 'ü' : 'i');
            return c switch
            {
                TurkishCase.Yonelme => $"n{a}", TurkishCase.Belirtme => $"n{i}", TurkishCase.Bulunma => $"nd{a}",
                TurkishCase.Ayrilma => $"nd{a}n", TurkishCase.Ilgi => $"n{i}n", _ => "",
            };
        }
        string w = new(pronunciation.Trim().ToLower(Tr).Where(char.IsLetter).ToArray());
        if (w.Length == 0) throw new ArgumentException("Okunuş boş");
        char last = w[^1];
        char lastVowel = w.LastOrDefault(ch => Vowels.Contains(ch));
        if (lastVowel == '\0') lastVowel = 'e';   // ünlüsüz kısaltmalar: ince varsay
        bool back = Back.Contains(lastVowel), rounded = Rounded.Contains(lastVowel);
        bool endsVowel = Vowels.Contains(last), hard = Voiceless.Contains(last);
        char a2 = back ? 'a' : 'e';
        char i4 = back ? (rounded ? 'u' : 'ı') : (rounded ? 'ü' : 'i');
        char d = hard ? 't' : 'd';
        return c switch
        {
            TurkishCase.Yonelme => (endsVowel ? "y" : "") + a2,
            TurkishCase.Belirtme => (endsVowel ? "y" : "") + i4,
            TurkishCase.Bulunma => $"{d}{a2}",
            TurkishCase.Ayrilma => $"{d}{a2}n",
            TurkishCase.Ilgi => (endsVowel ? "n" : "") + i4 + "n",
            TurkishCase.Vasita => (endsVowel ? "y" : "") + "l" + a2,
            _ => "",
        };
    }

    /// <summary>
    /// Bir terim biçimini hal ekiyle yazar. Özel isimde: "Biçim'ek". Cins isimde: kök + ek (yumuşama uygulanır).
    /// </summary>
    public static string Inflect(string form, string pronunciation, bool properNoun, TurkishCase c, string? stem = null, bool pronominalN = false)
    {
        if (c == TurkishCase.Yalin) return form;
        string suffix = For(pronunciation, c, pronominalN);
        if (properNoun) return form + "'" + suffix;
        bool suffixStartsWithVowel = Vowels.Contains(suffix[0]);
        string root = stem ?? (suffixStartsWithVowel ? Soften(form) : form);
        return root + suffix;
    }

    /// <summary>Çok heceli cins isimlerde sondaki p/ç/t/k yumuşar (kitap→kitab-, ağaç→ağac-, çiçek→çiçeğ-).</summary>
    public static string Soften(string word)
    {
        if (word.Length < 2) return word;
        int syllables = word.ToLower(Tr).Count(ch => Vowels.Contains(ch));
        if (syllables < 2) return word;
        char last = word[^1];
        char? soft = last switch { 'p' => 'b', 'ç' => 'c', 't' => 'd', 'k' => word[^2] == 'n' ? 'g' : 'ğ', _ => null };
        return soft == null ? word : word[..^1] + soft;
    }

    /// <summary>Türkçe kurala göre büyük harf (i → İ, ı → I).</summary>
    public static string Upper(string s) => s.ToUpper(Tr);
}
