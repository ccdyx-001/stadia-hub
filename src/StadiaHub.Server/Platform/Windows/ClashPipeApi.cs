using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StadiaHub.Server.Platform.Windows;

public sealed record ClashConfigState(bool Available, bool TunEnabled, string? Error = null);

/// <summary>
/// Minimal client for Clash Verge's local Mihomo named-pipe controller.
/// Only the two operations needed by the coexistence guard are implemented:
/// read the runtime tun flag and atomically toggle it. No subscription, node,
/// DNS or routing config is ever touched.
/// </summary>
public sealed class ClashPipeApi
{
    private readonly ILogger<ClashPipeApi> _logger;

    public ClashPipeApi(ILogger<ClashPipeApi> logger)
    {
        _logger = logger;
    }

    public async Task<ClashConfigState> GetConfigAsync(CancellationToken ct = default)
    {
        ClashEndpoint? endpoint = ReadEndpoint();
        if (endpoint == null) return new ClashConfigState(false, false, "未找到 Clash Verge 本地控制管道配置");

        try
        {
            (int status, string body) = await SendAsync(endpoint, "GET", "/configs", null, ct).ConfigureAwait(false);
            if (status is < 200 or >= 300)
                return new ClashConfigState(false, false, $"控制接口返回 HTTP {status}");
            using JsonDocument doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            bool tun = doc.RootElement.TryGetProperty("tun", out JsonElement tunEl) &&
                       tunEl.ValueKind == JsonValueKind.Object &&
                       tunEl.TryGetProperty("enable", out JsonElement enableEl) &&
                       enableEl.ValueKind == JsonValueKind.True;
            return new ClashConfigState(true, tun);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "读取 Clash 控制配置失败");
            return new ClashConfigState(false, false, "无法连接 Clash 本地控制接口");
        }
    }

    public async Task<(bool Ok, string Message)> SetTunEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        ClashEndpoint? endpoint = ReadEndpoint();
        if (endpoint == null) return (false, "未找到 Clash Verge 本地控制管道配置");
        string payload = enabled
            ? "{\"tun\":{\"enable\":true}}"
            : "{\"tun\":{\"enable\":false}}";
        try
        {
            (int status, _) = await SendAsync(endpoint, "PATCH", "/configs", payload, ct).ConfigureAwait(false);
            if (status is >= 200 and < 300)
                return (true, enabled ? "已恢复 TUN 模式" : "已暂停 TUN 模式");
            return (false, $"Clash 控制接口返回 HTTP {status}");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "切换 Clash TUN 状态失败");
            return (false, "无法修改 Clash TUN 状态，请确认 Clash Verge 正在运行");
        }
    }

    private async Task<(int Status, string Body)> SendAsync(
        ClashEndpoint endpoint, string method, string path, string? body, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var pipe = new NamedPipeClientStream(
            ".", endpoint.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Impersonation);
        await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);

        byte[] bodyBytes = string.IsNullOrEmpty(body) ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(body);
        string header =
            $"{method} {path} HTTP/1.1\r\n" +
            "Host: localhost\r\n" +
            $"Authorization: Bearer {endpoint.Secret}\r\n" +
            "Content-Type: application/json\r\n" +
            $"Content-Length: {bodyBytes.Length}\r\n" +
            "Connection: close\r\n\r\n";
        byte[] headerBytes = Encoding.UTF8.GetBytes(header);
        await pipe.WriteAsync(headerBytes.AsMemory(), timeout.Token).ConfigureAwait(false);
        if (bodyBytes.Length > 0)
            await pipe.WriteAsync(bodyBytes.AsMemory(), timeout.Token).ConfigureAwait(false);
        await pipe.FlushAsync(timeout.Token).ConfigureAwait(false);

        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192];
        int read;
        while ((read = await pipe.ReadAsync(chunk.AsMemory(), timeout.Token).ConfigureAwait(false)) > 0)
            buffer.Write(chunk, 0, read);

        string response = Encoding.UTF8.GetString(buffer.ToArray());
        int split = response.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        string head = split >= 0 ? response[..split] : response;
        string responseBody = split >= 0 ? response[(split + 4)..] : "";
        string firstLine = head.Split('\n', 2)[0].Trim();
        string[] parts = firstLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int status = parts.Length >= 2 && int.TryParse(parts[1], out int parsed) ? parsed : 0;
        return (status, responseBody);
    }

    private ClashEndpoint? ReadEndpoint()
    {
        try
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string configPath = Path.Combine(appData, "io.github.clash-verge-rev.clash-verge-rev", "config.yaml");
            if (!File.Exists(configPath)) return null;
            string? pipeValue = null;
            string secret = "";
            foreach (string line in File.ReadLines(configPath))
            {
                if (line.StartsWith("external-controller-pipe:", StringComparison.Ordinal))
                    pipeValue = line["external-controller-pipe:".Length..].Trim().Trim('\'', '"');
                else if (line.StartsWith("secret:", StringComparison.Ordinal))
                    secret = line["secret:".Length..].Trim().Trim('\'', '"');
            }
            if (string.IsNullOrWhiteSpace(pipeValue)) return null;
            Match m = Regex.Match(pipeValue, @"^\\\\\.\\pipe\\(?<name>.+)$");
            string pipeName = m.Success ? m.Groups["name"].Value : pipeValue.TrimStart('\\').Replace(@"\pipe\", "");
            if (string.IsNullOrWhiteSpace(pipeName)) return null;
            return new ClashEndpoint(pipeName, secret);
        }
        catch
        {
            return null;
        }
    }

    private sealed record ClashEndpoint(string PipeName, string Secret);
}
