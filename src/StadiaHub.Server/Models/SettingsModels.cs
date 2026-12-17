namespace StadiaHub.Server.Models;

/// <summary>User preferences persisted at %LOCALAPPDATA%\StadiaHub\settings.json.</summary>
public sealed record SettingsDto
{
    public bool Animations { get; init; } = true;
    public bool DemoMode { get; init; }
    public string PreferredGamepadMode { get; init; } = "xbox";
    public int TelemetryRateHz { get; init; } = 250;
    public bool LaunchAtLogin { get; init; }
    public bool ReduceMotion { get; init; }
}
