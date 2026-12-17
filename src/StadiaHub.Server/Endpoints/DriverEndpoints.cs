using StadiaHub.Server.Common;
using StadiaHub.Server.Features.Drivers;

namespace StadiaHub.Server.Endpoints;

/// <summary>Read-only driver status plus the opt-in elevated bootstrap trigger.</summary>
public static class DriverEndpoints
{
    public static void MapStadiaHubDriverApi(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder api = app.MapGroup("/api");

        api.MapGet("/drivers/status", async (DriverController drivers, CancellationToken ct) =>
            Results.Json(await drivers.GetStatusAsync(ct).ConfigureAwait(false), JsonDefaults.Options));

        api.MapPost("/drivers/install", async (DriverController drivers, CancellationToken ct) =>
        {
            DriverOperationResult result = await drivers.StartInstallAsync(ct).ConfigureAwait(false);
            DriverStatusDto status = await drivers.GetStatusAsync(ct).ConfigureAwait(false);
            return Results.Json(new
            {
                ok = result.Ok,
                message = result.Message,
                detail = result.Detail,
                status,
            }, JsonDefaults.Options, statusCode: result.StatusCode);
        });
    }
}
