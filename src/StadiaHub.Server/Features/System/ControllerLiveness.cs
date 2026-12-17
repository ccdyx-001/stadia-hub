using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.System;

/// <summary>
/// Single source of truth for whether a controller session is actually live.
/// A stadiacast controller entry can linger for minutes after the hotspot goes
/// away (last_seen_s grows, display still says "input"), and the ViGEm virtual
/// pad keeps producing zeroed XInput frames. Treating that as "wireless online"
/// was the false-live-data bug; every consumer (status, telemetry, UI) now
/// gates on this helper instead of trusting a stale controller count.
/// </summary>
public static class ControllerLiveness
{
    /// <summary>last_seen_s is refreshed by receiver heartbeats/input; allow a little jitter.</summary>
    public const double MaxLastSeenSeconds = 6.0;

    public static bool IsWirelessLive(ReceiverObservation receiver, HotspotObservation hotspot)
    {
        if (!receiver.Healthy || !receiver.Running || receiver.ControllerCount <= 0) return false;
        if (!string.Equals(hotspot.State, "On", StringComparison.OrdinalIgnoreCase)) return false;
        if (hotspot.ClientCount <= 0) return false;
        if (receiver.LastSeenSeconds is double seen && seen > MaxLastSeenSeconds) return false;
        return true;
    }

    /// <summary>A real USB Stadia (normal stage) is required to trust an XInput pad as wired.</summary>
    public static bool IsRealUsbStadia(DeviceObservation device) =>
        device.Present && string.Equals(device.Stage, "normal", StringComparison.OrdinalIgnoreCase);
}
