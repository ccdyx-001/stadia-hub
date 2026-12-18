STADIA HUB v0.5.1 — Quick Start
================================
NEW: bundled official driver installers (fixes "driver setup fails on another PC").
- v0.5.0 GitHub zip had NO driver installers; the old button only ran local installers under D:\google stadia\drivers and had NO downloader.
- 0.5.1 bundles unmodified ViGEmBus 1.22.0, VB-CABLE, HidHide 1.5.230 under tools\drivers\installers (33 files, 17.0MB; dist ~21.7MB).
- Driver setup resolves installers in this order: D:\google stadia\drivers -> <app>\tools\drivers\installers -> repo tools\drivers\installers; passes -InstallersRoot to the elevated install-drivers.ps1.
- Settings now shows installer availability, missing installers, and warns when the runtime directory is absent.

IMPORTANT: this is NOT yet a standalone portable app.
- Receiver stadiacast, Python venv, wired_bridge, ffmpeg/firmware tools still live in D:\google stadia (703.8MB total, 411.9MB logs; effective ~292MB).
- The venv points to C:\software\miniconda3 and cannot simply be copied to a machine without that Python.
- On another PC without D:\google stadia, driver install alone will not make wireless/wired/BLE work; the Settings page now warns about this.
- Actual UAC -> silent driver install -> HidHide whitelist on a truly clean PC is still awaiting real-machine verification.

Verified for 0.5.1:
- Clean-path simulation: dist extracted to temp + alt server with nonexistent --runtime-dir:
  installersAvailable=true, helperAvailable=true, missingInstallers=[], runtimeAvailable=false, installersRoot=<temp>\StadiaHub-v0.5.1\tools\drivers\installers.
- install-drivers.ps1 AST parse 0 errors; dotnet build 0 warning/0 error; JS syntax ok; existing UI/metric tests pass.
- If driver install still fails on the other PC, send %LOCALAPPDATA%\StadiaHub\logs\drivers-install-result.json and .json.log.

Included from 0.5.0: overview headline = RAW HID · REPORT RATE (live bridge-received ~820–900Hz; exclusive reference 979.5Hz; Hub XInput sample cap 250Hz labelled separately).
From 0.4.x: 4-step Link wizard; automatic ICS reset after hotspot password change; BLE full-restart guidance.
