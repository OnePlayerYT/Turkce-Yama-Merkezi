namespace LoreTR.PatchEngine;

/// <summary>
/// LoreTR'nin yazdığı her şeyin konumu (ARCHITECTURE_PROPOSAL §2, SECURITY_AND_UPDATE_PLAN §1).
/// Oyun klasörüne HİÇBİR ŞEY yazılmaz; tek istisna yoktur. Kök varsayılan olarak %LOCALAPPDATA%\LoreTR.
/// </summary>
public sealed class LoreTrPaths
{
    public string Root { get; }
    public LoreTrPaths(string? root = null) =>
        Root = Path.GetFullPath(root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoreTR"));

    public string Builds => Path.Combine(Root, "builds", "eldenring");
    public string Tools => Path.Combine(Root, "tools");
    public string Me3Dir => Path.Combine(Tools, "me3");
    public string Me3Exe => Path.Combine(Me3Dir, "bin", "me3.exe");
    public string Profiles => Path.Combine(Root, "profiles");
    public string Baselines => Path.Combine(Root, "baselines");
    public string Logs => Path.Combine(Root, "logs");
    public string State => Path.Combine(Root, "state.json");
    public string Me3Profile => Path.Combine(Root, "loretr-eldenring.me3");
    public string Launcher => Path.Combine(Root, "Elden Ring Türkçe.cmd");

}
