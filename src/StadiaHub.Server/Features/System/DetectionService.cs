using StadiaHub.Server.Common;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.System;

/// <summary>Immutable snapshot of everything discovered about the machine.</summary>
public sealed record DetectionSnapshot
{
    public ReceiverObservation Receiver { get; init; } = new();
    public HotspotObservation Hotspot { get; init; } = HotspotObservation.Unobserved(false);
    public ProxyObservation Proxy { get; init; } = new();
    public DriverPresence Drivers { get; init; } = new(false, false, false);
    public bool WifiSupported { get; init; }
    public long ObservedAtUnixMs { get; init; }
}

/// <summary>
/// Keeps a cached, read-only view of the environment so API handlers never run
/// expensive probes inline. A baseline is built synchronously in the
/// constructor, then a fast phase (receiver + proxy + drivers) runs on demand,
/// followed by hotspot WinRT probing and a 5 s refresh loop.
/// </summary>
public sealed class DetectionService : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

    private readonly ReceiverProbe _receiver;
    private readonly HotspotProbe _hotspot;
    private readonly ProxyProbe _proxy;
    private readonly SystemProbe _system;
    private readonly ILogger<DetectionService> _logger;
    private readonly object _fastLock = new();
    private Task? _fastTask;
    private DetectionSnapshot _current;

    public DetectionService(
        RuntimePaths paths,
        SystemProbe system,
        ReceiverProbe receiver,
        HotspotProbe hotspot,
        ProxyProbe proxy,
        ILogger<DetectionService> logger)
    {
        _system = system;
        _receiver = receiver;
        _hotspot = hotspot;
        _proxy = proxy;
        _logger = logger;

        // Baseline: only cheap facts, so /api/status is useful from the first request.
        bool wifi = ReadWifiSafe();
        _current = new DetectionSnapshot
        {
            Receiver = new ReceiverObservation
            {
                Installed = paths.StadiaCastExe != null && File.Exists(paths.StadiaCastExe),
                Version = paths.StadiaCastVersion,
                Port = 8008,
                Observed = false,
            },
            Hotspot = HotspotObservation.Unobserved(wifi),
            Proxy = new ProxyObservation(),
            Drivers = ReadDriversSafe(),
            WifiSupported = wifi,
            ObservedAtUnixMs = AppInfo.UnixMs(),
        };
    }

    public DetectionSnapshot Current => Volatile.Read(ref _current);

    /// <summary>
    /// Starts (once) and awaits the fast probe phase. The returned task never
    /// faults: probes enforce their own short timeouts and failures are logged.
    /// </summary>
    public Task EnsureFastAsync()
    {
        lock (_fastLock)
        {
            _fastTask ??= ProbeFastAsync();
            return _fastTask;
        }
    }

    /// <summary>
    /// Force a fresh probe after a controlled network action (hotspot / TUN /
    /// receiver change) so the very next /api/status reflects reality rather
    /// than waiting for the five-second cache refresh.
    /// </summary>
    public Task RefreshNowAsync(CancellationToken ct = default) => RefreshAllAsync(ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await EnsureFastAsync().ConfigureAwait(false);
            if (stoppingToken.IsCancellationRequested) return;

            // Slow phase: Windows Mobile Hotspot via PowerShell 5.1 WinRT (~1 s).
            await RefreshHotspotAsync(stoppingToken).ConfigureAwait(false);
            if (stoppingToken.IsCancellationRequested) return;

            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(RefreshInterval, stoppingToken).ConfigureAwait(false);
                await RefreshAllAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task ProbeFastAsync()
    {
        try
        {
            Task<ReceiverObservation> receiverTask = _receiver.ReadAsync(CancellationToken.None);
            Task<ProxyObservation> proxyTask = _proxy.ReadAsync(CancellationToken.None);
            await Task.WhenAll(receiverTask, proxyTask).ConfigureAwait(false);

            DetectionSnapshot previous = Current;
            DetectionSnapshot next = previous with
            {
                Receiver = receiverTask.Result,
                Proxy = proxyTask.Result,
                Drivers = ReadDriversSafe(),
                WifiSupported = ReadWifiSafe(),
                ObservedAtUnixMs = AppInfo.UnixMs(),
            };
            Volatile.Write(ref _current, next);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "快速系统探测失败，保留基线状态");
        }
    }

    private async Task RefreshHotspotAsync(CancellationToken ct)
    {
        try
        {
            HotspotObservation hotspot = await _hotspot.ReadAsync(ct).ConfigureAwait(false);
            DetectionSnapshot previous = Current;
            if (!hotspot.Observed && previous.Hotspot.Observed) return;
            Volatile.Write(ref _current, previous with
            {
                Hotspot = hotspot,
                ObservedAtUnixMs = AppInfo.UnixMs(),
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "热点状态探测失败");
        }
    }

    private async Task RefreshAllAsync(CancellationToken ct)
    {
        DetectionSnapshot previous = Current;
        Task<ReceiverObservation> receiverTask = _receiver.ReadAsync(ct);
        Task<HotspotObservation> hotspotTask = _hotspot.ReadAsync(ct);
        Task<ProxyObservation> proxyTask = _proxy.ReadAsync(ct);
        try
        {
            await Task.WhenAll(receiverTask, hotspotTask, proxyTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "系统探测部分失败，沿用上一份可用快照");
        }

        ReceiverObservation receiver = receiverTask.IsCompletedSuccessfully ? receiverTask.Result : previous.Receiver;
        ProxyObservation proxy = proxyTask.IsCompletedSuccessfully ? proxyTask.Result : previous.Proxy;
        HotspotObservation hotspot = previous.Hotspot;
        if (hotspotTask.IsCompletedSuccessfully)
        {
            HotspotObservation fresh = hotspotTask.Result;
            // Keep the last observed state if the helper failed transiently.
            if (fresh.Observed || !previous.Hotspot.Observed) hotspot = fresh;
        }

        Volatile.Write(ref _current, new DetectionSnapshot
        {
            Receiver = receiver,
            Hotspot = hotspot,
            Proxy = proxy,
            Drivers = ReadDriversSafe(),
            WifiSupported = ReadWifiSafe(),
            ObservedAtUnixMs = AppInfo.UnixMs(),
        });
    }

    private bool ReadWifiSafe()
    {
        try { return _system.HasWifiAdapter(); }
        catch { return false; }
    }

    private DriverPresence ReadDriversSafe()
    {
        try { return _system.ReadDrivers(); }
        catch { return new DriverPresence(false, false, false); }
    }
}
