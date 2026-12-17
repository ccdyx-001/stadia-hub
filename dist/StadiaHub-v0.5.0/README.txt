STADIA HUB v0.5.0 — Quick Start
================================
MAIN NUMBER IS NOW WHAT ACTUALLY ARRIVES (USB wired + wired_bridge live):
- Overview: RAW HID · REPORT RATE  (LIVE)
- Real measured on this PC: ~820–900 Hz from the live bridge, varying with load; window 600 reports / ~0.7 s; median ~1.00 ms, P95 ~2.0 ms.
- Hardware reference (exclusive Raw HID test, bridge paused): 979.5 Hz; median 0.998 ms; P95 1.172 ms.
- Hub XInput sample rate (max 250 Hz) is only the UI/3D update rate, shown in the methodology text, not the headline.
- Hardware row: 实时 857.1 Hz（bridge 实收）… 独占直读 979.5 Hz; links to Input Lab for an independent 4 s exclusive test.
- If no live Raw HID stats (wireless / USB unplugged / bridge stopped): the card falls back to HUB XINPUT SAMPLE RATE · AVG,
  explicitly marked "AVG · 上限 250 Hz / 当前无实时 Raw HID 统计 / 不是硬件回报率"; the hardware row shows the last exclusive
  measurement clearly marked 上次独占实测 (not live).
- Why bridge receives ~850 while exclusive read gets ~980: Python bridge loop/OS scheduling drops some reports; the headline
  shows what actually arrives. Getting live to ~980 needs bridge-loop optimization (not done). Hub XInput sampling is ~249 Hz.

Runtime requirement: local wired_bridge.py needs the hid-stats patch (backup .bak-pre-hidstats-20261218;
patch tools/runtime-patches/wired_bridge_hid_stats.patch). Stats go to %LOCALAPPDATA%\StadiaHub\logs\wired-hid-rate.json
every 0.5s via a dedicated daemon writer thread (never in the HID read loop). Venv pythonw is a launcher: stats pid is the
child interpreter, parentPid is the launcher PID Hub tracks; live matches either. Installers do not bundle this patch yet.

Also from 0.4.x: 4-step Link wizard; automatic ICS reset after hotspot password change; BLE full-restart guidance.
Verified on real USB: live=True 817–868 Hz; UI 863.3→857.1 Hz; exclusive 979.5; XInput 249.6; window 600/0.70 s.
Tests: overview_rate_tests 10 PASS; link_ui_tests 56; TelemetryMetricTests 13; DnsLogCountTests 16; build 0 warning/error.
Not yet: continuous wireless Raw HID stats; firmware flash; raw 17/17; portable runtime; TUN coexistence.
