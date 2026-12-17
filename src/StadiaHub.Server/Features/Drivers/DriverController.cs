using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Drivers;

public sealed class DriverStatusDto
{
    public bool Vigem { get; set; }
    public bool Hidhide { get; set; }
    public bool Vbcable { get; set; }
    public bool AllReady { get; set; }
    public List<string> Missing { get; set; } = new();
    public bool InstallersAvailable { get; set; }
    public List<string> MissingInstallers { get; set; } = new();
    public bool HelperAvailable { get; set; }
    public bool Installing { get; set; }
    public string? LastMessage { get; set; }
    public JsonElement? LastResult { get; set; }
    public string RuntimeRoot { get; set; } = "";
    public string? Error { get; set; }
}

public sealed record DriverOperationResult(bool Ok, int StatusCode, string Message, string? Detail = null);

/// <summary>
/// Opt-in driver setup. Read-only presence detection stays in SystemProbe; this
/// controller only starts the elevated, Hub-managed bootstrap script for missing
/// drivers (no autostart, no shortcuts, no Stadia process launches). When every
/// driver is already present it is a pure no-op that needs no UAC.
/// </summary>
public sealed class DriverController
{
    private readonly RuntimePaths _paths;
    private readonly DetectionService _detection;
    private readonly ILogger<DriverController> _logger;
    private readonly object _lock = new();
    private bool _installing;
    private DateTime _installStartedUtc;
    private JsonElement? _lastResult;
    private string? _lastMessage;

    public DriverController(RuntimePaths paths, DetectionService detection, ILogger<DriverController> logger)
    {
        _paths = paths;
        _detection = detection;
        _logger = logger;
    }

    private string ResultPath => Path.Combine(_paths.DataDir, "logs", "drivers-install-result.json");
    private string RuntimeRoot => _paths.RuntimeSearchDirs.FirstOrDefault(Directory.Exists) ?? _paths.RuntimeDir;

    public async Task<DriverStatusDto> GetStatusAsync(CancellationToken ct = default)
    {
        await _detection.EnsureFastAsync().ConfigureAwait(false);
        await ObserveResultAsync(ct, refreshDetection: true).ConfigureAwait(false);
        DriverPresence d = _detection.Current.Drivers;
        var missing = new List<string>();
        if (!d.Vigem) missing.Add("ViGEmBus");
        if (!d.Hidhide) missing.Add("HidHide");
        if (!d.Vbcable) missing.Add("VB-CABLE");
        var missingInstallers = new List<string>();
        foreach ((string name, string path) in InstallerPaths())
        {
            if (!File.Exists(path)) missingInstallers.Add(name);
        }
        bool installing;
        JsonElement? last;
        string? message;
        lock (_lock)
        {
            installing = _installing;
            last = _lastResult;
            message = _lastMessage;
        }
        return new DriverStatusDto
        {
            Vigem = d.Vigem,
            Hidhide = d.Hidhide,
            Vbcable = d.Vbcable,
            AllReady = missing.Count == 0,
            Missing = missing,
            InstallersAvailable = missingInstallers.Count == 0,
            MissingInstallers = missingInstallers,
            HelperAvailable = File.Exists(HelperPath),
            Installing = installing,
            LastMessage = message,
            LastResult = last,
            RuntimeRoot = RuntimeRoot,
            Error = missing.Count > 0 && missingInstallers.Count > 0
                ? "缺少驱动安装器，无法自动补齐：" + string.Join("、", missingInstallers)
                : null,
        };
    }

    public async Task<DriverOperationResult> StartInstallAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return new DriverOperationResult(false, 501, "驱动安装仅支持 Windows");
        await _detection.EnsureFastAsync().ConfigureAwait(false);
        DriverPresence d = _detection.Current.Drivers;
        if (d is { Vigem: true, Hidhide: true, Vbcable: true })
            return new DriverOperationResult(true, 200, "ViGEmBus / HidHide / VB-CABLE 均已就绪，无需安装。");
        lock (_lock)
        {
            if (_installing) return new DriverOperationResult(true, 202, "驱动安装正在进行中，请在弹出的 UAC / 安装窗口中确认。");
        }
        if (!File.Exists(HelperPath))
            return new DriverOperationResult(false, 500, "未找到驱动安装助手 install-drivers.ps1");
        List<string> missingInstallers = InstallerPaths().Where(p => !File.Exists(p.Path)).Select(p => p.Name).ToList();
        if (missingInstallers.Count > 0)
            return new DriverOperationResult(false, 500, "缺少驱动安装器：" + string.Join("、", missingInstallers));
        if (!File.Exists(_paths.PowerShellPath))
            return new DriverOperationResult(false, 500, "未找到 Windows PowerShell，无法启动驱动安装");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath)!);
            if (File.Exists(ResultPath)) File.Delete(ResultPath);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "清理旧驱动安装结果失败");
        }

        string script = HelperPath;
        string args = $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -RuntimeRoot \"{RuntimeRoot}\" -ResultPath \"{ResultPath}\"";
        var psi = new ProcessStartInfo
        {
            FileName = _paths.PowerShellPath,
            Arguments = args,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        try
        {
            using Process? process = Process.Start(psi);
            if (process == null) return new DriverOperationResult(false, 500, "无法启动提升权限的安装进程");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new DriverOperationResult(false, 403, "已取消管理员授权；驱动未发生任何变更。");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "启动驱动安装失败");
            return new DriverOperationResult(false, 500, "无法启动驱动安装：" + ex.Message);
        }

        lock (_lock)
        {
            _installing = true;
            _installStartedUtc = DateTime.UtcNow;
            _lastResult = null;
            _lastMessage = "已请求管理员权限，请确认 UAC 并等待驱动安装完成。";
        }
        return new DriverOperationResult(true, 202, "已请求管理员权限。请在弹出的 UAC 窗口确认；安装期间可能短暂闪屏或要求重启。",
            "完成后本页会自动刷新驱动状态。");
    }

    private async Task ObserveResultAsync(CancellationToken ct, bool refreshDetection)
    {
        bool installing;
        DateTime started;
        lock (_lock)
        {
            installing = _installing;
            started = _installStartedUtc;
        }
        if (!File.Exists(ResultPath))
        {
            if (installing && DateTime.UtcNow - started > TimeSpan.FromMinutes(12))
            {
                lock (_lock) { _installing = false; _lastMessage = "驱动安装超时（12 分钟未返回结果），请检查 UAC 窗口或日志。"; }
            }
            return;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(await File.ReadAllTextAsync(ResultPath, ct).ConfigureAwait(false));
            DateTime finished = File.GetLastWriteTimeUtc(ResultPath);
            JsonElement result = doc.RootElement.Clone();
            bool success = result.TryGetProperty("ok", out JsonElement okEl) && okEl.ValueKind == JsonValueKind.True;
            string message = result.TryGetProperty("message", out JsonElement msgEl) ? msgEl.GetString() ?? "" : "";
            bool apply = !installing || finished >= started.AddSeconds(-2);
            if (apply)
            {
                lock (_lock)
                {
                    _lastResult = result;
                    _lastMessage = message;
                    if (_installing && finished >= started.AddSeconds(-2)) _installing = false;
                }
                if (refreshDetection && _lastResult.HasValue && finished >= started.AddSeconds(-2))
                    await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
            }
            _logger.LogDebug("驱动安装结果: ok={Ok} {Message}", success, message);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogDebug(ex, "读取驱动安装结果失败（可能仍在写入）");
        }
    }

    private string HelperPath => Path.Combine(_paths.RepoRoot, "tools", "drivers", "install-drivers.ps1");

    private IEnumerable<(string Name, string Path)> InstallerPaths()
    {
        string root = RuntimeRoot;
        yield return ("ViGEmBus", Path.Combine(root, "drivers", "ViGEmBus", "ViGEmBus_1.22.0_x64_x86_arm64.exe"));
        yield return ("VB-CABLE", Path.Combine(root, "drivers", "VBCABLE", "VBCABLE_Setup_x64.exe"));
        yield return ("HidHide", Path.Combine(root, "drivers", "HidHide", "HidHide_1.5.230_x64.exe"));
    }
}
