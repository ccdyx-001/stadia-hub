using System.Text.Json;
using StadiaHub.Server.Common;
using StadiaHub.Server.Features.Network;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Models;

namespace StadiaHub.Server.Endpoints;

/// <summary>
/// Write-side endpoints for the Link Operations module. Each handler delegates
/// to one controller and returns a uniform envelope plus the fresh status.
/// Kept separate from the read-only API so feature boundaries stay visible.
/// </summary>
public static class NetworkEndpoints
{
    public static void MapStadiaHubNetworkApi(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder api = app.MapGroup("/api");

        api.MapPost("/proxy/guard/enable", async (ProxyGuardService guard, StatusService status, DetectionService detection, CancellationToken ct) =>
        {
            GuardOperationResult result = await guard.EnableAsync(ct).ConfigureAwait(false);
            await detection.RefreshNowAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, null, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/proxy/guard/disable", async (ProxyGuardService guard, StatusService status, DetectionService detection, CancellationToken ct) =>
        {
            GuardOperationResult result = await guard.DisableAsync(ct).ConfigureAwait(false);
            await detection.RefreshNowAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, null, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/hotspot/start", async (HotspotController hotspot, StatusService status, CancellationToken ct) =>
        {
            NetworkOperationResult result = await hotspot.StartAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/hotspot/stop", async (HotspotController hotspot, StatusService status, CancellationToken ct) =>
        {
            NetworkOperationResult result = await hotspot.StopAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/hotspot/rebind", async (HotspotController hotspot, StatusService status, CancellationToken ct) =>
        {
            NetworkOperationResult result = await hotspot.RebindAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/hotspot/reset-ics", async (HotspotController hotspot, StatusService status, CancellationToken ct) =>
        {
            NetworkOperationResult result = await hotspot.ResetIcsAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/hotspot/configure", async (HttpContext ctx, HotspotController hotspot, StatusService status, CancellationToken ct) =>
        {
            (string? ssid, string? password, string? error) = await ReadHotspotConfigAsync(ctx, ct).ConfigureAwait(false);
            if (error != null)
                return Results.Json(new ApiErrorDto { Error = "invalid_request", Message = error }, JsonDefaults.Options, statusCode: 400);
            NetworkOperationResult result = await hotspot.ConfigureAsync(ssid, password, ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/receiver/start", async (ReceiverController receiver, StatusService status, CancellationToken ct) =>
        {
            NetworkOperationResult result = await receiver.StartAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/receiver/stop", async (ReceiverController receiver, StatusService status, CancellationToken ct) =>
        {
            NetworkOperationResult result = await receiver.StopAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/wired/start", async (WiredBridgeController wired, StatusService status, CancellationToken ct) =>
        {
            NetworkOperationResult result = await wired.StartAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/wired/stop", async (WiredBridgeController wired, StatusService status, CancellationToken ct) =>
        {
            NetworkOperationResult result = await wired.StopAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });

        api.MapPost("/provision", async (ProvisionController provision, StatusService status, CancellationToken ct) =>
        {
            NetworkOperationResult result = await provision.ProvisionCurrentHotspotAsync(ct).ConfigureAwait(false);
            return Respond(result.Ok, result.StatusCode, result.Message, result.Detail, await status.BuildAsync(ct).ConfigureAwait(false));
        });
    }

    private static IResult Respond(bool ok, int code, string message, string? detail, StatusDto status)
    {
        return Results.Json(new NetworkActionResponse
        {
            Ok = ok,
            Message = message,
            Detail = detail,
            Status = status,
        }, JsonDefaults.Options, statusCode: code);
    }

    private static async Task<(string? Ssid, string? Password, string? Error)> ReadHotspotConfigAsync(HttpContext ctx, CancellationToken ct)
    {
        try
        {
            using JsonDocument doc = await JsonDocument.ParseAsync(ctx.Request.Body, cancellationToken: ct).ConfigureAwait(false);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (null, null, "请求体必须是 JSON 对象");
            string? ssid = root.TryGetProperty("ssid", out JsonElement s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            string? password = root.TryGetProperty("password", out JsonElement p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            if (string.IsNullOrWhiteSpace(ssid)) return (null, null, "缺少热点名称 ssid");
            return (ssid.Trim(), password ?? "", null);
        }
        catch (JsonException)
        {
            return (null, null, "请求体不是有效的 JSON");
        }
    }

    public sealed class NetworkActionResponse
    {
        public bool Ok { get; set; }
        public string Message { get; set; } = "";
        public string? Detail { get; set; }
        public StatusDto? Status { get; set; }
    }
}
