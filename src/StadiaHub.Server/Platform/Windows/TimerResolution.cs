using System.Runtime.InteropServices;

namespace StadiaHub.Server.Platform.Windows;

/// <summary>
/// Requests 1 ms timer resolution while the 250 Hz sampler is active. Without
/// this Windows' default 15.6 ms tick makes a 4 ms sleep loop collapse to ~64 Hz.
/// The request is always released when sampling goes idle or the service stops.
/// </summary>
internal static class TimerResolution
{
    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod", SetLastError = true)]
    private static extern uint TimeBeginPeriod(uint periodMilliseconds);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod", SetLastError = true)]
    private static extern uint TimeEndPeriod(uint periodMilliseconds);

    public static bool TryBegin(uint milliseconds)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { return TimeBeginPeriod(milliseconds) == 0; }
        catch (Exception) { return false; }
    }

    public static void End(uint milliseconds)
    {
        if (!OperatingSystem.IsWindows()) return;
        try { TimeEndPeriod(milliseconds); }
        catch (Exception) { /* best effort */ }
    }
}
