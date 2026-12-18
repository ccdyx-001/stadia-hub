STADIA HUB v0.5.5 — ONE ZIP, EXTRACT ONCE
=======================================
0.5.5: 0.5.4 showed the real stadiacast error: "--mic-device decodes the microphone with ffmpeg, and none was found on PATH".
Fix: --mic-device is now passed ONLY when an active VB-CABLE playback endpoint exists AND runtime ffmpeg is available; otherwise omitted (mic=off) and the receiver starts normally. This zip does NOT bundle the 165MB ffmpeg (keeps download at 108MB). Optional audio/mic: put ffmpeg.exe at runtime\tools\ffmpeg\bin\ to enable.
Also kept from 0.5.4: stale stadiacast cleanup, port precheck(443/80/8008, UDP 40000/40001) with owner, real error detail in toast.
Steps: extract once -> run StadiaHub.exe. If drivers were just installed, reboot Windows once. Settings -> check drivers -> Link -> start wireless.
STILL UNVERIFIED: real clean-PC UAC driver install, real firmware flash/eFuse/rollback, real no-VB-CABLE machine.
