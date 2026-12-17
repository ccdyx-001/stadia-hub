using System.Text.Json;
using StadiaHub.Server.Configuration;

namespace StadiaHub.Server.Platform.Windows;

public sealed class HotspotObservation
{
    public bool Supported { get; init; }
    public string State { get; init; } = "Off";
    public string Ssid { get; init; } = "CCDYX";
    public string Band { get; init; } = "5GHz";
    public int ClientCount { get; init; }
    public string? Ip { get; init; }
    /// <summary>True only when the helper answered; lets the cache keep the last known state on transient failures.</summary>
    public bool Observed { get; init; }

    public static HotspotObservation Unobserved(bool supported) => new() { Supported = supported };
}

/// <summary>
/// Read-only Windows Mobile Hotspot probe. Invokes the existing helper
/// <c>tools\experiments\hotspot.ps1 -Action status</c> (never start/stop) with
/// a strict timeout and maps its WinRT output to the public status contract.
/// </summary>
public sealed class HotspotProbe
{
    private static readonly TimeSpan HelperTimeout = TimeSpan.FromMilliseconds(3500);
    private readonly RuntimePaths _paths;
    private readonly SystemProbe _system;
    private readonly PowerShellProbe _powerShell;
    private readonly ILogger<HotspotProbe> _logger;

    public HotspotProbe(RuntimePaths paths, SystemProbe system, PowerShellProbe powerShell, ILogger<HotspotProbe> logger)
    {
        _paths = paths;
        _system = system;
        _powerShell = powerShell;
        _logger = logger;
    }

    public async Task<HotspotObservation> ReadAsync(CancellationToken ct)
    {
        bool wifiPresent = _system.HasWifiAdapter();
        HotspotObservation fallback = HotspotObservation.Unobserved(wifiPresent);
        if (!_powerShell.IsAvailable || !File.Exists(_paths.HotspotHelperPath)) return fallback;

        PowerShellResult result = await _powerShell.RunFileAsync(
            _paths.HotspotHelperPath,
            new[] { "-Action", "status" },
            HelperTimeout,
            ct).ConfigureAwait(false);
        if (!result.Success) return fallback;

        string json = ExtractJsonObject(result.StdOut);
        if (json.Length == 0) return fallback;

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return fallback;

            string rawState = GetString(root, "state") ?? "Off";
            string state = rawState switch
            {
                "On" => "On",
                "Off" => "Off",
                "InTransition" => "InTransition",
                "Unknown" => "Unknown",
                _ => "Off",
            };
            string ssid = GetString(root, "ssid") ?? "";
            if (string.IsNullOrWhiteSpace(ssid)) ssid = "CCDYX";
            string band = NormalizeBand(GetString(root, "band"));
            int clientCount = 0;
            if (root.TryGetProperty("clientCount", out JsonElement clientElement) &&
                clientElement.ValueKind == JsonValueKind.Number && clientElement.TryGetInt32(out int clients))
            {
                clientCount = Math.Max(0, clients);
            }

            string? ip = state == "On" ? _system.ReadSharedAccessScopeAddress() : null;
            return new HotspotObservation
            {
                Supported = true,
                State = state,
                Ssid = ssid,
                Band = band,
                ClientCount = clientCount,
                Ip = ip,
                Observed = true,
            };
        }
        catch (JsonException ex)
        {
            _logger.LogDebug(ex, "无法解析热点状态输出");
            return fallback;
        }
    }

    private static string? GetString(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out JsonElement element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;
    }

    private static string NormalizeBand(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "5GHz";
        return raw.Trim() switch
        {
            "FiveGigahertz" or "5GHz" or "5Ghz" or "5ghz" => "5GHz",
            "TwoPointFourGigahertz" or "2.4GHz" or "2.4Ghz" or "2.4ghz" => "2.4GHz",
            _ => raw.Trim(),
        };
    }

    private static string ExtractJsonObject(string output)
    {
        int first = output.IndexOf('{');
        int last = output.LastIndexOf('}');
        if (first < 0 || last <= first) return "";
        return output[first..(last + 1)];
    }
}
