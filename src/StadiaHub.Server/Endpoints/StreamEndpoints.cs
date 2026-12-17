using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using StadiaHub.Server.Common;
using StadiaHub.Server.Features.Streaming;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Features.Telemetry;
using StadiaHub.Server.Models;

namespace StadiaHub.Server.Endpoints;

/// <summary>
/// The single realtime endpoint: standard Server-Sent Events. The wire
/// sequence is hello (full status), telemetry (latest frame), then every new
/// telemetry frame plus a status event every 2 s (immediately after a demo
/// toggle) and a ": ping" comment every ~15 s.
/// </summary>
public static class StreamEndpoints
{
    public static void MapStreamEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/stream", HandleAsync);
    }

    private static async Task HandleAsync(
        HttpContext ctx,
        SseHub hub,
        StatusService status,
        TelemetryService telemetry,
        ILoggerFactory loggerFactory)
    {
        CancellationToken ct = ctx.RequestAborted;
        ILogger logger = loggerFactory.CreateLogger("StadiaHub.Stream");
        HttpResponse response = ctx.Response;

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        response.Headers["X-Accel-Buffering"] = "no";
        ctx.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

        SseHub.SseSubscription subscription = hub.Subscribe();
        logger.LogDebug("SSE 客户端已连接，当前订阅数 {Count}", hub.ClientCount);
        try
        {
            // 1) hello — fresh full status snapshot.
            StatusDto hello = await status.BuildAsync(ct).ConfigureAwait(false);
            await WriteEventAsync(response, "hello", JsonSerializer.Serialize(hello, JsonDefaults.Options), ct).ConfigureAwait(false);

            // 2) telemetry — latest frame, then every new frame from the hub.
            TelemetryFrame latest = telemetry.Latest;
            await WriteEventAsync(response, "telemetry", JsonSerializer.Serialize(latest, JsonDefaults.Options), ct).ConfigureAwait(false);
            long lastSeq = latest.Seq;

            var reader = subscription.Reader;
            while (!ct.IsCancellationRequested)
            {
                if (!await reader.WaitToReadAsync(ct).ConfigureAwait(false)) break;
                while (reader.TryRead(out SsePacket packet))
                {
                    // Frames queued between Subscribe() and reading Latest are not
                    // newer than what the client just received: skip them so seq
                    // stays strictly increasing on the wire.
                    if (packet.TelemetrySeq >= 0)
                    {
                        if (packet.TelemetrySeq <= lastSeq) continue;
                        lastSeq = packet.TelemetrySeq;
                    }
                    await WriteRawAsync(response, packet.Text, ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) { /* normal client disconnect / server shutdown */ }
        catch (IOException) { /* client vanished mid-write */ }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) logger.LogDebug(ex, "SSE 连接异常结束");
        }
        finally
        {
            subscription.Dispose();
            logger.LogDebug("SSE 客户端已断开，当前订阅数 {Count}", hub.ClientCount);
        }
    }

    private static async Task WriteEventAsync(HttpResponse response, string eventName, string json, CancellationToken ct)
    {
        await WriteRawAsync(response, "event: " + eventName + "\ndata: " + json + "\n\n", ct).ConfigureAwait(false);
    }

    private static async Task WriteRawAsync(HttpResponse response, string text, CancellationToken ct)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        await response.Body.WriteAsync(bytes, ct).ConfigureAwait(false);
        await response.Body.FlushAsync(ct).ConfigureAwait(false);
    }
}
