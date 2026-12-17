STADIA HUB v0.4.0 — Quick Start
================================
连接中心 = 4 步：
1 保护代理：启动链路时自动暂停 TUN、保留系统代理（不用单独点按钮）。
2 启动无线链路：自动启动接收端 → 重置热点 DNS（UAC 点是）→ 开启 5GHz 热点。
3 BLE 配网（仅首次 / 改密码后）：手柄橙灯模式（同时长按 Assistant + Capture 约 6 秒）→ 点「BLE 配网」。
4 完整重启手柄：长按 Stadia 约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。
   配网只写 Wi-Fi 凭据；按实测必须完整断电重启一次才会进入 Stadia 握手。只短按不可靠。

改热点密码 / 名称（「热点设置与排障」折叠区）：
- 保存时若热点开着：自动 configure → 重置热点服务（UAC 点是）→ 重开热点；不需要再手动点修复 DNS。
- 然后点第 3 步 BLE 配网（用新密码重新写入）→ 第 4 步完整断电重启手柄。
- 若热点关着：下次「启动无线链路」自动重置 DNS。

Removed buttons: refresh / guard-enable / guard-disable / hotspot-toggle / receiver-toggle / wired-toggle.
Typography: body 14–15px weight 500, step title 19px/700, hero 30px/700, buttons 42–46px; min visible text 12px.

Verified: tools/verify/link_ui_tests.py = 56 PASS (mock API, real SSE);
DnsLogCountTests = 16 PASS; TelemetryMetricTests = 13 PASS; build 0 warning/error.
Not yet verified: real firmware write/unlock/rollback, Guide/Capture/Assistant raw 17/17,
portable runtime bundling, TUN coexistence, PS4/audio/rumble/multi-controller/long-run.
