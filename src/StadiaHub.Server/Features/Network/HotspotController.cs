using System.Diagnostics;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Network;

/// <summary>
/// Write side of Windows Mobile Hotspot control. The actual WinRT calls are
/// isolated in a bundled PowerShell 5.1 helper because Windows PowerShell
/// exposes the WinRT projections reliably without adding native packages to
/// the .NET 7 web server. Secrets go through environment variables, never the
/// command line or logs.
/// </summary>
public sealed class HotspotController
{
    private readonly RuntimePaths _paths;
    private readonly DetectionService _detection;
    private readonly ProxyProbe _proxyProbe;
    private readonly ProxyGuardService _guard;
    private readonly ReceiverController _receiver;
    private readonly ILogger<HotspotController> _logger;

    public HotspotController(
        RuntimePaths paths,
        DetectionService detection,
        ProxyProbe proxyProbe,
        ProxyGuardService guard,
        ReceiverController receiver,
        ILogger<HotspotController> logger)
    {
        _paths = paths;
        _detection = detection;
        _proxyProbe = proxyProbe;
        _guard = guard;
        _receiver = receiver;
        _logger = logger;
    }

    public async Task<NetworkOperationResult> StartAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return NetworkOperationResult.Fail(501, "Windows 移动热点仅在 Windows 上可用");
        if (!File.Exists(_paths.HotspotHelperPath)) return NetworkOperationResult.Fail(500, "热点控制模块缺失");

        ProxyObservation proxy = await _proxyProbe.ReadAsync(ct).ConfigureAwait(false);
        if (proxy.TunEnabled && !_guard.IsActive)
            return NetworkOperationResult.Fail(409, "检测到 TUN 仍处于开启状态。请先启用“代理共存保护”，再开启热点。");

        (bool ok, string error, string stdout) = await RunHelperAsync("start", null, null, TimeSpan.FromSeconds(35), ct).ConfigureAwait(false);
        if (!ok)
        {
            _logger.LogWarning("启动热点失败: {Error}", error);
            return NetworkOperationResult.Fail(500, "开启移动热点失败", CleanError(error));
        }
        await Task.Delay(600, ct).ConfigureAwait(false);
        await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
        string ssid = TryReadString(stdout, "ssid") ?? "热点";
        return NetworkOperationResult.Success($"5GHz 热点 {ssid} 已开启；系统代理保持在线。");
    }

    public async Task<NetworkOperationResult> StopAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return NetworkOperationResult.Fail(501, "Windows 移动热点仅在 Windows 上可用");
        // Stop our receiver before removing the network it serves.
        try { await _receiver.StopAsync(ct).ConfigureAwait(false); }
        catch (Exception ex) { _logger.LogDebug(ex, "停止热点前停止接收端失败（可忽略）"); }

        (bool ok, string error, _) = await RunHelperAsync("stop", null, null, TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
        if (!ok)
            return NetworkOperationResult.Fail(500, "关闭移动热点失败", CleanError(error));
        await Task.Delay(600, ct).ConfigureAwait(false);
        await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
        return NetworkOperationResult.Success("移动热点已关闭。");
    }

    /// <summary>
    /// Archive-proven DNS recovery: when the receiver was restarted while the
    /// hotspot was already On, localhost DNS works but hotspot-client queries do
    /// not reach the new helper. Cycling the hotspot Off→On *without stopping
    /// the receiver* refreshes the client DNS path; the controller then needs a
    /// wake/power cycle. This method intentionally does not call StopAsync.
    /// </summary>
    public async Task<NetworkOperationResult> RebindAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return NetworkOperationResult.Fail(501, "Windows 移动热点仅在 Windows 上可用");
        if (!File.Exists(_paths.HotspotHelperPath)) return NetworkOperationResult.Fail(500, "热点控制模块缺失");

        (bool stopOk, string stopError, _) = await RunHelperAsync("stop", null, null, TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
        if (!stopOk) _logger.LogDebug("重绑热点：Stop 未成功（可能已关闭）: {Error}", CleanError(stopError));
        await Task.Delay(1500, ct).ConfigureAwait(false);

        (bool startOk, string startError, _) = await RunHelperAsync("start", null, null, TimeSpan.FromSeconds(35), ct).ConfigureAwait(false);
        await Task.Delay(900, ct).ConfigureAwait(false);
        await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
        if (!startOk)
            return NetworkOperationResult.Fail(500, "重新开启热点失败", CleanError(startError));

        return NetworkOperationResult.Success(
            "热点已重绑（Stop → Start），接收端保持在线，客户端 DNS 路径已刷新。请唤醒手柄（长按 4 秒关机 → 短按约 1 秒开机）。",
            "receiver 未重启"); 
    }

    /// <summary>
    /// Repairs Windows' stale client-DNS state after the receiver/hotspot were
    /// restarted normally. Empirically (00:56, 01:09, 01:24 sessions) the
    /// controller's DNS only reaches a fresh receiver after the Windows Mobile
    /// Hotspot service (icssvc) is restarted and the hotspot adapter's DNS is
    /// reset to automatic. This launches the bundled helper with a UAC prompt,
    /// keeps the receiver untouched and leaves the hotspot Off; callers must
    /// start the hotspot again afterwards.
    /// </summary>
    public async Task<NetworkOperationResult> ResetIcsAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return NetworkOperationResult.Fail(501, "Windows 移动热点仅在 Windows 上可用");
        string? script = ResolveIcsResetScript();
        if (script == null)
            return NetworkOperationResult.Fail(500, "缺少热点服务修复脚本", "tools\\network\\reset-hotspot-ics.ps1");

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        try
        {
            using Process? process = Process.Start(psi);
            if (process == null) return NetworkOperationResult.Fail(500, "无法启动管理员热点服务修复进程");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(55));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                try { process.Kill(entireProcessTree: true); } catch { /* best effort */ }
                return NetworkOperationResult.Fail(504, "重置 Windows 热点服务超时（UAC 是否未确认？）");
            }
            await Task.Delay(900, ct).ConfigureAwait(false);
            await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
            if (process.ExitCode != 0)
                return NetworkOperationResult.Fail(500, "重置 Windows 热点服务失败",
                    $"exit={process.ExitCode}；详见 %LOCALAPPDATA%\\StadiaHub\\logs\\reset-hotspot-ics.log");
            return NetworkOperationResult.Success(
                "Windows 热点服务（icssvc）已重置，热点适配器 DNS 已恢复自动；接收端未重启，热点当前关闭。",
                "UAC 已授权；下一步重新开启热点");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return NetworkOperationResult.Fail(403, "需要你在 UAC 弹窗中点「是」才能重置 Windows 热点服务（已取消）。",
                "未授权：客户端 DNS 可能仍指向旧状态");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "重置 ICS 失败");
            return NetworkOperationResult.Fail(500, "重置 Windows 热点服务失败", ex.Message);
        }
    }

    private string? ResolveIcsResetScript()
    {
        foreach (string root in new[] { _paths.RepoRoot, AppContext.BaseDirectory })
        {
            string path = Path.Combine(root, "tools", "network", "reset-hotspot-ics.ps1");
            if (File.Exists(path)) return path;
        }
        return null;
    }

    public async Task<NetworkOperationResult> ConfigureAsync(string? ssid, string? password, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return NetworkOperationResult.Fail(501, "Windows 移动热点仅在 Windows 上可用");
        ssid = ssid?.Trim() ?? "";
        password ??= "";
        if (ssid.Length is < 1 or > 32)
            return NetworkOperationResult.Fail(400, "热点名称必须为 1–32 个字符。");
        if (password.Length is > 0 and (< 8 or > 63))
            return NetworkOperationResult.Fail(400, "WPA2 密码必须为 8–63 位；留空表示保持当前密码。");

        (bool ok, string error, string stdout) = await RunHelperAsync(
            "configure", ssid, password.Length > 0 ? password : null, TimeSpan.FromSeconds(25), ct).ConfigureAwait(false);
        if (!ok)
        {
            _logger.LogWarning("应用热点配置失败: {Error}", error);
            return NetworkOperationResult.Fail(500, "应用热点配置失败", CleanError(error));
        }
        await _detection.RefreshNowAsync(ct).ConfigureAwait(false);
        string appliedSsid = TryReadString(stdout, "ssid") ?? ssid;
        return NetworkOperationResult.Success(
            password.Length > 0
                ? $"热点配置已应用：{appliedSsid}（5GHz / WPA2）。密码已更新：必须重新 BLE 配网，再完整断电重启手柄。"
                : $"热点配置已应用：{appliedSsid}（5GHz / 当前密码保持不变）。如改过名称，请重新 BLE 配网并完整重启手柄。");
    }

    private async Task<(bool Ok, string Error, string StdOut)> RunHelperAsync(
        string action, string? ssid, string? password, TimeSpan timeout, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = _paths.PowerShellPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", _paths.HotspotHelperPath, "-Action", action })
            psi.ArgumentList.Add(arg);
        if (!string.IsNullOrWhiteSpace(ssid))
        {
            psi.ArgumentList.Add("-Ssid");
            psi.ArgumentList.Add(ssid);
        }
        if (!string.IsNullOrEmpty(password))
            psi.Environment["STADIAHUB_HOTSPOT_PASSWORD"] = password;

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start()) return (false, "无法启动热点控制模块", "");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "启动热点控制模块失败");
            return (false, "无法启动热点控制模块", "");
        }
        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        bool timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryKill(process);
            throw;
        }
        catch (OperationCanceledException)
        {
            timedOut = true;
            TryKill(process);
        }
        string stdout = await SafeReadAsync(stdoutTask).ConfigureAwait(false);
        string stderr = await SafeReadAsync(stderrTask).ConfigureAwait(false);
        if (timedOut) return (false, "热点操作超时", stdout);
        if (process.ExitCode != 0) return (false, string.IsNullOrWhiteSpace(stderr) ? stdout : stderr, stdout);
        return (true, "", stdout);
    }

    private static string CleanError(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "未知错误";
        string cleaned = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return cleaned.Length > 260 ? cleaned[..260] + "…" : cleaned;
    }

    private static string? TryReadString(string stdout, string key)
    {
        int start = stdout.LastIndexOf('{');
        int end = stdout.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(stdout[start..(end + 1)]);
            return doc.RootElement.TryGetProperty(key, out JsonElement el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;
        }
        catch { return null; }
    }

    private static void TryKill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
    }

    private static async Task<string> SafeReadAsync(Task<string> task)
    {
        try { return await task.WaitAsync(TimeSpan.FromMilliseconds(800)).ConfigureAwait(false); }
        catch { return ""; }
    }
}
