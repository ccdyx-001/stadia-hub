# Stadia Hub — 架构与模块边界

## 1. 设计目标

1. **单应用拥有控制面**：用户只启动 `StadiaHub.exe`；驱动、接收端、热点、配网、代理保护、遥测、3D、测试都在其内编排。旧 VBS/PS1 只作为归档审计资料，不参与运行，更不注册自启动。
2. **功能可独立演进**：每个功能是一个有明确输入/输出的模块；不共享可变全局状态；一处失败不拖垮其他功能。
3. **高风险动作可回退**：任何网络/固件状态变化前先记录原状态；任何不可逆动作单独确认。
4. **真实读数**：界面绝不把模拟值伪装成硬件读数；DEMO 信号全程带“演示信号”标记，测量口径写清楚。

## 2. 运行形态

```text
StadiaHub.exe (WPF, 单实例 Mutex)
 ├─ WebView2 无边框窗口 ──► http://127.0.0.1:<随机空闲端口>/#/overview
 ├─ 同进程 ASP.NET Core 7 (Kestrel, loopback only) ──► 静态 Web + REST + SSE
 │    ├─ TelemetryService       250Hz 采样线程 / XInput / Demo
 │    ├─ DetectionService       5s 缓存探测 / 按需刷新
 │    ├─ SseHub + Broadcaster   hello/telemetry/status/ping
 │    ├─ ProxyGuardService      TUN 隔离 & 系统代理保护
 │    ├─ HotspotController      WinRT 热点助手（内部）
 │    ├─ ReceiverController     管理 stadiacast 进程
 │    ├─ ProvisionController    BLE 配网（stdin 凭据）
 │    ├─ SettingsService        原子持久化、校验、开机启动入口
 │    ├─ FirmwareService        只读镜像库 + SHA-256
 │    └─ DiagnosticsService     本地诊断快照
 └─ OnClosing ──► POST /api/app/shutdown ──► receiver → hotspot → guard 收束
```

- **端口与暴露面**：Kestrel 只绑 `127.0.0.1`，启动时向 OS 申请随机空闲端口；无 CORS、无 LAN 监听。
- **进程**：默认只有一个 StadiaHub 进程（加 WebView2 子进程，这是浏览器引擎自身）。不启动外部控制脚本；仅 stadiacast（必要时）由 `ReceiverController` 作为子进程启动。
- **退出**：`MainWindow.OnClosing` 取消首次关闭 → 调 `/api/app/shutdown` → 引擎按安全顺序收束 → 再关闭窗口。

## 3. 后端模块

| 模块 | 路径 | 职责 | 依赖方向 |
|---|---|---|---|
| Telemetry | `Features/Telemetry` | 250Hz 固定节拍采样（高分辨率定时）、XInput 映射、Demo 信号、最新帧 | 只依赖 XInputProbe / DemoState / Settings |
| Streaming | `Features/Streaming` | 有界 SSE 扇出，慢客户端丢旧帧，不阻塞采样线程；状态 2s 广播 | 只依赖各 feature 的事件，不反向调用 |
| System | `Features/System` | `DetectionService` 缓存探测 + `StatusService` 聚合公共状态 | 读取各 Probe & Guard，不写系统 |
| Proxy Guard | `Features/Network/ProxyGuardService` | 唯一网络状态协调器：暂停/恢复 TUN，记录/启用/还原系统代理，持久化 journal | 依赖 ClashPipeApi、SystemProxyController、Probes |
| Hotspot | `Features/Network/HotspotController` | 参数校验；通过内部 PS5.1 WinRT helper 执行状态/配置/启停；密码走环境变量 | 依赖 PowerShell/WinRT helper、Detection |
| Receiver | `Features/Network/ReceiverController` | 用已验证参数启动 stadiacast；等待 `/_status`；结束进程树；错误尾部回显 | 依赖 RuntimePaths、ReceiverProbe、Detection |
| Wired Bridge | `Features/Network/WiredBridgeController` | Hub 启动时自动启动 USB HID → ViGEm 桥；停止时只清理由 Hub 拥有/接管的进程；PID+启动时间快照用于崩溃后接管遗留桥接 | 依赖 RuntimePaths、SettingsService |
| Provision | `Features/Network/ProvisionController` | 读当前热点凭据（内存）→ stdin→ Python/bleak 桥；密码脱敏 | 依赖 PowerShellProbe、RuntimePaths |
| Firmware | `Features/Firmware` | 只读列出镜像、哈希、可用性、工具状态；禁止写入 | 只读文件系统 |
| Firmware Preflight | `Features/Firmware/FirmwarePreflightService` | 结合镜像白名单、PnP 阶段、序列号、驱动、工具链输出只读预检；`canWrite=false` 是硬编码安全决策 | 依赖 FirmwareService、DeviceProbe、DetectionService |
| Firmware Write | `Features/Firmware/FirmwareWriteService` | **实验性**写入编排：SDP/Flashloader 阶段门禁、白名单、零售序列号复述、无备份/eFuse 显式确认；后台执行 SDP overrun → flashloader → flash_firmware → 等待重启，轮询日志/步骤 | 依赖 FirmwareService、DeviceProbe、RuntimePaths、venv Python 与归档工具链；真机端到端写入未验证 |
| Device Probe | `Platform/Windows/DeviceProbe` | 原生 SetupAPI 枚举 18D1:9400 / 1FC9:0135 / 15A2:0073；解析阶段、序列号、友好名；2.5s 缓存 | 只读 setupapi.dll；不依赖 PowerShell/WMI（本机 Get-PnpDevice/CIM 均 30s+） |
| Settings | `Features/Settings` | 严格校验 + 合并 + 原子写；demoMode 同步；launchAtLogin 写单应用 HKCU Run | 依赖 StartupRegistrationService |
| Diagnostics | `Features/Diagnostics` | 只读路径/工具/权限/运行时快照 | 无写操作 |
| Drivers | `Features/Drivers/DriverController` | 读取驱动就绪状态；仅当缺失时经 UAC 启动 `tools/drivers/install-drivers.ps1`，返回异步结果 JSON；不写自启动/快捷方式 | 依赖 DetectionService、RuntimePaths、Windows PowerShell |
| Raw HID Measure | `Features/Telemetry/RawHidMeasureService` | 独占读取 USB 原始 HID 报告；`mode=rate` 测真实回报率/间隔，`mode=buttons` 解码全部 17 个 raw 通道（含 XInput 不可见的 Guide/Capture/Assistant）；暂停 wired bridge → `tools/probe/raw_hid_probe.py` → 重试流停滞样本 → 始终恢复 bridge；rate 结果缓存 `logs/raw-hid-latest.json` | 依赖 WiredBridgeController、RuntimePaths、venv Python/hidapi；仅允许有线桥运行中 |
| Handshake Diagnostics | `Features/Network/HandshakeDiagnosticsService` | 只读分层诊断：接收端 healthy/通告 IP、热点客户端数、DNS/TCP 监听、合成 DNS 重定向探针、`from_controller` 查询数、controller/gamepad 计数；给出 waiting-client / waiting-dns / waiting-dtls / ok 结论与建议 | 依赖 DetectionService、ReceiverProbe、RuntimePaths；不修改网络 |

### 3.1 解耦规则

- Controller 只依赖接口/窄服务，不直接解析 HTTP；端点只做输入解析 + 调一个 Controller + 返回统一响应。
- 可写操作集中在新文件 `Features/Network/*` 与 `Endpoints/NetworkEndpoints.cs`；只读探测不包含写逻辑。
- 跨功能通知走事件（`DemoState.Changed`）和 SSE；没有互相持有 UI 状态。
- 演示源（`DemoState`）独立于 XInput/真实硬件；关闭即刻回到真实源。
- 设备身份与输入解耦：XInput 只反映游戏输入；固件页的 PnP 阶段/序列号/模式由独立 `DeviceProbe` 提供，SDP 模式下手柄没有 XInput 也能显示设备。
- 有线桥接自启动是 App 壳的责任：`MainWindow` 在本地引擎就绪后调用 `/api/wired/start`；模拟/独立 Server 不会隐式启动它，方便测试。
- 崩溃恢复：`wired-bridge.pid` 记录 PID 与进程启动时间；新会话在验证两者匹配后才接管遗留 pythonw，避免 PID 复用误杀。停止/关闭 Hub 会清理该文件。
- 驱动安装是显式 opt-in：已就绪返回纯 no-op（不弹 UAC）；缺失才以 `Verb=runas` 启动提权脚本，结果写入数据目录 logs 后由状态轮询吸收；脚本自身也拒绝在非管理员下安装。
- Raw HID 测量必须独占设备：与 wired bridge 共读同一 HID 句柄会竞争丢包（实测 482–696Hz、2s 空档）。`RawHidMeasureService` 因此短暂停止 Hub 自有 bridge，运行探针时用 `idleTailMs` 检测“前 0.7s 有报告、后半段停滞”的假低速率样本并自动重试一次，最后无论成功失败都重启 bridge；其他已存在的 bridge（非 Hub 所有）不会被误停。
- Raw 17 键补测复用同一独占通道；前端在 Raw 窗口倒计时内让用户按下 Guide / Capture / Assistant，结果经 `recordRawButtonObservations` 只填补当前计数为 0 的通道（不覆盖 XInput 的实时计数与保持时间），从而把 raw-only 通道并入逐键验收和报告 `rawButtonObservations`。
- 固件写入永不从普通 USB 模式启动：后端在创建会话前强制 `stage ∈ {sdp, flashloader}`、可信 SHA、序列号与预检记录一致、`acknowledgeNoBackup`，永久解锁还要求 `acknowledgeIrreversible` 且必须从 SDP 开始。`win_sdp_overrun.py --permanent` 的 `REOPEN` 交互由服务显式喂入 stdin（UI 已做更强确认）。写入会话运行中，`/api/app/shutdown` 返回 409、WPF 拒绝关闭并弹窗提示，避免孤儿写入进程丢失日志。
- DNS 顺序恢复：归档实测发现“热点已 On 后才重启接收端”会让本机查询正常、客户端查询到不了新 DNS helper。`HotspotController.RebindAsync` 只切换热点（不调用会先停接收端的 `StopAsync`），保留 DNS helper 绑定；`/api/hotspot/rebind` 与“启动无线链路”自动重绑路径、连接中心按钮均调用它。
- 接收端生命周期串行化：`ReceiverController._lifecycleGate` 保护 `StartAsync/StopAsync`，并发启动只产生一套 stadiacast 进程树；前端各页面点击监听均在 `cleanup()` 中注销，避免重复挂载导致同一动作执行多次。
- ICS 客户端 DNS 修复：`HotspotController.ResetIcsAsync` 通过 UAC 运行随包脚本（`tools/network/reset-hotspot-ics.ps1`）；「启动无线链路」在接收端就绪后、热点启动前调用它，随后重新开启热点。前端 `resetIcsWithUac()` 统一处理 UAC 提示、取消回退与日志；热点面板「修复无线 DNS（UAC）」用于连接中救火（接收端 PID 保持不变）。
- 每个模块失败时返回统一 `NetworkOperationResult` / 安全默认状态，不抛出未处理异常给 UI。

### 3.2 代理共存状态机

```
STANDBY ──enable()──► ACTIVE (pausedTun=false, 仅记录并确保系统代理)
                         │
                         ├─ TUN on, API ok ─► PATCH tun=false ─► wait adapter gone
                         │                                └─ persist journal BEFORE change
                         └─ TUN on, API fail ─► 409 / 不改变网络

ACTIVE ──disable()──► 检查热点/接收端仍开启? ──yes──► 409（不恢复 TUN）
                         │ no
                         ├─ pausedTun? ─► PATCH tun=true ─► wait adapter up ─► fail 保留记录
                         ├─ changedSystemProxy? ─► 恢复原 ProxyEnable/Server/Override + WinINET refresh
                         └─ delete journal ─► STANDBY
```

`proxy-guard.json` 在任何网络变更前落盘；崩溃留下的安全状态为 TUN off + 系统代理 on。

### 3.3 无线链路顺序

依据归档中已实测的 DNS 绑定顺序：

1. `guard/enable`（先消除 TUN/ICS 冲突）
2. `receiver/start`（DNS helper 先行绑定）
3. `hotspot/start`（ICS 绑定到既有 helper；若热点已开而接收端未就绪，先关热点再重建）
4. 配网 / 唤醒（物理操作由用户执行）

`HotspotController.StopAsync` 会先停接收端；`shutdown` 再依次执行 receiver → hotspot → guard。

## 4. 前端模块

`src/StadiaHub.Web/public/` 为零构建原生 ES Modules（无 npm 安装/打包步骤）：

```
public/
 ├─ index.html               import map + CSS
 ├─ src/core/
 │   ├─ api.js               REST/SSE 传输层，统一错误
 │   ├─ model.js             数据规范化、默认值、按钮 ID
 │   ├─ store.js             低频 UI 状态（status/toasts/route/settings）
 │   ├─ telemetry.js         高频输入总线（250Hz）与 Lab 统计/报告
 │   ├─ router.js             hash 路由 + 导航表
 │   ├─ icons.js             SVG 图标系统
 │   └─ utils.js
 ├─ src/components/
 │   ├─ three-stage.js       Three.js + GLB 场景；GLB 失败自动退化为程序化模型
 │   └─ charts.js            无依赖 SVG 图表
 ├─ src/features/
 │   ├─ overview.js          主控台（3D 实时联动）
 │   ├─ link.js              连接中心（保护/热点/接收端/配网）
 │   ├─ lab.js               输入实验室（4 个独立面板）
 │   ├─ firmware.js          固件工坊
 │   └─ settings.js          设置/诊断
 └─ vendor/three/           Three.js r180（本地固定副本）
```

### 4.1 高频与低频隔离

- `store.js` 只存低频状态；250Hz 遥测不会触发整个壳重渲染。
- `telemetry.js` 是独立输入总线：3D 舞台、HUD、Lab 各自订阅，单个监听器抛错被捕获，不影响采样/其他面板。
- 路由切换时每页 `cleanup()` 释放订阅、3D 资源、ResizeObserver。
- 每页独立模板和事件委托；没有跨页可变全局对象（调试面 `StadiaHubDebug` 只读）。

### 4.2 3D 舞台

- Sculta 生成的 GLB 节点按契约命名（`Btn_A`、`Stick_L`、`Trigger_R` …）；每个控件被包在独立 pivot 中。
- 按键：缩放 + 向画面深度按压 + 独立材质发光；不改变共享材质。
- 摇杆：以底座 pivot 绕世界 X/Y 旋转；扳机：以铰链 pivot 绕 X 旋转（负值为扣下）。
- 渲染失败/模型缺失时退回程序化模型并在控制台告警；页面仍可操作。
- 渲染使用透明度、RoomEnvironment 反射、自发光强调；无需后处理链。

## 5. 安全与隐私

- Wi‑Fi 密码：由 WinRT 读取后只进入后端内存/环境/stdin；不写入设置文件、日志、API 响应；BLE 输出二次脱敏。
- 前端不显示已保存的密码；“留空保持当前密码”。
- 诊断快照只含路径、工具存在性、权限和版本；不含代理节点/订阅/密码。
- 升级/关机/异常崩溃：保护记录与 journal 可追踪；不要在 Hub 无线会话中手动改 TUN。
- 管理员权限：当前 App `asInvoker`；驱动/刷机类动作将来只在明确 UAC 下进行；0.3.1 本身不安装驱动、不写固件。

## 6. 扩展新功能的方式

1. 在 `Features/<Name>/` 新增独立 service/controller（构造注入，不访问 UI）。
2. 在 `Endpoints/` 新增端点映射；返回统一结构。
3. 需要系统动作时，先在 `Platform/Windows/` 增加窄适配器（带安全回滚/超时）。
4. 需要 UI 时在 `src/features/<name>.js` 新建页面并挂到 `router.js`；只通过 `api.js` 与核心状态交互。
5. 加测试/验收证据到 `docs/VERIFICATION.md`；不要在 `App` 或 `three-stage.js` 里加业务分支。
