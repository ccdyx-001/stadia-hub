using System.Diagnostics;
using System.Text;
using System.Text.Json;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Firmware;

public sealed class FlashStartRequest
{
    public string FirmwareId { get; set; } = "";
    public string Serial { get; set; } = "";
    public bool Permanent { get; set; }
    public bool AcknowledgeNoBackup { get; set; }
    public bool AcknowledgeIrreversible { get; set; }
}

public sealed class FlashStepDto
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>pending | running | done | skipped | failed</summary>
    public string Status { get; set; } = "pending";
    public string Detail { get; set; } = "";
}

public sealed class FlashSessionDto
{
    public string Id { get; set; } = "";
    /// <summary>idle | running | success | failed</summary>
    public string State { get; set; } = "idle";
    public string Phase { get; set; } = "";
    public string Message { get; set; } = "";
    public bool Ok { get; set; }
    public string FirmwareId { get; set; } = "";
    public string FirmwareName { get; set; } = "";
    public string? Serial { get; set; }
    public bool Permanent { get; set; }
    public string StartedAt { get; set; } = "";
    public string? FinishedAt { get; set; }
    public List<FlashStepDto> Steps { get; set; } = new();
    public List<string> Logs { get; set; } = new();
}

public sealed record FlashStartOutcome(bool Ok, int StatusCode, string Message, FlashSessionDto? Session);

/// <summary>
/// Experimental, heavily gated firmware write orchestration. It mirrors the
/// proven sequence in firmware_lab/flash_oneclick.ps1 (SDP overrun → flashloader
/// → Application B write → reboot) but runs inside the Hub. It is only reachable
/// when PnP proves the controller is already in SDP / Flashloader, the typed
/// serial matches the pre-SDP retail serial, the image hash is whitelisted and
/// explicit no-backup / eFuse acknowledgements are supplied.
///
/// End-to-end hardware write validation is still pending. Do not describe this
/// path as verified or fully recoverable.
/// </summary>
public sealed class FirmwareWriteService
{
    private static readonly Dictionary<string, string> TrustedHashes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dual"] = "fa6e505ada18632d8a2c0a9bda8982bd20010bb62e6bb124ff17409f8ed2b5b0",
        ["wired_only"] = "666023c3d3376be07bcfdb3e1acd5471fe383d0d6caadce1bc1b2b64445d3fcb",
        ["stock"] = "4545a7bcc889b911f19409ae363586806922c1423ca519ccdb44c595c1d9c261",
    };

    private readonly RuntimePaths _paths;
    private readonly FirmwareService _firmware;
    private readonly DeviceProbe _deviceProbe;
    private readonly ILogger<FirmwareWriteService> _logger;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private FlashSessionDto? _session;
    private bool _running;

    public FirmwareWriteService(RuntimePaths paths, FirmwareService firmware, DeviceProbe deviceProbe, ILogger<FirmwareWriteService> logger)
    {
        _paths = paths;
        _firmware = firmware;
        _deviceProbe = deviceProbe;
        _logger = logger;
    }

    public bool IsRunning { get { lock (_lock) return _running; } }

    public FlashSessionDto? Snapshot()
    {
        lock (_lock) return _session == null ? null : Clone(_session);
    }

    public async Task<FlashStartOutcome> StartAsync(FlashStartRequest request, CancellationToken ct = default)
    {
        await _startGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (IsRunning) return new(false, 409, "已有固件写入会话正在进行。", Snapshot());
            if (!request.AcknowledgeNoBackup)
                return new(false, 400, "必须明确确认：目前没有完整 Flash 备份与已实测回滚路径。", Snapshot());

            List<FirmwareItem> library = await _firmware.GetLibraryAsync(ct).ConfigureAwait(false);
            FirmwareItem? fw = library.FirstOrDefault(f => string.Equals(f.Id, request.FirmwareId, StringComparison.OrdinalIgnoreCase));
            if (fw == null) return new(false, 404, "未找到固件目标：" + request.FirmwareId, Snapshot());
            if (!fw.Available || string.IsNullOrWhiteSpace(fw.Sha256))
                return new(false, 400, "目标镜像不可用或尚未完成 SHA-256 计算。", Snapshot());
            if (!TrustedHashes.TryGetValue(fw.Id, out string? expected) || !string.Equals(expected, fw.Sha256, StringComparison.OrdinalIgnoreCase))
                return new(false, 400, "目标镜像 SHA-256 与可信白名单不一致，已阻断写入。", Snapshot());

            DeviceObservation device = await _deviceProbe.ReadAsync(ct, force: true).ConfigureAwait(false);
            if (!device.Present || device.Stage is not ("sdp" or "flashloader"))
                return new(false, 409, $"设备当前不在可写入阶段（stage={device.Stage}）。请按说明先将手柄进入 SDP 模式（1FC9:0135），成功预检后再发起写入。", Snapshot());
            if (request.Permanent && device.Stage != "sdp")
                return new(false, 409, "永久解锁只能从 SDP 模式发起；当前设备已在 Flashloader。请重新进入 SDP，或选择“不烧 eFuse”。", Snapshot());
            if (request.Permanent && !request.AcknowledgeIrreversible)
                return new(false, 400, "永久解锁会烧写 FIELD_RETURN eFuse（不可逆）；必须显式勾选确认。", Snapshot());

            string? knownSerial = _deviceProbe.LastNormalSerial;
            if (string.IsNullOrWhiteSpace(knownSerial))
                return new(false, 409, "尚未记录刷写前的零售版序列号。请先用普通 USB 模式运行一次开箱预检，再进入 SDP 模式。", Snapshot());
            if (string.IsNullOrWhiteSpace(request.Serial) || !string.Equals(request.Serial.Trim(), knownSerial, StringComparison.OrdinalIgnoreCase))
                return new(false, 400, $"序列号确认不匹配。请输入普通 USB 模式识别到的零售版序列号（{knownSerial}）。", Snapshot());

            string runtime = RuntimeRoot;
            string python = _paths.PythonExe ?? Path.Combine(runtime, ".venv", "Scripts", "python.exe");
            string sdpScript = Path.Combine(runtime, "firmware_lab", "sdp_win", "win_sdp_overrun.py");
            string toolScript = Path.Combine(runtime, "firmware_lab", "stadiatool_win", "stadiatool.py");
            if (!File.Exists(python) || !File.Exists(sdpScript) || !File.Exists(toolScript) || !File.Exists(fw.Path))
                return new(false, 500, "固件写入工具链不完整（python / SDP / stadiatool / 镜像文件缺失）。", Snapshot());

            var steps = new List<FlashStepDto>();
            if (device.Stage == "sdp")
            {
                steps.Add(new FlashStepDto
                {
                    Id = "unlock",
                    Label = request.Permanent ? "永久解锁 FIELD_RETURN eFuse（不可逆）" : "SDP 临时解锁（RAM patch）",
                    Status = "pending",
                });
                steps.Add(new FlashStepDto { Id = "flashloader", Label = "加载 Flashloader", Status = "pending" });
            }
            else
            {
                steps.Add(new FlashStepDto { Id = "unlock", Label = "解锁", Status = "skipped", Detail = "已处于 Flashloader" });
                steps.Add(new FlashStepDto { Id = "flashloader", Label = "加载 Flashloader", Status = "skipped", Detail = "已处于 Flashloader" });
            }
            steps.Add(new FlashStepDto { Id = "write", Label = "写入 Application B 并校验", Status = "pending" });
            steps.Add(new FlashStepDto { Id = "reboot", Label = "等待手柄重启", Status = "pending" });

            var session = new FlashSessionDto
            {
                Id = Guid.NewGuid().ToString("N")[..12],
                State = "running",
                Phase = "starting",
                Message = "写入会话已开始。请勿拔线、断电或让电脑休眠。",
                FirmwareId = fw.Id,
                FirmwareName = fw.Name,
                Serial = knownSerial,
                Permanent = request.Permanent,
                StartedAt = DateTimeOffset.Now.ToString("o"),
                Steps = steps,
            };
            lock (_lock)
            {
                _running = true;
                _session = session;
            }
            Log(session, $"[hub] 目标 {fw.Name} · {Path.GetFileName(fw.Path)} · SHA {fw.Sha256![..16]}…");
            Log(session, $"[hub] 设备阶段 {device.Stage} · 序列号 {knownSerial} · permanent={request.Permanent}");
            Log(session, "[hub] 安全确认：已勾选无完整备份风险；" + (request.Permanent ? "eFuse 永久解锁已确认。" : "本次不烧 eFuse。"));
            Log(session, "[hub] 警告：该写入路径尚未做完整真机回滚验收，请自行承担风险。");

            _ = Task.Run(() => RunAsync(session, fw, request.Permanent, device.Stage));
            return new(true, 202, "写入会话已启动；请保持连接并观察控制台。", Snapshot());
        }
        catch (OperationCanceledException)
        {
            return new(false, 499, "请求取消。", Snapshot());
        }
        finally
        {
            _startGate.Release();
        }
    }

    private string RuntimeRoot => _paths.RuntimeSearchDirs.FirstOrDefault(Directory.Exists) ?? _paths.RuntimeDir;

    private async Task RunAsync(FlashSessionDto session, FirmwareItem fw, bool permanent, string startStage)
    {
        string runtime = RuntimeRoot;
        string python = _paths.PythonExe ?? Path.Combine(runtime, ".venv", "Scripts", "python.exe");
        string sdpDir = Path.Combine(runtime, "firmware_lab", "sdp_win");
        string toolDir = Path.Combine(runtime, "firmware_lab", "stadiatool_win");
        string sdpScript = Path.Combine(sdpDir, "win_sdp_overrun.py");
        string toolScript = Path.Combine(toolDir, "stadiatool.py");
        try
        {
            if (startStage == "sdp")
            {
                SetPhase(session, "unlock", "正在发送 SDP 解锁 payload…");
                int code = await RunPythonAsync(session, python, sdpScript, sdpDir,
                    permanent ? new[] { "--permanent" } : Array.Empty<string>(), 180, permanent ? "REOPEN\n" : null);
                if (code != 0) throw new FlashStepException("unlock", $"win_sdp_overrun.py 退出码 {code}");
                Log(session, $"[hub] 解锁/overrun 步骤完成（exit {code}）。");
                if (!await WaitForStageAsync("sdp", 30)) throw new FlashStepException("unlock", "解锁后未在限定时间内观察到 SDP 重新枚举");

                SetPhase(session, "flashloader", "正在加载 Flashloader…");
                int loaderCode = await RunPythonAsync(session, python, toolScript, toolDir, new[] { "flashloader" }, 150, null);
                if (loaderCode != 0) throw new FlashStepException("flashloader", $"stadiatool.py flashloader 退出码 {loaderCode}");
                Log(session, "[hub] Flashloader 加载命令完成，等待 15A2:0073 枚举…");
                if (!await WaitForStageAsync("flashloader", 30)) throw new FlashStepException("flashloader", "未在限定时间内观察到 Flashloader (15A2:0073)");
            }
            else
            {
                Log(session, "[hub] 起始阶段已是 Flashloader，跳过解锁与加载。");
                MarkStep(session, "unlock", "skipped");
                MarkStep(session, "flashloader", "skipped");
            }

            SetPhase(session, "write", "正在写入 Application B（请绝对不要断电/拔线）…");
            int writeCode = await RunPythonAsync(session, python, toolScript, toolDir, new[] { "flash_firmware", fw.Path }, 420, null);
            if (writeCode != 0) throw new FlashStepException("write", $"stadiatool.py flash_firmware 退出码 {writeCode}");
            MarkStep(session, "write", "done", "写入命令已成功返回");
            Log(session, "[hub] 固件写入命令返回成功。等待手柄自动重启…");

            SetPhase(session, "reboot", "等待手柄自动重启为普通 USB 模式…");
            bool rebooted = await WaitForStageAsync("normal", 40);
            MarkStep(session, "reboot", rebooted ? "done" : "skipped", rebooted ? "已重新枚举为普通 USB 模式" : "未在 20 秒内确认重启，请查看手柄状态");
            Log(session, rebooted ? "[hub] 手柄已重启并重新枚举为普通 USB 模式。" : "[hub] 未观察到自动重启（可能稍后完成）；写入本身已返回成功。");

            lock (_lock)
            {
                session.State = "success";
                session.Ok = true;
                session.Phase = "done";
                session.Message = rebooted
                    ? "固件写入流程完成，手柄已重启为普通 USB 模式。请重新插拔并运行直连/输入验收。"
                    : "固件写入命令成功，但未确认手柄重启；请检查手柄是否已恢复为普通 USB 模式。";
                session.FinishedAt = DateTimeOffset.Now.ToString("o");
                _running = false;
            }
            Log(session, "[hub] 会话成功结束。请注意：真机全量回滚验收尚未完成。");
        }
        catch (FlashStepException ex)
        {
            MarkStep(session, ex.StepId, "failed", ex.Message);
            Fail(session, ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "固件写入会话异常");
            Fail(session, "写入会话异常：" + ex.Message);
        }
    }

    private sealed class FlashStepException : Exception
    {
        public string StepId { get; }
        public FlashStepException(string stepId, string message) : base(message) => StepId = stepId;
    }

    private void Fail(FlashSessionDto session, string message)
    {
        lock (_lock)
        {
            session.State = "failed";
            session.Ok = false;
            session.Phase = "failed";
            session.Message = message;
            session.FinishedAt = DateTimeOffset.Now.ToString("o");
            _running = false;
        }
        Log(session, "[hub] 写入失败：" + message);
        Log(session, "[hub] 未自动重试。请保持手柄连接并参考归档恢复步骤；不要反复上电。");
    }

    private async Task<bool> WaitForStageAsync(string stage, int attempts)
    {
        for (int i = 0; i < attempts; i++)
        {
            await Task.Delay(700).ConfigureAwait(false);
            try
            {
                DeviceObservation obs = await _deviceProbe.ReadAsync(force: true).ConfigureAwait(false);
                if (obs.Present && obs.Stage == stage) return true;
            }
            catch { /* polling */ }
        }
        return false;
    }

    private async Task<int> RunPythonAsync(FlashSessionDto session, string python, string script, string workingDirectory,
        string[] args, int timeoutSeconds, string? stdinLine)
    {
        var psi = new ProcessStartInfo
        {
            FileName = python,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdinLine != null,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(script);
        foreach (string arg in args) psi.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = psi };
        process.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log(session, e.Data); };
        process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log(session, "[stderr] " + e.Data); };
        Log(session, $"[hub] 执行 {Path.GetFileName(script)} {string.Join(" ", args)}");
        if (!process.Start()) throw new InvalidOperationException("无法启动固件工具进程");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (stdinLine != null)
        {
            await process.StandardInput.WriteAsync(stdinLine).ConfigureAwait(false);
            await process.StandardInput.FlushAsync().ConfigureAwait(false);
            try { process.StandardInput.Close(); } catch { }
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            throw new FlashStepException(session.Phase == "unlock" ? "unlock" : session.Phase == "flashloader" ? "flashloader" : session.Phase == "write" ? "write" : "reboot",
                $"{Path.GetFileName(script)} 超时（{timeoutSeconds} 秒）");
        }
        // Give async output handlers a moment to drain.
        await Task.Delay(250).ConfigureAwait(false);
        return process.ExitCode;
    }

    private void SetPhase(FlashSessionDto session, string stepId, string phase)
    {
        lock (_lock)
        {
            session.Phase = stepId;
            session.Message = phase;
            FlashStepDto? step = session.Steps.FirstOrDefault(s => s.Id == stepId);
            if (step != null && step.Status == "pending")
            {
                step.Status = "running";
                step.Detail = phase;
            }
        }
        Log(session, "[hub] " + phase);
    }

    private void MarkStep(FlashSessionDto session, string stepId, string status, string? detail = null)
    {
        lock (_lock)
        {
            FlashStepDto? step = session.Steps.FirstOrDefault(s => s.Id == stepId);
            if (step == null) return;
            step.Status = status;
            if (!string.IsNullOrWhiteSpace(detail)) step.Detail = detail;
        }
    }

    private void Log(FlashSessionDto session, string line)
    {
        string stamped = $"{DateTime.Now:HH:mm:ss} {line}";
        lock (_lock)
        {
            session.Logs.Add(stamped);
            if (session.Logs.Count > 360) session.Logs.RemoveRange(0, session.Logs.Count - 360);
        }
    }

    private static FlashSessionDto Clone(FlashSessionDto s) => new()
    {
        Id = s.Id, State = s.State, Phase = s.Phase, Message = s.Message, Ok = s.Ok,
        FirmwareId = s.FirmwareId, FirmwareName = s.FirmwareName, Serial = s.Serial,
        Permanent = s.Permanent, StartedAt = s.StartedAt, FinishedAt = s.FinishedAt,
        Steps = s.Steps.Select(x => new FlashStepDto { Id = x.Id, Label = x.Label, Status = x.Status, Detail = x.Detail }).ToList(),
        Logs = new List<string>(s.Logs),
    };
}
