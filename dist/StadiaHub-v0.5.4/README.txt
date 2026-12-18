STADIA HUB v0.5.4 — ONE ZIP, EXTRACT ONCE
========================================
This zip is the complete app + runtime:
  StadiaHub.exe, wwwroot\, tools\drivers\installers\, runtime\ (python, firmware_lab, stadiacast, tools\stadiacast-125hz)

1) Extract this zip into any folder. Run StadiaHub.exe. No second runtime download.
2) If drivers are missing: Settings -> Check & complete drivers -> accept UAC. REBOOT Windows once after installing drivers.
3) Firmware: Rescan -> expect 3/3 images (3.97MB each, SHA-256 matches), tools pass.
   Order: normal USB preflight (records 99... serial) -> enter SDP (...) -> preflight -> experimental write.
4) Wireless: if start fails, the toast now shows the real stadiacast reason (0.5.3 previously discarded it).
   Fixes in 0.5.4: auto-stop stale stadiacast trees before start; precheck TCP 443/80/8008 + UDP 40000/40001 and show owner PID/name;
   pass --mic-device only when an active VB-CABLE playback endpoint exists; surface stadiacast's detail output.
   If 443 is held by IIS/another app, close it (the error will name the owner). Reboot after driver install is still recommended.
NOT included: tools/ffmpeg (165MB, optional audio), logs, old .venv, research archive.
STILL UNVERIFIED: real clean-PC VB-CABLE-missing receiver start (omit-mic-device path tested), clean-PC UAC driver install,
real SDP->flashloader->write->reboot / eFuse / rollback. No full Flash backup exists.
