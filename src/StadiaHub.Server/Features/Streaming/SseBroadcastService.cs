using System.Text.Json;
using System.Threading.Channels;
using StadiaHub.Server.Common;
using StadiaHub.Server.Features.Demo;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Models;

namespace StadiaHub.Server.Features.Streaming;

/// <summary>
/// Drives the slow SSE events: a status snapshot every 2 s (and immediately
/// after a demo toggle) plus a ": ping" keepalive comment every ~15 s. Telemetry
/// frames themselves are published directly by the sampler.
/// </summary>
public sealed class SseBroadcastService : BackgroundService
{
    private static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(15);

    private readonly StatusService _status;
    private readonly SseHub _hub;
    private readonly DemoState _demo;
    private readonly ILogger<SseBroadcastService> _logger;
    private readonly Channel<bool> _statusWake = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true, SingleWriter = false });
    private long _lastPingMs;

    public SseBroadcastService(StatusService status, SseHub hub, DemoState demo, ILogger<SseBroadcastService> logger)
    {
        _status = status;
        _hub = hub;
        _demo = demo;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _demo.Changed += OnDemoChanged;
        _lastPingMs = Environment.TickCount64;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await PublishStatusAsync(stoppingToken).ConfigureAwait(false);
                MaybePing();

                long deadline = Environment.TickCount64 + (long)StatusInterval.TotalMilliseconds;
                while (!stoppingToken.IsCancellationRequested)
                {
                    long remaining = deadline - Environment.TickCount64;
                    if (remaining <= 0) break;
                    MaybePing();
                    using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    waitCts.CancelAfter(TimeSpan.FromMilliseconds(remaining));
                    try
                    {
                        await _statusWake.Reader.ReadAsync(waitCts.Token).ConfigureAwait(false);
                        break; // demo toggled: push a fresh status right now
                    }
                    catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                    {
                        break; // 2 s deadline reached
                    }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally
        {
            _demo.Changed -= OnDemoChanged;
        }
    }

    private void OnDemoChanged(bool _)
    {
        // Called on the request thread; TryWrite never blocks.
        _statusWake.Writer.TryWrite(true);
    }

    private void MaybePing()
    {
        long now = Environment.TickCount64;
        if (now - _lastPingMs < (long)PingInterval.TotalMilliseconds) return;
        _hub.PublishPing();
        _lastPingMs = now;
    }

    private async Task PublishStatusAsync(CancellationToken ct)
    {
        if (!_hub.HasSubscribers) return;
        try
        {
            StatusDto status = await _status.BuildAsync(ct).ConfigureAwait(false);
            string json = JsonSerializer.Serialize(status, JsonDefaults.Options);
            _hub.PublishStatus(json);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "推送 status 事件失败");
        }
    }
}
