using System.Text.Json.Serialization;

namespace StadiaHub.Server.Models;

public sealed class FirmwareItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Path { get; set; } = "";
    public long Size { get; set; }
    public string? Sha256 { get; set; }
    public bool Recommended { get; set; }
    /// <summary>False when the file is absent from this runtime; UI should disable the card.</summary>
    public bool Available { get; set; }
}

/// <summary>Read-only environment report for the firmware page (no flashing capability).</summary>
public sealed class FirmwareStatusDto
{
    public bool InstalledToolsDetected { get; set; }
    public bool RuntimeExists { get; set; }
    public string FirmwareDirectory { get; set; } = "";
    public bool FirmwareDirectoryExists { get; set; }
    public int AvailableCount { get; set; }
    public int TotalCount { get; set; }
    public bool FlashingSupported { get; set; }
    public bool FlashInProgress { get; set; }
    public bool ReadOnly { get; set; } = true;
    public DiagnosticsTools Tools { get; set; } = new();
    public string Message { get; set; } = "";
    public string CheckedAt { get; set; } = "";
}

/// <summary>Tool presence map; explicit names keep acronym casing stable on the wire.</summary>
public sealed class DiagnosticsTools
{
    [JsonPropertyName("stadiacast")] public bool Stadiacast { get; set; }
    [JsonPropertyName("stadiatool")] public bool Stadiatool { get; set; }
    [JsonPropertyName("sdp")] public bool Sdp { get; set; }
    [JsonPropertyName("zadig")] public bool Zadig { get; set; }
    [JsonPropertyName("python")] public bool Python { get; set; }
    [JsonPropertyName("powershell")] public bool Powershell { get; set; }
    [JsonPropertyName("hotspotHelper")] public bool HotspotHelper { get; set; }
}
