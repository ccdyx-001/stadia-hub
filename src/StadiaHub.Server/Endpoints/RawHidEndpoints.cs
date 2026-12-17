using StadiaHub.Server.Common;
using StadiaHub.Server.Features.Telemetry;
using System.Text.Json;

namespace StadiaHub.Server.Endpoints;

/// <summary>Exclusive raw-HID rate measurement (briefly pauses the wired bridge).</summary>
public static class RawHidEndpoints
{
    public static void MapStadiaHubRawHidApi(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder api = app.MapGroup("/api");

        api.MapGet("/rawhid/latest", (RawHidMeasureService measure) =>
            Results.Json(new { ok = true, latest = measure.Latest }, JsonDefaults.Options));

        api.MapPost("/rawhid/measure", async (HttpRequest request, RawHidMeasureService measure, CancellationToken ct) =>
        {
            string mode = "rate";
            double seconds = 4;
            try
            {
                using var reader = new StreamReader(request.Body);
                string body = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(body))
                {
                    using JsonDocument doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("mode", out JsonElement modeEl) && modeEl.ValueKind == JsonValueKind.String)
                        mode = modeEl.GetString() ?? "rate";
                    if (doc.RootElement.TryGetProperty("seconds", out JsonElement secEl) && secEl.ValueKind == JsonValueKind.Number)
                        seconds = secEl.GetDouble();
                }
            }
            catch (JsonException)
            {
                return Results.Json(new RawHidMeasurement
                {
                    Ok = false, Error = "invalid_json", Message = "请求体应为合法 JSON，例如 {\"mode\":\"buttons\",\"seconds\":15}",
                }, JsonDefaults.Options, statusCode: 400);
            }
            mode = mode == "buttons" ? "buttons" : "rate";
            RawHidMeasurement result = await measure.MeasureAsync(mode, seconds, ct).ConfigureAwait(false);
            return Results.Json(result, JsonDefaults.Options);
        });
    }
}
