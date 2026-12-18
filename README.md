# Stadia Hub

**把 Google Stadia Controller 的固件、热点、配网、输入验证与 3D 遥测，收束成一个精美、可靠、由你掌控的本地桌面应用。**

> 版本：`0.5.7` · Windows 11 x64 · 本地优先 / 无云端账号
>
> 当前里程碑：**代理共存 + 无线真机连通（DTLS/输入/虚拟手柄，代理保持在线）+ USB 有线桥接 + 实时 3D 主控台 + 原生输入实验室 + 固件工坊（只读预检 + 受控实验性写入）+ 驱动管理**已经落地；实体 Stadia 的 USB 与无线通道均已在本机进入 3D/遥测（无线证据见 [验证记录 §1.19/§1.23/§1.25](docs/VERIFICATION.md) 与 [无线在线截图](docs/screenshots/wireless-connected-v030.png)）。**0.3.1 起「启动无线链路」自动执行一次 UAC ICS 重置，根治“重启链路后只剩 Wi-Fi 已关联”**（端到端已验收）；复盘见 [RETROSPECTIVE.md](docs/RETROSPECTIVE.md)。Guide/Capture/Assistant 真机 raw 命中、固件真机写入/回滚仍待专项验收。

> **0.3.1 实时性修复**：状态/遥测/界面全部经过 `ControllerLiveness` 与新鲜度门控；关闭热点后不再显示“无线在线/旧电量/旧事件”，断开时事件带清空并显示 NO SIGNAL。见 [验证记录 §1.26](docs/VERIFICATION.md)。

> **0.3.2 遥测口径纠正**：概览大数字改为实测**平均**采样率（间隔数 ÷ 时间跨度），不再用中位周期换算成 250.0Hz；`420` 标明是滚动窗口上限，另显示持续增长的会话帧数；延迟标注为“采样时间戳 → 本机界面（单向）”；新增可见「实测口径」。见 [验证记录 §1.27](docs/VERIFICATION.md)。

> **0.4.0 连接中心 4 步向导**：保护代理 → 启动无线链路 → BLE 配网（仅首次/改密码后）→ 完整重启手柄；动态标题直接显示下一步。**改热点密码后自动重置 DNS 并重开热点，不再需要手动点“修复无线 DNS”**；字体放大加粗、去掉重复按钮与冗长说明。见 [验证记录 §1.28](docs/VERIFICATION.md) 与 [截图](docs/screenshots/link-redesign-v040-waiting.png)。

> **0.4.1 有线回报率口径分开**：硬件 Raw HID 最近独占实测 **979.5Hz**；概览的 ~230–250Hz 是 **Hub 对 XInput 虚拟手柄的采样率（上限 250Hz）**，不是手柄硬件回报率。概览已改名 `HUB XINPUT SAMPLE RATE` 并新增「硬件 Raw HID 回报率（上次独占实测）」行。见 [验证记录 §1.29](docs/VERIFICATION.md)。

> **0.5.0 概览主数字 = 实际收到的 Raw HID 回报率**：USB 有线且 wired_bridge 在读取时，主卡片为 `RAW HID · REPORT RATE`，大数字来自 bridge 实时统计（真机 820–900Hz，每 0.5s 刷新；控制器原始独占直读 979.5Hz 并列显示）；无实时 HID 统计（无线/未插 USB）才回退为带明确标注的 Hub XInput 采样率（上限 250Hz）。见 [验证记录 §1.30](docs/VERIFICATION.md) 与真机截图 [overview-actual-rawhid-v050-live.png](docs/screenshots/overview-actual-rawhid-v050-live.png)。

> **0.5.1 驱动安装修复**：v0.5.0 的 GitHub 包**没带驱动安装器**、也没有下载器，新电脑点“检查并补齐驱动”必然失败。0.5.1 已把官方 ViGEmBus / VB-CABLE / HidHide 安装器（17MB）随包放入 `tools\drivers\installers`；设置页会显示安装器/运行时状态。**运行时 `D:\google stadia` 仍未打包**（703.8MB，Python venv 指向本机 miniconda），另一台电脑需要它；界面会明确提示。见 [验证记录 §1.31](docs/VERIFICATION.md)。

> **0.5.2 修掉“还是装不上”的根因 + 相对路径审计**：0.5.1 编辑 `install-drivers.ps1` 时丢失 UTF-8 BOM，Windows PowerShell 5.1 按 GBK 解码导致脚本解析失败（UAC 闪一下、没有结果 JSON、UI 空等）。已恢复 BOM，并用 Windows PowerShell 5.1 直接执行验证通过；另给所有 tools `.ps1` 补 BOM、加 `Unblock-File`、`WorkingDirectory`、HidHideCLI 环境变量查找。运行时发现改为优先 `<程序目录>\runtime` / 同级 `runtime`（旧 D: 仅最后兼容）；`wired_bridge.py`、`wifi_provision_bridge.py`、助手脚本路径全部相对化。见 [验证记录 §1.32](docs/VERIFICATION.md) 与 [PORTABILITY.md](docs/PORTABILITY.md)。

> **0.5.3 运行时包 + 固件/驱动 UI 修复**：新增 `StadiaHub-runtime-v0.5.3-win-x64.zip`（96.9MB，顶层 `runtime/`：便携 Python 3.13.13 + `firmware_lab` 三张镜像与 stadiatool/sdp/zadig + `stadiacast` + 有线桥）——解压到程序目录即可补齐固件/接收端/配网/有线依赖，`/api/firmware/status` 3/3 可用、预检镜像与工具链 pass。驱动装完卡片立即刷新（不再被旧缓存挡）、黄色运行期提示正常横排。固件页区分“镜像文件缺失”与“哈希不匹配”，补 SDP/普通 USB 顺序指引；备份与 eFuse 仍是有意保留的确认门禁。**真机写入/回滚仍未验收**。见 [验证记录 §1.33](docs/VERIFICATION.md) 与 [v0.5.3 发布说明](docs/releases/v0.5.3.md)。

> **0.5.4 单包 + 无线 code 2 修复**：只发**一个** `StadiaHub-v0.5.4-win-x64.zip`（应用 + `runtime/` 一次解压，不再分两个包）。`Stadiacast 接收端启动后退出（code 2）` 已定位为 stadiacast 启动被拒（TCP 443 / UDP 40000 被占，或刚装 VB-CABLE 未重启导致 `--mic-device` 不存在）；现启动前自动清理残留 stadiacast、预检端口并报告占用者，VB-CABLE 端点未生效时自动省略 `--mic-device`，并把 stadiacast 原始错误 `detail` 透传到 toast/操作日志。见 [验证记录 §1.34](docs/VERIFICATION.md) 与 [v0.5.4 发布说明](docs/releases/v0.5.4.md)。

> **0.5.5 无线 code 2 最终修复**：0.5.4 已把真实错误显示出来——`--mic-device` 需要 ffmpeg，而单包没带。现在只有 **VB-CABLE 端点存在且运行时 ffmpeg 可用** 才传 `--mic-device`，否则省略（`--mic off`，接收端仍正常启动）；**单包保持 108.0MB，不塞 165MB ffmpeg**（音频为可选能力，需要时自行放 `ffmpeg.exe` 到 `runtime\tools\ffmpeg\bin`）。本机 VB-CABLE 端点存在、runtime 无 ffmpeg 时实测 `/api/receiver/start` → `ok=true·running=true·healthy=true`。见 [v0.5.5 发布说明](docs/releases/v0.5.5.md)。

> **已装 0.5.4 的电脑快速更新**：只下 `StadiaHub-v0.5.5-update-win-x64.zip`（12.5MB），解压覆盖到现有 0.5.4 文件夹（保留 `runtime\`）即可；**新电脑**仍用完整单包 `StadiaHub-v0.5.5-win-x64.zip`（108.0MB，下载解压一次）。两个 zip 都在 v0.5.5 Release。

> **0.5.6 Win10 热点脚本修复 + 单包瘦身**：Win10 19045 没有 `TetheringAuthenticationKind` 投影 → `hotspot.ps1` 里 `$cfg.AuthenticationKind.ToString()` 空引用异常，脚本没输出 JSON；于是热点实际已开、Hub 却报“开启移动热点失败”，状态也一直读成 Off。现对 `state/band/authentication` 全部 null 安全（Win10 的 `authentication` 可为 null）。同时移除 Hub 未用的 `stadiacast-provision.exe`/`stadiacast.exe.orig`，**完整单包降到 73.5MB**（解压 146.6MB）；已有 0.5.5 只需 **12.5MB 更新包**覆盖。见 [v0.5.6 发布说明](docs/releases/v0.5.6.md)。

> **0.5.7 新增彻底卸载 `StadiaHubUninstall.exe`**：v0.5.7 起完整单包与更新包根目录都带卸载器。先正常关闭 Hub → 运行 `StadiaHubUninstall.exe`（UAC）→ 一键清理进程、热点/ICS/DNS、代理/TUN 记录、HidHide 白名单与隐藏设备、**可选卸载 ViGEmBus / VB-CABLE / HidHide**、自启动/快捷方式/计划任务/防火墙规则、`%LOCALAPPDATA%\StadiaHub`、安装目录（含 runtime 固件镜像/Python/工具/卸载器自身）、可选同目录旧版与 `D:\google stadia`。**控制器里已刷的固件不会自动恢复**（要回原厂请卸载前刷原厂）；Windows 热点 SSID/密码配置保留。详见 [UNINSTALL.md](docs/UNINSTALL.md) 与 [v0.5.7 发布说明](docs/releases/v0.5.7.md)。

![Stadia Hub 主控台（真实 USB 手柄在线）](docs/screenshots/overview-v022.png)

关闭热点后的真实离线界面（0.3.1，无假在线/旧事件）：[offline-realtime-v031.png](docs/screenshots/offline-realtime-v031.png)

---

## 1. 现在能做什么

| 能力 | 状态 | 说明 |
|---|---|---|
| **无线手柄 + 代理同时在线** | ✅ 本机已实测 | 共存保护暂停 TUN、保留系统代理；实测热点开启期间 `7897` 代理访问 Google `204`、百度 `200`，直连百度 `200`、DeepSeek 可达；正常退出/关闭 Hub 会自动收束接收端、热点并恢复原代理模式 |
| **单应用控制** | ✅ | `StadiaHub.exe` 内置本地引擎；没有 VBS/PS1 自启动、没有托盘挂件、没有独立后台控制脚本 |
| **5GHz 热点控制** | ✅ | 读取/设置 SSID 与 WPA2 密码、开启/关闭、绑定检查；**重绑热点（修 DNS）** 可在不停止接收端的情况下修复“热点已开后重启接收端”的客户端 DNS 顺序陷阱；密码经环境变量传递，不写日志 |
| **BLE 配网** | ✅ 真机成功（多次） | 复用已验证的 stadiacast BLE provisioner；00:42/00:48 两次真机配网成功并加入热点；无橙灯手柄时返回准确错误；凭据经 stdin 传入，不外露 |
| **Stadiacast 接收端生命周期** | ✅ | 由 Hub 直接启动/停止，`/_status` 健康检查；自动处理 DNS-first 启动顺序 |
| **USB 有线即插即用** | ✅ 实机已接入 / ⏳ 全按键待逐项验 | Hub 启动时自动启动已实测的 `wired_bridge.py`，当前真机 Stadia（`VID_18D1&PID_9400`）识别为 XInput slot 0，真实轴值进入 3D/遥测；不再需要 VBS 启动脚本 |
| **有线 HID 电量** | ✅ 真机实测 | XInput 不提供百分比时，用 libusb 读取手柄 HID 电量控制报告（归档同款），概览 POWER CELL 显示真实百分比与 CHARGING；实测充电中 61%，首次约 690ms、缓存后 5–9ms |
| **实时 3D 手柄** | ✅ | Sculta 构建的真手柄 GLB，18 个可寻址节点、实时高亮按键、摇杆倾斜、扳机行程；可旋转/缩放/重置 |
| **输入实验室** | ✅ 界面 + 遥测 + 真机部分验收 | 17 键逐键验收、摇杆轨迹/范围、扳机 0–255 全覆盖、采样周期/到达周期/遥测年龄、报告导出。真机已覆盖 14/17 键、双扳机 255、摇杆 ±1；**独占 Raw HID 实测**约 976–981Hz、中位 0.999ms、P95 ~1.14ms；新增 **Raw 17 键补测**（Guide / Capture / Assistant 三个 XInput 不可见键，真机按键命中待操作验证） |
| **固件库 + 开箱向导** | ✅ 只读预检 + 实验性写入门禁；✅ 0.5.3 运行时包下 3/3 镜像与工具链 preflight pass；⏳ 真机端到端写入/回滚未验证 | 真实 SHA-256（三镜像白名单匹配）、原生 PnP 阶段/序列号（真机 `99180YCAC5PS7C`）、驱动/工具链检查。设备物理进入 SDP/Flashloader 且预检通过后，「实验性写入…」才可用：输入序列号、勾选无备份与 eFuse 风险；写入中阻止退出。未完成真机写入/回滚验收，界面明确标注实验性 |
| **驱动环境** | ✅ 状态探测 + 就绪零改动；✅ 驱动安装器已随包；✅ 0.5.2 修复 PowerShell 5.1 BOM 解析；✅ 0.5.3 安装后即时刷新/提示排版修复；⏳ 干净电脑完整 UAC 安装仍待实测 | 设置页显示 ViGEmBus / HidHide / VB-CABLE；三项就绪时不改系统；缺失时用随包官方安装器经 UAC 运行并配置 HidHide 白名单（不再需要联网下载）；运行期目录缺失会单独警告 |
| **主控台/连接中心/设置** | ✅ | 代理状态、链路就绪度、热点/接收端、演示信号、诊断快照、偏好保存 |
| **PS4 模式 / 音频 / 热键 / 多手柄** | ⏳ | 未在本轮做硬件验收；不在 0.3.1 的“已通过”声明中 |

---

## 2. 立刻启动

### 推荐方式：直接运行打包好的单应用

```powershell
Start-Process 'D:\Desktop\examples\手柄\stadia-hub\dist\StadiaHub-v0.5.5\StadiaHub.exe'
```

也可以双击同目录下的 `StadiaHub.exe`。它会：

1. 在本进程内启动仅监听 `127.0.0.1` 的本地引擎（随机空闲端口，无固定暴露面）；
2. 在 WebView2 无边框窗口中打开 Stadia Hub 控制台；
3. 关闭窗口时先停止由 Hub 启动的接收端/热点，再恢复被共存保护暂停的 TUN，最后退出。

> **不要**在 Hub 处于无线模式时手动再开 Clash 的 TUN；请使用「连接中心 → 启动无线链路 / 停止」。如果之前手动开过 TUN，Hub 检测到后会先暂停 TUN 再开热点。

### 换一台电脑：只需下载、解压一次

1. 下载 **唯一的** `StadiaHub-v0.5.7-win-x64.zip`（GitHub Release 附件，73.5MB；应用 + 运行时 + 卸载器已合并）。
2. 解压到任意文件夹。直接得到 `StadiaHub.exe` 与 `runtime\`（`python\`、`firmware_lab\`、`stadiacast\`、`tools\stadiacast-125hz\`）以及 `tools\drivers\installers\`；**不需要再单独下载运行时包**。
3. 运行 `StadiaHub.exe`；按需通过 UAC 补驱动（装完建议重启一次）。设置页应显示运行时已找到、驱动 READY；固件页「重新扫描」→ 3/3 镜像、SHA 匹配；无线启动失败时 toast 会显示真实错误原因。
4. 包内未含 `tools/ffmpeg`（165MB，可选音频；需要时放 `ffmpeg.exe` 到 `runtime\tools\ffmpeg\bin` 即自动启用）、`logs`、旧 `.venv`、研究归档；`drivers` 已随包。

> 已有 v0.5.6：只下 12.6MB `StadiaHub-v0.5.7-update-win-x64.zip`，解压覆盖到现有 `StadiaHub-v0.5.6-win-x64` 文件夹（保留 `runtime\`）即可获得卸载器与 0.5.7。

### 彻底卸载

1. 先正常关闭 StadiaHub（点 X；它会恢复 Clash TUN/系统代理）。
2. 运行安装目录里的 **`StadiaHubUninstall.exe`**，接受 UAC，按需勾选，点「开始彻底卸载」。
3. 完成后按提示重启（驱动移除）。日志 `%TEMP%\StadiaHub-Uninstall.log`。完整清理项与不会删除的内容见 [docs/UNINSTALL.md](docs/UNINSTALL.md)。

### 开发运行

```powershell
cd 'D:\Desktop\examples\手柄\stadia-hub'
dotnet build src\StadiaHub.App\StadiaHub.App.csproj -c Release
.\src\StadiaHub.App\bin\Release\net7.0-windows\StadiaHub.exe
```

仅运行后端（调 UI / 无窗口测试，默认 `http://127.0.0.1:5188`）：

```powershell
.\src\StadiaHub.Server\bin\Release\net7.0\StadiaHub.Server.exe --port 5188 --demo
```

需要：Windows 11 x64、已安装 .NET 7 Desktop + ASP.NET Core Runtime（本机已具备）、WebView2 Evergreen Runtime（本机 159.x）。`dist` 为框架依赖发布；运行时优先 `<程序目录>\runtime` / 同级 `runtime`，也支持 `--runtime-dir`、`STADIAHUB_RUNTIME_DIR`，旧 `D:\google stadia` 仅最后兼容。**0.5.4 单包已内含 `runtime/`**（便携 Python + firmware_lab + stadiacast；不含 ffmpeg），详见 [PORTABILITY.md](docs/PORTABILITY.md)。**驱动安装器（17MB）已随包提供**；**实时 Raw HID 主速率依赖 wired_bridge.py 的 hid-stats 补丁**（`tools/runtime-patches/wired_bridge_hid_stats.patch`；备份 `.bak-pre-hidstats-20261218`）。

---

## 3. 代理 ↔ 无线热点：我们到底怎么修的

### 已确认的故障链

在 Windows 11 上，**Windows 移动热点（ICS / Wi‑Fi Direct）与 Clash Verge 的 TUN 模式叠加**会造成多默认路由/NLA 身份冲突，出现大量 `dial DIRECT ... i/o timeout`，连 `api.deepseek.com` 的通信也被打断。仅停止 stadiacast 不能恢复；关闭热点可恢复。stadiacast 占 `0.0.0.0:443` 是另一个独立的 Steam++ 冲突。详见 [代理研究报告](research/proxy/REPORT.md)。

### 0.3.1 的稳定解法：共存保护

Hub 不假装自己能修复 Windows 的 TUN/ICS 缺陷，而是把风险变成显式、可撤销的状态：

```
进入无线链路
  1. 共存保护：GET Clash /configs → PATCH tun.enable=false → 等 TUN 网卡消失
                必要时启用系统代理 127.0.0.1:7897（记录原值）
  2. 接收端：启动 stadiacast（先占住 53/443/8008，保证 DNS helper 先监听）
  3. 热点：启动 / 重绑 5GHz Windows 移动热点（ICS 绑定到已监听的 DNS helper）
  4. 手柄：BLE 配网 → 返回 Hub 唤醒 → 两次短震动 + 稳定灯 → 进入输入实验室
退出 / 关闭 Hub
  1. 停止 stadiacast → 2. 关闭热点 → 3. 恢复原 TUN / 系统代理 → 4. 清空日志
```

**安全约束**

- 热点或接收端还在运行时，`guard/disable` 会拒绝恢复 TUN（409）——不会在热点开启时把 TUN 重新打开。
- 中途异常退出时，系统停留在 **TUN 关 + 系统代理开** 的可用状态；保护日志留在 `%LOCALAPPDATA%\StadiaHub\proxy-guard.json`，下次启动会提示并由你确认恢复。
- 保护只通过 Clash 自己的本地控制管道 `\\.\pipe\verge-mihomo` 改 `tun.enable`；不改订阅、节点、DNS、路由或安全设置。
- `Stadia Hub` 关闭窗口时走 `/api/app/shutdown` 做完整收束；不是直接杀进程。

**实测结果（2026‑12‑17，本机）**

| 场景 | 结果 |
|---|---|
| 热点 + 接收端 + 共存保护 | 系统代理 `7897` → Google `204`、百度 `200`；直连百度 `200`、DeepSeek `401`（端点存活）；`/_status` 健康 |
| TUN On → Guard Enable | TUN 被暂停，`pausedTun=true`，系统代理继续工作 |
| Guard Disable（热点已关） | TUN 恢复 `Meta Up`，直连 Google 恢复 `204` |
| 会话中直接 `/api/app/shutdown` | 接收端全部退出、`192.168.137.1` 消失、代理仍 `204/200` |
| 仅 `TUN Off + 系统代理 + 热点` | 代理可用，但不是“全流量代理”；依赖 TUN 的 UDP/游戏需等待后续独立 AP 或 TUN 级方案 |

> **边界**：这是目前稳定且已验收的“无线手柄 + 代理同时在线”路径。系统代理覆盖浏览器与尊重 Windows 代理的应用；不读系统代理的 CLI/服务/UDP 流量不会自动走代理。真正的 TUN 全流量共存仍是研究项（候选：`route-address 0.0.0.0/1+128.0.0.0/1` + 关闭 IPv6、独立 AP 等），未拿用户网络再次裸测。详见 [研究报告 §7](research/proxy/REPORT.md)。

---

## 4. 界面地图

| 页面 | 你在这里做什么 |
|---|---|
| **主控台** | 看 3D 手柄实时输入、连接/电量/链路就绪度、代理共存状态、采样周期、当前位置；一键进入连接或实验室 |
| **连接中心** | 4 步向导（保护代理 → 启动链路 → BLE 配网 → 完整重启手柄）；动态下一步；改热点密码自动重置 DNS 并重开热点；保存热点设置；USB 状态；折叠的热点设置/诊断/操作记录 |
| **输入实验室** | 17 键逐键验收；摇杆轨迹/范围；扳机 0–255 曲线与覆盖；采样率/抖动/遥测年龄；**Raw HID 原始报告实测（约 976–981Hz，独占读取，虚拟手柄短暂离线后自动恢复）**；导出 JSON 报告 |
| **固件工坊** | 识别当前设备；浏览并校验三张固件镜像；阅读安全底线；运行只读预检；SDP/Flashloader 下进入受控实验性写入（多确认 + 阻止退出） |
| **设置** | 演示信号（明确标注 DEMO）、虚拟手柄模式偏好、遥测采样率、单应用开机启动、诊断快照 |

实体手柄 USB 在线时的真实主控台：[overview-v022.png](docs/screenshots/overview-v022.png)；
真实 PnP 身份与预检：[firmware-v022.png](docs/screenshots/firmware-v022.png)、[firmware-v022-preflight.png](docs/screenshots/firmware-v022-preflight.png)；驱动就绪与补齐入口：[settings-v022.png](docs/screenshots/settings-v022.png)；
独占 Raw HID 实测（约 980Hz）：[lab-rate-v022.png](docs/screenshots/lab-rate-v022.png)。
Raw 17 键补测面板：[lab-rawkey-v023.png](docs/screenshots/lab-rawkey-v023.png)、[补测说明弹窗](docs/screenshots/lab-rawkey-modal-v023.png)。
Wi-Fi 已关联但未握手的提示与「重绑热点（修 DNS）」： [link-handshake-v026.png](docs/screenshots/link-handshake-v026.png)、[link-rebind-v026.png](docs/screenshots/link-rebind-v026.png)。

截图见 [docs/screenshots/](docs/screenshots/)。3D 模型由 `sculta` 0.4.7 从零用代码构建，来源/节点/许可/复现方式见 [3D 报告](research/3d/REPORT.md)。

---

## 5. 目录

```text
stadia-hub/
├─ src/
│  ├─ StadiaHub.Server/       # 本地引擎：遥测、SSE、状态探测、网络控制、设置、固件库
│  ├─ StadiaHub.App/          # 单应用 WPF + WebView2 外壳（内含本地引擎）
│  └─ StadiaHub.Web/public/   # 零构建前端（ES Modules + Three.js 本地副本）
├─ tools/
│  ├─ experiments/hotspot.ps1 # 内部 WinRT 热点助手（被引擎调用，不面向用户/不自启）
│  ├─ provision/              # BLE 配网 stdin→bleak 桥
│  └─ dev/mock-server.mjs     # 仅开发 UI 用的 mock，不随发布
├─ research/
│  ├─ proxy/REPORT.md         # TUN × 热点根因、实验、候选修复
│  └─ 3d/                     # sculta 源脚本、GLB、渲染、来源/许可、复现脚本
├─ docs/                      # 架构、验证、路线、API、截图
├─ dist/StadiaHub-v0.5.7/    # 可直接运行的发布目录（v0.5.6 等旧版同时保留作对照）
└─ README.md
```

更细的模块边界和依赖规则：[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)；端点：[docs/API.md](docs/API.md)；实测：[docs/VERIFICATION.md](docs/VERIFICATION.md)；下一步：[docs/ROADMAP.md](docs/ROADMAP.md)。

---

## 6. 重要边界（不藏）

- **这是 0.5.7 里程碑，不是“所有功能均已认证”的最终版。** USB 与无线实体手柄均已接入并实时进入 XInput/3D/遥测，代理共存实测通过；Guide/Capture/Assistant 真机 raw 命中（17/17）、固件真机写入/回滚、PS4、音频、震动、热键、多手柄等仍需专项验收。USB 有线主速率已接 wired_bridge 实时 Raw HID 统计并经真机验证（bridge 实收 820–900Hz；独占直读 979.5Hz；Hub 采样上限 250Hz）；无线连续 Raw HID 统计未做；实时 bridge 实收若要接近 980Hz 仍需优化 bridge 循环。**0.5.7 新增随包卸载器（含驱动/HidHide/防火墙/自启动清理），已做 dry-run、沙箱删文件与 UI 冒烟，但未在开发机实际执行完整卸载；Win10 热点修复基于诊断机证据 + null-safe 模拟；真实干净电脑 UAC 驱动安装、真机固件写入与回滚仍未验收。**
- **Raw 17 键补测**的位映射/离线合成测试/合并逻辑已通过；真机上 Guide、Capture、Assistant 的 raw 命中需要你在 15 秒 Raw 窗口内按下才能完成 17/17 验收（XInput 永远看不到这 3 个键）。
- **固件写入是实验性、强门禁、尚未真机端到端验收的能力。** 镜像 SHA、PnP 阶段、零售序列号、驱动/工具链与无备份/eFuse 确认缺一不可；仅当设备已物理进入 SDP/Flashloader 才可用，写入期间拒绝关闭 Hub。**没有完整 Flash 备份与完成过的回滚演练**；普通模式、未确认或无效序列号都会被后端拒绝。风险与归档恢复步骤见 docs/ROADMAP 与代码注释。
- **0.5.6 单包含运行时（73.5MB）**：便携 Python 3.13.13、`firmware_lab`（三镜像 + stadiatool + sdp + zadig）、`stadiacast`（仅 `stadiacast.exe`；已删未用的 provision/备份 exe）、`tools/stadiacast-125hz` 都在同一个 zip 的 `runtime/`。未包含 `tools/ffmpeg`（165MB，可选音频；0.5.5 起缺它时自动省略 `--mic-device`）、`logs`、旧 `.venv`、研究归档；`drivers` 已随包；老运行期脚本 `launcher_125hz.py`/`status_helper.py` 仍有 D: 写死（Hub 不调用）。
- **无线启动 code 2**：已定位到 stadiacast 自身启动被拒：TCP 443 / UDP 40000 被占，或 `--mic-device` 需要 ffmpeg 而 0.5.4 没带。0.5.5 自动清理残留 stadiacast、端口预检并显示占用者，只在 VB-CABLE 端点 + 运行时 ffmpeg 同时可用时传 `--mic-device`（否则 `--mic off` 启动），并把 stadiacast 原始错误透传到 toast。**如果仍失败**，先把 toast 完整内容 / `%LOCALAPPDATA%\StadiaHub\logs\receiver\server.jsonl` 发我；若是 IIS/其它程序占 443，需要关闭该程序。
- **驱动安装**：就绪路径已实测（本机三项 READY，零改动）；**0.5.1 的“仍装不上”已定位为脚本 BOM 丢失导致 PowerShell 5.1 解析失败，0.5.2 已修复并在本机 5.1 直接执行验证**；真正缺驱动的电脑上 `UAC→静默安装→白名单→重启` 仍需你实测；结果 JSON 与日志在 `%LOCALAPPDATA%\StadiaHub\logs\drivers-install-result.json(.log)`。0.5.3 修复装完后卡片不刷新（优先用 `/api/drivers/status` 新值）与黄色提示竖排。
- **TUN 全流量共存尚未解决**；当前稳定方案是系统代理 + TUN 隔离。不要在 Hub 无线会话期间手动切回 TUN。
- 模型尺寸为约 164.5 × 115.6 × 58.7 mm（官方 163 × 105 × 65），差异与简化见 3D 报告；参考图仅本地研究，未嵌入发布物。
- 3D 与内部研究资料包含 GPL-3.0 的 sculta 构建工具引用、CC 参考图说明与未公开发布边界，见相应报告。

---

## 7. 文档

- [版本发布说明 v0.5.7](docs/releases/v0.5.7.md) · [v0.5.6](docs/releases/v0.5.6.md) · [v0.5.5](docs/releases/v0.5.5.md) · [v0.5.4](docs/releases/v0.5.4.md) · [v0.5.3](docs/releases/v0.5.3.md) · [v0.5.2](docs/releases/v0.5.2.md) · [v0.5.1](docs/releases/v0.5.1.md) · [v0.5.0](docs/releases/v0.5.0.md) · [v0.4.1](docs/releases/v0.4.1.md) · [v0.4.0](docs/releases/v0.4.0.md) · [v0.3.2](docs/releases/v0.3.2.md) · [v0.3.1](docs/releases/v0.3.1.md) · [GitHub Releases](https://github.com/ccdyx-001/stadia-hub/releases)
- [架构与模块边界](docs/ARCHITECTURE.md)
- [验证记录与限制](docs/VERIFICATION.md)
- [下一步路线](docs/ROADMAP.md)
- [HTTP / SSE API](docs/API.md)
- [更新日志](CHANGELOG.md)
- [代理共存研究报告](research/proxy/REPORT.md)
- [3D 模型研究、节点与复现](research/3d/REPORT.md)
