using StadiaHub.Server.Common;

namespace StadiaHub.Server.Models;

// These DTOs mirror the public API contract (camelCase on the wire). They are
// deliberately plain data objects so detection logic stays decoupled from JSON.

public sealed class StatusDto
{
    public string Timestamp { get; set; } = "";
    public string Version { get; set; } = AppInfo.Version;
    public bool Demo { get; set; }
    public ControllerStatus Controller { get; set; } = new();
    public LinkStatus Link { get; set; } = new();
    public ProxyStatus Proxy { get; set; } = new();
    public DriversStatus Drivers { get; set; } = new();
    public List<FeatureStatus> Features { get; set; } = new();
}

public sealed class ControllerStatus
{
    public bool Connected { get; set; }
    public string Source { get; set; } = "none";
    public int? Slot { get; set; }
    public string Name { get; set; } = AppInfo.ControllerName;
    public string? Serial { get; set; }
    public int? BatteryPercent { get; set; }
    public bool? Charging { get; set; }
    public string? Firmware { get; set; }
}

public sealed class LinkStatus
{
    public string Mode { get; set; } = "offline";
    public ReceiverStatus Receiver { get; set; } = new();
    public HotspotStatus Hotspot { get; set; } = new();
    public VirtualGamepadStatus VirtualGamepad { get; set; } = new();
    public WiredBridgeStatus WiredBridge { get; set; } = new();
}

public sealed class WiredBridgeStatus
{
    public bool Running { get; set; }
    public int? Pid { get; set; }
    public string Mode { get; set; } = "xbox";
    public WiredHidRateStatus HidRate { get; set; } = new();
}

/// <summary>Live raw-HID report statistics published by the patched wired bridge.</summary>
public sealed class WiredHidRateStatus
{
    public bool Live { get; set; }
    public int? ParentPid { get; set; }
    public double? ObservedHz { get; set; }
    public int? WindowReports { get; set; }
    public double? WindowMs { get; set; }
    public double? MedianMs { get; set; }
    public double? P95Ms { get; set; }
    public double? MinMs { get; set; }
    public double? MaxMs { get; set; }
    public long? TotalReports { get; set; }
    public string? State { get; set; }
    public string? UpdatedAt { get; set; }
    public double? AgeSeconds { get; set; }
}

public sealed class ReceiverStatus
{
    public bool Installed { get; set; }
    public bool Running { get; set; }
    public bool Healthy { get; set; }
    public string? Version { get; set; }
    public int? Pid { get; set; }
    public int Port { get; set; } = 8008;
    public int GamepadCount { get; set; }
    public int ControllerCount { get; set; }
}

public sealed class HotspotStatus
{
    public bool Supported { get; set; }
    public string State { get; set; } = "Off";
    public string Ssid { get; set; } = "CCDYX";
    public string Band { get; set; } = "5GHz";
    public int ClientCount { get; set; }
    public string? Ip { get; set; }
}

public sealed class VirtualGamepadStatus
{
    public int? Slot { get; set; }
    public bool Present { get; set; }
}

public sealed class ProxyStatus
{
    public bool Detected { get; set; }
    public string? Product { get; set; }
    public bool SystemProxyEnabled { get; set; }
    public bool TunEnabled { get; set; }
    public int MixedPort { get; set; } = 7897;
    public bool EndpointReachable { get; set; }
    public ProxyGuardStatus Guard { get; set; } = new();
}

public sealed class ProxyGuardStatus
{
    public string State { get; set; } = "standby";
    public bool Active { get; set; }
    public bool PausedTun { get; set; }
    public string Message { get; set; } = "等待检测";
}

public sealed class DriversStatus
{
    public bool Vigem { get; set; }
    public bool Hidhide { get; set; }
    public bool Vbcable { get; set; }
}

public sealed class FeatureStatus
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string State { get; set; } = "";
    public string Detail { get; set; } = "";
}
