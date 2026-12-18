STADIA HUB v0.5.2 — Quick Start
================================
FIXES THE "driver still will not install" ROOT CAUSE:
- v0.5.1 shipped installers, but editing install-drivers.ps1 stripped its UTF-8 BOM. Hub runs Windows PowerShell 5.1, which decodes BOM-less .ps1 as ANSI/GBK -> Chinese strings became invalid tokens -> parse error, script never ran, no result JSON, UAC flashed and UI waited.
- 0.5.2 restores UTF-8 BOM on install-drivers.ps1 + network PS helpers; verified with Windows PowerShell 5.1 directly (exit 0, ok=true, alreadyInstalled=true here).
- Driver install hardening: Unblock-File, WorkingDirectory = installer folder (VB-CABLE needs sibling files), HidHideCLI found via ProgramFiles env vars.
- Bundled installers remain: ViGEmBus 1.22.0, VB-CABLE (full folder), HidHide 1.5.230 under tools\drivers\installers (17MB).

RELATIVE PATHS:
- Runtime now searched relative first: --runtime-dir -> STADIAHUB_RUNTIME_DIR -> <app>\runtime -> <app>\..\runtime -> <app>\..\..\runtime -> repo\runtime -> repo\..\runtime -> legacy D:\google stadia last.
- Helpers (hotspot/reset ICS/install drivers/BLE/Raw HID/battery) resolve app directory first; wired_bridge.py uses STADIAHUB_RUNTIME_DIR or ../../ relative; wifi_provision_bridge.py no longer hardcodes D:; settings text updated.
- Verified portable layout: dist extracted to temp + runtime junction next to app -> runtimeRoot=<app>\runtime, runtimeAvailable=true, installersAvailable=true, helperAvailable=true, installersRoot=<app>\runtime\drivers.
- Still NOT bundled: runtime assets (stadiacast, .venv, tools/stadiacast-125hz, firmware_lab; effective ~292MB). Put a copy as <app>\runtime or sibling runtime. .venv still points to C:\software\miniconda3 and needs that base Python on the other PC; portable Python is next step.

ON THE OTHER PC:
1) Use v0.5.2 zip (replace 0.5.1). 2) Settings -> Check & complete drivers -> accept UAC. 3) If it still fails, send %LOCALAPPDATA%\StadiaHub\logs\drivers-install-result.json and .json.log (per-installer exit codes).
Tested: build 0 warning/0 error; PS 5.1 parse 0 errors + execution ok; 5.2 portable runtime layout; overview 10, link 56, telemetry 13, DNS/liveness 16 PASS.
