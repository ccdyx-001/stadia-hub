STADIA HUB v0.5.3 — Quick Start
================================
WHAT'S NEW
- Settings: driver cards now use fresh /api/drivers/status (READY without restart); runtime warning layout fixed (no more one-character columns).
- Firmware: missing image/tools were caused by a missing runtime; 0.5.3 adds a separate runtime pack + portable Python; image/cards now distinguish "镜像文件缺失" from hash mismatch; SDP / normal-USB order guidance added.
- Runtime pack: StadiaHub-runtime-v0.5.3-win-x64.zip (96.9MB, top-level runtime/: python 82.9MB + firmware_lab 24.2MB + stadiacast 52.5MB + tools/stadiacast-125hz). Extract it into the same folder as StadiaHub.exe -> <app>\runtime. It does NOT include tools/ffmpeg, logs, old .venv, drivers (app bundles them).

INSTALL (another PC)
1) Extract StadiaHub-v0.5.3-win-x64.zip into a folder.
2) Extract StadiaHub-runtime-v0.5.3-win-x64.zip into that same folder (creates runtime\).
3) Run StadiaHub.exe. Driver installers are bundled; accept UAC if missing drivers.
4) Firmware: Rescan -> expect 3/3 images available, 3.97MB each, SHA-256 matches archive; tools pass.

FIRMWARE ORDER (IMPORTANT)
1) Plug controller normally (18D1:9400). Run preflight -> records retail serial (99...).
2) Unplug; hold ... (Options) and plug USB; release; then hold ... + Assistant + A + Y ~1s -> SDP mode (1FC9:0135).
3) Run preflight again; when image/tools/serial/drivers pass, "实验性写入…" enables. Select "双模高刷".
4) Acknowledge no-full-backup; tick permanent + irreversible ONLY for a brand-new controller needing FIELD_RETURN eFuse; type serial; start.
5) Keep the app open: normal-mode serial is held in process memory. To leave SDP: unplug, wait 2s, replug normally (without the Options combo).
Backup/eFuse warnings stay by design. Full real-device flash / rollback is STILL UNVERIFIED; no full Flash backup exists.

VERIFIED IN 0.5.3 (see docs/VERIFICATION.md 1.33)
- Runtime zip extracted into app -> runtimeRoot=<app>\runtime; firmware 3/3, tools all true; preflight image+toolchain pass; trustedHash=true; no device -> writeEligible=false.
- Portable Python imports ssl/ctypes/cryptography/hid/usb/bleak; sdp/raw probe help OK; wired_bridge py_compile + runs with runtime\python\pythonw.exe.
- Build 0 warning/0 error; tests overview 10, link 56, telemetry 13, DNS/liveness 16 PASS.
- Not verified: real SDP->flashloader->application write->reboot/eFuse/rollback; clean-PC UAC driver install; runtime-pack wireless/BLE/wired long-run.
