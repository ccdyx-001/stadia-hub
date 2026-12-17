# Stadia Hub Server — API & Runtime Notes (v0.3.1)

`src/StadiaHub.Server` is a dependency-free **.NET 7 / ASP.NET Core 7** console server
(`Microsoft.NET.Sdk.Web`, `net7.0`). It serves the zero-build UI from
`src/StadiaHub.Web/public`, exposes the REST + SSE API below, and performs **read-only**
detection of the controller, receiver, hotspot, proxy, drivers and firmware files.
It never starts/stops processes, changes network settings, writes the registry or flashes
firmware. Loopback only: it always binds `127.0.0.1` (never `0.0.0.0`).

## Run

```powershell
# from the repository root (D:\Desktop\examples\手柄\stadia-hub)
dotnet run --project src\StadiaHub.Server -- --port 5188
dotnet run --project src\StadiaHub.Server -- --port 5188 --demo

# or the Release build
dotnet build src\StadiaHub.Server -c Release
src\StadiaHub.Server\bin\Release\net7.0\StadiaHub.Server.exe --port 5188 --demo
```

| Option | Meaning |
|---|---|
| `--port <1-65535>` | Loopback port (default `5188`, env `STADIAHUB_PORT`) |
| `--demo` | Start with the synthetic 250 Hz telemetry signal enabled |
| `--web-root <dir>` | Static UI directory (default: auto-located `src\StadiaHub.Web\public`, env `STADIAHUB_WEB_ROOT`) |
| `--data-dir <dir>` | Settings directory (default: `%LOCALAPPDATA%\StadiaHub`, env `STADIAHUB_DATA_DIR`) |
| `--runtime-dir <dir>` | Runtime root (default: `D:\google stadia`; env `STADIAHUB_RUNTIME_DIR`) |
| `-h`, `--help` | Usage |

The web root, runtime root and data directory are resolved robustly from the executable
location, current directory and repo root, so the built exe can be launched from anywhere.

## Static UI & routing

- `/`, `/settings`, `/lab`, `/link`, `/firmware`, … (extension-less `GET`/`HEAD`) → `index.html`
  with `Cache-Control: no-cache, no-store, must-revalidate`.
- `/src/*`, `/styles/*`, `/vendor/*`, `/models/*`, `/favicon.svg` → served from `public/` with
  explicit MIME types (`js/mjs`, `css`, `json`, `svg`, `wasm`, `glb/gltf`, fonts, media, …;
  unknown extensions fall back to `application/octet-stream`).
- No caching for `index.html`/HTML; un-hashed app modules revalidate (`no-cache`); hashed
  filenames (`name-<8+ hex>.js`) get a one-year immutable cache; `/vendor/*` gets 1 day.
- Unknown `/api/*` route → `404 {"error":"not_found","message":"接口不存在"}`;
  wrong method → `405 {"error":"method_not_allowed",…}`. The UI uses this to treat optional
  capabilities as "not wired yet" (e.g. `/api/hotspot/start`, `/api/receiver/start`,
  `/api/proxy/guard/enable`, `/api/firmware/preflight` are **not** implemented).
- All API responses carry `Cache-Control: no-store` (the SSE stream keeps `no-cache`).

## Endpoints

All JSON is camelCase. Errors are `{"error":"code","message":"中文说明"}`.

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/health` | `{status:"ok", service, version, timestamp, demo, uptimeSeconds}` |
| GET | `/api/status` | Full status document (shape below) |
| GET | `/api/telemetry` | Latest telemetry frame (captured frame, never blocked on IO) |
| GET | `/api/stream` | SSE stream — see below |
| GET | `/api/demo` | `{enabled:bool}` |
| POST | `/api/demo` | body `{"enabled":bool}` → `{"enabled":bool,"message":"演示信号已开启\|已关闭"}` |
| GET | `/api/settings` | Full settings object |
| PUT | `/api/settings` | Partial merge of any subset of settings; returns full updated object |
| GET | `/api/firmware/library` | Array of firmware items (see below) |
| GET | `/api/firmware/status` | Read-only tool/runtime readiness |
| GET | `/api/diagnostics` | Server time, paths, tool presence, elevation, XInput, runtime |
| POST | `/api/app/shutdown` | Stops the server after replying `{ok:true,message:"服务正在关闭"}` |

### GET /api/status

```json
{
  "timestamp": "2026-12-17T15:02:52.4088447Z",
  "version": "0.3.1",
  "demo": true,
  "controller": {
    "connected": true, "source": "demo", "slot": null, "name": "Stadia Controller",
    "serial": null, "batteryPercent": 87, "charging": false, "firmware": null
  },
  "link": {
    "mode": "demo",
    "receiver": { "installed": true, "running": false, "healthy": false,
                  "version": "1.4.0", "pid": null, "port": 8008 },
    "hotspot": { "supported": true, "state": "Off", "ssid": "CCDYX",
                 "band": "5GHz", "clientCount": 0, "ip": null },
    "virtualGamepad": { "slot": null, "present": false }
  },
  "proxy": {
    "detected": true, "product": "Clash Verge", "systemProxyEnabled": true,
    "tunEnabled": false, "mixedPort": 7897, "endpointReachable": true,
    "guard": { "state": "standby", "active": false, "pausedTun": false,
               "message": "系统代理可用" }
  },
  "drivers": { "vigem": true, "hidhide": true, "vbcable": true },
  "features": [ { "id": "telemetry", "name": "实时遥测", "state": "ready", "detail": "演示源 · 250 Hz" } ]
}
```

Field semantics:

- `controller.connected` — true for a real XInput controller (slots 0–3, lowest wins) or demo.
  `source` is `"xinput" | "demo" | "none"`; `slot` 0–3/null; `batteryPercent`/`charging`
  come from `XInputGetBatteryInformation` (wireless coarse levels → 5/25/60/100 %; wired →
  `batteryPercent:null, charging:true`); demo uses a fixed synthetic 87 %. `serial`/`firmware`
  are always null (not exposed by XInput). Guide/capture/assistant are always false for XInput.
- `link.mode` — `"demo"` when demo is on; else `"wireless"` if a controller is connected and
  (`receiver.healthy` or hotspot On); else `"wired"`; else `"offline"`.
- `link.receiver` — `installed`: `stadiacast.exe` exists in the runtime; `running`: a
  `stadiacast` process exists **or** `127.0.0.1:8008` answers; `healthy`: HTTP GET
  `http://127.0.0.1:8008/_status` is 2xx (700 ms timeout, system proxy bypassed); `version`:
  from `_status` JSON, else parsed from the `stadiacast-<ver>-windows-…` folder name; `pid`:
  running process id. `virtualGamepad.present` = receiver healthy **and** `_status.gamepads`
  is non-empty; its `slot` mirrors the connected XInput slot when known.
- `link.hotspot` — read-only via `tools\experiments\hotspot.ps1 -Action status`
  (Windows PowerShell 5.1 WinRT, no window, 3.5 s timeout, called about every 5 s; cached).
  `FiveGigahertz`→`5GHz`, `TwoPointFourGigahertz`→`2.4GHz`; `ip` = ICS `ScopeAddress`
  only while On. First request may briefly show the safe default (`Off`, `CCDYX`, `5GHz`)
  until the first helper call finishes (~1 s).
- `proxy` — `detected`/`product`: Clash Verge processes (`clash-verge`,
  `verge-mihomo`, …) or its `%APPDATA%`/`%LOCALAPPDATA%` config folder → `"Clash Verge"`,
  other mihomo/clash process names → `"Mihomo"`; `systemProxyEnabled`: HKCU Internet Settings
  `ProxyEnable`; `mixedPort`: port parsed from `ProxyServer` (default 7897);
  `tunEnabled`: an Up adapter whose name/description matches Meta/Wintun/Mihomo/Clash/TUN;
  `endpointReachable`: TCP connect to `127.0.0.1:<mixedPort>` (350 ms).
  `guard` is **advisory only** right now: `state:"standby"`, `active:false`, `pausedTun:false`;
  `message` reflects the observed state ("系统代理可用", TUN warning, unreachable, etc.).
  No TUN or system-proxy write is performed by this server.
- `drivers` — `vigem` (ViGEmBus service/service key or `ViGEmBus.sys`), `hidhide`
  (HidHide service/key or `HidHide.sys`), `vbcable` (`HKLM\SOFTWARE\VB-Audio\Cable` or
  VBAudio service keys). Detection is presence-based, not a health check.
- `features` — `telemetry`, `receiver`, `hotspot`, `virtual-gamepad`, `firmware`, `proxy`;
  states used: `ready`, `active`, `idle`, `unavailable`.

Detection is cached: a cheap baseline is built at startup, a one-time fast probe
(receiver + proxy + drivers, ≤ ~750 ms, awaited at most 850 ms on the first status call)
precedes the hotspot probe, then everything refreshes every 5 s. `/api/status` normally
answers in ~2 ms from cache. No probe is awaited on the SSE/telemetry path.

### GET /api/telemetry & demo signal

```json
{"seq":8243,"timestamp":1797519796509,"connected":true,"source":"demo","demo":true,
 "buttons":{"a":false,"b":false,"x":false,"y":false,"up":false,"down":false,"left":false,
            "right":false,"lb":false,"rb":false,"back":false,"start":false,"ls":false,
            "rs":false,"guide":false,"capture":false,"assistant":false},
 "axes":{"leftX":0.052,"leftY":0.198,"rightX":0.114,"rightY":0.167},
 "triggers":{"left":231,"right":235}}
```

- `timestamp` = Unix epoch **milliseconds** when the frame was sampled; `seq` is a strictly
  increasing per-process counter. `axes` ∈ [-1,1], `leftY`/`rightY` positive = up;
  `triggers` ∈ [0,255]. XInput buttons: A/B/X/Y `0x1000/0x2000/0x4000/0x8000`, dpad
  `0x0001–0x0008`, Start/Back `0x0010/0x0020`, LS/RS `0x0040/0x0080`, LB/RB `0x0100/0x0200`;
  guide/capture/assistant are always false. Axis scaling is `raw/32767` (no deadzone,
  4 decimals). Idle frame (no controller, no demo): all false/zero, `connected:false`,
  `source:"none"`, emitted at **4 Hz** while XInput is still watched for hot-plug.
- Sampler: one dedicated `AboveNormal` background thread with
  `timeBeginPeriod(1)` while active, 4 ms cadence at the default 250 Hz
  (`settings.telemetryRateHz`, validated 30–250, adjusts pacing live). A new immutable frame
  is created per tick and published to SSE without blocking.
- Demo: deterministic pure function of elapsed demo time — overlapping sine/cosine stick
  paths, raised-cosine trigger sweeps, A/B/X/Y pulses, rotating D-pad directions, and
  occasional LB/RB/Back/Start/LS/RS/Guide/Capture/Assistant presses. All 17 buttons are
  exercised within ~11 s. Demo sets `controller.connected=true`, `source:"demo"`,
  `link.mode:"demo"`, `status.demo=true` and `demoMode:true` in settings.

### GET /api/stream (SSE)

Headers: `Content-Type: text/event-stream`, `Cache-Control: no-cache`, `X-Accel-Buffering: no`;
response buffering disabled; every event flushed individually. On connect:

```
event: hello
data: <full status JSON>

event: telemetry
data: <latest frame JSON>
```

Then: `event: telemetry` for every new frame; `event: status` every 2 s and **immediately**
(~10–35 ms observed) after a demo toggle via POST `/api/demo` or PUT `/api/settings`;
`: ping` keepalive comments about every 15 s (global heartbeat, so the first ping for a
new client can arrive sooner than 15 s). Queued frames older than the initial "latest"
snapshot are skipped, so telemetry `seq` is strictly increasing on the wire. Each client has
its own bounded channel (128 packets, DropOldest): a slow client drops old telemetry instead
of stalling the sampler. Disconnects are caught via `RequestAborted` and the subscription is
removed; an `IOException`/cancellation ends only that stream.

### Settings

Defaults (persisted as pretty UTF-8 JSON at `%LOCALAPPDATA%\StadiaHub\settings.json`, or
`STADIAHUB_DATA_DIR\settings.json`; atomic temp-file + move):

```json
{ "animations": true, "demoMode": false, "preferredGamepadMode": "xbox",
  "telemetryRateHz": 250, "launchAtLogin": false, "reduceMotion": false }
```

- `PUT /api/settings` accepts a **partial** object; missing fields keep their current values,
  unknown fields are ignored. `preferredGamepadMode` ∈ `xbox|ps4` (case-insensitive, stored
  lowercase); `telemetryRateHz` integer 30–250; the four switches must be JSON booleans.
  Wrong type/range → `400 {"error":"invalid_settings","message":"…"}` and nothing is changed.
  Write failure → 500 and nothing changed in memory. Malformed JSON → 400 `invalid_json`.
- `demoMode` and the live demo switch are kept in sync: POST `/api/demo` persists
  `demoMode`; PUT `{"demoMode":true|false}` toggles the live signal and persists it; starting
  without `--demo` honours a persisted `demoMode:true`. `--demo` enables the live signal
  for that run and reflects `demoMode:true` in GET `/api/settings` without writing the file.
- `launchAtLogin` is stored only; **no autostart task/registry entry is created**.

### Firmware (read-only)

`GET /api/firmware/library` (array, in this order; `available:false` with `size:0`,
`sha256:null` if a file is absent):

| id | name | fileName | source |
|---|---|---|---|
| `dual` | 双模高刷 | `316382_1000hz_wired_250hz_wifi.bin` | `firmware_lab\out` |
| `wired_only` | 仅 USB 高刷 | `316382_1000hz_wired_only.bin` | `firmware_lab\out` |
| `stock` | 原厂固件 | `ota.316382.stable-channel.gotham-pvt-b.da986392604309ea67eab5fa84f747e955f2875c.bin` | `firmware_lab\stadiatool_win\data` |

Primary root `D:\google stadia\firmware_lab` with per-file fallback to
`<repo>\..\0.0.1\software\runtime\firmware_lab`. SHA-256 is streamed (64 KiB buffer) and
cached by path+size+mtime. `GET /api/firmware/status` returns
`{installedToolsDetected, runtimeExists, firmwareDirectory, firmwareDirectoryExists,
availableCount, totalCount, flashingSupported:false, flashInProgress:false, readOnly:true,
tools:{stadiacast,stadiatool,sdp,zadig,python,powershell,hotspotHelper}, message, checkedAt}`.
`installedToolsDetected` = stadiatool + sdp + zadig + python present. **No flashing endpoint
exists.**

### Diagnostics

`GET /api/diagnostics` →
`{serverTime, version, isElevated, isWindows, runtimeExists, xinputFound, webRootExists,
processId, uptimeSeconds, installedToolsDetected, paths:{repoRoot, webRoot, dataDir,
settingsFile, runtimeDir, runtimeFallbackDir, firmwareDir, hotspotHelper},
tools:{stadiacast,stadiatool,sdp,zadig,python,powershell,hotspotHelper}}`.
`xinputFound` checks `%SystemRoot%\System32\xinput1_4.dll` (or `xinput9_1_0.dll`).

## Source layout

```
StadiaHub.Server.csproj        net7.0 web SDK, no NuGet references
Program.cs                     CLI, Kestrel loopback binding, DI, middleware order, graceful shutdown
Configuration/                 AppOptions (CLI), RuntimePaths (web/runtime/data/tool resolution, ToolInventory)
Common/                        AppInfo (version/clock), JsonDefaults (shared JSON contract)
Models/                        DTOs: status, telemetry, settings, firmware, diagnostics
Platform/Windows/              XInputProbe, SystemProbe, PowerShellProbe, ReceiverProbe,
                               HotspotProbe, ProxyProbe, TimerResolution
Features/Demo/                 DemoState (lock-free switch + Changed event)
Features/Telemetry/            TelemetryService (sampler thread + broadcast), XInputTelemetryMapper,
                               DemoSignalGenerator
Features/Streaming/            SseHub (per-client bounded channels), SseBroadcastService (2 s status + ping)
Features/System/               DetectionService (cached read-only probes), StatusService (compose DTO)
Features/Settings/             SettingsService (validation/merge/atomic persistence)
Features/Firmware/             FirmwareService (library, streaming SHA-256 cache, read-only status)
Features/Diagnostics/          DiagnosticsService, ToolReport
Endpoints/                     ApiEndpoints (REST), StreamEndpoints (SSE handler)
WebUi/                         WebUiExtensions (static files, MIME/cache policy, SPA fallback, API 404/405 JSON)
```

## Verified smoke tests (2026-12-17, Release build, 0 warnings / 0 errors)

- `dotnet build -c Release` → success; exe started headless with `--port 5199 --demo`.
- `/api/health`, `/api/status`, `/api/telemetry`, `/api/demo`, `/api/settings`,
  `/api/firmware/library`, `/api/firmware/status`, `/api/diagnostics` all 200 and match
  the shapes above. Observed on this machine: Clash Verge detected, system proxy on
  `:7897`, TUN off, endpoint reachable, guard "系统代理可用"; ViGEm/HidHide/VB-Cable present;
  hotspot `Off`/`CCDYX`/`5GHz`; stadiacast installed v1.4.0 not running; 3/3 firmware files
  hashed (4,163,944 bytes each); all tools present.
- SSE: headers correct; first events `hello`, then `telemetry`; **250.8 Hz / 249.0 Hz**
  measured over 1.5 s demo windows (max frame gap 5–6 ms, no duplicate/non-monotonic seq);
  idle 3.9 Hz; `status` gaps 2000–2001 ms; demo toggle → status event in 6–32 ms and
  telemetry source switch in 32–63 ms; 17 s run: 4,236 frames, 0 dup, 0 gaps, all 17 demo
  buttons observed, `: ping` seen.
- No-demo mode (fresh data dir, port 5200): controller `{connected:false, source:"none"}`,
  battery/charging null, `link.mode:"offline"`, idle frames 4 Hz, `demo:false`.
- Settings: partial PUT merge, unknown-field ignore (200), invalid rate/type/mode → 400
  with Chinese message and no state change, malformed JSON → 400; file written atomically;
  defaults restored; round-trip verified. Demo mode persisted across a restart without
  `--demo`.
- Static: `/` and `/settings` → `index.html` 200 `text/html; charset=utf-8` with no-store;
  `/src/main.js` → `text/javascript; charset=utf-8` `no-cache`; favicon `image/svg+xml`;
  missing asset 404; unknown API and POST `/api/hotspot/start` → JSON 404.
- Loopback-only verified with `Get-NetTCPConnection` (single listener `127.0.0.1:<port>`).
- `POST /api/app/shutdown` → 200 then process exit within ~0.5 s; no leftover server or
  PowerShell helper processes. `dotnet run --project … -- --port <free> --demo` verified.

## Write-side networking endpoints (added after the initial read-only handoff)

All return JSON `{ ok, message, detail?, status: StatusDto }` (errors use 4xx/5xx with the same body):

| Method | Path | Behaviour |
|---|---|---|
| POST | `/api/proxy/guard/enable` | Record original proxy state, pause Clash TUN via local pipe if needed, keep/enable system proxy; journal before changes |
| POST | `/api/proxy/guard/disable` | Refuse (409) while hotspot/receiver active; otherwise restore TUN + original system-proxy values, clear journal |
| POST | `/api/hotspot/start` | Requires TUN off or guard active; WinRT helper starts 5GHz hotspot; refreshes detection |
| POST | `/api/hotspot/stop` | Stops receiver first, then hotspot; guard stays active until explicitly disabled |
| POST | `/api/hotspot/rebind` | DNS-order repair: cycles only the hotspot Off→On (~11s) while keeping the receiver/DNS helper running; use when receiver was restarted after hotspot had been On, or when client DNS queries stop arriving |
| POST | `/api/hotspot/reset-ics` | **UAC required.** Runs bundled `tools/network/reset-hotspot-ics.ps1`: resets hotspot adapter DNS to automatic, restarts Windows Mobile Hotspot service (`icssvc`), leaves receiver running and hotspot Off. Returns 403 if UAC cancelled, 504 on timeout. Caller starts hotspot again. Needed after any normal wireless-chain stop/start on this Windows build. |
| POST | `/api/hotspot/configure` | `{ssid, password?}`; 1–32 chars SSID, optional 8–63 char WPA2 password via env only |
| POST | `/api/receiver/start` | Starts stadiacast (health-polled on `:8008`); expects to be started before hotspot |
| POST | `/api/receiver/stop` | Kills the stadiacast process tree and refreshes detection |
| POST | `/api/wired/start` | Starts the proven `wired_bridge.py` (no console); 2s health check; writes selected `gamepad_mode.txt` |
| POST | `/api/wired/stop` | Stops the Hub-owned wired bridge process |
| POST | `/api/provision` | Reads current hotspot credentials in-process → stdin → BLE bridge; never returns the password |
| GET | `/api/firmware/device` | Native SetupAPI PnP stage probe: `{stage: normal\|sdp\|flashloader\|none, present, serial, name, instanceIds, checkedAt}` (2.5s cache) |
| POST | `/api/firmware/preflight` | Body `{firmwareId:"dual"\|"wired_only"\|"stock"}` → read-only checks (image SHA whitelist, PnP stage, serial/DVT, drivers, tools, eFuse risk, backup gap); always `canWrite:false` until writer + rollback are verified |
| GET | `/api/firmware/flash/status` | Latest experimental write session or null: state/phase/steps/logs/message. In-memory; cleared on Hub restart |
| POST | `/api/firmware/flash` | **Experimental, unverified end-to-end.** Body `{firmwareId, serial, permanent, acknowledgeNoBackup, acknowledgeIrreversible}`. Requires PnP stage SDP/Flashloader, trusted hash, serial matching pre-SDP record, explicit acknowledgements. 202 starts background overrun → flashloader → flash_firmware → reboot; 400/404/409 reject without running anything; `/api/app/shutdown` returns 409 while a session runs |
| GET | `/api/drivers/status` | Live driver state + installer/helper availability + async install status/last result |
| POST | `/api/drivers/install` | No-op when all three drivers are READY; otherwise starts `tools/drivers/install-drivers.ps1` via UAC (`runas`) and returns 202; 403 when UAC is cancelled. No autostart/shortcut writes |
| GET | `/api/rawhid/latest` | Last successful exclusive Raw HID measurement (cached at `logs/raw-hid-latest.json`), or null |
| POST | `/api/rawhid/measure` | Body optional `{mode:"rate"\|"buttons", seconds}`. Stops Hub-owned wired bridge, runs `raw_hid_probe.py` exclusively (auto-retries a stalled stream once), restarts bridge. `rate`: `{observedHz, medianMs, p95Ms, reports, idleTailMs,...}`; `buttons` (3–20s): `{observed, missing, counts, rawOnlyObserved, observedChannels, all17,...}` for all 17 raw channels including Guide/Capture/Assistant. Requires wired bridge running |
| GET | `/api/handshake/diagnose` | Read-only end-to-end wireless handshake diagnosis: receiver/hotspot/client/controller counts, UDP 53 + TCP 443/80/8008 listeners, DNS redirect probe, `from_controller` DNS count, verdict + advice. Never changes network or wakes the controller |

On Hub startup the WPF shell automatically calls `POST /api/wired/start`; a `wired-bridge.pid` snapshot lets a restarted Hub adopt an orphaned bridge if PID + process start time match.

`POST /api/app/shutdown` now performs the full teardown: wired bridge → receiver → hotspot → proxy guard restoration, then stops the server.

## Known limitations

- `proxy.guard` is active only after `enable`/wireless flow; it pauses TUN and relies on the Windows system proxy. It is not full-traffic TUN coexistence.
- Firmware flashing / permanent unlock endpoints remain intentionally absent; read-only library, hashes, tools and diagnostics are implemented.
- Driver installation endpoints are not implemented yet; presence is reported read-only.
- XInput has no Stadia serial/firmware/guide/capture/assistant; those fields stay null/false.
- Hotspot state comes from the PowerShell helper (~1 s per call, cached ~5 s); it can lag
  reality briefly. If no physical Wi-Fi Internet profile exists the helper throws and the
  server falls back to `state:"Off"`, `supported` from Wi-Fi-adapter presence.
- `--demo` battery (87 %) and all demo buttons are synthetic by definition; real XInput
  battery is coarse (XInput exposes four levels only).
- No CORS headers: the UI is served same-origin. A Vite dev server would need a proxy.
- Tests used `STADIAHUB_DATA_DIR` temp directories; the packaged app's default data directory is `%LOCALAPPDATA%\StadiaHub`.
