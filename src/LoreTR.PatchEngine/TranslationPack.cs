using System.Text.Json;
using LoreTR.Core;

namespace LoreTR.PatchEngine;

/// <summary>Paketteki tek kayıt: İngilizce metin YOK, yalnızca anahtar, kaynak özeti ve Türkçe metin.</summary>
public sealed class PackEntry
{
    public string K { get; set; } = "";
    public string H { get; set; } = "";
    public string T { get; set; } = "";
    /// <summary>taslak / incelendi / onaylandı</summary>
    public string S { get; set; } = "taslak";
}

public sealed class PackInfo
{
    public string Id { get; set; } = "";          // er-base / er-sote
    public string Version { get; set; } = "";
    public string Game { get; set; } = "eldenring";
    public string Language { get; set; } = "engus";
    /// <summary>Bu paketin oyun içinde ya da kaynak eşleşmesiyle doğrulandığı exe sürümleri.</summary>
    public List<string> GameVersions { get; set; } = [];
    public string Model { get; set; } = "";
    public string License { get; set; } = "CC BY-NC-SA 4.0";
    public string Created { get; set; } = "";
    public int Count { get; set; }
}

/// <summary>Çeviri paketi (ARCHITECTURE_PROPOSAL §3.2): pack.json + entries.jsonl.</summary>
public sealed class TranslationPack
{
    public required PackInfo Info { get; init; }
    public required Dictionary<string, PackEntry> Entries { get; init; }

    public static TranslationPack Load(string dir)
    {
        var info = JsonSerializer.Deserialize<PackInfo>(File.ReadAllText(Path.Combine(dir, "pack.json")), Json.Pretty)
                   ?? throw new InvalidDataException("pack.json okunamadı");
        var entries = Jsonl.Read<PackEntry>(Path.Combine(dir, "entries.jsonl")).ToDictionary(e => e.K);
        if (info.Count != 0 && info.Count != entries.Count)
            throw new InvalidDataException($"{info.Id}: pack.json {info.Count} kayıt diyor, entries.jsonl {entries.Count} içeriyor");
        return new TranslationPack { Info = info, Entries = entries };
    }

    public void Save(string dir)
    {
        Directory.CreateDirectory(dir);
        Info.Count = Entries.Count;
        File.WriteAllText(Path.Combine(dir, "pack.json"), JsonSerializer.Serialize(Info, Json.Pretty));
        Jsonl.Write(Path.Combine(dir, "entries.jsonl"), Entries.Values.OrderBy(e => e.K, StringComparer.Ordinal));
    }
}
