using StadiaHub.Server.Features.System;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Firmware;

public sealed class PreflightCheck
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>pass | warn | block</summary>
    public string Status { get; set; } = "warn";
    public string Detail { get; set; } = "";
}

public sealed class FirmwarePreflightDto
{
    public string Timestamp { get; set; } = "";
    public string FirmwareId { get; set; } = "";
    public string FirmwareName { get; set; } = "";
    public string FileName { get; set; } = "";
    public string? Sha256 { get; set; }
    public long Size { get; set; }
    public bool TrustedHash { get; set; }
    public DeviceObservation Device { get; set; } = new();
    public List<PreflightCheck> Checks { get; set; } = new();
    public bool CanWrite { get; set; }
    /// <summary>True only when the hardware is physically in SDP/Flashloader and every technical precondition passes. Still requires explicit user confirmations and remains experimentally unverified end-to-end.</summary>
    public bool WriteEligible { get; set; }
    public List<string> WriteBlockReasons { get; set; } = new();
    public string? KnownSerial { get; set; }
    public List<string> BlockReasons { get; set; } = new();
    public string Message { get; set; } = "";
}

/// <summary>
/// Read-only unboxing preflight. It reconciles the selected image, live PnP
/// stage / serial, installed drivers and tool inventory. It deliberately cannot
/// write: returning canWrite=false is a hard safety decision until a full
/// backup + rollback rehearsal exists.
/// </summary>
public sealed class FirmwarePreflightService
{
    private static readonly Dictionary<string, string> TrustedHashes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dual"] = "fa6e505ada18632d8a2c0a9bda8982bd20010bb62e6bb124ff17409f8ed2b5b0",
        // Archive README transposed two chars here; this is the actual file hash.
        ["wired_only"] = "666023c3d3376be07bcfdb3e1acd5471fe383d0d6caadce1bc1b2b64445d3fcb",
        ["stock"] = "4545a7bcc889b911f19409ae363586806922c1423ca519ccdb44c595c1d9c261",
    };

    private readonly FirmwareService _firmware;
    private readonly DeviceProbe _deviceProbe;
    private readonly DetectionService _detection;
    private readonly ILogger<FirmwarePreflightService> _logger;

    public FirmwarePreflightService(FirmwareService firmware, DeviceProbe deviceProbe, DetectionService detection, ILogger<FirmwarePreflightService> logger)
    {
        _firmware = firmware;
        _deviceProbe = deviceProbe;
        _detection = detection;
        _logger = logger;
    }

    public async Task<FirmwarePreflightDto?> RunAsync(string firmwareId, CancellationToken ct = default)
    {
        List<FirmwareItem> library = await _firmware.GetLibraryAsync(ct).ConfigureAwait(false);
        FirmwareItem? fw = library.FirstOrDefault(f => string.Equals(f.Id, firmwareId, StringComparison.OrdinalIgnoreCase));
        if (fw == null) return null;

        await _detection.EnsureFastAsync().ConfigureAwait(false);
        DeviceObservation device = await _deviceProbe.ReadAsync(ct, force: true).ConfigureAwait(false);
        FirmwareStatusDto status = await _firmware.GetStatusAsync(ct).ConfigureAwait(false);
        DetectionSnapshot detection = _detection.Current;
        string? knownSerial = device.Stage == "normal"
            ? device.Serial
            : (_deviceProbe.LastNormalSerial ?? device.Serial);
        bool driversOk = detection.Drivers is { Vigem: true, Hidhide: true, Vbcable: true };
        bool toolsOk = status.InstalledToolsDetected;

        bool trusted = fw.Available && !string.IsNullOrWhiteSpace(fw.Sha256) &&
                       TrustedHashes.TryGetValue(fw.Id, out string? expected) &&
                       string.Equals(expected, fw.Sha256, StringComparison.OrdinalIgnoreCase);

        var checks = new List<PreflightCheck>
        {
            new()
            {
                Id = "firmware",
                Label = "镜像完整性",
                Status = trusted ? "pass" : "block",
                Detail = trusted
                    ? $"{fw.FileName} · SHA-256 实际值与白名单一致"
                    : fw.Available ? "SHA-256 与可信白名单不一致，禁止写入" : $"镜像文件不存在：{fw.FileName}（需要 runtime\\firmware_lab；请补齐运行时后重新扫描）",
            },
            new()
            {
                Id = "device",
                Label = "设备 USB 阶段",
                Status = device.Present ? (device.Stage is "sdp" or "flashloader" ? "pass" : "warn") : "warn",
                Detail = DeviceDetail(device),
            },
            new()
            {
                Id = "serial",
                Label = "型号与序列号",
                Status = SerialStatus(knownSerial),
                Detail = SerialDetail(knownSerial),
            },
            new()
            {
                Id = "drivers",
                Label = "驱动环境",
                Status = driversOk ? "pass" : "warn",
                Detail = DriverDetail(detection.Drivers),
            },
            new()
            {
                Id = "tools",
                Label = "刷机工具链",
                Status = toolsOk ? "pass" : "warn",
                Detail = ToolDetail(status.Tools),
            },
            new()
            {
                Id = "efuse",
                Label = "永久解锁风险",
                Status = "warn",
                Detail = "全新零售手柄首次刷入需永久烧写 FIELD_RETURN eFuse；不可逆、不可回滚。",
            },
            new()
            {
                Id = "backup",
                Label = "备份与回滚",
                Status = "block",
                Detail = "完整原始 Flash 备份缺失，原厂恢复尚未在真机做回滚演练；实验性写入需显式勾选确认此风险。",
            },
        };

        var blockReasons = checks.Where(c => c.Status == "block").Select(c => c.Detail).ToList();
        var writeBlockReasons = new List<string>();
        if (!trusted) writeBlockReasons.Add("镜像不在可信白名单");
        if (!device.Present) writeBlockReasons.Add("未检测到 Stadia 设备");
        else if (device.Stage is not ("sdp" or "flashloader")) writeBlockReasons.Add("设备尚未进入 SDP / Flashloader 模式（当前：" + device.Stage + "）");
        if (SerialStatus(knownSerial) == "block") writeBlockReasons.Add("序列号为 DVT 工程机范围，禁止写入");
        if (SerialStatus(knownSerial) != "pass") writeBlockReasons.Add("未取得可确认的零售版序列号（请先在普通 USB 模式运行预检）");
        if (!driversOk) writeBlockReasons.Add(DriverDetail(detection.Drivers));
        if (!toolsOk) writeBlockReasons.Add(ToolDetail(status.Tools));
        bool writeEligible = writeBlockReasons.Count == 0;
        string message;
        if (!device.Present)
            message = "只读预检：未检测到 Stadia 设备。请用数据线连接手柄；当前不会执行任何写入。";
        else if (device.Stage is "sdp" or "flashloader")
            message = writeEligible
                ? $"只读预检：设备处于 {device.Stage.ToUpperInvariant()} 模式，技术前置满足。可进入实验性写入（仍需显式确认无完整备份 / eFuse 风险；真机全量回滚未验证）。"
                : $"只读预检：设备处于 {device.Stage.ToUpperInvariant()} 模式，但写入前置未满足：" + string.Join("；", writeBlockReasons);
        else
            message = $"只读预检：检测到 Stadia（{device.Serial ?? "序列号未知"}，普通 USB 模式）。要进入写入，请先按说明切换到 SDP 模式并重新预检；当前不会写入。";

        return new FirmwarePreflightDto
        {
            Timestamp = DateTimeOffset.Now.ToString("o"),
            FirmwareId = fw.Id,
            FirmwareName = fw.Name,
            FileName = fw.FileName,
            Sha256 = fw.Sha256,
            Size = fw.Size,
            TrustedHash = trusted,
            Device = device,
            Checks = checks,
            CanWrite = false,
            WriteEligible = writeEligible,
            WriteBlockReasons = writeBlockReasons,
            KnownSerial = knownSerial,
            BlockReasons = blockReasons,
            Message = message,
        };
    }

    private static string DeviceDetail(DeviceObservation d)
    {
        if (!d.Present) return string.IsNullOrWhiteSpace(d.Error) ? "未检测到 18D1:9400 / 1FC9:0135 / 15A2:0073 设备" : d.Error;
        return d.Stage switch
        {
            "normal" => $"普通 USB 模式（18D1:9400）· {d.Name ?? "Stadia Controller"}。刷写前需进入 SDP 模式。",
            "sdp" => $"SDP 模式（1FC9:0135）· {d.Name ?? "SE/FR Blank RT Family"}",
            "flashloader" => $"Flashloader 模式（15A2:0073）· {d.Name ?? "FREESCALE USB COMPOSITE DEVICE"}",
            _ => d.Stage,
        };
    }

    private static string SerialStatus(string? serial)
    {
        if (string.IsNullOrWhiteSpace(serial)) return "warn";
        return IsDvt(serial) ? "block" : serial.StartsWith("99", StringComparison.Ordinal) ? "pass" : "warn";
    }

    private static string SerialDetail(string? serial)
    {
        if (string.IsNullOrWhiteSpace(serial)) return "未能解析设备序列号；请确认连接的是零售版 Stadia 数据口。";
        if (IsDvt(serial)) return $"序列号 {serial} 以 91–94 开头：DVT 工程机，禁止刷入通用固件。";
        return serial.StartsWith("99", StringComparison.Ordinal)
            ? $"零售版序列号 {serial}（99 前缀）"
            : $"序列号 {serial}；无法确认是否为零售版，写入前需人工核对。";
    }

    private static bool IsDvt(string serial)
    {
        if (serial.Length < 2) return false;
        return serial.StartsWith("91", StringComparison.Ordinal) || serial.StartsWith("92", StringComparison.Ordinal) ||
               serial.StartsWith("93", StringComparison.Ordinal) || serial.StartsWith("94", StringComparison.Ordinal);
    }

    private static string DriverDetail(DriverPresence d)
    {
        var missing = new List<string>();
        if (!d.Vigem) missing.Add("ViGEmBus");
        if (!d.Hidhide) missing.Add("HidHide");
        if (!d.Vbcable) missing.Add("VB-CABLE");
        return missing.Count == 0 ? "ViGEmBus / HidHide / VB-CABLE 均已安装" : "缺少：" + string.Join("、", missing);
    }

    private static string ToolDetail(DiagnosticsTools tools)
    {
        var missing = new List<string>();
        if (!tools.Stadiatool) missing.Add("stadiatool");
        if (!tools.Sdp) missing.Add("sdp");
        if (!tools.Zadig) missing.Add("zadig");
        if (!tools.Python) missing.Add("python");
        return missing.Count == 0 ? "stadiatool / SDP / Zadig / Python 均已找到" : "缺少：" + string.Join("、", missing);
    }
}
