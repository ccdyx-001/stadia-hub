using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace StadiaHub.Server.Platform.Windows;

public sealed class ProxyObservation
{
    public bool Detected { get; init; }
    public string? Product { get; init; }
    public bool SystemProxyEnabled { get; init; }
    public bool TunEnabled { get; init; }
    public int MixedPort { get; init; } = 7897;
    public bool EndpointReachable { get; init; }
}

/// <summary>
/// Read-only Clash Verge / Mihomo coexistence probe:
/// registry system-proxy flags, process/config detection, live TUN adapter and
/// a TCP connect to the mixed port. It never edits proxy or network settings.
/// </summary>
public sealed class ProxyProbe
{
    private const int DefaultMixedPort = 7897;
    private static readonly TimeSpan TcpTimeout = TimeSpan.FromMilliseconds(350);

    private readonly SystemProbe _system;
    private readonly ILogger<ProxyProbe> _logger;

    public ProxyProbe(SystemProbe system, ILogger<ProxyProbe> logger)
    {
        _system = system;
        _logger = logger;
    }

    public async Task<ProxyObservation> ReadAsync(CancellationToken ct)
    {
        if (!_system.IsWindows) return new ProxyObservation();

        ProxyRegistryInfo registry = _system.ReadProxyRegistry();
        int mixedPort = ParsePort(registry.Server) ?? DefaultMixedPort;

        HashSet<string> names = _system.GetProcessNames();
        bool vergeRunning =
            names.Contains("clash-verge") ||
            names.Contains("clash-verge-service") ||
            names.Contains("clash-verge-rev") ||
            names.Contains("verge-mihomo") ||
            names.Contains("verge-mihomo-alpha");
        bool otherClashRunning =
            names.Contains("mihomo") ||
            names.Contains("clash") ||
            names.Contains("clash-meta") ||
            names.Contains("clash-win64") ||
            names.Contains("clash-core");
        bool vergeConfigPresent = ClashVergeConfigPresent();

        string? product = null;
        if (vergeRunning || vergeConfigPresent) product = "Clash Verge";
        else if (otherClashRunning) product = "Mihomo";
        bool detected = product != null;

        bool tunEnabled = _system.IsTunAdapterPresent();
        bool reachable = await TcpReachableAsync(mixedPort, ct).ConfigureAwait(false);

        return new ProxyObservation
        {
            Detected = detected,
            Product = product,
            SystemProxyEnabled = registry.Enabled,
            TunEnabled = tunEnabled,
            MixedPort = mixedPort,
            EndpointReachable = reachable,
        };
    }

    private static bool ClashVergeConfigPresent()
    {
        try
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Directory.Exists(Path.Combine(appData, "io.github.clash-verge-rev.clash-verge-rev")) ||
                   Directory.Exists(Path.Combine(localAppData, "io.github.clash-verge-rev.clash-verge-rev"));
        }
        catch { return false; }
    }

    private async Task<bool> TcpReachableAsync(int port, CancellationToken ct)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TcpTimeout);
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port, timeoutCts.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return false; }
        catch (SocketException) { return false; }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "代理端口 {Port} 可达性检测失败", port);
            return false;
        }
    }

    /// <summary>Extracts the TCP port from values like "127.0.0.1:7897" or "http=127.0.0.1:7897;https=...".</summary>
    public static int? ParsePort(string? proxyServer)
    {
        if (string.IsNullOrWhiteSpace(proxyServer)) return null;
        foreach (string part in proxyServer.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string value = part.Trim();
            int equals = value.IndexOf('=');
            if (equals >= 0) value = value[(equals + 1)..].Trim();
            int scheme = value.IndexOf("://", StringComparison.Ordinal);
            if (scheme >= 0) value = value[(scheme + 3)..];
            value = value.TrimEnd('/');
            int colon = value.LastIndexOf(':');
            if (colon < 0) continue;
            if (int.TryParse(value[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int port) &&
                port > 0 && port < 65536)
            {
                return port;
            }
        }
        return null;
    }
}
