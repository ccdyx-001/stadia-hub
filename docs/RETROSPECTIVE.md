# 复盘：为什么无线反复失败，以及 0.3.1 的根治方式

## 直接根因（已复现并验证）

1. **Windows ICS 客户端 DNS 状态在链路重启后失效（主因，0.3.1 修复）**
   - 复现：01:15 用户正常「停止 → 启动无线链路」，接收端（PID 29072）与热点都起来，手柄回连 `.177` 且能 ping 通，但 `dns.jsonl` 从此只有主机自检（01:15:45、01:16:47），没有任何来自 `.177` 的查询。重启手柄也没用。
   - 对照：00:56、01:09、01:24 三次完整成功均发生在重启 `icssvc`（Mobile Hotspot 服务）之后；01:15 只做了普通 stop→start，没有 reset。
   - 结论：`HotspotController.StopAsync/StartAsync` 能让热点 On、客户端关联，但 Windows 仍把客户端 DNS 留在旧状态；**单纯重绑热点不够**，必须重启 `icssvc`（并把热点适配器 DNS 恢复自动）。
   - 0.3.1 修复：`HotspotController.ResetIcsAsync` + `POST /api/hotspot/reset-ics`（UAC 一次；保留接收端；清 adapter DNS；重启 icssvc）；「启动无线链路」在 receiver 就绪并等 2.6s 后自动执行，再启动热点；UAC 取消/超时回退并明确提示；热点面板新增「修复无线 DNS（UAC）」。

2. **短按唤醒可能只触发 Clearcut 60 秒重试，不是发现流程**
   - 01:09:51/01:10:51/01:11:51 每 60 秒只有 `play.googleapis.com` + `tls_refused (clearcut-block tls)`；无 `cloudcast-pa` / `cloudcast-gmsg`。
   - `clearcut-block tls` 是 stadiacast `live` 预设的防自动关机设计，是正常的；但短按可能把控制器留在重试态。
   - 只有**完整断电重启**（长按约 4 秒灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒）才会走 `time → cloudcast-pa → cloudcast-gmsg → DTLS → game-started`；01:13→01:14 的第二次 offer 才成功。

## 我犯的错（以及现在的规则）

| 错误 | 后果 | 已做修正 / 规则 |
|---|---|---|
| 把热点 clientCount=1 当成“手柄已连上” | 看到“Wi-Fi 已关联”就以为 Hub 误报 | 明确区分 Wi-Fi 关联与 `controllers≥1`；自检/提示用 `controllers` 与 `gamepads` 判断 |
| 误把 helper `from_controller`（默认 controller-ip=192.168.2.2）当唯一依据 | 把已到达的 DNS 误报 0 条，错误归因 | 按 `src=192.168.137.x`（排除主机 .1）统计；按 dns.jsonl 最后一次 `start` 清零；新增 7 项测试 |
| 没有把 ICS 重置纳入启动流程 | 每次正常重启链路后都回到“热点已关联、controllers=0”，让你反复手动救火 | 0.3.1 自动 UAC 重置 + 修复按钮；启动失败/取消有明确回退提示 |
| 在你还连着/正在按键时反复重启 Hub、重绑/重置热点 | 打断你已建立的会话（尤其 01:04 升级 0.2.9） | 建立规则：**你有活动会话时不重启、不重绑、不重置**；需要变更先说明并等你允许 |
| 回退运行原 `restart` VBS | 它杀掉 wired_bridge，自己的 rebind 又失败，USB 一度全无反应 | 不再在会话中使用旧脚本；`use_pc_hotspot.txt` 已补回只作兼容；wired_bridge 增加 auto-heal |
| 在热点适配器上试验 fallback DNS 别名/静态 DNS | tethering 进入 InTransition/Off，制造了额外不稳定 | 已全部撤销；当前适配器 DNS 为自动；不靠别名，靠 ICS 重置 |
| 把自动恢复“失效”当成 bug | 误判 auto-heal 有问题 | 核对 UI 日志：01:14:02 是你主动点了「停止 USB 有线桥接」，抑制重启是预期；手动 Start 正常 |
| 无线时 POWER CELL 仍显示 NO FEED | 体验差、误以为没读到电量 | v0.2.9 已把接收端 `battery_percent` 接入（实测 56%/54%），显示 `WIRELESS LINK` |
| 无线在线时热插 USB 的流程未讲清 | USB 不显示/无线断，难以理解 | 明确：先长按 4 秒关机再插 USB；拔线后短按唤醒；不要热插 |
| 诊断 advice 用历史查询数判断 waiting-dtls | 误报“DNS 已到、DTLS 卡住” | 源码已按会话清零；Clearcut 重试态给出完整断电重启指引 |
| 状态只看 `ControllerCount>0`，未校验热点/客户端/`last_seen_s`；遥测直接采信残留 ViGEm XInput；前端旧事件仍标 LIVE | 关闭热点后首页仍显示“无线在线 / 电量53% / LIVE FEED”，属于假实时 | 0.3.1：`ControllerLiveness` 门控 status/telemetry（热点 Off、client=0、last_seen>6s 即离线；有线需真实 USB normal）；断开清空事件/速率窗口/history；LIVE→NO SIGNAL；16 项断言通过 |
| 把滚动窗口中位数换算的 250.0Hz 当“实测采样率”；把窗口上限 420 写成“420 样本”；会话帧数漏计首帧 | 真实数据被展示成“永远 250.0Hz / 4.0ms / 420 样本”，看起来像写死假数据；实际均值约 235Hz | 0.3.2：平均吞吐 = 1000×间隔数÷时间跨度；中位/σ 另列；显示「滚动窗口 N 间隔 · 会话 N 帧」；可见“实测口径”；首帧 off-by-one 修复；13 项指标测试通过 |

## 以后怎么用（不踩坑）

1. 正常流程：点「启动无线链路」→ 在 UAC 弹窗点「是」（这是 0.3.1 新加的 ICS 重置，会短暂关/开热点，**不会重启接收端**）→ 对控制器**完整断电重启** → 等 20–30 秒。
2. 已经连着时：不要关闭/重启链路、不要点重绑/修复、不要热插 USB；Hub 和热点都别动。
3. 断开了：先看 Hub 是否 `client=1` 但 `controllers=0`。若是，点「修复无线 DNS（UAC）」并在 UAC 点「是」→ 再完整断电重启手柄（只短按可能只触发 Clearcut 重试）。
4. 要用 USB：先长按 Stadia 4 秒关机再插；USB 桥接被手动停止后，点「启动 USB 有线桥接」即可。

## 0.3.1 验证时又抓到的 bug（已修）

- 首次自动执行时（01:28:29），热点仍 Off，`reset-hotspot-ics.ps1` 因等不到 `192.168.137.1` 报 `Hotspot IP not found`，Hub 回退普通启动并警告。已修脚本：热点 Off 时按 Wi-Fi Direct 适配器描述找接口；适配器不存在则跳过 adapter DNS 重置、仍重启 `icssvc`。
- 01:29:05 重新“停止→启动”：自动 UAC 重置 01:29:21–27 成功（iface=none，icssvc OK），接收端 PID 41912 未变，01:29:34 热点 On；用户完整断电重启手柄；01:29:44 DNS 到达，01:30:23 再次 `mode=wireless`，电量 53%，代理 204/200（§1.25）。

## 仍未验证 / 边界

- 真机固件写入/永久解锁/回滚、Guide/Capture/Assistant 真机 raw 17/17 仍未验证；无完整 Flash 备份。
- 便携安装包/运行时去 `D:\google stadia` 依赖、TUN 全流量共存、PS4/音频/震动/多手柄/长时间回归未做。
