STADIA HUB v0.5.5 — ONE ZIP, EXTRACT ONCE (FFMPEG INCLUDED)
========================================================
Complete app + runtime: StadiaHub.exe, wwwroot\, tools\drivers\installers\, runtime\ (python, firmware_lab, stadiacast, tools\stadiacast-125hz, tools\ffmpeg).
WHY 0.5.5: 0.5.4 toast showed the real error: "--mic-device decodes the microphone with ffmpeg, and none was found on PATH".
The single package builds with ffmpeg now; Hub adds runtime\tools\ffmpeg\bin to PATH. Also --mic-device is passed only if BOTH an active VB-CABLE endpoint and ffmpeg exist; otherwise it is omitted (mic is off) so receiver still starts.
Steps: extract once -> run StadiaHub.exe. If drivers were just installed, reboot Windows once. Settings -> check drivers -> Link -> start wireless.
If it still fails, toast now includes stadiacast's real detail. Send screenshot or %LOCALAPPDATA%\StadiaHub\logs\receiver\server.jsonl.
STILL UNVERIFIED: real clean-PC VB-CABLE-missing receiver start (omit path tested), clean-PC UAC driver install, real firmware flash/eFuse/rollback. No full Flash backup.
