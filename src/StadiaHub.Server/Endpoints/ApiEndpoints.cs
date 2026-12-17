using System.Text.Json;
using StadiaHub.Server.Common;
using StadiaHub.Server.Features.Demo;
using StadiaHub.Server.Features.Diagnostics;
using StadiaHub.Server.Features.Firmware;
using StadiaHub.Server.Features.Network;
using StadiaHub.Server.Features.Settings;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Features.Telemetry;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Endpoints;

/// <summary>All REST endpoints except the SSE stream. Handlers stay thin and delegate to feature services.</summary>
public static class ApiEndpoints
{
    private const int MaxJsonBodyBytes = 64 * 1024;

    public static void MapStadiaHubApi(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder api = app.MapGroup("/api");

        api.MapGet("/health", (DemoState demo) => Json(new HealthDto
        {
            Status = "ok",
            Service = AppInfo.ServiceName,
            Version = AppInfo.Version,
            Timestamp = AppInfo.UtcNowIso(),
            Demo = demo.Enabled,
            UptimeSeconds = AppInfo.UptimeSeconds,
        }));

        api.MapGet("/status", async (StatusService status, CancellationToken ct) =>
            Json(await status.BuildAsync(ct).ConfigureAwait(false)));

        api.MapGet("/telemetry", (TelemetryService telemetry) => Json(telemetry.Latest));

        api.MapGet("/demo", (DemoState demo) => Json(new DemoStateDto { Enabled = demo.Enabled }));
        api.MapPost("/demo", ToggleDemoAsync);

        api.MapGet("/settings", (SettingsService settings) => Json(settings.Current));
        api.MapPut("/settings", PutSettingsAsync);

        api.MapGet("/firmware/library", async (FirmwareService firmware, CancellationToken ct) =>
            Json(await firmware.GetLibraryAsync(ct).ConfigureAwait(false)));

        api.MapGet("/firmware/status", async (FirmwareService firmware, CancellationToken ct) =>
            Json(await firmware.GetStatusAsync(ct).ConfigureAwait(false)));

        api.MapGet("/firmware/device", async (DeviceProbe probe, CancellationToken ct) =>
            Json(await probe.ReadAsync(ct).ConfigureAwait(false)));

        api.MapPost("/firmware/preflight", async (HttpRequest request, FirmwarePreflightService preflight, CancellationToken ct) =>
        {
            string? firmwareId = null;
            try
            {
                using JsonDocument doc = await JsonDocument.ParseAsync(request.Body, cancellationToken: ct).ConfigureAwait(false);
                if (doc.RootElement.TryGetProperty("firmwareId", out JsonElement idEl) && idEl.ValueKind == JsonValueKind.String)
                    firmwareId = idEl.GetString();
            }
            catch (JsonException)
            {
                return Error(400, "invalid_json", "请求体必须是合法 JSON，例如 {\"firmwareId\":\"dual\"}");
            }
            if (string.IsNullOrWhiteSpace(firmwareId)) return Error(400, "missing_firmware_id", "缺少 firmwareId");
            FirmwarePreflightDto? result = await preflight.RunAsync(firmwareId, ct).ConfigureAwait(false);
            return result == null ? Error(404, "firmware_not_found", $"未找到固件目标：{firmwareId}") : Json(result);
        });

        api.MapGet("/firmware/flash/status", (FirmwareWriteService flashWriter) => Json(flashWriter.Snapshot()));

        api.MapPost("/firmware/flash", async (HttpRequest request, FirmwareWriteService flashWriter, CancellationToken ct) =>
        {
            FlashStartRequest req = new();
            try
            {
                using JsonDocument doc = await JsonDocument.ParseAsync(request.Body, cancellationToken: ct).ConfigureAwait(false);
                JsonElement r = doc.RootElement;
                req.FirmwareId = GetString(r, "firmwareId");
                req.Serial = GetString(r, "serial");
                req.Permanent = GetBool(r, "permanent");
                req.AcknowledgeNoBackup = GetBool(r, "acknowledgeNoBackup");
                req.AcknowledgeIrreversible = GetBool(r, "acknowledgeIrreversible");
            }
            catch (JsonException)
            {
                return Error(400, "invalid_json", "请求体必须为合法 JSON。");
            }
            FlashStartOutcome outcome = await flashWriter.StartAsync(req, ct).ConfigureAwait(false);
            return Results.Json(new { ok = outcome.Ok, message = outcome.Message, session = outcome.Session },
                JsonDefaults.Options, statusCode: outcome.StatusCode);
        });

        api.MapGet("/diagnostics", (DiagnosticsService diagnostics) => Json(diagnostics.Build()));

        api.MapPost("/app/shutdown", async (
            IHostApplicationLifetime lifetime,
            ILoggerFactory loggerFactory,
            ReceiverController receiver,
            HotspotController hotspot,
            WiredBridgeController wired,
            ProxyGuardService guard,
            FirmwareWriteService flashWriter) =>
        {
            if (flashWriter.IsRunning)
                return Error(409, "flash_in_progress", "固件写入正在进行中，不能关闭 Stadia Hub。请等待写入结束后再退出。");
            loggerFactory.CreateLogger("StadiaHub.Api").LogInformation("收到 /api/app/shutdown 请求，服务即将关闭");
            // Collapse everything the Hub owns in the only safe order: receiver
            // first, network second, proxy restoration last. Never restore TUN
            // while the hotspot is still broadcasting.
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(22));
                await wired.StopAsync(cts.Token).ConfigureAwait(false);
                await receiver.StopAsync(cts.Token).ConfigureAwait(false);
                await hotspot.StopAsync(cts.Token).ConfigureAwait(false);
                if (guard.IsActive)
                    await guard.DisableAsync(cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                loggerFactory.CreateLogger("StadiaHub.Api").LogWarning(ex, "退出收束过程中出现异常");
            }
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(150).ConfigureAwait(false);
                    lifetime.StopApplication();
                }
                catch { /* shutting down */ }
            });
            return Json(new ApiMessageDto { Ok = true, Message = "无线链路已收束，服务正在关闭" });
        });
    }

    private static async Task<IResult> ToggleDemoAsync(
        HttpContext ctx,
        DemoState demo,
        SettingsService settings,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        (JsonDocument? document, IResult? bodyError) = await ReadJsonAsync(ctx.Request, ct).ConfigureAwait(false);
        if (bodyError != null) return bodyError;
        using (document)
        {
            JsonElement root = document!.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("enabled", out JsonElement enabledElement) ||
                !TryGetBool(enabledElement, out bool enabled))
            {
                return Error(400, "invalid_request", "请求体应为 {\"enabled\": true|false}");
            }

            // Flip the live signal first so the next sampled frame and the immediate
            // status broadcast both reflect the new state, then persist demoMode.
            demo.Set(enabled);
            bool persisted;
            try
            {
                persisted = await settings.SetDemoModeAsync(enabled, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                persisted = false;
                loggerFactory.CreateLogger("StadiaHub.Api").LogWarning(ex, "保存 demoMode 时出现异常");
            }
            if (!persisted)
            {
                loggerFactory.CreateLogger("StadiaHub.Api").LogWarning("演示信号已切换，但 demoMode 未能写入设置文件");
            }

            return Json(new DemoToggleResponse
            {
                Enabled = enabled,
                Message = enabled ? "演示信号已开启" : "演示信号已关闭",
            });
        }
    }

    private static async Task<IResult> PutSettingsAsync(
        HttpContext ctx,
        SettingsService settings,
        DemoState demo,
        CancellationToken ct)
    {
        (JsonDocument? document, IResult? bodyError) = await ReadJsonAsync(ctx.Request, ct).ConfigureAwait(false);
        if (bodyError != null) return bodyError;
        using (document)
        {
            SettingsUpdateOutcome outcome = await settings.PatchAsync(document!.RootElement, ct).ConfigureAwait(false);
            if (!outcome.Ok)
            {
                return Error(outcome.ErrorStatus, outcome.ErrorStatus == 500 ? "settings_write_failed" : "invalid_settings",
                    outcome.Error ?? "设置无效");
            }

            // settings.demoMode and the live demo switch are kept in sync.
            if (outcome.DemoModeSpecified) demo.Set(outcome.Settings.DemoMode);
            return Json(outcome.Settings);
        }
    }

    private static async Task<(JsonDocument? Document, IResult? Error)> ReadJsonAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is > MaxJsonBodyBytes)
            return (null, Error(413, "payload_too_large", "请求体过大"));

        try
        {
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[4096];
            int total = 0;
            int read;
            while ((read = await request.Body.ReadAsync(chunk.AsMemory(0, chunk.Length), ct).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > MaxJsonBodyBytes) return (null, Error(413, "payload_too_large", "请求体过大"));
                buffer.Write(chunk, 0, read);
            }
            if (total == 0) return (null, Error(400, "invalid_json", "请求体不能为空"));
            buffer.Position = 0;
            JsonDocument document = await JsonDocument.ParseAsync(buffer, cancellationToken: ct).ConfigureAwait(false);
            return (document, null);
        }
        catch (JsonException)
        {
            return (null, Error(400, "invalid_json", "请求体不是有效的 JSON"));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
    }

    private static bool TryGetBool(JsonElement element, out bool value)
    {
        if (element.ValueKind == JsonValueKind.True) { value = true; return true; }
        if (element.ValueKind == JsonValueKind.False) { value = false; return true; }
        value = false;
        return false;
    }

    private static string GetString(JsonElement r, string name) =>
        r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool GetBool(JsonElement r, string name) =>
        r.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    private static IResult Json<T>(T value, int statusCode = StatusCodes.Status200OK) =>
        Results.Json(value, JsonDefaults.Options, statusCode: statusCode);

    private static IResult Error(int statusCode, string error, string message) =>
        Results.Json(new ApiErrorDto { Error = error, Message = message }, JsonDefaults.Options, statusCode: statusCode);
}
