using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using StadiaHub.Server.Configuration;

namespace StadiaHub.Server.Platform.Windows;

/// <summary>Stage of a connected Stadia Controller as exposed by Windows PnP.</summary>
public sealed class DeviceObservation
{
    /// <summary>normal | sdp | flashloader | none</summary>
    public string Stage { get; set; } = "none";
    public bool Present { get; set; }
    public string? Serial { get; set; }
    public string? Name { get; set; }
    public List<string> InstanceIds { get; set; } = new();
    public string? Error { get; set; }
    public string CheckedAt { get; set; } = "";
}

/// <summary>
/// Read-only SetupAPI PnP stage probe for the three Stadia USB modes
/// (18D1:9400 normal, 1FC9:0135 SDP, 15A2:0073 Flashloader). Native enumeration
/// takes milliseconds; shelling out to Get-PnpDevice / CIM took 30+ seconds on
/// this machine and would block the device panel. It never writes to the device.
/// </summary>
public sealed class DeviceProbe
{
    private const uint DigcfPresent = 0x00000002;
    private const uint DigcfAllClasses = 0x00000004;
    private const uint SpdrpDeviceDesc = 0x00000000;
    private const uint SpdrpFriendlyName = 0x0000000C;
    private static readonly Regex StadiaPattern = new(
        "VID_18D1&PID_9400|VID_1FC9&PID_0135|VID_15A2&PID_0073",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly ILogger<DeviceProbe> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile DeviceObservation _cached = new();
    private DateTime _cacheAt = DateTime.MinValue;

    public DeviceProbe(ILogger<DeviceProbe> logger) => _logger = logger;

    /// <summary>Last SetupAPI observation (refreshed by ReadAsync callers; never throws).</summary>
    public DeviceObservation LatestCached => _cached;

    /// <summary>
    /// Last serial observed in normal USB mode. SDP / Flashloader enumerations
    /// do not expose the retail serial, so the flash confirmation compares the
    /// user's input against this pre-SDP value captured by preflight.
    /// </summary>
    public string? LastNormalSerial { get; private set; }

    public async Task<DeviceObservation> ReadAsync(CancellationToken ct = default, bool force = false)
    {
        if (!force && DateTime.UtcNow - _cacheAt < TimeSpan.FromSeconds(2.5))
            return Clone(_cached);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!force && DateTime.UtcNow - _cacheAt < TimeSpan.FromSeconds(2.5)) return Clone(_cached);
            var result = new DeviceObservation { CheckedAt = DateTimeOffset.Now.ToString("o") };
            if (!OperatingSystem.IsWindows())
            {
                result.Error = "设备探测仅支持 Windows";
            }
            else
            {
                try
                {
                    List<PnpRow> rows = EnumeratePresentStadia();
                    Fill(result, rows);
                    if (result is { Stage: "normal", Serial: { Length: > 0 } serial })
                        LastNormalSerial = serial;
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "SetupAPI 设备枚举失败");
                    result.Error = "设备探测失败";
                }
            }
            _cached = result;
            _cacheAt = DateTime.UtcNow;
            return Clone(result);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static List<PnpRow> EnumeratePresentStadia()
    {
        var rows = new List<PnpRow>();
        if (!OperatingSystem.IsWindows()) return rows;
        IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, DigcfPresent | DigcfAllClasses);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return rows;
        try
        {
            var data = new SpDevInfoData { cbSize = (uint)Marshal.SizeOf<SpDevInfoData>() };
            for (uint index = 0; SetupDiEnumDeviceInfo(set, index, ref data); index++)
            {
                var id = new StringBuilder(512);
                if (!SetupDiGetDeviceInstanceId(set, ref data, id, id.Capacity, out _)) continue;
                string instanceId = id.ToString();
                if (!StadiaPattern.IsMatch(instanceId)) continue;
                string name = GetStringProperty(set, ref data, SpdrpFriendlyName)
                              ?? GetStringProperty(set, ref data, SpdrpDeviceDesc)
                              ?? "";
                rows.Add(new PnpRow { InstanceId = instanceId, Name = name });
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return rows;
    }

    private static string? GetStringProperty(IntPtr set, ref SpDevInfoData data, uint property)
    {
        try
        {
            byte[] buffer = new byte[1024];
            if (!SetupDiGetDeviceRegistryProperty(set, ref data, property, out uint type, buffer, (uint)buffer.Length, out _))
                return null;
            // REG_SZ = 1, REG_MULTI_SZ = 7 (both UTF-16LE; stop at first NUL)
            if (type is not (1 or 7)) return null;
            string value = Encoding.Unicode.GetString(buffer);
            int nul = value.IndexOf('\0');
            return nul >= 0 ? value[..nul] : value;
        }
        catch { return null; }
    }

    private static void Fill(DeviceObservation result, List<PnpRow> rows)
    {
        result.InstanceIds = rows.Select(r => r.InstanceId).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        if (rows.Count == 0) return;
        PnpRow? flash = rows.FirstOrDefault(r => r.InstanceId.Contains("VID_15A2&PID_0073", StringComparison.OrdinalIgnoreCase));
        PnpRow? sdp = rows.FirstOrDefault(r => r.InstanceId.Contains("VID_1FC9&PID_0135", StringComparison.OrdinalIgnoreCase));
        PnpRow? normal = rows.FirstOrDefault(r => r.InstanceId.Contains("VID_18D1&PID_9400", StringComparison.OrdinalIgnoreCase) &&
                                                   r.InstanceId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase) &&
                                                   !r.InstanceId.Contains("&MI_", StringComparison.OrdinalIgnoreCase));
        normal ??= rows.FirstOrDefault(r => r.InstanceId.Contains("VID_18D1&PID_9400", StringComparison.OrdinalIgnoreCase));
        PnpRow? chosen = flash ?? sdp ?? normal;
        if (chosen == null) return;
        result.Present = true;
        result.Stage = flash != null ? "flashloader" : sdp != null ? "sdp" : "normal";
        result.Name = rows.FirstOrDefault(r => r.Name.Contains("Stadia", StringComparison.OrdinalIgnoreCase))?.Name ?? chosen.Name;
        result.Serial = ExtractSerial(chosen.InstanceId);
    }

    private static string? ExtractSerial(string instanceId)
    {
        string[] parts = instanceId.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return null;
        string candidate = parts[^1].Trim();
        if (candidate.Length is < 4 or > 48 || candidate.Contains('&')) return null;
        // Composite interface instances end in hashes such as 8&D51B...; only
        // accept the parent USB instance's serial-like suffix.
        return Regex.IsMatch(candidate, @"^[A-Za-z0-9._-]+$") ? candidate : null;
    }

    private static DeviceObservation Clone(DeviceObservation s) => new()
    {
        Stage = s.Stage, Present = s.Present, Serial = s.Serial, Name = s.Name,
        InstanceIds = new List<string>(s.InstanceIds), Error = s.Error, CheckedAt = s.CheckedAt,
    };

    private sealed class PnpRow
    {
        public string Name { get; set; } = "";
        public string InstanceId { get; set; } = "";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevInfoData
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SpDevInfoData deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstanceId(IntPtr deviceInfoSet, ref SpDevInfoData deviceInfoData, StringBuilder deviceInstanceId, int deviceInstanceIdSize, out int requiredSize);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr deviceInfoSet, ref SpDevInfoData deviceInfoData, uint property, out uint propertyRegDataType, byte[]? propertyBuffer, uint propertyBufferSize, out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);
}
