using System.Diagnostics;
using System.Text.Json;
using StadiaHub.Server.Configuration;

namespace StadiaHub.Server.Features.Telemetry;

/// <summary>
/// Reads the Stadia Controller's real HID battery percentage over USB. XInput
/// reports the battery type as "wired" with no percentage for this controller,
/// so the UI used to show NO FEED while charging. The archived status helper
/// already solved this with a libusb HID class control transfer; this service
/// runs a tiny read-only Python probe against the existing venv and caches the
/// value briefly so /api/status stays cheap and never spawns a process storm.
/// </summary>
public sealed class WiredBatteryService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan FailureBackoff = TimeSpan.FromSeconds(12);

    private readonly RuntimePaths _paths;
    private readonly ILogger<WiredBatteryService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int? _cachedPercent;
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;
    private DateTimeOffset _nextAttemptAt = DateTimeOffset.MinValue;

    public WiredBatteryService(RuntimePaths paths, ILogger<WiredBatteryService> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    /// <summary>Last successful percentage if it is still fresh; otherwise null.</summary>
    public int? FreshPercent =>
        _cachedPercent is int value && DateTimeOffset.Now - _cachedAt <= CacheTtl ? value : null;

    public async Task<int?> EnsureFreshAsync(bool controllerConnected, CancellationToken ct = default)
    {
        if (!controllerConnected) return null;
        if (FreshPercent is int fresh) return fresh;
        if (DateTimeOffset.Now < _nextAttemptAt) return null;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (FreshPercent is int again) return again;
            if (DateTimeOffset.Now < _nextAttemptAt) return null;

            string python = _paths.PythonExe ?? Path.Combine(_paths.RuntimeDir, ".venv", "Scripts", "python.exe");
            string script = _paths.AssetPath("tools", "probe", "stadia_battery.py");
            if (!File.Exists(python) || !File.Exists(script))
            {
                _nextAttemptAt = DateTimeOffset.Now + FailureBackoff;
                return null;
            }

            var psi = new ProcessStartInfo
            {
                FileName = python,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = _paths.RepoRoot,
            };
            psi.ArgumentList.Add(script);

            using Process? process = Process.Start(psi);
            if (process == null) { _nextAttemptAt = DateTimeOffset.Now + FailureBackoff; return null; }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            string stdout;
            try
            {
                stdout = await process.StandardOutput.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { /* best effort */ }
                _nextAttemptAt = DateTimeOffset.Now + FailureBackoff;
                return null;
            }

            string? line = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("{", StringComparison.Ordinal));
            if (line == null) { _nextAttemptAt = DateTimeOffset.Now + FailureBackoff; return null; }

            using JsonDocument doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("ok", out JsonElement ok) && ok.ValueKind == JsonValueKind.True
                && doc.RootElement.TryGetProperty("percent", out JsonElement pct) && pct.TryGetInt32(out int value)
                && value is >= 0 and <= 100)
            {
                _cachedPercent = value;
                _cachedAt = DateTimeOffset.Now;
                return value;
            }

            string error = doc.RootElement.TryGetProperty("error", out JsonElement err) ? err.ToString() : "unknown";
            _logger.LogDebug("HID 电量读取未成功：{Error}", error);
            _nextAttemptAt = DateTimeOffset.Now + FailureBackoff;
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "HID 电量读取失败");
            _nextAttemptAt = DateTimeOffset.Now + FailureBackoff;
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }
}
