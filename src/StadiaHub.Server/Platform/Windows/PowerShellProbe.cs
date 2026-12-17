using System.Diagnostics;
using System.Text;
using StadiaHub.Server.Configuration;

namespace StadiaHub.Server.Platform.Windows;

public readonly record struct PowerShellResult(bool Started, int ExitCode, string StdOut, string StdErr, bool TimedOut)
{
    public bool Success => Started && !TimedOut && ExitCode == 0;

    public static PowerShellResult NotStarted(string reason) => new(false, -1, "", reason, false);
}

/// <summary>
/// Runs a bundled, read-only helper script through Windows PowerShell 5.1 with
/// no window, no profile and a hard timeout. Used for WinRT hotspot status,
/// which PowerShell 5.1 projects natively.
/// </summary>
public sealed class PowerShellProbe
{
    private readonly string _powerShellPath;
    private readonly ILogger<PowerShellProbe> _logger;

    public PowerShellProbe(RuntimePaths paths, ILogger<PowerShellProbe> logger)
    {
        _powerShellPath = paths.PowerShellPath;
        _logger = logger;
    }

    public bool IsAvailable => OperatingSystem.IsWindows() &&
                               (File.Exists(_powerShellPath) || !Path.IsPathRooted(_powerShellPath));

    /// <summary>
    /// Runs <paramref name="scriptPath"/> with <c>-File</c> and the supplied
    /// arguments. Never throws for timeouts or non-zero exits; cancels and
    /// kills the process tree if the caller cancels.
    /// </summary>
    public async Task<PowerShellResult> RunFileAsync(
        string scriptPath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken ct)
    {
        if (!IsAvailable) return PowerShellResult.NotStarted("Windows PowerShell 不可用");
        if (!File.Exists(scriptPath)) return PowerShellResult.NotStarted("脚本不存在: " + scriptPath);

        var psi = new ProcessStartInfo
        {
            FileName = _powerShellPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("-NoLogo");
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(scriptPath);
        foreach (string argument in arguments) psi.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start()) return PowerShellResult.NotStarted("无法启动 PowerShell");
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "无法启动 PowerShell 辅助脚本");
            return PowerShellResult.NotStarted(ex.Message);
        }

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();
        bool timedOut = false;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            KillTree(process);
            throw;
        }
        catch (OperationCanceledException)
        {
            timedOut = true;
            _logger.LogDebug("PowerShell 辅助脚本超时 ({TimeoutMs} ms): {Script}",
                timeout.TotalMilliseconds, Path.GetFileName(scriptPath));
            KillTree(process);
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMilliseconds(800)).ConfigureAwait(false); }
            catch { /* best effort */ }
        }

        string stdout = await ReadSafeAsync(stdoutTask).ConfigureAwait(false);
        string stderr = await ReadSafeAsync(stderrTask).ConfigureAwait(false);
        int exitCode = -1;
        try { exitCode = process.ExitCode; } catch { /* process already gone */ }
        if (!timedOut && exitCode != 0)
        {
            _logger.LogDebug("PowerShell 辅助脚本退出码 {Code}: {Error}",
                exitCode, stderr.Length > 400 ? stderr[..400] : stderr);
        }
        return new PowerShellResult(true, exitCode, stdout, stderr, timedOut);
    }

    private static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch { /* already exited */ }
    }

    private static async Task<string> ReadSafeAsync(Task<string> task)
    {
        try { return await task.WaitAsync(TimeSpan.FromMilliseconds(800)).ConfigureAwait(false); }
        catch { return ""; }
    }
}
