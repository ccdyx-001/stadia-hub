STADIA HUB v0.3.2 — Quick Start
================================
NEW in 0.3.2: Honest telemetry metrics.
- TELEMETRY RATE big number is now the actual average throughput in the rolling window:
  rate = 1000 * interval_count / time_span. Previously it was 1000/median(interval), which read
  250.0 Hz even when the real average was ~235 Hz (median ignores occasional long gaps).
- "420 samples" was the rolling-window cap (SERIES_LIMIT=420), not a total. Now the UI shows
  "滚动窗口 N 间隔 · 会话 N 帧"; the session frame counter keeps growing (and the first-frame
  off-by-one is fixed). Median interval and jitter are shown separately.
- PIPELINE LATENCY is labelled as a one-way observation: sample timestamp -> page receipt on the
  same PC. It is NOT controller/game end-to-end latency.
- A visible 实测口径 paragraph and card tooltips explain every formula. When disconnected all
  KPIs show — and windows/session are cleared.
- Tests: node tools/verify/TelemetryMetricTests.mjs = 13 PASS; DNS/liveness = 16 PASS.

USAGE (same as 0.3.1)
- Wireless: 连接中心 -> 启动无线链路 -> UAC YES -> 5GHz hotspot -> fully power-cycle controller:
  hold Stadia ~4s until light off -> wait 3–5s -> short-press 1–2s until first vibration -> wait 20–30s.
- If associated but controllers=0: click 修复无线 DNS（UAC） (YES), then full power-cycle.
- Do not close/rebind hotspot or hot-plug USB while wireless is active.
- Closing hotspot externally: within seconds UI becomes 等待手柄 / NO SIGNAL, battery —; no stale data.

Not yet verified: real firmware write/unlock/rollback, Guide/Capture/Assistant raw 17/17,
portable runtime bundling, TUN coexistence, PS4/audio/rumble/multi-controller/long-run.
