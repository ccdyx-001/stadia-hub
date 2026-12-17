using StadiaHub.Server.Common;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Diagnostics;

/// <summary>Assembles the read-only environment report shown on the settings page.</summary>
public sealed class DiagnosticsService
{
    private readonly RuntimePaths _paths;
    private readonly SystemProbe _system;

    public DiagnosticsService(RuntimePaths paths, SystemProbe system)
    {
        _paths = paths;
        _system = system;
    }

    public DiagnosticsDto Build()
    {
        ToolInventory tools = _paths.GetTools();
        return new DiagnosticsDto
        {
            ServerTime = AppInfo.UtcNowIso(),
            Version = AppInfo.Version,
            IsElevated = _system.IsElevated(),
            IsWindows = _system.IsWindows,
            RuntimeExists = Directory.Exists(_paths.RuntimeDir),
            XInputFound = _paths.XInputFound,
            WebRootExists = _paths.WebRootExists,
            ProcessId = Environment.ProcessId,
            UptimeSeconds = AppInfo.UptimeSeconds,
            InstalledToolsDetected = ToolReport.FirmwareToolsDetected(tools),
            Paths = new DiagnosticsPaths
            {
                RepoRoot = _paths.RepoRoot,
                WebRoot = _paths.WebRoot,
                DataDir = _paths.DataDir,
                SettingsFile = _paths.SettingsFile,
                RuntimeDir = _paths.RuntimeDir,
                RuntimeFallbackDir = _paths.RuntimeFallbackDir,
                FirmwareDir = _paths.FirmwareDisplayDir,
                HotspotHelper = _paths.HotspotHelperPath,
            },
            Tools = ToolReport.ToDto(tools),
        };
    }
}
