using System.Text.RegularExpressions;

namespace StadiaHub.Server.Features.Network;

public sealed record DnsLogCounts(int FromControllerQueries, int TotalQueries, string? LastFromControllerQueryAt);

/// <summary>
/// Counts DNS queries only for the current receiver session (resets at each
/// dns.jsonl start event) and treats hotspot-subnet sources other than the host
/// as controller queries. The helper's own from_controller flag compares to
/// --controller-ip (default 192.168.2.2), which stays false on 192.168.137.x.
/// </summary>
public static class DnsLogCounter
{
    private static readonly Regex SrcRegex = new("\"src\":\\s*\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex TsRegex = new("\"ts\":\\s*\"([^\"]+)\"", RegexOptions.Compiled);

    public static DnsLogCounts Count(IEnumerable<string> lines)
    {
        int fromController = 0, total = 0;
        string? lastAt = null;
        foreach (string line in lines)
        {
            if (line.Contains("\"event\": \"start\"", StringComparison.Ordinal))
            {
                fromController = 0;
                total = 0;
                lastAt = null;
                continue;
            }
            if (!line.Contains("\"event\": \"query\"", StringComparison.Ordinal)) continue;
            total++;
            bool flagged = line.Contains("\"from_controller\": true", StringComparison.Ordinal);
            bool fromClientSubnet = false;
            Match src = SrcRegex.Match(line);
            if (src.Success)
            {
                string raw = src.Groups[1].Value;
                int colon = raw.LastIndexOf(':');
                string ip = colon > 0 ? raw[..colon] : raw;
                fromClientSubnet = ip.StartsWith("192.168.137.", StringComparison.Ordinal) && ip != "192.168.137.1";
            }
            if (!flagged && !fromClientSubnet) continue;
            fromController++;
            Match ts = TsRegex.Match(line);
            if (ts.Success) lastAt = ts.Groups[1].Value;
        }
        return new DnsLogCounts(fromController, total, lastAt);
    }
}
