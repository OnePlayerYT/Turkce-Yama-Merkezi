using System.Text;
using LoreTR.GameData;
using LoreTR.GameDetection;

namespace LoreTR.PatchEngine;

/// <summary>
/// Oyun güncellemesine karşı yapı denetimi. Yama, oyunun yalnızca belirli dosyaları (msg/engus/item_dlc02.msgbnd.dcx,
/// menu_dlc02.msgbnd.dcx ve font/*/font.gfx) okuduğuna dayanır. FromSoftware bu adları ya da arşiv düzenini değiştirirse
/// yama sessizce işe yaramaz; bu denetim bunu derlemeden ÖNCE yakalayıp açık bir mesaj verir.
/// </summary>
public static class GameLayout
{
    /// <summary>Oyunun exe'sinde bulunması gereken dosya adları (ASCII ya da UTF-16).</summary>
    public static readonly string[] ExpectedNames = ["item_dlc02.msgbnd", "menu_dlc02.msgbnd", "font.gfx"];

    /// <summary>Sorun listesi; boşsa yapı bilinen düzenle uyumludur.</summary>
    public static List<string> Check(GameInstall game)
    {
        var problems = new List<string>();
        string exe = Path.Combine(game.GameDir, "eldenring.exe");
        try
        {
            byte[] bytes = File.ReadAllBytes(exe);
            foreach (string name in ExpectedNames)
                if (!Contains(bytes, Encoding.ASCII.GetBytes(name)) && !Contains(bytes, Encoding.Unicode.GetBytes(name)))
                    problems.Add($"Oyun artık '{name}' dosyasını okumuyor gibi görünüyor.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problems.Add("eldenring.exe okunamadı: " + ex.Message);
        }
        if (problems.Count > 0) return problems;

        try
        {
            var containers = MsgData.ReadOriginalContainers(game.GameDir);
            foreach (string c in new[] { "item_dlc02", "menu_dlc02" })
                if (!containers.Any(k => k.Key == c)) problems.Add($"Metin arşivi '{c}' okunamadı.");
            foreach (var (c, bytes) in containers)
            {
                int records = MsgData.Records(c, bytes).Count();
                if (records < 5000) problems.Add($"'{c}' beklenenden çok az kayıt içeriyor ({records}); arşiv düzeni değişmiş olabilir.");
            }
        }
        catch (Exception ex)
        {
            problems.Add("Metin arşivi okunamadı (şifre ya da biçim değişmiş olabilir): " + ex.Message);
        }
        return problems;
    }

    private static bool Contains(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;
}
