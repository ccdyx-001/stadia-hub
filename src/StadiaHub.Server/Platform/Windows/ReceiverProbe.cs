using System.Net.Http;
using System.Text.Json;
using StadiaHub.Server.Configuration;

namespace StadiaHub.Server.Platform.Windows;

public sealed class ReceiverObservation
{
    public bool Installed { get; init; }
    public bool Running { get; init; }
    public bool Healthy { get; init; }
    public string? Version { get; init; }
    public int? Pid { get; init; }
    public int Port { get; init; } = 8008;
    public int GamepadCount { get; init; }
    public int ControllerCount { get; init; }
    public string? AdvertiseIp { get; init; }
    /// <summary>Battery percent reported by the wireless controller (session.display.battery_percent), if present.</summary>
    public int? BatteryPercent { get; init; }
    /// <summary>Seconds since the receiver last saw the controller (controllers.c0.last_seen_s).</summary>
    public double? LastSeenSeconds { get; init; }
    public bool Observed { get; init; }
}

/// <summary>
/// Read-only stadiacast receiver probe: installed files, running process, and
/// a short-timeout HTTP GET of <c>http://127.0.0.1:8008/_status</c>.
/// System proxies are bypassed explicitly so loopback checks stay direct.
/// </summary>
public sealed class ReceiverProbe : IDisposable
{
    private const string StatusUrl = "http://127.0.0.1:8008/_status";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMilliseconds(700);

    private readonly RuntimePaths _paths;
    private readonly SystemProbe _system;
    private readonly ILogger<ReceiverProbe> _logger;
    private readonly HttpClient _http;

    public ReceiverProbe(RuntimePaths paths, SystemProbe system, ILogger<ReceiverProbe> logger)
    {
        _paths = paths;
        _system = system;
        _logger = logger;
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromMilliseconds(350),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        };
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public async Task<ReceiverObservation> ReadAsync(CancellationToken ct)
    {
        string? exe = _paths.StadiaCastExe;
        bool installed = exe != null && File.Exists(exe);
        int? pid = _system.FindProcessId("stadiacast");
        bool running = pid.HasValue;
        string? version = _paths.StadiaCastVersion;
        bool healthy = false;
        int gamepadCount = 0;
        int controllerCount = 0;
        string? advertiseIp = null;
        int? batteryPercent = null;
        double? lastSeenSeconds = null;

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(RequestTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, StatusUrl);
            using HttpResponseMessage response = await _http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                string body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                healthy = true;
                running = true;
                ParseStatus(body, ref version, ref gamepadCount, ref controllerCount, ref advertiseIp, ref batteryPercent, ref lastSeenSeconds);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            // 700 ms budget exhausted; the receiver may simply be starting up.
        }
        catch (HttpRequestException)
        {
            // Nothing is listening (or the port is blocked): healthy stays false.
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "读取 stadiacast /_status 失败");
        }

        return new ReceiverObservation
        {
            Installed = installed,
            Running = running,
            Healthy = healthy,
            Version = version,
            Pid = pid,
            Port = 8008,
            GamepadCount = gamepadCount,
            ControllerCount = controllerCount,
            AdvertiseIp = advertiseIp,
            BatteryPercent = batteryPercent,
            LastSeenSeconds = lastSeenSeconds,
            Observed = true,
        };
    }

    private static void ParseStatus(string body, ref string? version, ref int gamepadCount, ref int controllerCount, ref string? advertiseIp, ref int? batteryPercent, ref double? lastSeenSeconds)
    {
        if (string.IsNullOrWhiteSpace(body)) return;
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;

            if (root.TryGetProperty("version", out JsonElement versionElement) &&
                versionElement.ValueKind == JsonValueKind.String)
            {
                string? parsed = versionElement.GetString();
                if (!string.IsNullOrWhiteSpace(parsed)) version = parsed.Trim();
            }

            if (root.TryGetProperty("gamepads", out JsonElement pads)) gamepadCount = CountEntries(pads);
            if (root.TryGetProperty("controllers", out JsonElement controllers)) controllerCount = CountEntries(controllers);
            if (controllers.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty controller in controllers.EnumerateObject())
                {
                    if (controller.Value.ValueKind != JsonValueKind.Object) continue;
                    if (lastSeenSeconds == null &&
                        controller.Value.TryGetProperty("last_seen_s", out JsonElement lastSeen) &&
                        lastSeen.ValueKind == JsonValueKind.Number && lastSeen.TryGetDouble(out double lastSeenValue))
                        lastSeenSeconds = lastSeenValue;
                    if (batteryPercent == null &&
                        controller.Value.TryGetProperty("session", out JsonElement session) &&
                        session.ValueKind == JsonValueKind.Object &&
                        session.TryGetProperty("display", out JsonElement display) &&
                        display.ValueKind == JsonValueKind.Object &&
                        display.TryGetProperty("battery_percent", out JsonElement battery) &&
                        battery.TryGetInt32(out int percent) && percent is >= 0 and <= 100)
                    {
                        batteryPercent = percent;
                    }
                    if (lastSeenSeconds != null && batteryPercent != null) break;
                }
            }
            if (root.TryGetProperty("advertise_ip", out JsonElement advertiseEl) && advertiseEl.ValueKind == JsonValueKind.String)
                advertiseIp = advertiseEl.GetString();
        }
        catch (JsonException)
        {
            // HTTP success is the health signal; an unfamiliar body is still healthy.
        }
    }

    /// <summary>
    /// stadiacast v1.4.0 returns {"controllers": {...}, "gamepads": {...}} as
    /// objects keyed by id, while older/newer builds may use arrays or a count.
    /// Count all three shapes so "wireless" is only shown when a real wireless
    /// controller exists (not merely because the receiver is running).
    /// </summary>
    private static int CountEntries(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => value.GetArrayLength(),
        JsonValueKind.Object => value.EnumerateObject().Count(),
        JsonValueKind.Number when value.TryGetInt32(out int n) => Math.Max(0, n),
        _ => 0,
    };

    public void Dispose() => _http.Dispose();
}
