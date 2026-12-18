using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;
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
        // Stop any receiver tree before starting, even when the health probe
        // says "not running": a crashed/orphaned stadiacast can still hold
        // TCP 443 / UDP 40000, making the new instance exit with code 2.
        if (existing.Running || Process.GetProcessesByName("stadiacast").Length > 0)
        {
            await StopCoreAsync(ct).ConfigureAwait(false);
            await Task.Delay(500, ct).ConfigureAwait(false);
        }

        NetworkOperationResult? portConflict = CheckReceiverPorts();
        if (portConflict != null) return portConflict;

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
        var argsList = new List<string>
        {
            "--preset", "live",
            "--advertise-ip", "192.168.137.1",
            "--dns-upstream", gateway ?? "192.168.10.1",
            "--dns-redirect", "time.google.com,clients3.google.com,clients4.google.com,connectivitycheck.gstatic.com,connectivitycheck.tencent.com,www.google.com",
            "--gamepad", "vigem",
            "--mic", "off",
        };
        // --mic-device is optional (mic is off). A freshly installed VB-CABLE
        // has no active playback endpoint until Windows reboots; passing the
        // name unconditionally made stadiacast exit 2 before it could listen.
        bool vbCableActive = HasVbCablePlaybackEndpoint();
        if (vbCableActive && ffmpegDir != null)
        {
            argsList.Add("--mic-device");
            argsList.Add("CABLE In 16ch (VB-Audio Virtual Cable)");
        }
        else if (!vbCableActive)
        {
            _logger.LogInformation("未检测到活动的 VB-CABLE 播放端点，跳过 --mic-device（mic=off）；如刚装完驱动请重启 Windows");
        }
        else
        {
            _logger.LogInformation("未找到 ffmpeg（runtime\\tools\\ffmpeg\\bin 或 PATH），跳过 --mic-device（mic=off）；如需麦克风/音频请补齐 ffmpeg");
        }
        argsList.Add("--log-dir");
        argsList.Add(logDir);
        foreach (string arg in argsList)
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
                (string message, string detail) = DescribeStadiacastFailure(exitCode, tail);
                return NetworkOperationResult.Fail(500, message, detail);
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

    private static readonly (string Proto, int Port, string Label)[] ReceiverPorts =
    {
        ("tcp", 443, "HTTPS"),
        ("tcp", 80, "HTTP"),
        ("tcp", 8008, "控制端口"),
        ("udp", 40000, "display link"),
        ("udp", 40001, "game link"),
    };

    private NetworkOperationResult? CheckReceiverPorts()
    {
        foreach ((string proto, int port, string label) in ReceiverPorts)
        {
            bool canBind;
            try
            {
                if (proto == "tcp")
                {
                    var listener = new TcpListener(IPAddress.Any, port) { ExclusiveAddressUse = true };
                    listener.Start();
                    listener.Stop();
                }
                else
                {
                    using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)
                    {
                        ExclusiveAddressUse = true,
                    };
                    socket.Bind(new IPEndPoint(IPAddress.Any, port));
                }
                canBind = true;
            }
            catch
            {
                canBind = false;
            }
            if (canBind) continue;
            string owner = DescribePortOwner(port, proto == "udp");
            string message = $"启动端口被占用：{label}（{proto.ToUpperInvariant()} {port}）" + (owner.Length > 0 ? $" — {owner}" : "");
            string detail = "Stadiacast 需要 TCP 443/80/8008 与 UDP 40000/40001（以及 UDP 53/123，由内置 DNS/SNTP 尝试绑定）。请关闭占用程序后重试（常见：IIS 或其它 Web 服务、另一个代理/服务、残留 stadiacast）。若刚装完驱动，也请重启 Windows 后再试。" +
                            (owner.Length > 0 ? "\n占用来源：" + owner : "");
            return NetworkOperationResult.Fail(409, message, detail);
        }
        return null;
    }

    private string DescribePortOwner(int port, bool udp)
    {
        try
        {
            string ps = udp
                ? $"Get-NetUDPEndpoint -LocalPort {port} -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty OwningProcess"
                : $"Get-NetTCPConnection -LocalPort {port} -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty OwningProcess";
            var psi = new ProcessStartInfo
            {
                FileName = _paths.PowerShellPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(ps);
            using Process? p = Process.Start(psi);
            if (p == null) return "";
            string text = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(2500)) { try { p.Kill(true); } catch { } return ""; }
            if (!int.TryParse(text.Trim().Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0), out int pid) || pid <= 0) return "";
            using Process? owner = Process.GetProcessById(pid);
            return $"PID {pid} · {owner.ProcessName}";
        }
        catch
        {
            return "";
        }
    }

    private static (string Message, string Detail) DescribeStadiacastFailure(int exitCode, string tail)
    {
        string clean = string.IsNullOrWhiteSpace(tail) ? "未捕获到错误输出；请查看接收端日志。" : tail;
        string message = $"Stadiacast 接收端启动后退出（code {exitCode}）";
        if (clean.Contains("TCP port 443", StringComparison.OrdinalIgnoreCase) || clean.Contains("0.0.0.0:443", StringComparison.OrdinalIgnoreCase))
            message = "启动失败：TCP 443（HTTPS）被占用";
        else if (clean.Contains("TCP port 80", StringComparison.OrdinalIgnoreCase) || clean.Contains("0.0.0.0:80", StringComparison.OrdinalIgnoreCase))
            message = "启动失败：TCP 80（HTTP）被占用";
        else if (clean.Contains("port 40000", StringComparison.OrdinalIgnoreCase))
            message = "启动失败：UDP 40000（display link）被占用";
        else if (clean.Contains("port 40001", StringComparison.OrdinalIgnoreCase))
            message = "启动失败：UDP 40001（game link）被占用";
        else if (clean.Contains("no playback device matches", StringComparison.OrdinalIgnoreCase))
            message = "启动失败：找不到指定音频播放设备（VB-CABLE 未生效）";
        else if (clean.Contains("address already in use", StringComparison.OrdinalIgnoreCase) || clean.Contains("taken by another program", StringComparison.OrdinalIgnoreCase))
            message = "启动失败：端口被其它程序占用";
        return (message, clean);
    }

    /// <summary>
    /// Active Windows playback endpoint named "CABLE In 16ch". Registry only;
    /// no COM/audio session, safe to call before stadiacast starts.
    /// </summary>
    private static bool HasVbCablePlaybackEndpoint()
    {
        try
        {
            using RegistryKey? root = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render");
            if (root == null) return false;
            foreach (string sub in root.GetSubKeyNames())
            {
                using RegistryKey? dev = root.OpenSubKey(sub);
                if (dev?.GetValue("DeviceState") is not int state || state != 1) continue;
                using RegistryKey? props = dev.OpenSubKey("Properties");
                if (props?.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") is string name &&
                    name.Contains("CABLE In 16ch", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch (Exception ex)
        {
            global::System.Diagnostics.Debug.WriteLine("VB-CABLE endpoint probe failed: " + ex.Message);
        }
        return false;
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
