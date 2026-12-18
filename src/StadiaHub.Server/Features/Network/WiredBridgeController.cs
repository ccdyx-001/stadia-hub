using System.Diagnostics;
using System.Text.Json;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Features.Settings;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Network;

/// <summary>
/// Lifecycle owner for the proven USB HID → ViGEm wired bridge. It replaces the
/// old "always start pythonw from a VBS" behaviour: the bridge is only started
/// on explicit request (or future startup policy) and stopped with the Hub.
/// The Python script itself lives in the existing runtime and is invoked
/// without a console window.
/// </summary>
public sealed class WiredBridgeController : IDisposable
{
    private readonly RuntimePaths _paths;
    private readonly SettingsService _settings;
    private readonly ILogger<WiredBridgeController> _logger;
    private Process? _process;
    private volatile bool _autoRestartSuppressed;
    private DateTime _lastAutoRestartAttemptUtc = DateTime.MinValue;
    private string PidFile => Path.Combine(_paths.DataDir, "wired-bridge.pid");
    private string HidStatsPath => Path.Combine(_paths.DataDir, "logs", "wired-hid-rate.json");

    public WiredBridgeController(RuntimePaths paths, SettingsService settings, ILogger<WiredBridgeController> logger)
    {
        _paths = paths;
        _settings = settings;
        _logger = logger;
    }

    public WiredBridgeStatus GetStatus()
    {
        TryAdoptOrphan();
        Process? p = _process;
        if (p != null)
        {
            try
            {
                if (p.HasExited)
                {
                    p.Dispose();
                    _process = null;
                    p = null;
                }
            }
            catch { p = null; }
        }
        // External scripts (or a crash) can kill pythonw behind our back. A
        // plug-in event then looked "dead" because Hub did not bring the bridge
        // back. Re-arm it automatically unless the user/API explicitly stopped
        // it (StopAsync) or RAW HID measurement temporarily owns the device.
        if (p == null && !_autoRestartSuppressed && DateTime.UtcNow - _lastAutoRestartAttemptUtc > TimeSpan.FromSeconds(12))
        {
            _lastAutoRestartAttemptUtc = DateTime.UtcNow;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(1200).ConfigureAwait(false);
                    if (_process == null && !_autoRestartSuppressed) await StartAsync().ConfigureAwait(false);
                }
                catch (Exception ex) { _logger.LogDebug(ex, "自动恢复 wired_bridge 失败"); }
            });
        }
        var status = new WiredBridgeStatus
        {
            Running = p != null,
            Pid = p != null ? p.Id : null,
            Mode = _settings.Current.PreferredGamepadMode,
        };
        status.HidRate = ReadHidRate(status.Pid);
        return status;
    }

    /// <summary>
    /// Reads the rolling raw-HID report rate published by wired_bridge.py. Only
    /// counts as live when it belongs to the current bridge PID, says "reading",
    /// and was refreshed within the last 3 seconds. Failure is never fatal.
    /// </summary>
    private WiredHidRateStatus ReadHidRate(int? pid)
    {
        var result = new WiredHidRateStatus();
        try
        {
            string path = HidStatsPath;
            if (!File.Exists(path)) return result;
            double ageSeconds = Math.Max(0, (DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalSeconds);
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return result;
            int? statsPid = root.TryGetProperty("pid", out JsonElement pe) && pe.TryGetInt32(out int pv) ? pv : null;
            int? statsParentPid = root.TryGetProperty("parentPid", out JsonElement ppe) && ppe.TryGetInt32(out int ppv) ? ppv : null;
            result.State = root.TryGetProperty("state", out JsonElement se) && se.ValueKind == JsonValueKind.String ? se.GetString() : null;
            result.ParentPid = statsParentPid;
            result.ObservedHz = ReadDouble(root, "observedHz");
            result.WindowReports = ReadInt(root, "windowReports");
            result.WindowMs = ReadDouble(root, "windowMs");
            result.MedianMs = ReadDouble(root, "medianMs");
            result.P95Ms = ReadDouble(root, "p95Ms");
            result.MinMs = ReadDouble(root, "minMs");
            result.MaxMs = ReadDouble(root, "maxMs");
            result.TotalReports = root.TryGetProperty("totalReports", out JsonElement te) && te.TryGetInt64(out long tv) ? tv : null;
            result.UpdatedAt = root.TryGetProperty("updatedAt", out JsonElement ue) && ue.ValueKind == JsonValueKind.String ? ue.GetString() : null;
            result.AgeSeconds = Math.Round(ageSeconds, 1);
            // The venv pythonw.exe launcher is the process Hub tracks; the real
            // interpreter (which writes the stats) is its child. Accept either
            // the launcher PID or the child whose parentPid is the launcher.
            bool belongsToBridge = pid != null && (statsPid == pid || statsParentPid == pid);
            result.Live = belongsToBridge && ageSeconds <= 3.0 && result.State == "reading" && result.ObservedHz is > 0;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "读取 wired HID 速率统计失败");
        }
        return result;
    }

    private static double? ReadDouble(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out double v) ? v : null;

    private static int? ReadInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v) ? v : null;

    public async Task<NetworkOperationResult> StartAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return NetworkOperationResult.Fail(501, "有线桥接仅支持 Windows");
        _autoRestartSuppressed = false;
        TryAdoptOrphan();
        WiredBridgeStatus current = GetStatus();
        if (current.Running) return NetworkOperationResult.Success("USB 有线桥接已经运行（已接管上次会话留下的桥接进程）。", $"PID {current.Pid}");

        string runtime = _paths.RuntimeSearchDirs.FirstOrDefault(Directory.Exists) ?? _paths.RuntimeDir;
        string script = Path.Combine(runtime, "tools", "stadiacast-125hz", "wired_bridge.py");
        string pythonw = _paths.PythonwExe ?? Path.Combine(runtime, ".venv", "Scripts", "pythonw.exe");
        if (!File.Exists(script)) return NetworkOperationResult.Fail(500, "未找到有线桥接脚本 wired_bridge.py");
        if (!File.Exists(pythonw)) return NetworkOperationResult.Fail(500, "未找到有线桥接 Python 环境");

        try
        {
            // wired_bridge reads this file for Xbox / PS4 target selection.
            string modeFile = Path.Combine(runtime, "gamepad_mode.txt");
            string mode = _settings.Current.PreferredGamepadMode is "ps4" ? "ps4" : "xbox";
            File.WriteAllText(modeFile, mode);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "写入 gamepad_mode.txt 失败，继续使用桥接默认值");
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = pythonw,
                WorkingDirectory = runtime,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            try { Directory.CreateDirectory(Path.GetDirectoryName(HidStatsPath)!); } catch { }
            psi.Environment["STADIAHUB_RUNTIME_DIR"] = runtime;
            psi.Environment["STADIAHUB_WIRED_HID_STATS"] = HidStatsPath;
            psi.ArgumentList.Add(script);
            var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            if (!process.Start()) return NetworkOperationResult.Fail(500, "无法启动有线桥接进程");
            _process = process;
            WritePidFile(process);
            AttachExitHandler(process);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "启动 wired_bridge 失败");
            return NetworkOperationResult.Fail(500, "启动有线桥接失败", ex.Message);
        }

        await Task.Delay(1300, ct).ConfigureAwait(false);
        WiredBridgeStatus state = GetStatus();
        if (!state.Running)
        {
            string tail = ReadLogTail();
            return NetworkOperationResult.Fail(500, "有线桥接进程启动后立即退出", tail);
        }
        return NetworkOperationResult.Success("USB 有线桥接已启动。插入 Stadia 数据线后会创建虚拟 Xbox 手柄（模式：" + state.Mode + "）。", $"PID {state.Pid}");
    }

    public async Task<NetworkOperationResult> StopAsync(CancellationToken ct = default)
    {
        _autoRestartSuppressed = true;
        TryAdoptOrphan();
        Process? p = _process;
        _process = null;
        if (p == null)
        {
            TryDeletePidFile();
            return NetworkOperationResult.Success("USB 有线桥接原本没有运行。");
        }
        try
        {
            if (!p.HasExited)
            {
                p.Kill(entireProcessTree: true);
                await p.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false);
            }
            p.Dispose();
            TryDeletePidFile();
            return NetworkOperationResult.Success("USB 有线桥接已停止。");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "停止 wired_bridge 失败");
            try { p.Dispose(); } catch { }
            return NetworkOperationResult.Fail(500, "停止有线桥接时出现异常", ex.Message);
        }
    }

    private string ReadLogTail()
    {
        try
        {
            string runtime = _paths.RuntimeSearchDirs.FirstOrDefault(Directory.Exists) ?? _paths.RuntimeDir;
            string log = Path.Combine(runtime, "logs", "wired_bridge.log");
            if (!File.Exists(log)) return "";
            string[] lines = File.ReadAllLines(log);
            return string.Join("\n", lines.TakeLast(5));
        }
        catch { return ""; }
    }

    private static int SafePid(Process? p) { try { return p?.Id ?? 0; } catch { return 0; } }
    private static int SafeExit(Process? p) { try { return p?.ExitCode ?? 0; } catch { return 0; } }

    /// <summary>
    /// After a Hub crash an earlier pythonw bridge may still be alive. Adopt it
    /// only when both PID *and* process start time match our small pid file, so
    /// PID reuse cannot hijack an unrelated Python process.
    /// </summary>
    private void TryAdoptOrphan()
    {
        if (_process != null) return;
        try
        {
            if (!File.Exists(PidFile)) return;
            string[] lines = File.ReadAllLines(PidFile);
            if (lines.Length < 2 || !int.TryParse(lines[0].Trim(), out int pid) ||
                !long.TryParse(lines[1].Trim(), out long startTicks)) { TryDeletePidFile(); return; }
            Process p;
            try { p = Process.GetProcessById(pid); }
            catch { TryDeletePidFile(); return; }
            string name = p.ProcessName.ToLowerInvariant();
            if (!name.Contains("python")) { p.Dispose(); TryDeletePidFile(); return; }
            long actual = p.StartTime.ToUniversalTime().Ticks;
            if (Math.Abs(actual - startTicks) > TimeSpan.FromSeconds(3).Ticks) { p.Dispose(); TryDeletePidFile(); return; }
            if (p.HasExited) { p.Dispose(); TryDeletePidFile(); return; }
            AttachExitHandler(p);
            _process = p;
            _logger.LogInformation("已接管遗留 wired_bridge 进程 PID {Pid}", pid);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "检查遗留 wired_bridge 进程失败");
        }
    }

    private void AttachExitHandler(Process p)
    {
        try
        {
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) =>
            {
                if (ReferenceEquals(_process, p)) _process = null;
                TryDeletePidFile();
                _logger.LogInformation("wired_bridge 进程退出: PID {Pid}, code {Code}", SafePid(p), SafeExit(p));
            };
        }
        catch { /* exit notification is best effort */ }
    }

    private void WritePidFile(Process p)
    {
        try
        {
            Directory.CreateDirectory(_paths.DataDir);
            File.WriteAllLines(PidFile, new[] { p.Id.ToString(), p.StartTime.ToUniversalTime().Ticks.ToString() });
        }
        catch (Exception ex) { _logger.LogDebug(ex, "写入 wired bridge PID 文件失败"); }
    }

    private void TryDeletePidFile()
    {
        try { if (File.Exists(PidFile)) File.Delete(PidFile); } catch { /* best effort */ }
    }

    public void Dispose()
    {
        _autoRestartSuppressed = true;
        try
        {
            if (_process is { HasExited: false }) _process.Kill(entireProcessTree: true);
            _process?.Dispose();
        }
        catch { /* best effort */ }
        _process = null;
        TryDeletePidFile();
    }
}
