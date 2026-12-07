using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LoreTR.GameDetection;

namespace LoreTR.App.Services;

/// <summary>Ana sayfada listelenen bir oyunun sabit bilgisi.</summary>
public sealed record GameDef(string Id, string Title, string Tagline, int SteamAppId, int? DlcAppId = null, string? DlcTitle = null);

public static class GameCatalog
{
    public static readonly GameDef EldenRing = new("eldenring", "ELDEN RING", "Shadow of the Erdtree dahil", 1245620, 2778580, "Shadow of the Erdtree");
}

/// <summary>
/// Oyun afişleri. Afiş ve banner dosyaları DAĞITILMAZ: oyuncunun kendi bilgisayarındaki Steam önbelleğinden
/// (Steam\appcache\librarycache\&lt;appid&gt;) okunur. Bulunamazsa arayüz yazı tabanlı bir yedek afiş çizer.
/// </summary>
public static class PosterService
{
    public static ImageSource? Poster(int appId) => Load(appId, "library_600x900.jpg", 560);
    public static ImageSource? Hero(int appId) => Load(appId, "library_hero.jpg", 1500);
    /// <summary>Steam mağaza başlık görseli (DLC'lerin kütüphane önbelleğinde genellikle yalnızca bu bulunur).</summary>
    public static ImageSource? Header(int appId) => Load(appId, "header.jpg", 920);

    private static ImageSource? Load(int appId, string file, int decodeWidth)
    {
        try
        {
            string? steam = GameDetector.SteamPath();
            if (steam == null) return null;
            string dir = Path.Combine(steam, "appcache", "librarycache", appId.ToString());
            if (!Directory.Exists(dir)) return null;
            string? path = Directory.EnumerateFiles(dir, file, SearchOption.AllDirectories).FirstOrDefault();
            if (path == null) return null;
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad; // dosyayı kilitlemesin
            img.DecodePixelWidth = decodeWidth;
            img.UriSource = new Uri(path);
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or UriFormatException)
        {
            return null;
        }
    }
}
