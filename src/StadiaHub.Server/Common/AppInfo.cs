using System.Diagnostics;
using System.Globalization;

namespace StadiaHub.Server.Common;

/// <summary>Static identity and clock helpers shared by every feature module.</summary>
public static class AppInfo
{
    public const string Version = "0.5.2";
    public const string ServiceName = "StadiaHub.Server";
    public const string ControllerName = "Stadia Controller";

    private static readonly long StartedAt = Stopwatch.GetTimestamp();

    public static double UptimeSeconds =>
        Math.Round((Stopwatch.GetTimestamp() - StartedAt) / (double)Stopwatch.Frequency, 1);

    /// <summary>UTC ISO-8601 timestamp, e.g. 2026-12-17T15:00:00.1234567Z.</summary>
    public static string UtcNowIso() => DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    public static long UnixMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
