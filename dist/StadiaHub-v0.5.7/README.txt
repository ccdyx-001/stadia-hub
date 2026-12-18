STADIA HUB v0.5.7 — includes StadiaHubUninstall.exe
================================================
UNINSTALL (clean everything):
1) Close StadiaHub normally first if it is open (it restores Clash TUN / system proxy on normal exit).
2) Run StadiaHubUninstall.exe (in this folder). Accept UAC. If SmartScreen appears choose More info -> Run anyway.
3) Review options and click "开始彻底卸载".
The uninstaller removes:
- StadiaHub / stadiacast / wired_bridge processes; closes Windows Mobile Hotspot; resets ICS/hotspot DNS; restores system proxy / Clash TUN if it was changed by the coexistence guard.
- App + runtime folder (firmware images, firmware_lab tools, Python, stadiacast, driver installers, scripts, StadiaHubUninstall.exe itself).
- %LOCALAPPDATA%\StadiaHub (settings, logs, proxy-guard.json).
- HidHide config (cloak off, unhide Stadia HID, remove app whitelist entries) + uninstalls ViGEmBus / VB-CABLE / HidHide drivers (optional checkbox; drivers may be shared with other software).
- HKCU Run "StadiaHub", startup entries, scheduled tasks, shortcuts, Windows Firewall rules (StadiaHub Handshake / stadiacast).
- Optionally sibling old StadiaHub folders/zips and legacy D:\google stadia runtime.
NOT removed / cannot be undone by the uninstaller:
- Firmware already flashed into the controller stays. Restore stock 316382 in Firmware Foundry BEFORE uninstalling if desired.
- Windows hotspot SSID/password is a Windows setting; hotspot is turned off but the profile remains editable in Windows Settings.
- Windows Event Logs / MUI cache / restore points are Windows-managed.
- Files you copied elsewhere (only the install folder, its same-parent StadiaHub-* siblings, and optional legacy runtime are deleted).
Reboot after removing drivers if Windows asks.
