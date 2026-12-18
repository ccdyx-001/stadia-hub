using System.Diagnostics;
using System.Text.Json;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Features.Network;
using StadiaHub.Server.Models;

namespace StadiaHub.Server.Features.Telemetry;

/// <summary>Result of an exclusive raw HID report-arrival measurement.</summary>
public sealed class RawHidMeasurement
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string? Message { get; set; }
    public string Source { get; set; } = "raw_hid_usb";
    public string Mode { get; set; } = "rate";
    public string? MeasuredAt { get; set; }
    public double Seconds { get; set; }
    public double DurationS { get; set; }
    public double SpanS { get; set; }
    public double IdleTailMs { get; set; }
    public int Reports { get; set; }
    public double ObservedHz { get; set; }
    public double MedianMs { get; set; }
    public double MeanMs { get; set; }
    public double P95Ms { get; set; }
    public double P99Ms { get; set; }
    public double MinMs { get; set; }
    public double MaxMs { get; set; }
    public int Over5Ms { get; set; }
    public int Over10Ms { get; set; }
    public List<string> Observed { get; set; } = new();
    public List<string> Missing { get; set; } = new();
    public Dictionary<string, int> Counts { get; set; } = new();
    public int ObservedChannels { get; set; }
    public bool All17 { get; set; }
    public Dictionary<string, int> RawOnlyObserved { get; set; } = new();
    public bool BridgeWasRunning { get; set; }
    public bool BridgeRestarted { get; set; }
    public string? BridgeRestartError { get; set; }
    public string Note { get; set; } = "独占读取 USB 原始 HID 输入报告；测量期间有线虚拟手柄短暂离线并已恢复。它测量报告到达周期，不是按键→屏幕像素的端到端延迟。";
}

/// <summary>
/// Measures the real wired HID report rate, not the Hub's 250 Hz sampling rate.
/// A second HID reader alongside wired_bridge competes for reports (observed
/// 482–696 Hz with multi-second gaps), so this service stops the Hub-owned
/// bridge for ~seconds, runs the probe exclusively, and always restores it.
/// </summary>
public sealed class RawHidMeasureService
{
    private readonly RuntimePaths _paths;
    private readonly WiredBridgeController _wired;
    private readonly ILogger<RawHidMeasureService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private RawHidMeasurement? _latest;

    public RawHidMeasureService(RuntimePaths paths, WiredBridgeController wired, ILogger<RawHidMeasureService> logger)
    {
        _paths = paths;
        _wired = wired;
        _logger = logger;
        LoadLatest();
    }

    public RawHidMeasurement? Latest
    {
        get
        {
            lock (_gate) return _latest;
        }
    }

    private string LatestPath => Path.Combine(_paths.DataDir, "logs", "raw-hid-latest.json");
    private string RuntimeRoot => _paths.RuntimeSearchDirs.FirstOrDefault(Directory.Exists) ?? _paths.RuntimeDir;

    public async Task<RawHidMeasurement> MeasureAsync(string mode = "rate", double seconds = 4, CancellationToken ct = default)
    {
        mode = mode == "buttons" ? "buttons" : "rate";
        seconds = mode == "buttons" ? Math.Clamp(seconds, 3, 20) : Math.Clamp(seconds, 2, 8);
        if (!await _gate.WaitAsync(0, ct).ConfigureAwait(false))
            return Fail("busy", "Raw HID 测量正在进行，请稍候。");
        bool bridgeWasRunning = false;
        RawHidMeasurement? result = null;
        try
        {
            if (!OperatingSystem.IsWindows()) return Fail("unsupported", "Raw HID 测量仅支持 Windows");
            WiredBridgeStatus bridge = _wired.GetStatus();
            bridgeWasRunning = bridge.Running;
            if (!bridge.Running)
                return Fail("bridge_not_running", "请先在连接中心启动「USB 有线桥接」。Raw HID 需要独占读取，不能用无线接收端或演示信号替代。");

            string runtime = RuntimeRoot;
            string python = _paths.PythonExe ?? Path.Combine(runtime, ".venv", "Scripts", "python.exe");
            string script = _paths.AssetPath("tools", "probe", "raw_hid_probe.py");
            if (!File.Exists(python)) return Fail("python_missing", "未找到运行环境的 Python，无法测量 Raw HID。");
            if (!File.Exists(script)) return Fail("probe_missing", "未找到 raw_hid_probe.py 测量脚本。");

            var stopResult = await _wired.StopAsync(ct).ConfigureAwait(false);
            if (!stopResult.Ok) return Fail("bridge_stop_failed", stopResult.Message);
            // Give Windows a moment to release the HID handle held by the bridge.
            await Task.Delay(800, ct).ConfigureAwait(false);

            RawHidMeasurement? lastBad = null;
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                string jsonLine;
                try
                {
                    jsonLine = await RunProbeAsync(python, script, runtime, seconds, mode, ct).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    return Fail("probe_failed", "Raw HID 测量失败：" + ex.Message);
                }
                RawHidMeasurement? parsed = Parse(jsonLine);
                if (parsed == null)
                    return Fail("probe_bad_output", "Raw HID 探针未返回有效结果（可能没有可读的 USB HID 路径，或手柄不在有线模式）。");
                if (parsed.Ok)
                {
                    result = parsed;
                    break;
                }
                lastBad = parsed;
                // A stream that stalls after <1s can look healthy by median gap
                // yet collapse in overall rate (observed once as 178 Hz). Retry
                // once rather than reporting that transient as the hardware rate.
                if (attempt < 2 && parsed.Error is "stream_stalled" or "too_few_reports")
                {
                    _logger.LogInformation("Raw HID 样本停滞（{Error}, idleTail={IdleTail} ms），重试一次", parsed.Error, parsed.IdleTailMs);
                    await Task.Delay(450, ct).ConfigureAwait(false);
                    continue;
                }
                break;
            }
            if (result == null)
            {
                string detail = lastBad?.Error switch
                {
                    "stream_stalled" => $"Raw HID 数据流在 {lastBad.Reports} 份报告后停顿（尾部空档 {lastBad.IdleTailMs:0} ms），已自动重试仍未成功。请确认没有其他程序同时读取 HID，然后重试。",
                    "too_few_reports" => "Raw HID 几乎收不到报告；请确认使用的是能传数据的 USB 线，且手柄处于有线模式。",
                    _ => "Raw HID 探针未返回有效结果（可能没有可读的 USB HID 路径，或手柄不在有线模式）。",
                };
                return Fail((lastBad?.Error ?? "probe_failed"), detail);
            }

            result.Mode = mode;
            result.BridgeWasRunning = bridgeWasRunning;
            result.MeasuredAt = DateTimeOffset.Now.ToString("o");
            if (mode == "buttons")
            {
                string rawOnly = result.RawOnlyObserved.Count == 0
                    ? "未观察到 Guide / Capture / Assistant"
                    : string.Join(" / ", result.RawOnlyObserved.Select(kv => $"{kv.Key}×{kv.Value}"));
                result.Message = $"Raw 17 键补测：观察到 {result.ObservedChannels}/17 个通道 · {rawOnly}（{result.Reports} 份 / {result.DurationS:0.0}s）";
            }
            else
            {
                result.Message = $"原始 HID 报告实测 {result.ObservedHz:0.0} Hz · 中位 {result.MedianMs:0.000} ms · P95 {result.P95Ms:0.000} ms（{result.Reports} 份 / {result.DurationS:0.00}s）";
                lock (_gate) _latest = result;
                SaveLatest(result);
            }
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Fail("cancelled", "Raw HID 测量已取消。");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Raw HID 测量异常");
            return Fail("measure_failed", "Raw HID 测量异常：" + ex.Message);
        }
        finally
        {
            if (bridgeWasRunning)
            {
                try
                {
                    using var restartCts = new CancellationTokenSource(TimeSpan.FromSeconds(18));
                    NetworkOperationResult restart = await _wired.StartAsync(restartCts.Token).ConfigureAwait(false);
                    if (result != null)
                    {
                        result.BridgeRestarted = restart.Ok;
                        result.BridgeRestartError = restart.Ok ? null : restart.Message;
                    }
                    RawHidMeasurement? latest = null;
                    lock (_gate) latest = _latest;
                    if (latest != null && !ReferenceEquals(latest, result))
                    {
                        latest.BridgeRestarted = restart.Ok;
                        latest.BridgeRestartError = restart.Ok ? null : restart.Message;
                    }
                    if (!restart.Ok) _logger.LogWarning("Raw HID 测量后重启 wired bridge 失败: {Message}", restart.Message);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Raw HID 测量后重启 wired bridge 异常");
                }
            }
            _gate.Release();
        }
    }

    private async Task<string> RunProbeAsync(string python, string script, string runtime, double seconds, string mode, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = python,
            WorkingDirectory = runtime,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = global::System.Text.Encoding.UTF8,
            StandardErrorEncoding = global::System.Text.Encoding.UTF8,
        };
        psi.ArgumentList.Add(script);
        psi.ArgumentList.Add("--mode");
        psi.ArgumentList.Add(mode);
        psi.ArgumentList.Add("--seconds");
        psi.ArgumentList.Add(seconds.ToString(global::System.Globalization.CultureInfo.InvariantCulture));
        using Process process = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 Raw HID 探针");
        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        Task<string> stderrTask = process.StandardError.ReadToEndAsync(ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(22));
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* best effort */ }
            if (ct.IsCancellationRequested) throw;
            throw new TimeoutException("探针超时（22 秒）");
        }
        string stdout = await stdoutTask.ConfigureAwait(false);
        string stderr = await stderrTask.ConfigureAwait(false);
        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(stdout) ? (stderr.Trim() is { Length: > 0 } e ? e[..Math.Min(e.Length, 240)] : "探针退出码 " + process.ExitCode) : stdout.Trim());
        string line = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault(l => l.StartsWith('{')) ?? "";
        if (line.Length == 0) throw new InvalidOperationException("探针没有输出 JSON");
        return line;
    }

    private static RawHidMeasurement? Parse(string line)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            JsonElement r = doc.RootElement;
            bool ok = r.TryGetProperty("ok", out JsonElement okEl) && okEl.ValueKind == JsonValueKind.True;
            string? error = r.TryGetProperty("error", out JsonElement errEl) && errEl.ValueKind == JsonValueKind.String ? errEl.GetString() : null;
            return new RawHidMeasurement
            {
                Ok = ok,
                Error = error,
                Mode = r.TryGetProperty("mode", out JsonElement modeEl) && modeEl.ValueKind == JsonValueKind.String ? modeEl.GetString() ?? "rate" : "rate",
                Seconds = GetDouble(r, "seconds"),
                DurationS = GetDouble(r, "durationS"),
                SpanS = GetDouble(r, "spanS"),
                IdleTailMs = GetDouble(r, "idleTailMs"),
                Reports = (int)GetDouble(r, "reports"),
                ObservedHz = GetDouble(r, "observedHz"),
                MedianMs = GetDouble(r, "medianMs"),
                MeanMs = GetDouble(r, "meanMs"),
                P95Ms = GetDouble(r, "p95Ms"),
                P99Ms = GetDouble(r, "p99Ms"),
                MinMs = GetDouble(r, "minMs"),
                MaxMs = GetDouble(r, "maxMs"),
                Over5Ms = (int)GetDouble(r, "over5Ms"),
                Over10Ms = (int)GetDouble(r, "over10Ms"),
                Observed = GetStringList(r, "observed"),
                Missing = GetStringList(r, "missing"),
                Counts = GetIntMap(r, "counts"),
                RawOnlyObserved = GetIntMap(r, "rawOnlyObserved"),
                ObservedChannels = (int)GetDouble(r, "observedChannels"),
                All17 = r.TryGetProperty("all17", out JsonElement allEl) && allEl.ValueKind == JsonValueKind.True,
            };
        }
        catch { return null; }
    }

    private static double GetDouble(JsonElement r, string name) =>
        r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    private static List<string> GetStringList(JsonElement r, string name)
    {
        var list = new List<string>();
        if (!r.TryGetProperty(name, out JsonElement v) || v.ValueKind != JsonValueKind.Array) return list;
        foreach (JsonElement item in v.EnumerateArray())
            if (item.ValueKind == JsonValueKind.String) list.Add(item.GetString() ?? "");
        return list;
    }

    private static Dictionary<string, int> GetIntMap(JsonElement r, string name)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (!r.TryGetProperty(name, out JsonElement v) || v.ValueKind != JsonValueKind.Object) return map;
        foreach (JsonProperty p in v.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.Number) map[p.Name] = p.Value.GetInt32();
        return map;
    }

    private RawHidMeasurement Fail(string error, string message) => new()
    {
        Ok = false,
        Error = error,
        Message = message,
        Source = "raw_hid_usb",
        BridgeWasRunning = _wired.GetStatus().Running,
    };

    private void SaveLatest(RawHidMeasurement result)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LatestPath)!);
            var options = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            File.WriteAllText(LatestPath, JsonSerializer.Serialize(result, options));
        }
        catch (Exception ex) { _logger.LogDebug(ex, "写入 Raw HID 最近结果失败"); }
    }

    private void LoadLatest()
    {
        try
        {
            if (!File.Exists(LatestPath)) return;
            RawHidMeasurement? parsed = JsonSerializer.Deserialize<RawHidMeasurement>(File.ReadAllText(LatestPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (parsed is { Ok: true }) _latest = parsed;
        }
        catch { /* stale/corrupt cache is ignored */ }
    }
}
