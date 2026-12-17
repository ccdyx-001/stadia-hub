using StadiaHub.Server.Common;
using StadiaHub.Server.Features.Network;

namespace StadiaHub.Server.Endpoints;

/// <summary>Read-only end-to-end wireless handshake diagnosis.</summary>
public static class HandshakeEndpoints
{
    public static void MapStadiaHubHandshakeApi(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder api = app.MapGroup("/api");

        api.MapGet("/handshake/diagnose", async (HandshakeDiagnosticsService diagnostics, CancellationToken ct) =>
            Results.Json(await diagnostics.AnalyzeAsync(ct).ConfigureAwait(false), JsonDefaults.Options));
    }
}
