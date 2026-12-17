STADIA HUB v0.3.1 — Quick Start
================================
0.31 FIX: Real-time honesty. Status + telemetry + UI are now gated by ControllerLiveness:
  wireless requires receiver healthy AND hotspot On AND clientCount>0 AND last_seen_s<=6s.
  A dead/closed hotspot can no longer show "wireless online", old battery or LIVE events.
  Wired requires a real USB Stadia in normal stage (normal DeviceProbe). Ghost ViGEm XInput
  frames are discarded (telemetry idle, connected=false, source=none).
  On disconnect the event tape/rate windows/history are cleared; LIVE -> NO SIGNAL.

USAGE
- Wireless: 连接中心 -> 启动无线链路 -> click YES in UAC (automatic ICS reset) ->
  5GHz hotspot starts -> fully power-cycle controller: long-press Stadia ~4s until light off
  -> wait 3–5s -> short-press 1–2s until first vibration -> wait 20–30s.
- Short presses may only trigger Clearcut retry (play.googleapis.com) and never discovery.
- If associated but controllers=0, click 「修复无线 DNS（UAC）」 (YES) then full power-cycle.
- Do NOT close/rebind the hotspot or hot-plug USB while wireless is active.
  To switch to USB: long-press Stadia ~4s to power off, then plug USB.
- Closing the hotspot externally: within a few seconds UI turns to 等待手柄 / NO SIGNAL,
  battery —, counts 0; no stale data is shown.

NEW in 0.3.1
- ControllerLiveness (hotspot/client/last_seen gating), DeviceProbe normal-stage wired
  detection, ReceiverProbe.last_seen_s, TelemetryService ghost-frame filtering,
  disconnect session reset, LIVE/NO SIGNAL labels, dynamic event tape empty state.
- Tests: tools/verify/DnsLogCountTests = 7 DNS + 9 liveness assertions all pass.
0.3.0: automatic UAC ICS reset in 启动无线链路 / 修复无线 DNS（UAC）.
0.2.9: wireless battery, wired bridge auto-heal, single receiver mutex, 2.6s order.
0.2.4: experimental gated firmware write (END-TO-END UNVERIFIED).
Not yet verified: real firmware write/unlock/rollback, Guide/Capture/Assistant raw 17/17,
portable runtime bundling, TUN coexistence.
