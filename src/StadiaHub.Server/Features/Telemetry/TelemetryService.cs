using System.Diagnostics;
using System.Text.Json;
using StadiaHub.Server.Common;
using StadiaHub.Server.Features.Demo;
using StadiaHub.Server.Features.Settings;
using StadiaHub.Server.Features.Streaming;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Telemetry;

/// <summary>
/// Dedicated high-rate sampler. A single background thread polls XInput (or
/// synthesises the deterministic demo signal) at the configured rate, up to
/// 250 Hz (4 ms), and publishes every frame to SSE subscribers. When no
/// controller is present and demo is off it emits an idle frame at 4 Hz and
/// still watches for a controller so hot-plugging is picked up within 250 ms.
/// </summary>
public sealed class TelemetryService : BackgroundService
{
    private const int IdleIntervalMs = 250;
    private const int MinRateHz = 30;
    private const int MaxRateHz = 250;

    private readonly DemoState _demo;
    private readonly SettingsService _settings;
    private readonly XInputProbe _xinput;
    private readonly SseHub _hub;
    private readonly DetectionService _detection;
    private readonly DeviceProbe _deviceProbe;
    private readonly ILogger<TelemetryService> _logger;
    private readonly TaskCompletionSource _samplerStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private TelemetryFrame _latest;
    private long _seq;
    private long _framesEmitted;
    private int _publishErrorLogged;

    public TelemetryService(
        DemoState demo,
        SettingsService settings,
        XInputProbe xinput,
        SseHub hub,
        DetectionService detection,
        DeviceProbe deviceProbe,
        ILogger<TelemetryService> logger)
    {
        _demo = demo;
        _settings = settings;
        _xinput = xinput;
        _hub = hub;
        _detection = detection;
        _deviceProbe = deviceProbe;
        _logger = logger;
        // seq 0 is the initial idle frame, available immediately after startup.
        _latest = new TelemetryFrame { Seq = 0, Timestamp = AppInfo.UnixMs() };
    }

    /// <summary>Most recently sampled frame; immutable once published.</summary>
    public TelemetryFrame Latest => Volatile.Read(ref _latest);

    public long FramesEmitted => Interlocked.Read(ref _framesEmitted);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var thread = new Thread(() =>
        {
            try
            {
                SamplerLoop(stoppingToken);
            }
            catch (Exception ex)
            {
                if (!stoppingToken.IsCancellationRequested) _logger.LogError(ex, "遥测采样线程异常退出");
            }
            finally
            {
                _samplerStopped.TrySetResult();
            }
        })
        {
            IsBackground = true,
            Name = "StadiaHub.TelemetrySampler",
            Priority = ThreadPriority.AboveNormal,
        };
        thread.Start();

        // Keep the BackgroundService alive for as long as the sampler runs, then
        // wait briefly for the thread to release timer resolution on shutdown.
        try
        {
            await _samplerStopped.Task.WaitAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { await _samplerStopped.Task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch (TimeoutException) { _logger.LogWarning("遥测采样线程未在 2 秒内退出"); }
        }
    }

    private void SamplerLoop(CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        double nextDueMs = 0;
        double lastIntervalMs = -1;
        bool highResolution = false;
        bool demoWasEnabled = false;
        long demoStartTimestamp = 0;
        DateTime lastDeviceProbeUtc = DateTime.MinValue;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                double startMs = clock.Elapsed.TotalMilliseconds;

                bool demo = _demo.Enabled;
                if (demo && !demoWasEnabled) demoStartTimestamp = Stopwatch.GetTimestamp();
                demoWasEnabled = demo;

                int rateHz = Math.Clamp(_settings.Current.TelemetryRateHz, MinRateHz, MaxRateHz);
                int slot = -1;
                XInputReading reading = default;
                if (!demo)
                {
                    for (int candidate = 0; candidate < 4; candidate++)
                    {
                        if (_xinput.TryRead(candidate, out reading))
                        {
                            slot = candidate;
                            break;
                        }
                    }
                    // A dead wireless session leaves a ViGEm virtual pad behind
                    // that keeps reporting zeroed XInput frames. Only treat an
                    // XInput pad as live when the receiver+hotspot are fresh
                    // (wireless) or SetupAPI sees a real USB Stadia.
                    if (slot >= 0)
                    {
                        DetectionSnapshot snapshot = _detection.Current;
                        bool wirelessLive = ControllerLiveness.IsWirelessLive(snapshot.Receiver, snapshot.Hotspot);
                        bool usbPresent = ControllerLiveness.IsRealUsbStadia(_deviceProbe.LatestCached);
                        if (!wirelessLive && !usbPresent) slot = -1;
                    }
                    if (DateTime.UtcNow - lastDeviceProbeUtc > TimeSpan.FromSeconds(2))
                    {
                        lastDeviceProbeUtc = DateTime.UtcNow;
                        _ = _deviceProbe.ReadAsync();
                    }
                }

                bool active = demo || slot >= 0;
                double intervalMs = active ? 1000.0 / rateHz : IdleIntervalMs;

                if (active != highResolution)
                {
                    highResolution = active;
                    if (active) TimerResolution.TryBegin(1);
                    else TimerResolution.End(1);
                }

                // Re-anchor after a stall or a rate change so we never emit a burst.
                if (nextDueMs < startMs - 0.5 || Math.Abs(intervalMs - lastIntervalMs) > 0.05)
                    nextDueMs = startMs;
                lastIntervalMs = intervalMs;

                var frame = new TelemetryFrame
                {
                    Seq = ++_seq,
                    Timestamp = AppInfo.UnixMs(),
                };

                if (demo)
                {
                    frame.Connected = true;
                    frame.Source = "demo";
                    frame.Demo = true;
                    double elapsed = (Stopwatch.GetTimestamp() - demoStartTimestamp) / (double)Stopwatch.Frequency;
                    DemoSignalGenerator.Apply(elapsed, frame);
                }
                else if (slot >= 0)
                {
                    XInputTelemetryMapper.Apply(reading, frame);
                }
                // Otherwise the defaults already describe an idle frame: connected=false, source="none".

                PublishFrame(frame);

                // Fixed-rate cadence, with at least one interval of spacing after the
                // actual sample instant (so delays lower the rate instead of bursting).
                nextDueMs = Math.Max(nextDueMs + intervalMs, startMs + intervalMs);
                WaitUntil(nextDueMs, clock, ct);
            }
        }
        finally
        {
            if (highResolution) TimerResolution.End(1);
        }
    }

    private void PublishFrame(TelemetryFrame frame)
    {
        Volatile.Write(ref _latest, frame);
        Interlocked.Increment(ref _framesEmitted);
        if (!_hub.HasSubscribers) return;

        try
        {
            string json = JsonSerializer.Serialize(frame, JsonDefaults.Options);
            _hub.PublishTelemetry(frame.Seq, json);
        }
        catch (Exception ex)
        {
            // Serialization is deterministic; log once rather than 250 times a second.
            if (Interlocked.Exchange(ref _publishErrorLogged, 1) == 0)
                _logger.LogWarning(ex, "遥测帧序列化或广播失败");
        }
    }

    private static void WaitUntil(double dueMs, Stopwatch clock, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            double remaining = dueMs - clock.Elapsed.TotalMilliseconds;
            if (remaining <= 0) return;

            if (remaining > 1.4) Thread.Sleep((int)(remaining - 0.6));
            else if (remaining > 0.25) Thread.Yield();
            else Thread.SpinWait(64);
        }
    }
}
