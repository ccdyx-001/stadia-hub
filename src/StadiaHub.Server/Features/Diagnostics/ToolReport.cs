using StadiaHub.Server.Configuration;
using StadiaHub.Server.Models;

namespace StadiaHub.Server.Features.Diagnostics;

/// <summary>Maps the filesystem tool inventory onto the public JSON shape.</summary>
public static class ToolReport
{
    public static bool FirmwareToolsDetected(ToolInventory tools) =>
        tools.Stadiatool && tools.Sdp && tools.Zadig && tools.Python;

    public static DiagnosticsTools ToDto(ToolInventory tools) => new()
    {
        Stadiacast = tools.Stadiacast,
        Stadiatool = tools.Stadiatool,
        Sdp = tools.Sdp,
        Zadig = tools.Zadig,
        Python = tools.Python,
        Powershell = tools.Powershell,
        HotspotHelper = tools.HotspotHelper,
    };
}
