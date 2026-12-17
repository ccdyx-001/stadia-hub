using System.Net;
using System.Net.Sockets;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Network;

public sealed class HandshakeCheck
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>pass | warn | fail | info</summary>
    public string Status { get; set; } = "info";
    public string Detail { get; set; } = "";
}

public sealed class HandshakeDiagnosticDto
{
    public string CheckedAt { get; set; } = "";
    /// <summary>ok | waiting-client | waiting-dns | waiting-dtls | waiting-config | error</summary>
    public string Verdict { get; set; } = "waiting-config";
    public string Summary { get; set; } = "";
    public string Advice { get; set; } = "";
    public List<HandshakeCheck> Checks { get; set; } = new();
    public int ClientCount { get; set; }
    public int ControllerCount { get; set; }
    public int GamepadCount { get; set; }
    public int FromControllerQueries { get; set; }
    public string? LastFromControllerQueryAt { get; set; }
    public string AdvertiseIp { get; set; } = "";
}

/// <summary>
/// Read-only end-to-end diagnosis of the wireless handshake path. It checks the
/// receiver, hotspot clients, DNS/TCP listeners, a synthetic DNS redirect query
/// and the receiver's from_controller query count; then tells the user which
/// layer is waiting. It never writes network state or wakes the controller.
/// </summary>
public sealed class HandshakeDiagnosticsService
{
    private readonly RuntimePaths _paths;
    private readonly DetectionService _detection;
    private readonly ReceiverProbe _receiverProbe;
    private readonly ILogger<HandshakeDiagnosticsService> _logger;

    public HandshakeDiagnosticsService(RuntimePaths paths, DetectionService detection, ReceiverProbe receiverProbe, ILogger<HandshakeDiagnosticsService> logger)
    {
        _paths = paths;
        _detection = detection;
        _receiverProbe = receiverProbe;
        _logger = logger;
    }

    public async Task<HandshakeDiagnosticDto> AnalyzeAsync(CancellationToken ct = default)
    {
        await _detection.EnsureFastAsync().ConfigureAwait(false);
        ReceiverObservation rx = await _receiverProbe.ReadAsync(ct).ConfigureAwait(false);
        HotspotObservation hs = _detection.Current.Hotspot;
        bool hotspotOn = string.Equals(hs.State, "On", StringComparison.OrdinalIgnoreCase);
        int clients = hs.ClientCount;
        int controllers = rx.ControllerCount;
        int gamepads = rx.GamepadCount;
        string advertiseIp = string.IsNullOrWhiteSpace(rx.AdvertiseIp) ? "192.168.137.1" : rx.AdvertiseIp!;

        (int fromController, int totalQueries, string? lastFromControllerAt) = ReadDnsLog();
        (bool AllPresent, string Detail) tcp = CheckTcpListeners();
        bool udp53 = CheckUdpListener(53);
        (bool? dnsRedirectOk, string dnsDetail) = hotspotOn ? TestDnsRedirect(advertiseIp) : (null, "热点未开启，跳过 DNS 重定向测试");

        var checks = new List<HandshakeCheck>
        {
            new() { Id = "receiver", Label = "Stadiacast 接收端与 8008 控制面", Status = rx.Running && rx.Healthy ? "pass" : "fail",
                Detail = rx.Running && rx.Healthy ? $"v{rx.Version ?? "?"} · healthy · 通告 IP {advertiseIp} · {controllers} CTRL / {gamepads} PAD" : "接收端未运行或 8008 不健康" },
            new() { Id = "hotspot", Label = "5GHz 热点", Status = hotspotOn ? "pass" : "fail",
                Detail = hotspotOn ? $"{hs.Ssid} · {hs.Band} · {clients} 个客户端" : "热点未开启" },
            new() { Id = "dns_listener", Label = "UDP 53 DNS sink 监听", Status = udp53 ? "pass" : "fail",
                Detail = udp53 ? "0.0.0.0:53 有监听（ICS 与 stadiacast 可同时绑定）" : "UDP 53 无监听" },
            new() { Id = "tcp_listeners", Label = "接收端 443 / 80 / 8008 监听", Status = tcp.AllPresent ? "pass" : "fail",
                Detail = tcp.Detail },
            new() { Id = "dns_redirect", Label = "DNS 重定向（time.google.com → 热点 IP）", Status = dnsRedirectOk == true ? "pass" : dnsRedirectOk == false ? "fail" : "info",
                Detail = dnsDetail },
            new() { Id = "client", Label = "热点客户端", Status = clients > 0 ? "pass" : "warn",
                Detail = clients > 0 ? $"{clients} 个客户端已关联热点（含手柄）" : "当前没有客户端连上热点" },
            new() { Id = "controller_dns", Label = "来自手柄的 DNS 查询", Status = fromController > 0 ? "pass" : "warn",
                Detail = fromController > 0
                    ? $"共 {fromController} 条来自手柄网段（192.168.137.x，非主机）的查询 · 最近 {lastFromControllerAt ?? "?"}（总查询 {totalQueries}）"
                    : $"0 条来自手柄网段的 DNS 查询（总查询 {totalQueries}；仅本机/其他来源）" },
            new() { Id = "controller", Label = "Stadiacast 控制器会话", Status = controllers > 0 ? "pass" : "warn",
                Detail = controllers > 0 ? $"{controllers} 个控制器 · {gamepads} 个虚拟手柄" : "controllers=0：尚未建立 Stadia 无线会话" },
        };

        string verdict;
        string summary;
        string advice;
        if (controllers > 0)
        {
            verdict = "ok";
            summary = "无线手柄已建立会话：controllers > 0。";
            advice = "可以回到主控台/输入实验室验证无线输入。";
        }
        else if (!(rx.Running && rx.Healthy) || !hotspotOn)
        {
            verdict = "waiting-config";
            summary = "无线链路尚未就绪：接收端或热点未运行。";
            advice = "回到连接中心，点击「启动无线链路」，等待接收端 healthy 与热点 On。";
        }
        else if (clients == 0)
        {
            verdict = "waiting-client";
            summary = "接收端与热点就绪，但热点上没有客户端。";
            advice = "手柄没有连上 Wi‑Fi：短按 Stadia 约 1 秒唤醒（感到第一次震动即松手）；若只闪一下没震动，等 2–3 秒再短按一次。若从未配网，先做 BLE 配网（橙灯）。";
        }
        else if (fromController == 0)
        {
            verdict = "waiting-dns";
            summary = "手柄已关联 Wi‑Fi，但还没有向接收端发起 DNS/握手。";
            advice = "先短按 Stadia 约 1 秒唤醒并等 10 秒；若只闪灯无震动，先充到 50% 以上，再长按 4 秒关机→短按 1–2 秒开机（等两次短震动+稳定灯）。若刚刚重启过接收端而热点原本就开着，点「重绑热点（修 DNS）」后再唤醒。";
        }
        else
        {
            verdict = "waiting-dtls";
            summary = $"已收到 {fromController} 条手柄 DNS 查询，但控制器会话尚未建立。";
            advice = "DNS 已到达。若 server.jsonl 只有 play.googleapis.com 的 tls_refused（reason=clearcut-block tls，属于正常防关机设计）而没有 cloudcast-pa / cloudcast-gmsg 查询，说明手柄停在 Clearcut 60 秒重试中：请完整断电重启（长按约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒），不要只短按。若已出现 cloudcast 查询，再检查 443/DTLS 与接收端日志。";
        }

        return new HandshakeDiagnosticDto
        {
            CheckedAt = DateTimeOffset.Now.ToString("o"),
            Verdict = verdict,
            Summary = summary,
            Advice = advice,
            Checks = checks,
            ClientCount = clients,
            ControllerCount = controllers,
            GamepadCount = gamepads,
            FromControllerQueries = fromController,
            LastFromControllerQueryAt = lastFromControllerAt,
            AdvertiseIp = advertiseIp,
        };
    }

    private (int FromController, int TotalQueries, string? LastFromControllerAt) ReadDnsLog()
    {
        try
        {
            var candidates = new List<string> { Path.Combine(_paths.DataDir, "logs", "receiver", "dns.jsonl") };
            string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StadiaHub", "logs", "receiver", "dns.jsonl");
            if (!candidates.Contains(local, StringComparer.OrdinalIgnoreCase)) candidates.Add(local);
            string? path = candidates.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (path == null) return (0, 0, null);
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fs);
            var lines = new Queue<string>();
            while (reader.ReadLine() is { } line)
            {
                lines.Enqueue(line);
                if (lines.Count > 1200) lines.Dequeue();
            }
            // Reset counters at each receiver start (inside DnsLogCounter) so a
            // previous session's queries cannot make the current, still-sleeping
            // controller look like "DNS arrived, waiting for DTLS".
            DnsLogCounts counts = DnsLogCounter.Count(lines);
            return (counts.FromControllerQueries, counts.TotalQueries, counts.LastFromControllerQueryAt);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "读取 dns.jsonl 失败");
            return (0, 0, null);
        }
    }

    private static (bool AllPresent, string Detail) CheckTcpListeners()
    {
        try
        {
            var ports = global::System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveTcpListeners().Where(p => p.Port is 443 or 80 or 8008).Select(p => p.Port).ToHashSet();
            bool all = ports.Contains(443) && ports.Contains(80) && ports.Contains(8008);
            return (all, all ? "443 / 80 / 8008 均在监听" : "缺少端口：" + string.Join("、", new[] { 443, 80, 8008 }.Where(p => !ports.Contains(p))));
        }
        catch (Exception ex) { return (false, "监听检查失败：" + ex.Message); }
    }

    private static bool CheckUdpListener(int port)
    {
        try
        {
            return global::System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(p => p.Port == port);
        }
        catch { return false; }
    }

    private (bool? Ok, string Detail) TestDnsRedirect(string advertiseIp)
    {
        try
        {
            if (!IPAddress.TryParse(advertiseIp, out IPAddress? address) || address.AddressFamily != AddressFamily.InterNetwork)
                return (null, $"无法解析通告 IP：{advertiseIp}");
            byte[] query = BuildDnsQuery("time.google.com", 0x5354);
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.ReceiveTimeout = 1600;
            udp.Send(query, query.Length, new IPEndPoint(address, 53));
            IPEndPoint? remote = null;
            byte[] response = udp.Receive(ref remote);
            byte[] expected = address.GetAddressBytes();
            bool hasRedirect = false, hasQueryId = response.Length >= 2 && response[0] == 0x53 && response[1] == 0x54;
            for (int i = 12; i + 3 < response.Length; i++)
                if (response[i] == expected[0] && response[i + 1] == expected[1] && response[i + 2] == expected[2] && response[i + 3] == expected[3]) { hasRedirect = true; break; }
            if (hasRedirect)
                return (true, $"查询 time.google.com → {address}；响应命中重定向 IP {address}（{response.Length} bytes）");
            return (false, $"收到 {response.Length} 字节响应，但未包含重定向 IP {address}（queryIdOk={hasQueryId}）");
        }
        catch (SocketException ex)
        {
            return (false, "DNS 重定向探针超时/被拒：" + ex.SocketErrorCode);
        }
        catch (Exception ex)
        {
            return (false, "DNS 重定向探针失败：" + ex.Message);
        }
    }

    private static byte[] BuildDnsQuery(string host, ushort id)
    {
        var body = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
        foreach (string label in host.Split('.'))
        {
            body.Add((byte)label.Length);
            body.AddRange(global::System.Text.Encoding.ASCII.GetBytes(label));
        }
        body.Add(0);
        body.AddRange(new byte[] { 0x00, 0x01, 0x00, 0x01 });
        return body.ToArray();
    }
}
