using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Features.Settings;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Network;

/// <summary>
/// Process-lifecycle owner for the proven stadiacast receiver. It replaces the
/// old VBS launcher: no registry autostart, no visible scripts, no stray
/// helper windows. All arguments match the verified local deployment.
/// </summary>
public sealed class ReceiverController
{
    private readonly RuntimePaths _paths;
    private readonly ReceiverProbe _probe;
    private readonly DetectionService _detection;
    private readonly SettingsService _settings;
    private readonly ILogger<ReceiverController> _logger;
    private readonly ConcurrentQueue<string> _recentOutput = new();
    // Serializes receiver lifecycle calls. Without this, two quick clicks (or a
    // UI click overlapping an API call) both pass the "not running" probe and
    // launch duplicate stadiacast trees — only one can bind 443/8008, while the
    // orphans keep DNS helpers on UDP 53 and muddy diagnostics.
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private Process? _managed;

    public ReceiverController(
        RuntimePaths paths,
        ReceiverProbe probe,
        DetectionService detection,
        SettingsService settings,
        ILogger<ReceiverController> logger)
    {
        _paths = paths;
        _probe = probe;
        _detection = detection;
        _settings = settings;
        _logger = logger;
    }

    public async Task<NetworkOperationResult> StartAsync(CancellationToken ct = default)
    {
        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await StartCoreAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task<NetworkOperationResult> StartCoreAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return NetworkOperationResult.Fail(501, "Stadiacast 接收端仅支持 Windows");
        string? exe = _paths.StadiaCastExe;
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            return NetworkOperationResult.Fail(500, "未找到 stadiacast.exe，请检查运行环境");

        ReceiverObservation existing = await _probe.ReadAsync(ct).ConfigureAwait(false);
        if (existing.Running && existing.Healthy)
            return NetworkOperationResult.Success("Stadiacast 接收端已经在线。", $"v{existing.Version ?? "1.4.0"} · :{existing.Port}");
        if (existing.Running)
        {
            await StopCoreAsync(ct).ConfigureAwait(false);
            await Task.Delay(500, ct).ConfigureAwait(false);
        }

        string? gateway = FindWlanGateway();
        string logDir = Path.Combine(_paths.DataDir, "logs", "receiver");
        Directory.CreateDirectory(logDir);
        try
        {
            // The patched stadiacast launcher and wired bridge both read this
            // file at start. Apply the saved preference before each launch so
            // changing Xbox/PS4 in Settings is no longer a dead toggle.
            string runtime = _paths.RuntimeSearchDirs.FirstOrDefault(Directory.Exists) ?? _paths.RuntimeDir;
            string mode = _settings.Current.PreferredGamepadMode is "ps4" ? "ps4" : "xbox";
            File.WriteAllText(Path.Combine(runtime, "gamepad_mode.txt"), mode);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "写入 gamepad_mode.txt 失败，接收端将使用运行时默认模式");
        }
        string stadiacastDir = Path.GetDirectoryName(exe)!;
        string? ffmpegDir = FindFfmpegDir();
        _recentOutput.Clear();

        var psi = new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = stadiacastDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = global::System.Text.Encoding.UTF8,
            StandardErrorEncoding = global::System.Text.Encoding.UTF8,
        };
        foreach (string arg in new[]
                 {
                     "--preset", "live",
                     "--advertise-ip", "192.168.137.1",
                     "--dns-upstream", gateway ?? "192.168.10.1",
                     "--dns-redirect", "time.google.com,clients3.google.com,clients4.google.com,connectivitycheck.gstatic.com,connectivitycheck.tencent.com,www.google.com",
                     "--gamepad", "vigem",
                     "--mic", "off",
                     "--mic-device", "CABLE In 16ch (VB-Audio Virtual Cable)",
                     "--log-dir", logDir,
                 })
            psi.ArgumentList.Add(arg);

        if (!string.IsNullOrEmpty(ffmpegDir))
            psi.Environment["PATH"] = ffmpegDir + ";" + Environment.GetEnvironmentVariable("PATH");

        Process process;
        try
        {
            process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => CaptureLine(e.Data);
            process.ErrorDataReceived += (_, e) => CaptureLine(e.Data);
            if (!process.Start()) return NetworkOperationResult.Fail(500, "无法启动 Stadiacast 接收端");
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            _managed = process;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "启动 stadiacast 失败");
            return NetworkOperationResult.Fail(500, "无法启动 Stadiacast 接收端", ex.Message);
        }

        // Wait for the control port. Typical cold start is 1–3 s; the Python
        // unpack can occasionally take longer on HDD, so allow 15 s.
        for (int i = 0; i < 50; i++)
        {
            if (ct.IsCancellationRequested) break;
            await Task.Delay(300, ct).ConfigureAwait(false);
            if (process.HasExited)
            {
                int exitCode = -1;
                try { exitCode = process.ExitCode; } catch { }
                string tail = RecentOutput();
                try { await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromMilliseconds(400)).ConfigureAwait(false); } catch { }
                process.Dispose();
                _managed = null;
                _logger.LogWarning("stadiacast 提前退出: code={Code}, tail={Tail}", exitCode, tail);
                await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
                return NetworkOperationResult.Fail(500, $"Stadiacast 接收端启动后退出（code {exitCode}）", string.IsNullOrWhiteSpace(tail) ? "未捕获到错误输出；请查看接收端日志。" : tail);
            }
            ReceiverObservation probe = await _probe.ReadAsync(ct).ConfigureAwait(false);
            if (probe.Running && probe.Healthy)
            {
                await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
                return NetworkOperationResult.Success("Stadiacast 接收端已上线。", $"PID {process.Id} · http://127.0.0.1:8008");
            }
        }

        string recent = RecentOutput();
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        _managed = null;
        await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
        return NetworkOperationResult.Fail(500, "接收端启动超时（8008 未就绪）", recent);
    }

    public async Task<NetworkOperationResult> StopAsync(CancellationToken ct = default)
    {
        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await StopCoreAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task<NetworkOperationResult> StopCoreAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return NetworkOperationResult.Success("非 Windows 环境，无需停止接收端");
        int killed = 0;
        try
        {
            Process[] processes = Process.GetProcessesByName("stadiacast");
            foreach (Process p in processes)
            {
                try
                {
                    if (!p.HasExited) { p.Kill(entireProcessTree: true); killed++; }
                }
                catch (Exception ex) { _logger.LogDebug(ex, "结束 stadiacast 进程 {Pid} 失败", p.Id); }
                finally { p.Dispose(); }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "枚举 stadiacast 进程失败");
        }
        if (killed > 0)
        {
            for (int i = 0; i < 15; i++)
            {
                await Task.Delay(200, ct).ConfigureAwait(false);
                if (Process.GetProcessesByName("stadiacast").Length == 0) break;
            }
        }
        _managed = null;
        await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
        return NetworkOperationResult.Success(killed > 0 ? $"Stadiacast 接收端已停止（{killed} 个进程）。" : "Stadiacast 接收端本来就没有运行。");
    }

    private void CaptureLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        _recentOutput.Enqueue(line.Length > 500 ? line[..500] : line);
        while (_recentOutput.Count > 36) _recentOutput.TryDequeue(out _);
    }

    private string RecentOutput()
    {
        string[] lines = _recentOutput.ToArray();
        string tail = string.Join("\n", lines.TakeLast(6));
        return tail.Length > 900 ? tail[^900..] : tail;
    }

    private string? FindFfmpegDir()
    {
        foreach (string root in _paths.RuntimeSearchDirs)
        {
            string dir = Path.Combine(root, "tools", "ffmpeg", "bin");
            if (Directory.Exists(dir)) return dir;
        }
        return null;
    }

    private static string? FindWlanGateway()
    {
        try
        {
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                string desc = nic.Description ?? "";
                string name = nic.Name ?? "";
                if (!(nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                      name.Equals("WLAN", StringComparison.OrdinalIgnoreCase) ||
                      name.Equals("Wi-Fi", StringComparison.OrdinalIgnoreCase))) continue;
                if (desc.Contains("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase)) continue;
                IPInterfaceProperties props = nic.GetIPProperties();
                GatewayIPAddressInformation? gateway = props.GatewayAddresses.FirstOrDefault(
                    g => g.Address.AddressFamily == AddressFamily.InterNetwork &&
                         !g.Address.Equals(global::System.Net.IPAddress.Any));
                if (gateway != null) return gateway.Address.ToString();
            }
        }
        catch { }
        return null;
    }
}
