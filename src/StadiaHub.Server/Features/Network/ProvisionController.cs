using System.Diagnostics;
using System.Text;
using System.Text.Json;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Network;

/// <summary>
/// BLE Wi-Fi provisioning coordinator. Credentials are read from the current
/// Windows hotspot configuration in-process and handed to the Python/bleak
/// bridge through stdin; they never touch command lines or application logs.
/// </summary>
public sealed class ProvisionController
{
    private readonly RuntimePaths _paths;
    private readonly PowerShellProbe _powerShell;
    private readonly ILogger<ProvisionController> _logger;

    public ProvisionController(RuntimePaths paths, PowerShellProbe powerShell, ILogger<ProvisionController> logger)
    {
        _paths = paths;
        _powerShell = powerShell;
        _logger = logger;
    }

    public async Task<NetworkOperationResult> ProvisionCurrentHotspotAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return NetworkOperationResult.Fail(501, "BLE 配网仅在 Windows 上可用");
        if (!File.Exists(_paths.HotspotHelperPath))
            return NetworkOperationResult.Fail(500, "热点控制模块缺失，无法读取当前热点凭据");

        PowerShellResult credentialsResult = await _powerShell.RunFileAsync(
            _paths.HotspotHelperPath,
            new[] { "-Action", "credentials" },
            TimeSpan.FromSeconds(5),
            ct).ConfigureAwait(false);
        if (!credentialsResult.Success)
            return NetworkOperationResult.Fail(409, "无法读取当前热点配置，请先在连接中心应用并开启热点。");

        string? ssid = null;
        string? password = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(ExtractJsonObject(credentialsResult.StdOut));
            ssid = doc.RootElement.TryGetProperty("ssid", out JsonElement s) ? s.GetString() : null;
            password = doc.RootElement.TryGetProperty("passphrase", out JsonElement p) ? p.GetString() : null;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "解析热点凭据失败");
        }
        if (string.IsNullOrWhiteSpace(ssid))
            return NetworkOperationResult.Fail(409, "当前没有可用的热点 SSID，请先配置热点。");

        string? python = _paths.PythonExe ?? FindRuntimeFile(Path.Combine(".venv", "Scripts", "python.exe"));
        string bridge = _paths.AssetPath("tools", "provision", "wifi_provision_bridge.py");
        if (python == null || !File.Exists(python))
            return NetworkOperationResult.Fail(500, "未找到 BLE 配网所需的 Python 环境");
        if (!File.Exists(bridge))
            return NetworkOperationResult.Fail(500, "未找到 BLE 配网桥接模块");

        var psi = new ProcessStartInfo
        {
            FileName = python,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(bridge);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUNBUFFERED"] = "1";
        string runtimeEnv = _paths.RuntimeSearchDirs.FirstOrDefault(Directory.Exists) ?? _paths.RuntimeDir;
        psi.Environment["STADIAHUB_RUNTIME_DIR"] = runtimeEnv;
        if (!string.IsNullOrEmpty(_paths.StadiaCastExe))
            psi.Environment["STADIAHUB_STADIACAST_EXE"] = _paths.StadiaCastExe;

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start()) return NetworkOperationResult.Fail(500, "无法启动 BLE 配网进程");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "启动 BLE 配网进程失败");
            return NetworkOperationResult.Fail(500, "无法启动 BLE 配网进程");
        }
        string payload = JsonSerializer.Serialize(new { ssid, password = password ?? "" });
        await process.StandardInput.WriteAsync(payload.AsMemory(), ct).ConfigureAwait(false);
        process.StandardInput.Close();
        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(40));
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
        // Never allow a password (even if a dependency echoes stdin) to reach the UI/logs.
        if (!string.IsNullOrEmpty(password))
        {
            stdout = stdout.Replace(password, "••••••••", StringComparison.Ordinal);
            stderr = stderr.Replace(password, "••••••••", StringComparison.Ordinal);
        }
        string combined = string.Join("\n", new[] { stdout.Trim(), stderr.Trim() }.Where(s => s.Length > 0));
        if (combined.Length > 3000) combined = combined[^3000..];

        if (timedOut)
            return NetworkOperationResult.Fail(504, "BLE 配网超时，请确认手柄仍处于橙灯设置模式后重试。", combined);
        if (process.ExitCode == 0 && stdout.Contains("SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("BLE 配网成功，SSID={Ssid}", ssid);
            return NetworkOperationResult.Success(
                "Wi-Fi 配网成功。现在完整断电重启手柄：长按 Stadia 约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。",
                combined);
        }

        string firstError = (stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "配网失败").Trim();
        if (firstError.Length > 200) firstError = firstError[..200];
        _logger.LogInformation("BLE 配网未成功（exit={Code}）", process.ExitCode);
        return NetworkOperationResult.Fail(422, firstError, combined);
    }

    private string? FindRuntimeFile(string relative)
    {
        foreach (string root in _paths.RuntimeSearchDirs)
        {
            string candidate = Path.Combine(root, relative);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static string ExtractJsonObject(string text)
    {
        int start = text.LastIndexOf('{');
        int end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : "{}";
    }

    private static void TryKill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
    }

    private static async Task<string> SafeReadAsync(Task<string> task)
    {
        try { return await task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
        catch { return ""; }
    }
}
