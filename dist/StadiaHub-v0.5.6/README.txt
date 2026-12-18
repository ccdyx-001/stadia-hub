STADIA HUB v0.5.6 — HOTSPOT WIN10 FIX
===================================
Fixes "开启移动热点失败" on Windows 10 22H2 (19045):
hotspot.ps1 called $cfg.AuthenticationKind.ToString(), but Windows 10 has no TetheringAuthenticationKind projection -> property is $null -> InvokeMethodOnNull; script exited 1 before emitting JSON, so Hub thought hotspot start failed and hotspot status was always default Off.
0.5.6 makes state/band/authentication serialization null-safe (authentication may be null on Win10; backend does not consume it). Also keeps 0.5.5 fixes: no --mic-device unless VB-CABLE+ffmpeg; stale stadiacast cleanup; port precheck; real error detail.
Existing v0.5.5 folder: use StadiaHub-v0.5.6-update-win-x64.zip (12.5MB), extract over folder (keep runtime\). New PC: StadiaHub-v0.5.6-win-x64.zip (single full package).
