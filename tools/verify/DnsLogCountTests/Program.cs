using StadiaHub.Server.Features.Network;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Platform.Windows;

// No test framework is required: this tiny console harness exercises the pure
// DnsLogCounter logic against the exact JSONL shapes stadiacast writes.
int failures = 0;
void Check(bool condition, string name)
{
    Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    if (!condition) failures++;
}

string Q(string ts, string src, string name, bool flagged = false) =>
    $"{{\"ts\": \"{ts}\", \"event\": \"query\", \"action\": \"redirect\", \"answers\": [\"192.168.137.1\"], \"rtt_ms\": 0.0, \"proto\": \"udp\", \"src\": \"{src}\", \"from_controller\": {(flagged ? "true" : "false")}, \"id\": 1, \"qname\": \"{name}\", \"qtype\": \"A\"}}";
string Start(string ts) => $"{{\"ts\": \"{ts}\", \"event\": \"start\", \"listen\": \"0.0.0.0:53\"}}";

// 1) Previous-session queries must be discarded at a new receiver start.
var prior = new[]
{
    Start("2026-12-18T00:56:44.000+08:00"),
    Q("2026-12-18T00:56:44.674+08:00", "192.168.137.72:27052", "time.google.com"),
    Q("2026-12-18T00:56:44.863+08:00", "192.168.137.72:9758", "cloudcast-pa.googleapis.com"),
    Start("2026-12-18T01:04:28.527+08:00"),
    Q("2026-12-18T01:05:03.378+08:00", "192.168.137.1:63787", "time.google.com"),
};
DnsLogCounts a = DnsLogCounter.Count(prior);
Check(a.FromControllerQueries == 0, "stale queries before the latest start are not counted");
Check(a.TotalQueries == 1, "total counts only queries after the latest start");
Check(a.LastFromControllerQueryAt == null, "no controller timestamp from stale session");

// 2) Hotspot-subnet sources other than the host count even when from_controller is false.
var live = new[]
{
    Start("2026-12-18T01:04:28.527+08:00"),
    Q("2026-12-18T01:06:40.001+08:00", "192.168.137.72:27052", "time.google.com"),
    Q("2026-12-18T01:06:40.200+08:00", "192.168.137.1:9999", "time.google.com"),
    Q("2026-12-18T01:06:41.000+08:00", "192.168.137.72:9758", "play.googleapis.com"),
    Q("2026-12-18T01:06:42.000+08:00", "192.168.10.96:1234", "example.com", flagged: true),
};
DnsLogCounts b = DnsLogCounter.Count(live);
Check(b.FromControllerQueries == 3, "two hotspot-client queries + one explicitly flagged query counted");
Check(b.TotalQueries == 4, "total counts every query after start");
Check(b.LastFromControllerQueryAt == "2026-12-18T01:06:42.000+08:00", "last controller timestamp is tracked");

// 3) Empty / malformed input is harmless.
DnsLogCounts c = DnsLogCounter.Count(Array.Empty<string>());
Check(c.FromControllerQueries == 0 && c.TotalQueries == 0 && c.LastFromControllerQueryAt == null, "empty log is safe");

// 4) False-live gating: a hotspot-off receiver ghost must never count as live.
ReceiverObservation Rx(bool healthy, int controllers, double? lastSeen) => new()
{
    Running = healthy, Healthy = healthy, ControllerCount = controllers, LastSeenSeconds = lastSeen,
};
HotspotObservation Hs(string state, int clients) => new()
{
    Supported = true, Observed = true, State = state, ClientCount = clients,
};
Check(ControllerLiveness.IsWirelessLive(Rx(true, 1, 0.4), Hs("On", 1)), "fresh controller + hotspot On with one client is live");
Check(!ControllerLiveness.IsWirelessLive(Rx(true, 1, 179), Hs("On", 1)), "stale last_seen_s is NOT live");
Check(!ControllerLiveness.IsWirelessLive(Rx(true, 1, 0.4), Hs("Off", 0)), "hotspot Off is NOT live");
Check(!ControllerLiveness.IsWirelessLive(Rx(true, 1, 0.4), Hs("On", 0)), "zero hotspot clients is NOT live");
Check(!ControllerLiveness.IsWirelessLive(Rx(true, 0, 0.4), Hs("On", 1)), "zero controllers is NOT live");
Check(!ControllerLiveness.IsWirelessLive(Rx(false, 1, 0.4), Hs("On", 1)), "unhealthy receiver is NOT live");
Check(ControllerLiveness.IsRealUsbStadia(new DeviceObservation { Present = true, Stage = "normal" }), "normal USB stage counts as real wired controller");
Check(!ControllerLiveness.IsRealUsbStadia(new DeviceObservation { Present = true, Stage = "sdp" }), "SDP bootloader stage is not a controller");
Check(!ControllerLiveness.IsRealUsbStadia(new DeviceObservation { Present = false }), "absent USB is not a controller");

Console.WriteLine(failures == 0 ? "ALL DNS/LIVENESS TESTS PASSED" : $"{failures} TEST(S) FAILED");
return failures == 0 ? 0 : 1;
