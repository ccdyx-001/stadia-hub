namespace StadiaHub.Server.Features.Network;

/// <summary>Uniform result envelope for controllable network features.</summary>
public sealed record NetworkOperationResult(
    bool Ok,
    int StatusCode,
    string Message,
    string? Detail = null)
{
    public static NetworkOperationResult Success(string message, string? detail = null) =>
        new(true, 200, message, detail);

    public static NetworkOperationResult Fail(int statusCode, string message, string? detail = null) =>
        new(false, statusCode, message, detail);
}
