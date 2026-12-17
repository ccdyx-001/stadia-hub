STADIA HUB v0.4.1 — Quick Start
================================
NEW: "250 Hz" is clearly the HUB XINPUT SAMPLE RATE, not the wired controller's hardware report rate.
- Hardware USB Raw HID: last exclusive measurement 979.5 Hz (3918 reports / 4.00s, median 0.998 ms, P95 1.172 ms, >5ms 0).
  wired_bridge.py forwards every 11-byte HID report to ViGEm.
- XInput layer: read-only probe found ~535 new packets/s at 1 kHz polling (median change 1.00 ms, P95 5.00 ms);
  at 250 Hz polling ~230 new packets/s. Even 1 kHz polling cannot recover the full 1000 Hz hardware stream.
- Hub sampler: capped at 250 Hz (setting range 30–250). Overview big number is the measured average Hub sample rate.
- Overview now: HUB XINPUT SAMPLE RATE · AVG; chip "AVG · 设置 250 Hz · 上限 250"; visible note "不是手柄硬件回报率";
  new 硬件 Raw HID 回报率 row (last exclusive measurement + time) and a link to the Input Lab raw HID test.
- Input Lab: XINPUT SAMPLE RATE · HUB + REAL USB HID panel (the only place that shows ~980 Hz hardware rate).
  The Raw HID 4s test pauses the bridge for ~5s and auto-restarts it; it is not continuous 1000 Hz telemetry.

Also included: 0.4.0 four-step Link wizard (protect proxy → start chain → BLE provision → full power-cycle),
automatic ICS reset after hotspot password change, BLE full-restart guidance; 0.3.2 honest telemetry mean/window.
Verified: link_ui_tests 56 PASS; overview_rate_tests 7 PASS; TelemetryMetricTests 13 PASS; DNS/liveness 16 PASS;
XInputRateProbe read-only measurement; build 0 warning/0 error.
Not yet: continuous 1000 Hz Raw telemetry, real firmware write/unlock/rollback, raw 17/17, portable runtime, TUN coexistence.
