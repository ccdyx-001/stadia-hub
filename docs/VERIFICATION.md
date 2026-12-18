# Stadia Hub — 验证记录与边界

验证时间：2026‑12‑17 晚（Asia/Shanghai）。以下区分“实际执行过”与“仍待真机执行”。

## 1. 已实际验证

### 1.1 构建

- `dotnet build src\StadiaHub.App\StadiaHub.App.csproj -c Release`：**成功，0 warning，0 error**（.NET 7 SDK；WPF + WebView2 1.0.4402.50；项目引用同源 Server）。
- 后端源码 0 个第三方 NuGet 依赖；前端 0 个构建步骤、无 Node 运行时依赖（Three.js r180 本地副本）。

### 1.2 单应用与 WebView2

- 启动 `dist\StadiaHub-v0.3.1\StadiaHub.exe`：进程运行、窗口标题 `Stadia Hub`；同进程 Kestrel 仅监听 `127.0.0.1` 随机端口（本次 51646）。
- 通过 WebView2 远程调试确认实际嵌入页面：`title="主控台 · Stadia Hub"`，URL `http://127.0.0.1:51646/#/overview`，内嵌 UI 无白屏/无 Console error。
- 主窗口实际截图：`research/ui/wpf-real-overview.png`；无边框窗口标题栏按钮由页面 → `WebMessageReceived` 驱动。
- 关闭窗口：`CloseMainWindow` → 等待收束 → 进程退出，无残留 StadiaHub / stadiacast / 临时端口（当次为离线会话）。

### 1.3 实时遥测与 SSE

- 后端 `--demo` 真实 SSE：`250.0 Hz`（UI 显示 `250.0 Hz`，中位周期 4.0 ms，抖动约 0.45–0.92 ms；样本 400+）。
- 实测遥测年龄均值约 0.5–1.5 ms（本机 headless Chromium + 本机环回）；不是硬件级端到端延迟。
- 无 demo 且无 XInput 时：`connected=false`、`source=none`、`/api/status` 正常返回；不会伪造在线状态。
- `--demo` 切换：状态与遥测源同步；UI 全程显示“演示信号 / DEMO FEED / 演示”标记。
- 页面 Console：overview/link/lab/firmware/settings 及 Lab 四标签、Firmware 预检、导出下载均 **0 error**。

### 1.3.1 实体 USB 手柄（真机已接入）

- Windows PnP：`USB\VID_18D1&PID_9400\99180YCAC5PS7C`（Stadia Controller rev. A）、HID-compliant game controller、`XBOX Synthetic Gamepad Bus`。
- Hub 启动时自动调用 `/api/wired/start` 启动 `wired_bridge.py`；状态实测：`controller.connected=true`、`source=xinput`、`slot=0`、`link.mode=wired`、`link.wiredBridge.running=true`。
- `/api/telemetry` 接收到真实非零轴值（例如 `leftX=0.0551, leftY=0.0157`，静止轻微偏移），不是 Demo；UI 显示“有线在线 / WIRED LINK”，主控台 3D 与“左摇杆合成矢量”实时更新，Hub 遥测采样率 250.0Hz。
- 实拍截图：`research/ui/real-wired-overview.png` → `docs/screenshots/overview-wired-real.png`。
- 本机状态：`batteryPercent=null`、`charging=true`（XInput 暴露的充电标志；电量数字未从 HID 读取，UI 明示 `NO FEED`）。
- 仍需专项验收：17 个按键的物理逐键测试、真实扳机 0–255、Guide/Capture/Assistant 物理通道（XInput 不可见）、raw HID 原始回报率/延迟、长按与热键。
- **真机实时交互观测**（只读采样用户当前会话，不注入任何输入）：输入实验室覆盖计数达到 **14/17**；左右扳机均触达 `255`；左摇杆 `−1.00..+1.00`、右摇杆 `−1.00..+0.99` 与 `−0.84..+0.84`；动作直接来自 `source=xinput`。剩余 3 键未在观测窗口出现，不能算全按键通过。
- **旁路 raw HID 探针（已废弃）**：venv Python 打开同一 HID 句柄与 wired bridge 并发读取，3s 观测 696Hz/5s 482Hz，并出现 2s 空档 → 共读存在竞争，不可作为真实回报率。v0.3.1 改为暂停 bridge 后独占测量，见 §1.9。

### 1.3.2 Hub 崩溃/遗留桥接接管

- 在隔离数据目录写入 `wired-bridge.pid`（PID + 进程启动时间），挂一个真实长驻 `pythonw.exe` 作为“上次会话遗留桥接”；
- 启动隔离后端（5190）→ `/api/status.link.wiredBridge` 返回 `running=true, pid=52908`；`POST /api/wired/stop` 成功终止该进程、状态转 false、PID 文件删除；
- 启动时间不匹配或进程名非 python 时会丢弃快照，避免 PID 复用时误杀；正常 Hub 关闭也会清理 PID 文件。

### 1.4 代理 ↔ 无线热点共存（核心）

以实际 Clash Verge 2.4.3 / Mihomo 1.19.15、真实系统代理 `127.0.0.1:7897`、真实 Windows 移动热点 CCDYX 5GHz 测试：

| 步骤 | 观测 |
|---|---|
| 基线 | TUN On、系统代理 On、热点 Off；直接访问 Google `204` |
| 仅 guard/enable（TUN On） | 返回成功；`pausedTun=true`；TUN 随后被暂停；`api/deepseek` 直连 `401`、百度 `200`、7897 代理 Google `204` |
| guard/disable（热点/接收端关闭） | TUN 恢复（`Meta Up`），直连 Google 恢复 `204`，百度 `200` |
| 旧版网络流程（guard 未启用） | 热点 On、接收端 healthy、系统代理 On：代理 Google `204`、百度 `200`；直连百度 `200`、DeepSeek `401` |
| **最新 UI 流程**：点击「启动无线链路」 | 约 8 秒后：guard active=true、hotspot On/CCDYX/5GHz、receiver healthy/v1.4.0；`tun=false`、`systemProxy=true` |
| 无线会话中网络 | 7897 代理 Google `204`（~4.9s 冷启动）、百度 `200`；直连百度 `200`、DeepSeek `401`；直连 Google 被重置属预期（TUN 已暂停） |
| 无线会话中 `POST /api/app/shutdown` | 返回“无线链路已收束”；后端退出；stadiacast 0；`192.168.137.*` 消失；`Meta` 未在热点开启时恢复；7897 代理 Google `204`、百度 `200`；journal 被清空 |
| BLE 配网失败路径 | 无橙灯手柄：约 8 秒扫描后返回 422，中文错误准确，无挂起；stdout/stderr 无密码 |
| 热点配置 | WinRT configure 同 SSID、5GHz、保留密码：成功并回读一致；未将密码写入日志 |

证据文件：

- 截图：`research/ui/flow2-wireless-on.png`、`research/ui/link-live-1.png`、`research/ui/wpf-real-overview.png`
- 后端日志：`research/ui/flow2-backend.out.log`、`research/ui/flow-backend.out.log`
- 代理研究：`research/proxy/REPORT.md`（只读分析）、`research/proxy/live-evidence/`
- 测试数据目录：`.devdata\...`（仅测试，无真实凭据；`proxy-guard.json` 在正常收束后删除）

### 1.5 输入实验室

- 17 个数字通道全部在 Demo 中触发；逐键计数、最长保持、已触发状态更新。
- 摇杆：归一化坐标、合成半径、最大半径、轨迹、死区/外圈参考；实测左右轴值在 ±0.84/±0.80、±0.72/±0.66 范围。
- 扳机：0–255、最小/最大、不同取值数 256、覆盖区间 100%；实时曲线/游标/进度条更新。
- 回报率：Hub 采样率 250.0 Hz、SSE 到达率 250.0 Hz；抖动/ P95；遥测年龄。
- 报告：17/17 覆盖、报告生成、JSON 下载成功；报告明确写出未包含硬件级端到端延迟。
- 说明：以上为后端 250Hz Demo 与真实 UI 管线的实测；**实体手柄的 XInput 数据**尚未在本轮接入验收。

### 1.6 固件工坊

- 真实读取 `D:\google stadia` 三张镜像并核对 SHA-256：双模/仅高刷/原厂 316382 三个哈希均与归档一致，大小 4,163,944 bytes。
- **哈希勘误**：归档 README/docs 中 wired-only 哈希有一处转写错误（写成 `…be7bfcdb3e…`）；用 `Get-FileHash` 对归档副本与正式目录两个文件独立计算结果均为 `666023c3d3376be07bcfdb3e1acd5471fe383d0d6caadce1bc1b2b64445d3fcb`。Hub 使用后者的真实值；未修改原始归档。
- 前端“校验所选镜像”通过；控制台记录哈希；只读预检在“无实体手柄/演示源”时正确阻止，不执行写入。
- 设备名/型号来自运行时检测；不伪造序列号（Demo 中明确显示 DEMO）。
- **原生 PnP 设备探测（SetupAPI，不依赖 PowerShell/WMI）**：真机当前 `stage=normal`、`present=true`、`serial=99180YCAC5PS7C`、`name=Stadia Controller rev. A`，实例 `USB\VID_18D1&PID_9400\99180YCAC5PS7C`；接口 `MI_00/MI_01` 与 `XBOX Synthetic Gamepad Bus` 同时存在。
- **`POST /api/firmware/preflight` + 固件页**：真机点击“运行开箱预检”实测——镜像完整性 pass、序列号 99 前缀 pass、驱动环境 pass、刷机工具链 pass；设备处于普通 USB 模式 warn（需 SDP 才可写）、eFuse 不可逆 warn、备份/回滚 block；`canWrite=false`，UI 显示 `READ-ONLY`，六个向导步骤正确显示 DONE/WAIT。截图：`research/ui/firmware-real-preflight.png`。

### 1.7 设置与诊断

- `GET/PUT /api/settings`：校验、合并、原子写；Demo 开关即时生效并持久化。
- 诊断快照显示版本/权限/运行环境/XInput/工具/Web root；与真实环境一致。
- `launchAtLogin` 通过单应用 `HKCU\...\Run\StadiaHub` 实现（仅在 StadiaHub.exe 内启用；设置页默认关）；不写 VBS/PS1 启动项。
- 设置页新增只读「驱动环境」卡片：ViGEmBus / HidHide / VB-CABLE 状态来自实时 `/api/status.drivers`，实测三项均 READY；安装与白名单管理仍待后续。
- **驱动补齐（就绪路径）**：`tools\drivers\install-drivers.ps1 -RuntimeRoot "D:\google stadia" -ResultPath <tmp>` 在 Windows PowerShell 5.1 下以非管理员身份运行，检测三项已装后直接返回 `alreadyInstalled=true, ok=true`（无 UAC、无改动）；脚本含中文，已确认需 UTF-8 BOM 供 PS5.1 正确解析。
- 后端 `/api/drivers/status` 返回 `allReady=true, installersAvailable=true, helperAvailable=true`；`POST /api/drivers/install` 返回 `ok=true` + “均已就绪，无需安装”，不启动提权进程；设置页点击「检查并补齐驱动」显示成功 toast，Console 0 error。
- **未实测**：缺失驱动时经 UAC 的 `runas` 启动、官方安装器静默安装、HidHide 白名单/cloak 与重启路径（本机三项已装，无法在不破坏当前可玩状态的情况下做卸载演练）。实现已就绪，等待新机/专项回滚测试；如 UAC 被取消，接口返回 403 且不改系统。

### 1.8 v0.3.1 发布打包

- `dotnet build StadiaHub.App -c Release`：0 warning / 0 error；版本 `0.3.1`（assembly + API + UI footer）。
- `dist\StadiaHub-v0.3.1` 完整复制输出（wwwroot / tools / WebView2 runtimes / 三方 DLL），`dist\StadiaHub-v0.3.1-win-x64.zip` 约 1.86 MB；`dist\LATEST.txt` 指向它。
- **当前运行的 v0.3.1 WPF 验证**：进程 PID 67560，端口 `127.0.0.1:62542`，`health=0.3.1`；已验证“真实离线”（§1.26，截图 `offline-realtime-v031.png`），并用 0.3.1 的启动无线链路完成自动 ICS 重置（01:39:20–28，热点 01:39:36 On、接收端 healthy、guard active）；截至 01:40:56 等待用户完整断电重启手柄回连（client=0）。
- 上一版 v0.3.0（PID 62764 / :50193）完整端到端验证了自动 ICS 重置（§1.25）：01:29:05 停止→启动 → 自动 UAC 重置（接收端 PID 41912 不变）→ 热点重开 → 用户完整断电重启手柄 → 01:30:23 `mode=wireless`、电量 53%、代理 204/200；截图 `wireless-connected-v030.png`。
- 0.3.1 包含实时性门控（§1.26）、握手自检会话清零、Clearcut/完整断电重启指引、2.6s 等待、无线电量、wired_bridge auto-heal。旧 v0.3.0 及更早 `dist` 已清理；`dist/LATEST.txt` 指向 v0.3.1。

### 1.9 Raw HID 真实回报率（v0.2.2 新功能）

- 背景：与 wired_bridge 共读 HID 时速率不稳定（482–696Hz + 2 秒空档），不能代表硬件；新 `RawHidMeasureService` 短暂停止 Hub 自有 bridge（约 5–7 秒），用 venv Python + hidapi 独占读取 4 秒原始报告，再自动重启 bridge。
- **实测结果（真机 USB，固件双模 1000Hz）**：
  - API 两次：`980.5 Hz / 3922 份 / 中位 0.999ms / P95 1.141ms / 0 次 >5ms`；`981.5 Hz / 3927 / 0.999 / 1.137 / 0`；
  - 输入实验室按钮（headless）：`975.7 Hz / 3903 / 0.998 / 1.113 / P99 2.014 / 0 次 >5ms`；`bridgeRestarted=true`，测量后 controller 恢复 true；
  - v0.3.1 WPF 实机按钮：`979.5 Hz / 3918 / 0.998 / P95 1.172 / P99 1.993 / 0 次 >5ms`；随后 `controller=true, wiredBridge.running=true`（新 PID 54320）；
  - 对照：Hub 采样率 250.0Hz、SSE 到达率 250.0Hz —— 三套口径分开显示，不再把 250 当硬件回报率。
- **假低速率防护**：首次实现时遇到一次探测流在 721 份后停滞（显示 178.4Hz，但 median 0.998ms、max gap 3.978ms 自相矛盾）。探针新增 `spanS / idleTailMs`，`idleTailMs>250ms` 或 `<20 份` 标记 `stream_stalled`；后端自动重试一次；连续多次复测均稳定在 ~976–981Hz。
- 代价与边界：测量期间有线虚拟手柄短暂离线（约 5–7 秒），完成后自动恢复；只支持 USB 有线桥运行中，不能用于无线接收端/演示信号；测量的是原始 HID 报告到达周期，**不是**按键→屏幕像素的端到端延迟，也未测无线链路。
- 截图：`docs/screenshots/lab-rate-v022.png`；脚本：`tools/probe/raw_hid_probe.py`。

### 1.10 Raw 17 键补测（v0.3.1 新功能）

- **原因**：XInput 只能暴露 14 个通道，本轮真机逐键观测上限恰为 14/17；Guide / Capture / Assistant 在 XInput 中不可见（此前桥接日志曾记录 `Capture long -> Win+Alt+R`，证明物理 Capture 确实有事件）。这三个键只能从 USB 原始 HID 报告读取。
- **实现**：`raw_hid_probe.py --mode buttons --seconds 15` 解码 17 通道；后端 `/api/rawhid/measure {mode:"buttons",seconds:15}` 复用独占暂停/重试/恢复流程；实验室按键面板新增「Guide / Capture / Assistant 补测」弹窗（倒计时 + 提示 + 结果），结果通过 `recordRawButtonObservations` 只填补未覆盖通道并进入报告。
- **离线位映射测试**：合成 0x03 USB 报告 10 组（Guide/Capture/Assistant、start/back/rs、ABXY、LB/RB/LS、8 向 hat、组合键）全部与预期一致；`ALL_OK True`。
- **API 实测（无按键窗口）**：`mode=buttons, seconds=15` → 回包 `ok=true, observedHz=977.2, reports=14658, durationS=15, observedChannels=0, all17=false`；bridge 自动恢复 `controller=true, wired=true`（耗时约 17.9s）。
- **UI 流程实测**：打开补测弹窗（15 秒倒计时、三键说明）→ 点击开始 → 倒计时/运行态 → 结果弹窗显示 `0/17`、`bridge restored`；Console 0 error；随后 `GET /api/status` 恢复 wired=true。
- **合并逻辑**：用模块级单元检查注入 `{guide:1,capture:2,assistant:1}` → `added=3`、逐键覆盖 `3`、报告 `tested=[guide,capture,assistant]`、`rawButtonObservations` 正确（测试后已复位，不计为真机结果）。
- **尚未验证**：在 15 秒 Raw 窗口内真实按下 Guide/Capture/Assistant 并取得 raw 命中（需要实体按键操作）；因此 17/17 真机逐键验收尚未完成，不能宣称已全部通过。

### 1.11 实验性固件写入引擎（v0.2.4 新功能，**仅门禁验证**）

- **实现**：`FirmwareWriteService` 在后台按归档 `flash_oneclick.ps1` 的顺序执行 `win_sdp_overrun.py`（永久模式 stdin 喂入 `REOPEN`）→ 轮询 SDP 重新枚举 → `stadiatool.py flashloader` → 轮询 `15A2:0073` → `stadiatool.py flash_firmware` → 轮询普通 USB 重启；日志 360 行环缓冲，步骤状态见 `/api/firmware/flash/status`；任一步失败即停、不自动重试。
- **门禁实测（当前设备已被拔出，PnP=none）**：
  - `/api/firmware/preflight` → `writeEligible=false`，`writeBlockReasons` 含“未检测到 Stadia 设备 / 未取得可确认的零售版序列号”。
  - `POST /api/firmware/flash` 未确认 → HTTP 400 “必须明确确认没有完整 Flash 备份与已实测回滚路径”，无 session、无 python 写入进程启动。
  - 已确认但 stage=none → HTTP 409 “设备当前不在可写入阶段（stage=none）…”，无 session。
  - 固件页预检后 `#fw-open-flash` 保持 disabled，`title=需要设备处于 SDP / Flashloader 并完成预检`，Console 0 error；`flash/status` 仍为空。
- **额外安全**：`/api/app/shutdown` 在写入运行中返回 409；WPF 关闭流程看到非 2xx 会拒绝关闭并弹窗（代码已编译；未能在真实写入中触发验证）。
- **未验证（重要）**：真机 SDP/Flashloader 写入全流程、永久解锁 eFuse、Flashloader 加载、写入后重启、失败恢复与回滚。未在设备不在 SDP 的情况下运行任何写入命令；不得把本功能描述为“已通过验证”。请先做受控真机验证并完整记录日志。

### 1.12 无线模式误判修正（v0.2.5）

- **发现**：用户开启无线链路（hotspot On、receiver healthy）同时有线桥也在跑时，旧逻辑仅凭 `receiverOk || hotspotOn` 就把 XInput 手柄标为 `mode=wireless`。实际 stadiacast `/_status` 返回 `controllers={}`、`gamepads={}`、hotspot clientCount=0；当前 XInput 来自有线虚拟手柄。
- **根因二**：`ReceiverProbe` 只支持 `gamepads` 为数组/数字；v1.4.0 返回对象 `{}`，所以 `gamepadCount` 恒为 0，无法据控制器数判断。
- **修复**：对象/数组/数字三种形状都计数；新增 `controllerCount/gamepadCount` 到 API 与 UI；`mode=wireless` 仅当 `controllerCount>0`；Link 节点与接收端文案显示 `N CTRL · N PAD` / “等待无线手柄”。
- **实测**：用户尝试无线期间读取 `/api/status`：接收端 healthy、controllers=0、gamepads=0、hotspot clientCount=0，有线桥 controller 时旧版误报 wireless；修复版本（隔离后端）在同样 live receiver 下 `controllerCount=0`。控制器的 `mode=wired` 分支需等实体重新插入后再做最终复验（逻辑为 `wirelessController ? "wireless" : "wired"`）。**未观察到真实无线控制器接入**，无线握手/配网仍需用户完成橙灯步骤。
- **配网进展（v0.3.1，用户会话只读观测）**：热点 `clientCount` 从 0 变为 1；`Get-NetNeighbor` 显示 `192.168.137.30` 的 MAC 为 `F0-EF-86-24-1D-1D`（IEEE OUI 属 Google, Inc.）。但同一时刻 stadiacast `controllers={}`、`gamepads={}`，`dns.jsonl` 没有查询记录，`mode=offline`。说明手柄已关联 Wi-Fi，尚未发起 Stadia DNS/信令握手；下一步应短按 Stadia 键唤醒。**仍不能算无线在线**。
- 已通过运行中的 Webview 发非阻塞提示（未改页面状态）：告知“检测到 Wi-Fi 客户端，但接收端尚未握手，请按 Stadia 键唤醒”。未自动注入任何按键或网络操作。

### 1.13 BLE 配网成功与 Wi-Fi 关联（v0.3.1 观测）

- 页面显示 `BLE 配网完成 / Wi-Fi 配网成功`；热点 `clientCount=1`，邻居 `192.168.137.30` 的 MAC `F0-EF-86-24-1D-1D`（Google OUI）。→ **BLE 写入 Wi-Fi 凭据成功，手柄已关联热点**。
- 同一时刻接收端 `controllers={}`、`gamepads={}`，`dns.jsonl` 仍只有启动记录（无客户端查询），`mode=offline/controller=false`。说明尚未发生 Stadia DNS/HTTP/DTLS 握手；不能算“无线在线”。
- 随后用户停止了接收端与热点（receiver=false, hotspot=Off）；guard 仍 active，随后升级修复。未发现握手失败证书/端口报错（因为尚未有握手请求）。
- 新增 v0.3.1 握手提示：接收端在线 + controllers=0 + hotspot clientCount>0 时，显示正确唤醒步骤；同时 BLE 配网成功 toast 改为“长按 Stadia 约 4 秒关机 → 短按约 1 秒开机，等待两次短震动与稳定灯”。隔离后端 + Playwright 实测提示可见、文案正确、Console 0 error；截图 `docs/screenshots/link-handshake-v026.png`。
- **按归档排障记录执行 DNS 顺序修复（v0.3.1）**：归档 `01-部署过程与排障记录 §6.4` / `05` 指出——接收端在热点已开后才启动/重启时，本机 DNS 正常但热点客户端查询不达新 helper；有效做法是保持接收端运行、把热点 Stop→Start 一次，再唤醒手柄。v0.3.1 新增 `POST /api/hotspot/rebind`（只切热点，不调用会先停接收端的 `StopAsync`）。
  - 真机执行：接收端保持 healthy（PID 不变），热点 Stop→Start 共 11.5s，返回 ok；`/api/status` → receiver=true/healthy=true、hotspot=On；约 17s 后手柄自动重连热点（client=1）；guard 始终 active、TUN=false；7897 代理保持可用。
  - 重绑后 `controllers` 仍为 0、`from_controller` 查询仍为 0；需用户完成长按 4 秒关机→短按约 1 秒开机（或短按 1 秒唤醒）后才会产生握手。**这解决了客户端 DNS 不达 helper 的已知根因，但无线握手仍需物理唤醒来最终验证。**
  - UI/自动路径：热点面板新增「重绑热点（修 DNS）」；`start-wireless` 在 receiver+hotspot 已同时运行时自动重绑；WPF 实机点击已验证（接收端 PID 不变、热点重绑成功、guard 保持 active、Console 0 error）。
  - 重绑后复查：手柄重新关联热点并取得新租约 **192.168.137.146**（同 Google MAC `F0-EF-86-24-1D-1D`，clientCount=1）；`controllers` 仍 0，`from_controller` 查询仍 0，`mode=offline`。说明“客户端 DNS 顺序”已按归档修复，但手柄仍未发起握手；归档 §6.5 还记录了**电量偏低（约 30%）会导致连上 Wi-Fi 但不完成会话**，已建议用户短按约 1 秒唤醒（感到首次震动即松手，若只闪一下无震动等 2–3 秒再短按），并插 USB 充到 50% 以上再试。
- 后续 v0.3.1 观测：热点客户端再次变为 `192.168.137.175`（同 Google MAC），`ping` 2/2 回复、TTL=255；BLE 只读扫描 4 个设备、没有 Stadia 广播（即手柄已退出 BLE setup 广播状态）。但 `controllers`/`gamepads` 仍 0、`from_controller` 查询仍 0，说明手柄 Wi-Fi 芯片在线、尚未进入 Stadia 会话。下一步需要用户确认长按 4 秒关机/短按 1–2 秒开机的灯与震动反馈，或先充电至 50%+ 再试。
- 用户报告“白→一次震动→橙呼吸灯”后按建议插 USB 充电：`/api/status` → `mode=wired`、`controller=true source=xinput slot=0`、`charging=true`；用归档同款 HID 控制传输读得 `wired_bat=60%`（XInput battery 仍为空）。60% 已达到归档无线成功时的 61–62% 附近；下一步为拔线 → 长按 4 秒关机 → 短按 1–2 秒开机。
- **网络路径已分段验证（v0.3.1 观测）**：
  - `Get-NetNeighbor` 显示 192.168.137.5 与旧的 192.168.137.30 同为 Google MAC `F0-EF-86-24-1D-1D`；`ping 192.168.137.5` 2/2 回复（0–1ms），说明手柄 Wi-Fi 在线（.30 已超时，应为旧租约）。
  - `netstat -ano -p UDP` 显示 ICS `svchost`(4900) 与 stadiacast dns_sink(5188) 同时绑 `0.0.0.0:53`；从本机向 `192.168.137.1:53` 查询 `time.google.com`，`dns.jsonl` 立即记录 `query/redirect -> 192.168.137.1 (from_controller:false)`，说明 **DNS 重定向可用**，不是 DNS 端口被 ICS 独占导致。
  - 443/80/8008 均由 stadiacast 监听 `0.0.0.0`；接收端无来自 192.168.137.5 的 `tcp_accept`，`dns.jsonl` 也无 `from_controller:true` 查询。当前所有查询均来自本机测试（from_controller=false）。
  - 结论：热点、DHCP、ICMP、DNS sink、接收端监听均已就绪；**缺的是手柄端发起 Stadia 握手**（需用户完成长按 4 秒关机 → 短按 1 秒开机，等待两次短震动+稳定灯）。仍不能称无线模式已通。

### 1.15 无线握手自检（v0.3.1 新功能）

- `HandshakeDiagnosticsService` + `GET /api/handshake/diagnose` + 连接中心「握手自检」按钮：只读收集 8 项检查（接收端/通告 IP、热点、UDP 53 监听、443·80·8008、合成 DNS 重定向探针、热点客户端、from_controller 查询、controllers/gamepads），返回 `verdict`（ok / waiting-client / waiting-dns / waiting-dtls / waiting-config）与建议。
- 隔离后端对照实时状态（hotspot On + receiver healthy + client=0）实测：5 项 pass、3 项 warn；`summary=接收端与热点就绪，但热点上没有客户端`；DNS 探针返回 `192.168.137.1 (49 bytes)`；模态框 8 行检查、Console 0 error；截图 `docs/screenshots/handshake-diagnose-v027.png`。
- 之前 client=1、controllers=0、from_controller=0 的状态由 API 实测得到 `verdict=waiting-dns`、`summary=手柄已关联 Wi-Fi，但还没有向接收端发起 DNS/握手`，并给出“短按约 1 秒 → 低电量先充到 50% → 长按 4 秒关机 → 短按 1–2 秒开机；若热点顺序被破坏先重绑”的建议。
- 「手动启动接收端且热点已运行」分支新增自动 `hotspotRebind`，与 start-wireless 的自动重绑一致；语法检查通过（v0.3.1 未在 WPF 实机点击该分支，仅代码路径验证）。
- 仍停留在 `client=1 / controllers=0 / from_controller=0`：手柄是否进入 Stadia 会话取决于实体按键/电量，本自检不唤醒、不修改网络。

### 1.16 有线 HID 电量接入（v0.3.1 修复）

- 现象：用户插 USB 充电时 Hub 概览 POWER CELL 仍显示 `— / NO FEED`；`/api/status.controller.batteryPercent=null`，`charging=true`。XInput 对 Stadia 有线只报 battery type=wired，无百分比。
- 修复：`tools/probe/stadia_battery.py`（libusb HID class control transfer 0x83/0x84，与归档 `status_helper.py` 相同）→ `WiredBatteryService`（8s 缓存、12s 失败退避、2.4s 超时上限、3s 子进程超时）；`StatusService` 在 connected 且 XInput 无百分比时刷新并在 Build 中回填。
- 真机实测（USB 充电中）：`wired_bat=61%`；新后端 `/api/status` → `controller.connected=true, source=xinput, slot=0, batteryPercent=61, charging=true`；首次请求 690ms（含子进程），后续 5–9ms。`dotnet build` 0 warning / 0 error。
- 已部署到运行中的 v0.3.1（PID 38228 / :64106）并在概览 UI 断言 `61` + `CHARGING`、Console 0 error；截图 `docs/screenshots/overview-battery-v027.png`（见 §1.8）。

### 1.17 重复接收端修复（v0.3.1）与“白灯→震动→橙灯”排查

- **真实故障证据**：00:37:51–53 一次“启动无线链路”后出现 3 个 `--preset live` 主进程（4136/16884/24372，父进程均为 38228）+ 各自子进程，共 3 套 dns_sink + 3 套 sntp_server；`netstat` 显示 UDP 53 有 ICS svchost(4900) + 三个 dns_sink(42360/67124/50448) 共 4 个绑定，而 443/80/8008 只由其中一套 (`47616`/`33872`) 持有。
- **根因**：`link.js` 的 `root.addEventListener('click', …)` 没有登记到 cleanup；页面重复挂载后多个闭包各自触发 `start-wireless`（各有独立 busy 标志）。`firmware.js`、`settings.js` 存在同类监听泄漏，一并修复。
- **后端防重**：`ReceiverController` 增加 `_lifecycleGate` 串行化 Start/Stop；并发请求第二次看到 healthy 直接返回“已经在线”。
- **实测（v0.3.1，PID 38432 / :56593）**：冷启动后并发 3 次 `POST /api/receiver/start` → 1 个“已上线”（PID 4836）+ 2 个“已经在线”，2 秒完成；进程树只有 `4836 → 27972 → (dns_sink 33900, sntp_server 63852)`；`netstat` UDP 53 只有 ICS 4900 + dns_sink 33900；443/80/8008 均由 27972 监听。随后 guard enable → hotspot start：`receiver healthy, hotspot On, guard=true, TUN=false, systemProxy=true`。
- 在干净单接收端上执行 `POST /api/hotspot/rebind`：receiver PID 4836 不变、healthy；热点 Stop→Start 11.7 秒成功；客户端重新关联为 `192.168.137.129`（Google MAC），`client=1`、`controllers=0`、`from_controller=0`。
- 用户描述“重启后白灯闪一会 → 一次震动 → 橙色闪烁灯”：正对应手柄尝试无线连接后失败、退回配对/配网等待；该现象发生在上述**三套重复接收端存在期间**。还未在“单套干净接收端 + 重绑后”窗口重新按过按键。`sntp.jsonl` 与 `server.jsonl` 里没有任何来自 192.168.137.x 的 SNTP 或 TCP 连接记录（tcp_accept 全为 127.0.0.1），确认手柄尚未触达接收端。
- 干净链路后（00:43–00:45）复查：`client=1`（192.168.137.129，Google MAC），`controllers=0`、`from_controller=0`，仍无来自 192.168.137.x 的 SNTP/TCP；BLE 扫描 5 个设备中无 Stadia 广播（不在 BLE setup 模式）。鉴于 BLE 配网后手柄可能缓存了“旧三套接收端/失败尝试”的端点状态，下一步建议在干净单套链路上做一次**重新 BLE 配网**（Assistant+Capture 约 6 秒 → 扫描并配网 → 长按关机 → 短按开机），以清除旧会话缓存；文档未声称该步已执行/成功。
- **更深的网络层发现**：
  - 用原始 DHCP DISCOVER/REQUEST 探针（伪造客户端 MAC）实测：ICS DHCP 的 OFFER/ACK 仅有 option 1/3/15/46/51/53/54/58/59，**没有 option 6（DNS server）**；router 为 192.168.137.1。绑定热点适配器 DNS 为 192.168.137.1 并重绑热点后，DHCP 仍不含 option 6（Windows ICS 行为）。
  - 防火墙入站规则中此前没有任何 UDP 53 端口规则（仅 stadiacast.exe 程序级 Allow）；若 DNS 包落到 ICS svchost 的 socket，可能被入站默认阻止。经 UAC 提权运行 `tools/network/repair-handshake.ps1`：为 `192.168.137.0/24` 增加 UDP 53、123、40000–40005 与 TCP 80/443/8008 的入站 Allow 规则；将热点适配器 `本地连接* 10` 的 DNS 设为 192.168.137.1；日志 `%LOCALAPPDATA%\StadiaHub\logs\repair-handshake.log`。未修改全局 DNS/WLAN/防火墙默认策略。之后 `from_controller` 仍为 0（用户尚未在最新链路上再按）。
  - 按用户要求回退尝试原 `D:\google stadia\scripts\restart-stadiaremote-重启.vbs`：它杀掉所有 stadiacast 与 wired_bridge，但 `_deploy\rebind-hotspot.ps1` 的 `Wait-WinRt StopTetheringAsync` 报 `status= error=`（exit 1），无接收端/热点留下；且原脚本依赖的 **`D:\google stadia\use_pc_hotspot.txt` 缺失**（无此文件则不会强制 advertise .137.1，也不会调用 rebind）。已重建该 marker（内容 192.168.137.1）。
  - 随后由 Hub 按归档顺序恢复：receiver start（PID 37892，healthy）→ 2.6s → hotspot start（主进程原已启动；后续代码将在启动流程中加入相同 2.5s 等待）→ hotspot On，guard=true/TUN=false；客户端重新关联为 192.168.137.58（同 Google MAC），`client=1`、`controllers=0`、`from_controller=0`。单套 clean receiver 进程树（1 dns_sink、1 sntp）。

### 1.18 Fallback DNS 捕获（v0.2.x 运行期试验，未采用）

- 继 §1.17 的认证 DHCP 探针后确认：Windows ICS 的 DHCP OFFER/ACK **不含 option 6**；因此手柄可能直接使用固件内建 fallback DNS（文档明确提到 `8.8.8.8`），这能解释“WLAN 已关联但 dns.jsonl 一条来自手柄的查询都没有、最后白灯→一次震动→橙灯”。
- 通过 UAC 提权运行 `tools/network/alias-fallback-dns.ps1`：把 `8.8.8.8/32`、`8.8.4.4/32`、`1.1.1.1/32`、`1.0.0.1/32` 作为 SkipAsSource 地址挂到热点适配器（`本地连接* 10`，ifIndex 20）。此时从热点子网源地址向 8.8.8.8:53 的查询被本机路由到 stadiacast dns_sink：Python 探针收到 49 字节响应且包含 `192.168.137.1`；`dns.jsonl` 记录 `action=redirect, qname=time.google.com, answers=[192.168.137.1]`。从 WLAN 源地址的查询在路由调整后也命中 sink。
- 添加别名会导致 Windows Mobile Hotspot 进入 InTransition→Off；随后用 Hub 的 hotspot start 重新开启（receiver PID 37892 保持 healthy），别名仍然保留；重新开启后热点 On、guard=true/TUN=false。最新状态：`client=0`（手柄尚未回连/唤醒），`controllers=0`，`from_controller=0`；**尚未验证手柄在 fallback DNS 被接住后的握手结果**。
- 清理（若需撤销）：`powershell -File tools\network\alias-fallback-dns.ps1 -Remove`（需管理员）；日志 `%LOCALAPPDATA%\StadiaHub\logs\alias-fallback-dns.log`。
- 注意：该修复只覆盖 8.8.8.8/8.8.4.4/1.1.1.1/1.0.0.1；若手柄仍使用 192.168.10.1（上游路由器）等其它 resolver，需要另行探测/重定向。原脚本 `restart-stadiaremote-重启.vbs` 在此次测试中杀掉了旧接收端但 rebind 失败；`use_pc_hotspot.txt` 已补回，后续不再依赖该现成脚本，而是在 Hub 中复刻其参数与顺序。

### 1.19 无线真机连通（2026-12-18 00:56:50，核心里程碑）

**首次实测无线在线并输入进入 3D/遥测，同时代理保持可用。** 证据如下（运行 v0.3.1，PID 38432 / :56593）：

- 00:56:39 热点重建成功（此前已：移除热点适配器上的 fallback DNS 别名、将热点适配器 DNS 恢复为空、重置 `icssvc`/ICS 状态并重启；`use_pc_hotspot.txt` 已补回）。00:56:44–45 `dns.jsonl` 记录到来自 **192.168.137.72** 的查询：`time.google.com`、`cloudcast-pa.googleapis.com`、`cloudcast-gmsg-prod.googleapis.com`，均 `action=redirect → 192.168.137.1`。
- 00:56:49.367 `game-started`；00:56:49.646 `game connected`；**00:56:50 `/api/status` → `mode=wireless, controller=true, source=xinput, slot=0, controllerCount=1, gamepadCount=1, hotspot=On, clientCount=1, guard=active, tun=false, systemProxy=true`**。
- 接收端 `/_status`：`controllers.c0.serial=99180YCAC5PS7C`，`ip=192.168.137.72`，`session.state=dtls-connected`，`display.state=input`，`game.state=game-started`，`display.battery_percent=58`，`game.input_messages=2086`，`gamepad c0 slot=0`，`rtc.srtp_profile=SRTP_AES128_CM_SHA1_80`，`srtp_errors=0`。
- 真实输入：`/api/telemetry` 22:56:?? 采样 `leftX=-0.8858, leftY=-0.4641`（随后回中 0）；`gamepads.c0.frames` 从 160 增长至 **2072**，`game.input_messages=2086`，`input` 事件含 buttons/axes 变化。主控台显示「无线在线 / WIRELESS LINK」、链路就绪度 **4/4**、5GHz 热点 1 设备；截图 `docs/screenshots/wireless-connected-v028.png`、`docs/screenshots/link-wireless-connected-v028.png`。连接中心显示「接收端在线 · 已接入 1 路无线手柄」。
- 代理共存：无线在线期间经系统代理 `127.0.0.1:7897` 访问 Google `/generate_204` = **204**、百度 = **200**；直连百度 = **200**；`TUN=false`、`guard=active`。
- 00:57:43 连接断开并非崩溃：前端命令日志出现「关闭 Windows 移动热点」(`1797526663469`) →「热点已关闭」(`1797526670095`)，WLAN 运行日志 00:57:45 event 8008「开始停止承载网络 … 原因：网络被用户断开」。说明是**有人点了关闭热点**，之前 00:56:50–00:57:43 的无线状态稳定可用。
- 00:58:36 重新开启热点；00:58:37 手柄自动回连（`client=1`）；截至 00:59:19 仍 `controllers=0`，等待短按唤醒。
- **重要修正**：`dns.jsonl` 的 `from_controller` 标记为 false 是因为接收端未传 `--controller-ip`（helper 默认 192.168.2.2），并非没有查询。实际来自 .252（00:55:59）和 .72（00:56:44）的查询一直存在；此前 v0.3.1 握手自检把它误计为 0（待 v0.3.1 改为按热点网段 src 计数）。无线连通本身不受该标记影响。
- 过程事实：节点配置/配网/防火墙/ICS 多次调整后，在“移除 fallback 别名 → 热点适配器 DNS 恢复自动 → icssvc 重置 → receiver→hotspot 重建 → 用户唤醒”后首次连通；其中 BLE 重新配网由用户于 00:48:29–00:48:56 执行成功。尚不能把功劳归因于单个步骤，但**结果已真机验收**。

### 1.20 无线成功后的 USB/桥接缺口与 v0.3.1 修复（尚未部署）

- 用户报告“插 USB 不显示 USB 连接”：实测 `wiredBridge.running=false`，`pythonw` 为 0；`wired_bridge.log` 最后一条是 00:41:27（在回退测试原 restart 脚本之前）。原因是原 `restart-stadiaremote` 脚本杀掉 `wired_bridge.py` 后自身 rebind 失败，Hub 没有自动把桥接重新拉起（`WiredBridgeController` 只会清理 stale `_process`，不会重开）。
- 现场通过 `POST /api/wired/start` 恢复：PID 57716（父）/40444（子）pythonw 运行，日志 01:00:45 `Watching USB Stadia Controller(s) (mode=xbox)`；`/api/status` wiredBridge=true/57716。随后控制器回连热点 client=1（01:01:12）。
- v0.3.1 代码修复（未重启）：`GetStatus()` 在 `!suppressed && 12s` 限频下自动 re-arm 桥接；`StopAsync`/Dispose 设置抑制，`StartAsync` 解除。`ReceiverProbe` 增加 BatteryPercent 并从 `_status.controllers.*.session.display.battery_percent` 解析；`StatusService` 在无线控制器路径回填（58%）；`overview.js` 无线时显示 `WIRELESS LINK`。
- 诊断修正实测：隔离后端 5189（新构建）`GET /api/handshake/diagnose` → `verdict=waiting-client`, `fromControllerQueries=9`, `[pass] 来自手柄的 DNS 查询 :: 共 9 条来自手柄网段（192.168.137.x，非主机）的查询 · 最近 2026-12-18T00:56:44.863+08:00`；旧版会误报 0。未打扰运行中 v0.2.8 链路（hotspot On、receiver healthy、wired bridge running）。
- **v0.3.1 已部署并验证桥接自动恢复**：01:04:19 关闭 v0.2.8、启动 v0.3.1（PID 60684 / :55013）；01:04:26 用户在 UI 点「启动无线链路」；v0.3.1 单套接收端、2.6s 等待、guard active 生效。01:05:26 外部杀掉 wired_bridge（25412/63852）→ 01:05:31 自动恢复新 PID 9892（约 1.4s）。
- **v0.3.1 诊断仍暴露一个时序 bug**：`/api/handshake/diagnose` 在 01:05 报 `verdict=waiting-dtls, fromCtrl=9`（9 条为 00:55–00:57 历史查询），但 01:04:28 重启接收端后来自手柄的查询=0；会误导为“DNS 已到、DTLS 卡住”。源码已修为按 dns.jsonl 最后一次 `start` 重置计数（并用 `src=192.168.137.x` 排除主机）；提示文案改为先短按约 1 秒、没反应再长按 4 秒关机→短按 1–2 秒；构建通过（0 warning/0 error），待下次打包部署（未再重启 Hub，避免打断用户）。
- 当前用户状态（01:06）：v0.3.1；hotspot On、client=1、controllers=0、mode=offline、wiredBridge running(9892)、guard active、USB 未插；等短按唤醒回无线。
- 已清理旧 v0.2.8 包；`dist/LATEST.txt` 指向 v0.3.1。

### 1.21 无线成功后的状态复核（v0.2.9 运行期，01:06–01:08）

- v0.3.1 已运行（PID 60684 / :55013）；01:04:26 用户启动无线链路后单套接收端（13364→57076→dns 66784/sntp 49308），热点 On、client=1、guard active、wiredBridge 9892（自动恢复成功）。
- 01:04:28 之后 dns.jsonl 只有 2 条主机自检（`src=192.168.137.1`）查询，来自手柄的查询 = 0，因此 `controllers=0`、`mode=offline`；UI 显示“Wi-Fi 已关联，但接收端还没有收到无线手柄”是**准确状态**。00:56:50 成功会话与现在环境相同，差一次唤醒。
- 直接从 `192.168.137.1:68` 发 DHCP DISCOVER/REQUEST 再次确认：OFFER/ACK 仍无 option 6，router=192.168.137.1，lease 192.168.137.54；即无 DNS 选项并非临时现象，但成功会话里控制器仍向网关 .137.1 发出了查询（00:55:59 从 .252、00:56:44 从 .72），说明固件会按网关/回退路径解析；别名拦截不是必要条件（现均已撤销）。
- 当前保留：v0.2.9 运行中、单套接收端、热点 On、client=1、USB 桥接 9892 自动恢复、`use_pc_hotspot.txt` 已补回、热点子网防火墙 Allow 规则（UDP 53/123/40000–40005、TCP 80/443/8008）。静态热点 DNS 与 fallback 别名均已移除，ICS 已重置；`Restart-Service SharedAccess` 失败但 `icssvc` 重启后工作正常。
- 未部署的源码小修：握手自检按 dns.jsonl 最后一次 `start` 重置查询计数（避免历史 9 条查询导致 waiting-dtls 误判）；握手指引改为“先短按约 1 秒，没反应再长按 4 秒关机 → 短按 1–2 秒”。`dotnet build` 0 warning/0 error；**不再为此重启 Hub**，等下次自然切换。
- 上述查询计数已抽成纯函数 `DnsLogCounter`（可测、无 I/O），并新增零依赖测试程序 `tools/verify/DnsLogCountTests`：7 项断言全部 PASS（历史会话在 start 处清零；主机 .137.1 不计；.137.72 即使 from_controller=false 也计；显式 flag 计；时间戳与空输入）。`dotnet run --project tools\verify\DnsLogCountTests -c Release` → exit 0。

### 1.22 Clearcut TLS 拒绝与“短按只在重试”定位（01:09–01:12，v0.3.1）

- ICS 重置并重开热点后，控制器（`192.168.137.245`）终于再次发出网络请求：01:09:31 `time.google.com` → SNTP 请求（`accounted` 正常）→ 01:09:51 `play.googleapis.com` → `tls_client_hello` → **`tls_refused`, reason `clearcut-block tls`**。
- 之后它没有再发 `update`/`connectivitycheck`/`cloudcast-pa`/`cloudcast-gmsg`，而是分别在 **01:10:51.422、01:11:51.436（间隔恰好 60s）**再次查询 `play.googleapis.com` 并被同样拒绝——这是 Clearcut 上传失败的 60 秒重试（stadiacast docs/protocol §7：`live` 预设故意快速拒绝 Clearcut TLS，防止上传成功导致手柄约 0.3s 后自动关机）。在此期间 `controllers=0` 不是 DNS 或热点故障。
- 00:56:44 成功那次的新一轮 boot 顺序是 `time.google.com → cloudcast-pa.googleapis.com → cloudcast-gmsg-prod.googleapis.com → controller_new → dtls_connected → game_started`，没有先发 `play.googleapis.com`。因此当前“短按唤醒后只反复 play.googleapis.com”的会话，需要**完整断电重启**（长按 Stadia 约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒）才会重新走 cloudcast 发现流程；这也是 00:56 成功的路径。
- 已更新源码提示与握手自检 advice：显示/提示要求完整断电重启；`waiting-dtls` 时说明若只有 `play.googleapis.com tls_refused` 而无 cloudcast 查询，就是 Clearcut 重试，不要只短按。构建 0 warning / 0 error（待部署）。
- 用户要求不要再动热点；此阶段未再 rebind/重启/关闭热点或 Hub。当前热点 On、client=1、接收端 healthy、guard active、USB 桥接 running。

### 1.23 v0.2.9 无线再次连通（01:14:08，用户确认“现在又可以了”）

- 在用户按要求完整断电重启后：01:12:51 先出现一次 `play.googleapis.com` 重试；01:13:07 新一轮 boot 到达 `cloudcast-pa.googleapis.com` → `controller_new` → `offer_accepted` → `discovery_resolved`，但首次 `dtls_connected` 未发生（`offer-received / display=idle`）。
- 随后出现 `boot_state_reset`，第二次 `offer_accepted / dtls_connected` 成功：**01:14:08 起 `game_input` 持续流入；01:14:18 `/api/status` → `mode=wireless, controller=true, source=xinput, slot=0, battery=56, charging=false, controllerCount=1, gamepadCount=1, guard=active, TUN=false`**。`c0: dtls-connected / display=input / game=game-started / ip=192.168.137.245 / battery=56`；`frames=1540 → 6499`，`gameInput=1823 → 6796`（用户移动左摇杆 `leftY=0.9041`）。
- **v0.2.9 无线电量 UI 实测**：概览 POWER CELL 断言 `#ov-battery-value=56`、`#ov-battery-source=WIRELESS LINK`、note「无线会话 · 电量来自接收端」；截图 `docs/screenshots/wireless-connected-v029.png`、`docs/screenshots/link-wireless-connected-v029.png`；连接中心「接收端在线 · 已接入 1 路无线手柄」，hint 隐藏，Console 0 error。
- 同时代理仍可用：Google `/generate_204`=**204**、百度=**200**（系统代理 7897）；TUN=false、guard=true。
- 结论（两次真机成功 00:56:50 与 01:14:08，用户确认）：**无线模式 + 代理同时可用的核心目标已达成且可复现**。成功路径：干净单套接收端 → 等 2.6s → 热点 → 完整断电重启（长按 4s 灯灭 → 等 3–5s → 短按 1–2s）；短按有时只进入 Clearcut 60s 重试。
- 更正（随后核对 UI 命令日志）：用户 01:14:02 主动点了「停止 USB 有线桥接」，所以 wired_bridge 不自动恢复是 `StopAsync` 的预期抑制，不是 auto-heal 故障。01:14:56 手动 `POST /api/wired/start` 后恢复为 PID 58024；自动恢复 1.4s 的验证见 §1.20。

### 1.24 复现并定位“重启无线链路后只剩 Wi-Fi 已关联”的根因（01:15–01:24）

- 用户 01:15:08 点「停止无线链路」，01:15:14 热点关闭，01:15:19 再点「启动无线链路」：guard → 接收端（PID 29072，01:15:21 上线）→ 2.6s → 热点 On；控制器随后回连为 `192.168.137.177`（ping 通，BLE 无广播）。用户仅完整重启手柄后，界面仍为“Wi-Fi 已关联 1 个客户端 · 等待 Stadia 握手”。
- 01:15:21–01:21:33：`dns.jsonl` **只有 2 条来自主机 192.168.137.1 的自检查询**，没有来自手柄的查询；server.jsonl 也无 tls/controller 事件。即：这次**重启接收端/热点后，控制器 DNS 不再到达新接收端**（不是手柄没电/没连 Wi-Fi）。
- 对比成功案例：00:56 成功前（00:56:12）与 01:09 成功前（01:09:05）都执行过 `reset-hotspot-ics.ps1`（重启 `icssvc`、清掉热点适配器静态 DNS）；01:15 这次只做了普通 stop→start，没有 reset → 查询不达。**根因指向 Windows ICS/tethering 的客户端 DNS 状态在链路重启后未刷新；Hub 的「启动无线链路」流程缺少这一步。**
- 01:21:48 再次执行 `reset-hotspot-ics.ps1`（icssvc 重启；receiver 未重启，PID 29072 保持 healthy）→ 01:21:59 用 Hub 重新开热点；01:23:46 用户开机后立刻出现来自 `192.168.137.233` 的查询，01:23:57 从 `192.168.137.177` 出现 `play`/`cloudcast-pa`/`cloudcast-gmsg`；**01:24:09 `mode=wireless / controllers=1 / gamepads=1` 再次完整连通**。
- 01:24:21 复核：`dtls-connected / display=input / game=game-started`，IP .177，电量 54%，`frames=293`、`gameInput=338`；代理 Google **204**、百度 **200**，TUN=false；`wiredBridge=true/58024`。
- **0.3.1 修复（待部署验证）**：`HotspotController.ResetIcsAsync` + `POST /api/hotspot/reset-ics`；「启动无线链路」自动 UAC 重置 ICS 后再开热点；热点面板新增「修复无线 DNS（UAC）」；UAC 取消/超时有回退与明确警告。代码构建 0 warning / 0 error；`reset-hotspot-ics.ps1` 已进入构建输出 `tools/network/`。部署后需按“关闭 Hub → 启动 0.3.1 → 点击启动无线链路（UAC 点是）→ 完整断电重启手柄”验证。

### 1.25 v0.3.1 自动 ICS 重置端到端验收（01:28–01:30）

- **首次自动尝试暴露并修复一个脚本 bug**：01:28 用户启动 v0.3.1 后点「启动无线链路」，自动 UAC 脚本被执行（01:28:29），但当时热点 Off、`192.168.137.1` 尚未出现，脚本报 `ERROR Hotspot IP 192.168.137.1 not found`；Hub 按设计回退普通启动热点并给出「ICS 未重置」警告（旧日志中的错误）。**已修**：`reset-hotspot-ics.ps1` 在热点 Off 时按 `Wi-Fi Direct Virtual Adapter` 描述找适配器；找不到适配器则跳过 adapter DNS 重置，仍然重启 `icssvc`。更新了源码、构建输出与 `dist\StadiaHub-v0.3.1\tools\network\reset-hotspot-ics.ps1`。
- **从热点 Off 重新端到端验证**（01:29:05）：在运行中的 v0.3.1（PID 62764 / :50193）点「停止无线链路」（接收端/hotspot 全停）→ 01:29:12 点「启动无线链路」→ guard → receiver（PID 41912，01:29:15 healthy）→ 2.6s → **自动 UAC 重置**：`reset-hotspot-ics.log` 01:29:21 `START iface=none`（热点 Off 无适配器）→ icssvc stopped → 01:29:27 icssvc started → **OK**（SharedAccess 停止仍报 warn 但不影响）；01:29:34 热点 On。**接收端 PID 41912 全程未变**。
- 用户按提示对控制器完整断电重启：01:29:44 来自 `.180` 的 DNS 到达（`time/play`），01:29:56、01:30:11 更多查询（含 `cloudcast-pa`、`cloudcast-gmsg`）；01:30:12 `controllers=1`；**01:30:23 `mode=wireless, gamepads=1`**。
- 01:30:37 复核：`ver=0.3.1, mode=wireless, controller=true, source=xinput, battery=53, charger=false, controllers=1, gamepads=1, hotspot=On, client=1, guard=active, TUN=false`；c0 `dtls-connected / display=input / game=game-started`，IP .180，`frames=2096`、`gameInput=2412`；`wiredBridge=true/43244`；概览 `#ov-battery-value=53`, `#ov-battery-source=WIRELESS LINK`；代理 Google **204**/百度 **200**；截图 `wireless-connected-v030.png`、`link-wireless-connected-v030.png`。
- **结论：0.3.1 的“停止→启动链路 → 自动 UAC 重置 ICS → 热点重开 → 完整断电重启手柄 → wireless”路径已端到端通过**；不再需要手工运行 reset 脚本。

### 1.26 实时反馈 / 禁止假在线（0.3.1，01:34–01:40）

- **现象（用户报告）**：关闭热点后主控台仍显示「无线在线 / WIRELESS LINK」、电量 53%、LIVE FEED 和 01:30:33 的旧输入事件。
- **根因**：stadiacast `/_status` 的 controller 会话在热点消失后不立即清除（01:34:43：`hotspot=Off, clientCount=0`，但 `controllers.c0.last_seen_s=179.3`、`session=dtls-connected`、`display=input`、`game=game-started`、`frames=14613`）；ViGEm 虚拟手柄也仍给出全 0 的 XInput 帧。旧 `StatusService` 的 `wirelessController = receiverOk && ControllerCount>0` 与 `TelemetryService` 的 `slot>=0` 均未做新鲜度/热点门控 → 假在线；旧前端事件列表在断开后不清空，`LIVE` 标签静态。
- **修复**：`ControllerLiveness`（wireless 需 hotspot On + clientCount>0 + last_seen_s ≤6s；real USB 需 DeviceProbe normal）、`ReceiverProbe.LastSeenSeconds`、StatusService 全量门控（connected/battery/counts/virtual pad/mode）、TelemetryService 幽灵帧门控、前端 `describeConnection` 仅按 `link.mode` 判无线、断开清空事件/速率窗口/history、LIVE→NO SIGNAL。
- **隔离后端对照真实 ghost 状态验证**（未动运行中 app）：新构建后端 5189 → `mode=offline, controller=false, battery=null, receiver=true/healthy, ctrlCount=0, gamepads=0, hotspot=Off, client=0, virtualPad={slot:null,present:false}`；`/api/telemetry → seq=29, connected=false, source=none`。旧运行实例仍显示假 wireless（部署前）。
- **单测**：`tools/verify/DnsLogCountTests` 扩为 16 项断言（7 DNS + 9 liveness：新鲜/stale last_seen/热点 Off/client=0/controllers=0/接收端不健康/normal USB/SDP/absent）→ 全部 PASS。
- **0.3.1 已部署复核（01:38–01:40）**：PID 67560 / :62542；热点 Off、接收端已随旧实例关闭 → `/api/status` `mode=offline, controller=false, battery=null, wired=true, receiver=false, hotspot=Off`；`/api/telemetry` `connected=false, source=none`。Playwright 断言主页：`无线在线=False`、`WIRELESS LINK=False`、`LIVE FEED=False`、`NO SIGNAL=True`、`等待手柄=True`、电量 `— / NO FEED`、事件区「手柄未连接 · 无实时输入事件（旧会话数据已清空）」；截图 `docs/screenshots/offline-realtime-v031.png`。
- 随后通过 0.3.1 的「启动无线链路」启动链路：自动 UAC 重置 01:39:20–28 成功（`iface=none → icssvc OK`），接收端 healthy、01:39:36 热点 On、guard active。**截至 01:40:56 控制器尚未回连（client=0、controllers=0）**，因此“连接态下门控仍放行无线”尚待用户完整断电重启手柄后复核；9 条 liveness 单测覆盖热点/client/last_seen 判定，旧连接态数据（last_seen=0、hotspot On、client=1）满足该条件。

### 1.27 遥测指标口径核实与纠正（0.3.2，02:00–02:10）

- **用户质疑**：概览长期显示 `250.0 Hz / 采样周期中位 4.0 ms · 420 样本 / 0.9 ms`，怀疑是固定假数据。
- **核实结论：不是伪造**，但显示口径有误导：
  - `420` 是 `telemetry.js` 的 `SERIES_LIMIT=420` 滚动窗口上限（250Hz 约 1.68s）；到顶后恒为 420，旧文案称“420 样本”。会话实际帧数未显示，且新会话首帧因 `updateSession` off-by-one 漏计。
  - 旧 `rate = 1000 / 中位间隔`：中位数忽略偶发长间隔。连接态独立抽样（`/api/telemetry` ×32，3.4s）：`seq` 798 帧、timestamp 跨度 3.41s → **234.8Hz**（按 seq 235Hz）；UI 同时显示 250.0Hz。`TARGET 250` 是 `telemetryRateHz` 设置值。
  - 实测变化证据（同一连接会话连续 3 次）：JITTER 0.54 → 0.42 → 0.41 ms；PIPELINE LATENCY 0.4 → 0.6 → 0.5 ms；P95 2.0 ms；`source.count=420` 但 `session.samples` 在增长。断开后（01:59:26）：`mode=offline, controller=false, battery=null`，`/api/telemetry` 4Hz idle `connected=false/source=none`，UI KPI 全为 `—`。
  - `0.9ms` = `Date.now() - frame.timestamp`（同机、采样时间戳→页面收到）；不是端到端/手柄延迟。
- **0.3.2 修改**：`summarize` 增加 `rate`（平均吞吐=1000×count/sum）、`medianRate`、`windowMs`；概览标题 `TELEMETRY RATE · MEAN`、大数字用平均 rate、副标题「滚动窗口 N 间隔 · 会话 N 帧」、JITTER 行「中位 X ms · JITTER Y ms」、延迟副标题「采样时间戳 → 本机界面（单向）」、新增可见「实测口径」段落 + 卡片 title 提示；Input Lab 同步；`updateSession` 修复首帧漏计；断开清空逻辑保持。
- **测试**：`node tools/verify/TelemetryMetricTests.mjs` → 13 项 PASS（偏态间隔 23×4ms+2×20ms：medianRate=250.0、meanRate=189.4、windowMs=132；窗口 cap=420、session=526；断开清空）；原 `DnsLogCountTests` 16 项 PASS；JS `node --check` 全通过。
- **新 UI 隔离实测**（独立后端 5190，DEMO 模式，未动运行中 0.3.1）：页面标明 `演示信号 / DEMO FEED` 与 `SH//0.3.2`；KPI `232.2 Hz`（连续 3 次 234.6 → 232.2 → 232.8 Hz，实时变化）；副标题 `滚动窗口 420 间隔 · 会话 1497 → 1962 → 2441 帧` 持续增长；JITTER 0.44 → 0.60 → 0.46 ms；`中位 4.0 ms · JITTER` 并列；Latency 0.8ms / P95 2.0ms，副标题「采样时间戳 → 本机界面（单向）」；可见实测口径段落出现 `当前来源：demo（DEMO 演示信号）`。独立 seq 抽样 724 帧 / 3.011s = **240.5Hz**，与 UI 均值同量级（不再固定 250.0）。截图 `docs/screenshots/metrics-honest-v032-demo.png`。
- 说明：0.3.2 已构建/打包并上传 GitHub；运行中的示例仍是 0.3.1（用户正在进行无线链路调试，未擅自重启）。

### 1.28 连接中心 4 步向导与“配网 / 改密码”流程澄清（0.4.0，02:15–02:45）

**用户问题与实测结论**

- **BLE 配网后是否必须重启手柄？** 按我们全部成功会话与观测：**是，必须完整断电重启一次**。配网桥只把 Wi-Fi SSID/密码写入控制器；配网成功后热点会出现客户端（`client=1`，Google MAC），但 `controllers=0`、`gamepads=0`、`dns.jsonl` 无来自手柄的查询、`mode=offline`（§1.13、§1.14）。只有长按 4 秒关机 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒后，才观察到 `time.google.com → cloudcast-pa → cloudcast-gmsg → DTLS → game-started`。没有观察到“配网后不重启就握手成功”的案例；因此把它写成必需的第 4 步，而不是可选提示。
- **改完热点密码后是否必须点“修复无线 DNS（UAC）”？** 在 v0.3.2 中**确实需要**，这是流程缺陷，不是 Windows 必然：`POST /api/hotspot/configure` 修改热点配置后不会自动重置 `icssvc`；而热点重建后客户端 DNS 会留在旧状态（§1.24）。同时，控制器保留的是旧密码，**必须重新 BLE 配网**，然后**完整断电重启**。
- **0.4.0 修复**：保存热点设置时，如果热点正在运行，前端自动执行 `hotspotConfigure → hotspotResetIcs（UAC 一次，接收端保持在线）→ hotspotStart`；若热点原本关闭，下次「启动无线链路」会按已有流程自动重置 ICS。保存后 `needsProvision` 标记写入 sessionStorage，顶部/步骤 3/提示条明确显示“下一步：BLE 配网 → 完整断电重启”。「重置热点服务（UAC）」仅保留在折叠的排障区，正常流程无需点击。

**界面改版**

- 结构：单个主面板 = 动态标题/说明 + 两个主按钮（启动 / 停止无线链路）+ 2×2 步骤卡片（保护代理、启动无线链路、BLE 配网、完整重启手柄）+ 底部 USB 一行 + 可折叠「热点设置与排障」（热点表单、诊断、操作记录）。
- 删除按钮：刷新、guard-enable、guard-disable、hotspot-toggle、receiver-toggle、wired-toggle；删除管线/共存面板与重复 facts 等大段说明，文案压缩为每步一句。
- 字体审计（1500×1000，Playwright）：页面最小可见文字 **12.0px**；副标题 15px、步骤正文 14px/1.75、步骤标题 19px/700、按钮 15px/700、表单标签 13px/600；主按钮高 46px。无横向溢出。`node --check` 全部 JS 通过。
- 自动化：`tools/verify/link_ui_tests.py`（静态服务器 + mock API + 真 SSE，不触碰热点/手柄）**56/56 PASS**：
  - offline：hero「先启动无线链路」、只显示启动、BLE 配网禁用、旧按钮集合不存在。
  - waiting（client=0）：hero「等待手柄开机」、步骤 2 done、步骤 4 active。
  - associated（client=1，controllers=0）：hero「Wi-Fi 已连上，等待 Stadia 握手」，明确“完整断电重启手柄”，步骤 4 tag「完整重启」，BLE 按钮隐藏。
  - wireless：hero「已连接 · 无线在线」、电量 51%、步骤 4 done、start 隐藏/stop 可见。
  - wired：hero「已连接 · USB 有线」、电量 52%、步骤 4 done、USB 行表明已连接。
  - 改密码：真实顺序 `POST /hotspot/configure → POST /hotspot/reset-ics → POST /hotspot/start`，随后 hero 自动变为「下一步：BLE 配网」，步骤 3 高亮 + 明确提示；再次 BLE 配网后变回「Wi-Fi 已连上，等待 Stadia 握手」，步骤 4 active。未调用手动 repair/rebind。
  - 直接 BLE 配网：步骤 3 done → 步骤 4 active，无需 DNS repair。
  - 握手自检弹窗、字体审计、无 Console error。
- 截图：`docs/screenshots/link-redesign-v040-waiting.png`、`...-associated.png`、`...-wireless.png`、`...-advanced.png`（隔离 mock 场景，非真实硬件状态截图）。
- 运行中 v0.3.2 在改版期间保持运行未重启；0.4.0 已构建/上传，切换时机另行确认。

### 1.29 有线 1000Hz：硬件 Raw HID vs XInput 层 vs Hub 采样率的实测（0.4.1，02:55–03:10）

**结论：不是伪造，但把 Hub 的 250Hz 采样率展示成“TELEMETRY RATE”会造成误解；已在 0.4.1 分开标注。**

| 层 | 实测/定义 | 证据 |
|---|---|---|
| 硬件 USB Raw HID | **979.5Hz**（中位 0.998ms，P95 1.172ms，P99 1.993ms，>5ms 0；3918 份/4.00s，23:58 独占测量） | `raw-hid-latest.json` / Input Lab Raw HID 面板；`wired_bridge.py` 每收到 11 字节报告即 `vigem_target_x360_update` |
| XInput 虚拟手柄层（1kHz 轮询） | 995.5 次读取/s，其中 **2139/3982 次** 是新 `PacketNumber`（约 **535 个新包/s**；变化间隔中位 1.00ms、P95 5.00ms、max 10ms）；GetState 成本中位 0.009ms | 新增只读 `tools/verify/XInputRateProbe`（本轮真机运行，未写 bridge/receiver） |
| XInput 虚拟手柄层（250Hz 轮询） | 1000 次读取/4s，918 次是新包（**约 230 个/s**） | 同上探针第二轮 |
| Hub 采样率 | 上限写死 **250Hz**（`SettingsService.MaxTelemetryRateHz=250`，`TelemetryService.MaxRateHz=250`）；本轮运行 UI 实测 **230.9Hz**（滚动窗口平均；中位 4.0ms、JITTER 0.57ms） | `/api/status` `/api/telemetry` 与概览 DOM |

- **为什么会有 250 而不是 1000**：Hub 的遥测链路读取的是 ViGEm 虚拟 Xbox 手柄的 XInput 状态，并以 250Hz 采样目标生成画面帧；它没有直接读取 1kHz USB HID 报告。1000Hz 只在 Input Lab 的 `Raw HID 4 秒` 独占测量中短暂读取（会暂停 bridge 约 5 秒）。
- **本轮未重跑 Raw HID 测量**：用户正使用有线连接，exclusive 测量会暂停虚拟手柄数秒；采用上次 23:58 的持久结果并明确标“上次独占实测”。新增 XInput 探针是只读的，不影响当前连接。
- **0.4.1 UI 修正**：概览 `TELEMETRY RATE · MEAN` → `HUB XINPUT SAMPLE RATE · AVG`；chip `AVG · 设置 250 Hz · 上限 250`；新增 `硬件 Raw HID 回报率（USB 有线）` 行（读 `/api/rawhid/latest`，显示上次实测 Hz/中位/P95/时间，按钮跳到输入实验室）与“不是硬件回报率”的可见口径；Input Lab 改称 `XINPUT SAMPLE RATE · HUB` 并指向 Raw HID 面板。
- **未提高采样上限**：XInput 层 1kHz 轮询只得到约 535 个新包/s，把 Hub 目标调到 1000 只会增加 SSE/UI 负载，不能恢复 1000Hz 硬件报告；连续 1000Hz Raw 遥测需要改造 bridge/采集链路（未做，列入边界）。
- 测试：`link_ui_tests.py` 56 项、`TelemetryMetricTests` 13 项、`DnsLogCountTests` 16 项保持通过；新增 `overview_rate_tests.py` **7 项 PASS**（隔离静态页 + mock API/SSE）：标题为 `HUB XINPUT SAMPLE RATE`、chip 有“上限 250”、可见口径含“不是手柄硬件回报率”、Raw HID 行显示上次 979.5Hz/0.998ms/时间、实时采样值非 `—`、可跳转输入实验室、0 console error；`XInputRateProbe` 只读实测；JS 语法检查通过。截图 `docs/screenshots/overview-rate-clarity-v041.png`。

### 1.30 概览主速率改为 wired_bridge 实测 Raw HID（0.5.0，03:05–03:25）

- **用户要求**：“这个地方就应该按实际的来，是多少就是多少”——不接受把 250Hz Hub XInput 采样率当主数字。
- **实现**：给运行期 `wired_bridge.py` 增加只读滚动统计（最近 600 个合法 HID 报告间隔，每 0.5s 原子写入 `%LOCALAPPDATA%\StadiaHub\logs\wired-hid-rate.json`；不改恢复/热键/ViGEm 路径；备份 `.bak-pre-hidstats-20261218`，补丁 `tools/runtime-patches/wired_bridge_hid_stats.patch`）；`WiredBridgeController` 启动时传 `STADIAHUB_WIRED_HID_STATS`，在 `/api/status.link.wiredBridge.hidRate` 输出（当前 PID + state=reading + ≤3s 才 live）；`WiredHidRateStatus` 模型。
- **概览行为**：有线且 live → 主标题 `RAW HID · REPORT RATE`，主数字=wired_bridge 当前实收的 Raw HID 窗口均值，chip `LIVE`，副标题=窗口份数/时长，下方=中位/P95，sparkline=最近 live 序列；口径明确“这是 bridge 实收的 Raw HID 回报率（会随循环/负载变化），不是 XInput 采样率；控制器原始独占直读约 979.5Hz；Hub XInput 采样率 X Hz（上限 250）仅用于画面/3D”。无 live（无线/未插 USB/桥接未运行）→ 回退 `HUB XINPUT SAMPLE RATE · AVG` 并标 `AVG · 上限 250 Hz` + “当前无实时 Raw HID 统计 / 不是硬件回报率”；硬件行显示“上次独占实测 979.5Hz”并标非实时。USB 插入后自动切换。
- **验证**：
  - bridge 统计写入器离线合成 1.02ms 间隔：state=reading、observedHz=980.4、windowReports=600、median=1.02、totalReports=1600（`HID STATS LOGIC OK`）。
  - `overview_rate_tests.py` **10 项 PASS**：live 主数字 979.8Hz / `LIVE` / 窗口 600 份 / 明示非 XInput；fallback 主数字为 Hub XInput 采样率并标上限 250 / 无 live 提示 / 硬件行显示“上次独占实测”；链接跳输入实验室；0 console error。0.5.0 的 mock 截图 `overview-actual-rawhid-v050.png`；真机 live 截图 `overview-actual-rawhid-v050-live.png`（857.1Hz bridge 实收 / 独占直读 979.5Hz）。
  - `link_ui_tests.py` 56 项、`TelemetryMetricTests` 13 项、`DnsLogCountTests` 16 项通过；build 0 warning/error；JS syntax 通过。
- **真机插线验证（03:15–03:19）与两处修正**：
  - 首次 live 失败：venv `pythonw.exe` 启动器 PID（39532 等）与真正写 stats 的子解释器 PID（68092 等）不同；Hub 只认 `pid==bridge`。bridge stats 增加 `parentPid=os.getppid()`，后端接受 `pid==bridge || parentPid==bridge` 后 03:15:43 live=True、903.6Hz。
  - 同步写文件导致卡顿：初版在 HID 读循环里每 0.5s 同步写 JSON；真机观测到 `maxMs=431ms`、窗口均值 546–700Hz、文件 age 3.5s 使 live 反复 false。改为 daemon writer 线程（0.5s 异步快照写文件；HID 循环只 deque.append）后，`max` gap 降至 4–8ms，live 稳定。03:17:38–44：live=True、817.5/829.8/824.2/862.0/843.9/841.6/868.3/836.9Hz；03:18:54–56 真实 UI：`RAW HID · REPORT RATE` 863.3→857.1Hz，窗口 600 份/0.70s，中位 1.002ms，P95 2.036ms；硬件行 `实时 857.1 Hz（bridge 实收）… 独占直读 979.5Hz`；providence 同时列出 Hub XInput 采样 249.6Hz（上限 250）。截图 `overview-actual-rawhid-v050-live.png`。
  - **口径边界**：bridge 实收（当前 820–900Hz）低于独占直读 979.5Hz，差异来自 Python bridge 循环/系统调度丢报；主数字是“bridge 实际收到多少就是多少”，不再显示采样上限或目标值。独占直读作为硬件参考并列显示；若要让实时也接近 980Hz 需优化 bridge 循环（未做）。无线模式无 Raw HID 统计，回退值有明确标注。bridge 补丁仅本机运行期目录，安装包未内置/自动应用。

### 1.31 另一台电脑“缺少驱动环境 / 补齐失败”的根因与修复（0.5.1，12:45–13:10）

- **用户报告**：从 GitHub 最新版在另一台电脑上运行 → 驱动环境缺失；点「检查并补齐驱动」并请求管理员权限后“没能正常下载”。
- **核对结果**：这不是网络问题，是发行包缺件 + 根本没有下载器。
  - GitHub v0.5.0 asset `StadiaHub-v0.5.0-win-x64.zip` = **1,918,573 字节**；`tools\drivers\` 下只有 `install-drivers.ps1`（8.5KB），**没有** ViGEmBus/HidHide/VB-CABLE 安装器；也没有 `D:\google stadia` 运行时。
  - `DriverController.InstallerPaths()` 只查 `RuntimeRoot\drivers\...`（本机 = `D:\google stadia\drivers`）；`StartInstallAsync` 在启动 PowerShell/UAC **之前**就检查安装器存在，缺失时返回 500 “缺少驱动安装器：…”（不会弹 UAC）。
  - `install-drivers.ps1` 没有 `Invoke-WebRequest/下载` 逻辑，只对三个本地 `.exe` 执行 `Start-Process`。所以“管理员权限后下载失败”实质是：包里没有安装器，也没有任何下载实现；弹窗按钮文案“确认并请求管理员权限”进一步误导。
  - 独立缺口：运行时目录 703.8MB（日志 411.9MB；有效约 292MB：stadiacast 52.5MB、tools 165.2MB 其中 ffmpeg 165.2MB、.venv 32.5MB、drivers 17MB、firmware_lab 24.3MB）；`.venv\pyvenv.cfg` 的 home 指向 `C:\software\miniconda3`，不能直接搬到另一台机器。没有该目录时驱动安装成功也无法启动接收端/有线桥接。
- **0.5.1 修复**：
  - 官方安装器原样入包：`tools\drivers\installers\{ViGEmBus,VBCABLE,HidHide}`（33 文件 / 17.0MB；VBCABLE 31 文件整套），csproj `Content Include="..\..\tools\drivers\installers\**\*"` 复制到 `tools\drivers\installers\`；dist 从 6.5MB 增至 **21.7MB**，zip 从 1.9MB 增至 **13.1MB**。
  - `DriverController`：`ResolveInstallers()` 依次检查 `RuntimeRoot\drivers`、`AppContext.BaseDirectory\tools\drivers\installers`、`RepoRoot\tools\drivers\installers`，选第一个三项齐全的目录；`HelperPath` 优先 RepoRoot、回退 BaseDirectory；UAC 调用增加 `-InstallersRoot \"...\"`；DTO 增加 `runtimeAvailable/installersRoot`。`install-drivers.ps1` 增加 `-InstallersRoot`（默认 RuntimeRoot\drivers）并用它定位三个安装器。
  - 设置页：/api/drivers/status 显示“安装器已随包提供，无需联网下载”或明确列出 missingInstallers；runtime 缺失时警告“驱动可装，但无线/有线仍需运行期目录”；安装器缺失时不再进入 UAC，改为说明原因。
- **干净路径模拟**（dist 解压到 `%TEMP%\StadiaHub-clean-test\StadiaHub-v0.5.1`，alt server `--port 5196 --runtime-dir <不存在目录> --data-dir <temp>`）：
  - `/api/drivers/status`：`installersAvailable=true`、`helperAvailable=true`、`missingInstallers=[]`、`installersRoot=<temp>\StadiaHub-v0.5.1\tools\drivers\installers`、`runtimeAvailable=false`、`runtimeRoot=<temp>\no-such-runtime`。
  - 因本机三项驱动其实已安装，`missing=[]`；在真正缺驱动的机器上 `missing` 会是三项，而安装器仍由随包目录提供。`install-drivers.ps1` AST parse 0 错误；JS syntax、build 0 warning/0 error。
- **仍未验证**：在真正缺驱动的电脑上完整走 `UAC → 3 个静默安装 → HidHide 白名单 → 可能需要重启`；需要用户在另一台电脑实测，若失败请回传 `%LOCALAPPDATA%\StadiaHub\logs\drivers-install-result.json` 和 `.json.log`（会写第一步/退出码）。运行时打包（去 `D:\google stadia` 依赖）仍未做，0.5.1 仅在 UI/文档明确提示。

### 1.32 0.5.1 仍装不上驱动：PowerShell 5.1 BOM 丢失 + 相对路径审计（0.5.2，13:08–13:35）

- **用户反馈**：0.5.1 仍然“驱动安装不上”，并要求检查整个软件是否仍用绝对路径。
- **实际根因（已在本机精确复现）**：0.5.1 修改 `install-drivers.ps1` 后 **UTF-8 BOM 丢失**；Hub 以 Windows PowerShell 5.1 运行该脚本，5.1 对无 BOM 的 .ps1 按 ANSI/GBK 解码，中文提示字符串变成乱码 token → 解析失败（`Unexpected token '闇€瑕佺鐞嗗憳鏉冮檺...'`、`Try statement is missing Catch`），脚本一行未执行；不产生 `drivers-install-result.json`，UI 一直等待/超时，用户只看到 UAC 一闪。0.3.1–0.5.0 原脚本有 BOM，0.5.1 编辑时丢失（回归）。另有 `reset-hotspot-ics.ps1` 等同样无 BOM，一并加回；`install-drivers.ps1` 还加 `Unblock-File`、安装器 `WorkingDirectory`、HidHideCLI 用环境变量 ProgramFiles 查找。
- **BOM 修复验证**：Windows PowerShell 5.1 直接执行 `install-drivers.ps1 -RuntimeRoot 'D:\google stadia' -ResultPath <temp> -InstallersRoot tools\drivers\installers` → exit 0，结果 JSON `ok=true, alreadyInstalled=true`，日志正常；5 个 tools `.ps1` 在 5.1 AST parse 全 0 错误。
- **相对路径审计与修复**：
  - `RuntimePaths` 删除 `DefaultRuntimeDir=D:\google stadia` 首选，改为 显式 → `STADIAHUB_RUNTIME_DIR` → `<app>\runtime` → `<app>\..\runtime` → `<app>\..\..\runtime` → `<repo>\runtime` → `<repo>\..\runtime` → 旧 `D:\google stadia`（仅最后兼容）→ 旧归档。新增 `ResolveAssetPath/AssetPath`（程序目录优先）用于 hotspot/ICS/驱动/BLE/Raw HID/battery 助手。
  - `wired_bridge.py` 的 MODE_FILE/LOG_FILE/server_log 改 `STADIAHUB_RUNTIME_DIR` 或脚本相对 `../../`；Hub 启动时传该 env（`WiredBridgeController`、`ProvisionController`）；`wifi_provision_bridge.py` stadiacast 路径用 env/相对 glob（去 D: 写死）；`settings.js` runtime 提示改为程序目录/同级 `runtime`。详见 `docs/PORTABILITY.md`。
  - **便携布局验证**：dist v0.5.2 解压到 `%TEMP%\StadiaHub-portable-test\StadiaHub-v0.5.2`，旁建 `runtime` junction → alt server（不传 --runtime-dir）`/api/drivers/status`：`runtimeRoot=<app>\runtime`、`runtimeAvailable=true`、`installersAvailable=true`、`helperAvailable=true`、`installersRoot=<app>\runtime\drivers`。删除 junction 后 `D:\google stadia\stadiacast` 完好。
  - 源码/运行期脚本剩余 D: 检索：`RuntimePaths` 仅保留最后兼容项；`install-drivers.ps1` 无 C:\ 写死；旧运行期 `launcher_125hz.py`/`status_helper.py`（Hub 不调用）与开发测试脚本仍有示例路径，记录在 PORTABILITY §4。
- **仍未解决**：运行时本体未随包（292MB 有效；.venv 的 `home=C:\software\miniconda3`，缺 base Python 的机器上 Python 相关功能仍不可用）；真实干净电脑上的完整 UAC 安装仍需用户复测（0.5.2 修掉了脚本不执行的编码根因，请回传 `drivers-install-result.json(.log)`）。

### 1.33 0.5.3：驱动 UI 刷新/提示排版、固件页缺失根因、便携 Python 运行时包（13:30–14:10）

- **驱动 UI 反馈**（用户截图）：装完驱动仍 MISSING，重启才变；黄色运行期提示竖排成单字列。
  - 根因：`renderDrivers` 的卡片读全局 `getState().status.drivers`（旧缓存），而驱动轮询拿到的是 `/api/drivers/status` 新值；警告文本直接放在 flex 容器里（文本节点 + `<b>` 各自成 flex item）→ 窄列。
  - 修复：`driverSetup` 存在时卡片布尔值直接用它；note 文本包 `<span>` + `overflow-wrap:anywhere`。Playwright mock（全局 status drivers=false 而 drivers/status 三项 true）→ 卡片 READY；警告块 845×75px 正常横排。截图 `settings-driver-warning-v053.png`。黄色是 runtime 缺失，不是驱动未装；运行时到位后自动消失。
- **固件页截图**：
  - 3 卡片 0 B / `需核验` / “固件库已刷新：3 个镜像” 是 **3 个定义、0 个文件**；根因是那台电脑没有 runtime（firmware_lab + 工具 + Python）。UI 改为显示 `可用/总数`、缺失卡片标 `镜像文件缺失`、校验不再误报“哈希不匹配”；有文件时自动 `校验通过`。
  - 设备在 SDP 模式 → 读不到序列号 → 必须先在普通 USB 模式预检记录 99 前缀序列号再进入 SDP；UI 补下一步提示、SDP 按键顺序与退出方法（拔线正常重插）。`LastNormalSerial` 仅进程内存；不要中途重启。
  - 备份/eFuse 两项是保留的安全门禁（需要显式勾选），不是故障。
- **便携 Python + 运行时包**：
  - 从 `C:\software\miniconda3` 复制 CPython 3.13.13 运行文件/标准库 + 把 `.venv\Lib\site-packages` 合并进 `runtime\python\Lib\site-packages`，DLL 依赖放 python 根目录；`RuntimePaths.PythonExe/PythonwExe` 优先 `runtime\python`，回退 `.venv\Scripts`；更新 WiredBridge/Provision/RawHid/WiredBattery/FirmwareWrite/GetTools，驱动 HidHide 白名单加入便携 Python；补 `stadia_battery.py` 进 csproj。
  - 运行时包：`StadiaHub-runtime-v0.5.3-win-x64.zip` = **101,645,448 字节（96.9MB）**，顶层 `runtime/`：python 82.9MB、firmware_lab 24.2MB、stadiacast 52.5MB、tools/stadiacast-125hz 0.2MB（未压缩 159.8MB）。不含 ffmpeg/logs/drivers/.venv。
  - 验证：真实 `Expand-Archive` 到临时 app（非 junction）→ 无 `--runtime-dir` 启动：`runtimeRoot=<app>\runtime`；`/api/firmware/status` = 3/3、tools 全 true（stadiatool/sdp/zadig/python）；`/api/firmware/preflight(dual)`：`trustedHash=true`、镜像 pass、工具链 pass、驱动 pass，无设备 → `writeEligible=false`；三镜像 SHA 与白名单一致；便携 Python import ssl/ctypes/cryptography/hid/usb/bleak/libusb_package 成功；`win_sdp_overrun.py --help`、`raw_hid_probe.py --help` OK；`wired_bridge.py` py_compile 并通过 runtime\python\pythonw 实际启动（测试后清理孤儿进程）。
  - 固件页 UI（runtime 就位、无设备）：三卡 3.97MB + SHA 匹配归档、`校验通过`，预检镜像/工具链 pass、设备 warn、备份 block、writeEligible=false、0 console error；截图 `firmware-v053-runtime-check.png`。
- **未验证**：真机 SDP→Flashloader→写入→重启全流程、eFuse、回滚；干净电脑 UAC 驱动安装；运行时包下的无线/BLE/有线实际启动。均如实写入发布说明。

### 1.34 0.5.4：接收端 code 2 故障注入、诊断透传、单包交付（14:12–14:40）

- 用户 0.5.3 报 `启动无线链路失败 · Stadiacast 接收端启动后退出（code 2）`。0.5.3 `api.js` 丢弃服务端 `detail`，toast 只剩 code。
- 故障注入（runtime pack 的 stadiacast，无 ffmpeg，真实启动）：
  - baseline → ready，监听 443/80/8008，UDP 40000/40001；说明无 ffmpeg 不影响接收端。
  - 独占 TCP 443 → exit 2 `TCP port 443 is taken by another program`；独占 UDP 40000 → exit 2；`--mic-device` 为不存在设备 → exit 2 `no playback device matches 'CABLE In 16ch ...'`（对应刚装 VB-CABLE 未重启）；占用 8008 → 不退出但无控制端口（Hub 15s 超时）。
  - 不带 `--mic-device`（`--mic off`）→ ready、`mic_device=None`，可正常启动。
- 修复（ReceiverController）：非健康状态也先 StopCore 清理所有 stadiacast 进程树；端口预检 TCP 443/80/8008 + UDP 40000/40001（UDP 53/123 易与 Windows 共享绑定误报，移出硬预检）；冲突时 409 + best-effort 占用者（Get-NetTCPConnection/Get-NetUDPEndpoint → PID → 进程名）；`--mic-device` 仅在注册表 MMDevices\Audio\Render 有 DeviceState=1 且友好名含 `CABLE In 16ch` 时传入；失败标题翻译 + detail 原始输出。
- `api.js` `ApiError.detail` 透传 `payload.detail`；`link.js` 启动失败 toast/操作日志展示 detail 摘要（≤600 字符）。
- 验证：`/api/receiver/start` → ok=true, running=true, healthy=true（PID 67972）；`/api/receiver/stop` → 1 进程已停止；独占 443 → 409 `启动端口被占用：HTTPS（TCP 443） — PID 56416 · python`（不再启动 stadiacast）。Build 0 warning/0 error；overview 10 / link 56 / telemetry 13 / DNS 16 PASS。
- 单包交付：`StadiaHub-v0.5.4-win-x64.zip` = 108.0MB（解压 181.5MB）= 应用 dist + `runtime/`（python 82.9MB + firmware_lab 24.2MB + stadiacast 52.5MB + tools 0.2MB + 应用/驱动器）；真实解压到临时目录后启动 alt server 验证：`runtime=true`、`runtimeRoot=<app>\runtime`、`installersAvailable=true`、固件 3/3、tools=true、`version=0.5.4`；无需第二个 zip。
- 仍未验证：真实缺 VB-CABLE 端点的机器（省略参数启动路径已测）、真实干净电脑 UAC 驱动安装、真机固件写入/重启/回滚。

### 1.35 0.5.5：code 2 最终定位（ffmpeg 缺失）与单包补全（14:44–15:05）

- 用户 0.5.4 截图真实 detail：`stadiacast: --mic-device decodes the microphone with ffmpeg, and none was found on PATH`。
- 本机复现：PATH 仅 `C:\Windows\System32;C:\Windows` + 无 ffmpeg 时，runtime pack 的 stadiacast 带 `--mic-device` → exit 2、同样信息；不传 `--mic-device`（保持 `--mic off`）→ ready。带 `runtime\tools\ffmpeg\bin` 的 PATH（且 PATH 无其它 ffmpeg）→ 带 `--mic-device` ready、`mic_device=CABLE In 16ch...`。原因：0.5.4 只判断 VB-CABLE 端点，未判断 ffmpeg；单包漏 ffmpeg；本机 WinGet PATH 里的 ffmpeg 掩盖了问题。
- 修复：`--mic-device` 需同时满足 vbCableActive && ffmpegDir != null，否则省略并记录日志。**最终决定不把 165MB ffmpeg 放进单包**（单 zip 保持 108.0MB / 解压 181.5MB；下载更快）。麦克风/耳机音频是可选能力、Hub 目前不使用；需要时自行放 `ffmpeg.exe` 到 `runtime\tools\ffmpeg\bin` 即自动启用。保留 0.5.4 清理/端口预检/错误透传。
- 验证：直接测试无 ffmpeg 时带 `--mic-device` → 复现 exit 2；不带 → ready；有 ffmpeg 时带 → ready（`mic_device=CABLE In 16ch...`）。**最终无 ffmpeg 的 0.5.5 单 zip 真实解压** → alt server：runtimeRoot=<app>\runtime、runtime=true、固件 3/3、tools=true；`/api/receiver/start` → `ok=true·running=true·healthy=true`（本机 VB-CABLE 端点存在、runtime 无 ffmpeg，自动省略 mic-device，正对应用户环境）；stop 成功；build 0/0；JS syntax OK。
- 未验证：真实干净电脑 UAC 驱动安装、真机固件写入/回滚、真实无 VB-CABLE 机器（省略分支已通过无 ffmpeg 直接启动验证）。

### 1.36 0.5.6：Win10 19045 热点脚本 AuthenticationKind 空引用修复（16:02–16:30）

- 用户另一台电脑诊断（`D:\Desktop\StadiaHub-无线链路-移动热点报错-诊断.md`）：Win10 22H2 19045 无 `TetheringAuthenticationKind` 投影，`$cfg.AuthenticationKind` 为 null；`hotspot.ps1` 结果组装时直接 `.ToString()` → `InvokeMethodOnNull`；`$ErrorActionPreference='Stop'` → 无 JSON、exit 1。于是 `start` 已把 5GHz 热点打开，但 Hub 报“开启移动热点失败”；`status` 同段代码失败 → UI 永远“热点已关”。诊断机实测热点 On/FiveGigahertz/192.168.137.1。与 0.5.5 ffmpeg 问题无关。
- 修复：`tools\experiments\hotspot.ps1` 对 `TetheringOperationalState` / `Band` / `AuthenticationKind` 做 null 安全；`authentication` Win10 允许 null（服务端不消费）。其余 WinRT 调用 Win10 正常，未改。
- 验证：WinPS 5.1 本机 `-Action status` exit 0、输出 JSON（state Off / band FiveGigahertz / auth Wpa2）；WinPS 5.1 模拟无 AuthenticationKind 的 PSCustomObject → `authentication:null`、无异常；真实解压 0.5.6 单包 → `/api/status` hotspot.state=Off（本机实际）、supported=true、固件 3/3、tools=true、receiver start→healthy、BLE 配网桥从 `stadiacast.exe` 提取 `stadiacast.ble_provisioner` 成功。
- 打包：移除 Hub 未使用的 `stadiacast-provision.exe`、`stadiacast.exe.orig`；完整单包 73.5MB（解压 146.6MB），update 包 12.5MB；build 0 warning/0 error。
- 未验证：本机为 Win11，未在 Win10 物理机上实际点 start；真实干净电脑 UAC 驱动安装、真机固件写入/回滚仍未实测。

### 1.37 0.5.7：随包卸载器 StadiaHubUninstall.exe + 彻底清理（17:00–17:40）

- 新增 `StadiaHubUninstall.exe`（164KB WinExe 启动器，runas 启动 `tools\uninstall\uninstall.ps1`，WinForms UI）。功能：正常关 Hub → 结束残留进程；关热点/重置 ICS；按 proxy-guard.json 恢复系统代理并 named-pipe 恢复 Clash TUN；HidHide cloak-off/unhide/unreg；按注册表卸载 HidHide/ViGEmBus（msiexec）与 VB-CABLE（-u -h）；Run/启动项/计划任务/快捷方式/防火墙规则；%LOCALAPPDATA%\StadiaHub 与 %TEMP%\stadiacast-*；安装目录（含 runtime/固件镜像/Python/工具/自身）；可选同目录旧版与 zip、可选 D:\google stadia；驱动卸载需重启时提示。
- 验证：WinPS 5.1 AST parse 0 错；`-DryRun`（dev dist）识别 installDir、data 388MB、3 驱动（VBCABLE/HidHide/ViGEmBus）、14 防火墙规则、6 HidHide 白名单、1 隐藏设备、11 sibling 目录 + 14 zip、legacy D:\google stadia；`-FilesOnlyTest` 在 %TEMP% 沙箱成功删除模拟安装目录与数据目录（exit 0）；`-TestUi` 表单冒烟 1500ms 退出 0；真实解压 v0.5.7 单包后 `-DryRun` 自动推导安装目录 146.8MB；/api/status version=0.5.7；receiver start→healthy→stop。
- 未验证（诚实）：**没有在开发机执行真实卸载**（会移除本机驱动/运行资产）；真实驱动静默卸载、HidHide 清理、防火墙/任务删除、代理/TUN 恢复与重启路径需用户机器实测；日志 `%TEMP%\StadiaHub-Uninstall.log`。控制器固件不会被卸载器恢复（需卸载前刷原厂）；Windows 热点 SSID/密码配置保留；Windows 日志/MUI/还原点不清理。

## 2. 仍未验证 / 未交付

> 核心“无线模式 + 代理同时可用”已在 §1.19（00:56:50–00:57:43）与 §1.23（01:14:08 起）两次真机通过，用户确认“现在又可以了”。下表只列仍未验收/未交付的边界，不否定已完成项。

| 项 | 状态 |
|---|---|
| 实体 Stadia 无线握手/输入 + 代理共存 | ✅ 两次真机通过：`mode=wireless`、`dtls-connected`、`display=input`、`game=game-started`、slot 0、电量 56%、输入帧 6499+；同时 Google 204 / 百度 200、TUN=false；用户确认。⏳ 重复性仍依赖完整断电重启（短按可能只触发 Clearcut 重试） |
| 实体 USB → XInput 实时输入 | ✅ 已接入：真实设备、slot 0、真实轴值、3D/遥测/有线桥接联动 |
| 实体全按键/扳机逐项 | 🟡 进行中：XInput 真机会话覆盖 14/17；扳机 255、摇杆范围已验；Raw 17 键补测已实现并离线验证映射/合并，真机按下 Guide/Capture/Assistant 的 raw 命中待操作验证 |
| raw HID 回报率 | ✅ 独占实测 ~976–981Hz，中位 ~0.999ms，P95 ~1.14ms，0 次 >5ms；⏳ 连续统计、无线链路与按键→像素端到端延迟未测 |
| BLE 配网成功路径（找到橙灯手柄并写入） | ✅ 真机多次成功（00:42/00:48 等；配网后控制器加入 CCDYX，`clientCount=1`）；密码不落盘 |
| 固件实际写入/永久解锁/恢复原厂 | 🟡 实验性引擎 + 多确认 + 阶段/序列号/哈希门禁已编码并测过拒绝路径；**真机 SDP 写入/解锁/回滚完全未验证**；无完整 Flash 备份 |
| 新机开箱全程一键 | ⏳ 目前是只读预检 + 安全提示 + 真实镜像校验；写入与 Zadig/UAC 步骤下一阶段 |
| PS4 模式 / 音频 / 麦克风 / 震动 / Capture/Assistant/Fn | ⏳ 未做回归；仍按归档的未验证项记录 |
| 多手柄 / 长时间 / 睡眠唤醒 | ⏳ 未测 |
| wired_bridge 自动恢复 | ✅ 首次外部 kill 后 1.4s 恢复已实测；01:14 的“消失”经核对是用户点了「停止 USB 有线桥接」（预期抑制），随后手动 Start 恢复 PID 58024 |
| TUN 全流量共存 | ⏳ 当前稳定方案是 TUN 隔离 + 系统代理；研究候选见报告 |
| 独立安装包（含运行时/驱动/签名） | ⏳ 当前 `dist` 依赖本机 .NET 7 / WebView2 与本机 `D:\google stadia` 资产 |

## 3. 复验命令

```powershell
# 1) 启动真实后端（不 demo）
.\src\StadiaHub.Server\bin\Release\net7.0\StadiaHub.Server.exe --port 5189 --data-dir .\.devdata\verify
# 2) 检查只读状态
Invoke-RestMethod http://127.0.0.1:5189/api/status -NoProxy | ConvertTo-Json -Depth 5
# 3) 如需手动验证 guard（请先关闭热点/接收端）：
Invoke-RestMethod http://127.0.0.1:5189/api/proxy/guard/enable -Method Post -NoProxy
Invoke-RestMethod http://127.0.0.1:5189/api/proxy/guard/disable -Method Post -NoProxy
# 4) 关闭并收束：
Invoke-RestMethod http://127.0.0.1:5189/api/app/shutdown -Method Post -NoProxy
```

> 在无线会话中不要手动切 TUN；不要在热点 On 时尝试 `guard/disable`（设计上会拒绝）。
