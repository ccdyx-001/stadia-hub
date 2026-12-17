using System.Text.Json.Serialization;

namespace StadiaHub.Server.Models;

public sealed class DiagnosticsDto
{
    public string ServerTime { get; set; } = "";
    public string Version { get; set; } = "";
    public bool IsElevated { get; set; }
    public bool IsWindows { get; set; }
    public bool RuntimeExists { get; set; }
    [JsonPropertyName("xinputFound")] public bool XInputFound { get; set; }
    public bool WebRootExists { get; set; }
    public int ProcessId { get; set; }
    public double UptimeSeconds { get; set; }
    public bool InstalledToolsDetected { get; set; }
    public DiagnosticsPaths Paths { get; set; } = new();
    public DiagnosticsTools Tools { get; set; } = new();
}

public sealed class DiagnosticsPaths
{
    public string RepoRoot { get; set; } = "";
    public string WebRoot { get; set; } = "";
    public string DataDir { get; set; } = "";
    public string SettingsFile { get; set; } = "";
    public string RuntimeDir { get; set; } = "";
    public string RuntimeFallbackDir { get; set; } = "";
    public string FirmwareDir { get; set; } = "";
    public string HotspotHelper { get; set; } = "";
}

public sealed class HealthDto
{
    public string Status { get; set; } = "ok";
    public string Service { get; set; } = "StadiaHub.Server";
    public string Version { get; set; } = "";
    public string Timestamp { get; set; } = "";
    public bool Demo { get; set; }
    public double UptimeSeconds { get; set; }
}

public sealed class DemoStateDto
{
    public bool Enabled { get; set; }
}

public sealed class DemoToggleResponse
{
    public bool Enabled { get; set; }
    public string Message { get; set; } = "";
}

public sealed class ApiMessageDto
{
    public bool Ok { get; set; } = true;
    public string Message { get; set; } = "";
}

public sealed class ApiErrorDto
{
    public string Error { get; set; } = "error";
    public string Message { get; set; } = "";
}
