using System.Text.Json.Serialization;

namespace LoreTR.Updates;

/// <summary>İmzalı güncelleme manifesti (SECURITY_AND_UPDATE_PLAN §5.1). İstemci bunu imza doğrulandıktan SONRA ayrıştırır.</summary>
public sealed class UpdateManifest
{
    public int SchemaVersion { get; set; } = 1;
    /// <summary>Yalnızca artar; küçük ya da eşit seq'li yeni manifest reddedilir (geri sarma saldırısı).</summary>
    public long Seq { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    /// <summary>Geçmişse yeni manifest reddedilir (dondurma saldırısı); kurulu paketler çalışmaya devam eder.</summary>
    public DateTimeOffset Expires { get; set; }
    public string MinAppVersion { get; set; } = "0.0.0";
    public List<KnownGameVersion> KnownGameVersions { get; set; } = [];
    public List<PackRelease> Packs { get; set; } = [];
    public List<ToolRelease> Tools { get; set; } = [];
    public AppRelease? App { get; set; }
    /// <summary>İptal edilmiş anahtar kimlikleri (anahtar ele geçirilirse; asıl iptal uygulama güncellemesiyle gelir).</summary>
    public List<string> RevokedKeys { get; set; } = [];
}

public sealed class KnownGameVersion
{
    public string ExeFileVersion { get; set; } = "";
    public string? ExeSha256 { get; set; }
    public string Label { get; set; } = "";
}

public sealed class PackRelease
{
    public string Id { get; set; } = "";
    public string Version { get; set; } = "";
    public string Title { get; set; } = "";
    public string Changelog { get; set; } = "";
    public string Url { get; set; } = "";
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
    public List<string> GameVersions { get; set; } = [];
    /// <summary>ör. { "er-base": ">=1.4.0" }</summary>
    public Dictionary<string, string> Requires { get; set; } = [];
}

/// <summary>Üçüncü taraf araç (me3). Resmî kaynaktan indirilir; SHA-256 bu imzalı manifestte sabitlenir (D-04).</summary>
public sealed class ToolRelease
{
    public string Id { get; set; } = "";
    public string Version { get; set; } = "";
    public string Url { get; set; } = "";
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
    /// <summary>Zip içindeki ana çalıştırılabilir dosya, ör. "bin/me3.exe".</summary>
    public string Exe { get; set; } = "";
    public string License { get; set; } = "";
}

public sealed class AppRelease
{
    public string Version { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Url { get; set; } = "";
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
    [JsonIgnore] public bool IsNewerThanCurrent { get; set; }
}

/// <summary>Basit anlamsal sürüm karşılaştırması: "1.4.0" &gt; "1.4.0-taslak" &gt; "1.3.9".</summary>
public static class SemVer
{
    public static int Compare(string a, string b)
    {
        static (int[] Nums, string Pre) P(string v)
        {
            int dash = v.IndexOf('-');
            string core = dash < 0 ? v : v[..dash], pre = dash < 0 ? "" : v[(dash + 1)..];
            var nums = core.Split('.').Select(x => int.TryParse(x, out int n) ? n : 0).ToArray();
            return (nums, pre);
        }
        var (na, pa) = P(a.Trim().TrimStart('v'));
        var (nb, pb) = P(b.Trim().TrimStart('v'));
        for (int i = 0; i < Math.Max(na.Length, nb.Length); i++)
        {
            int x = i < na.Length ? na[i] : 0, y = i < nb.Length ? nb[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        if (pa == pb) return 0;
        if (pa == "") return 1;
        if (pb == "") return -1;
        return string.CompareOrdinal(pa, pb);
    }

    /// <summary>"&gt;=1.4.0" biçimli koşul.</summary>
    public static bool Satisfies(string version, string requirement)
    {
        string r = requirement.Trim();
        if (r.StartsWith(">=")) return Compare(version, r[2..]) >= 0;
        if (r.StartsWith('>')) return Compare(version, r[1..]) > 0;
        if (r.StartsWith("==")) return Compare(version, r[2..]) == 0;
        return Compare(version, r) >= 0;
    }
}
