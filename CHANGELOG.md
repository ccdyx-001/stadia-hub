# Changelog

## 0.5.7 — 2026-12-18

### 新增彻底卸载：`StadiaHubUninstall.exe`（随包）
- 包根目录新增 `StadiaHubUninstall.exe`（原生启动器，UAC 提权）+ `tools\uninstall\uninstall.ps1`（WinForms 卸载界面）；完整单包与更新包都包含。
- 卸载内容（可在界面里勾选）：
  - 先尝试正常关闭 StadiaHub（让其退出路径恢复 TUN/系统代理），再结束残留 StadiaHub / stadiacast / wired_bridge / 相关 Python；关闭热点、重置 ICS/热点适配器 DNS；按 `proxy-guard.json` 恢复被改写的系统代理，并 best-effort 经 Clash named-pipe 恢复被暂停的 TUN。
  - HidHide：cloak off、unhide 被隐藏的 Stadia 控制器、解除 StadiaHub/runtime 相关白名单；随后按注册表 UninstallString 用 `msiexec /x /qn` 卸载 HidHide、ViGEmBus，用 `VBCABLE_Setup_x64.exe -u -h` 卸载 VB-CABLE（可取消“卸载驱动”，因为驱动可能被其它软件共用）。
  - 清理 `HKCU Run\StadiaHub`、开始菜单/桌面/启动文件夹快捷方式、计划任务、Windows 防火墙规则；`HKCU/HKLM\Software\StadiaHub`。
  - 删除 `%LOCALAPPDATA%\StadiaHub`、`%TEMP%\stadiacast-*` 等；删除安装目录（含 runtime、固件镜像、Python、工具、本卸载器自身）；可选删同目录旧版 `StadiaHub-v*`/`runtime-pack-*`/`StadiaHub-*.zip` 与旧 `D:\google stadia`。
  - 安全边界：不删除控制器里已刷的固件（需卸载前刷回原厂）；不删除 Windows 移动热点 SSID/密码配置（关闭但保留系统设置）；不改 Windows Event Log/MUI/还原点；`D:\google stadia` 默认不删。
- 验证：WinPS 5.1 解析 0 错误；`-DryRun` 只读扫描（3 驱动、14 防火墙、6 HidHide 白名单、1 隐藏设备、388MB 数据）；`-FilesOnlyTest` 在 `%TEMP%` 沙箱删目录成功；`-TestUi` 表单冒烟正常；解压 v0.5.7 单包后脚本正确推导安装目录、version 0.5.7、receiver healthy。**未在开发机执行真实卸载**；真实驱动静默卸载/代理恢复需另一台电脑实测。

## 0.5.6 — 2026-12-18

### Win10 22H2 (19045)「开启移动热点失败」：hotspot.ps1 的 AuthenticationKind 空引用
- 另一台电脑诊断：Win10 19045 没有 `TetheringAuthenticationKind` WinRT 投影，`$cfg.AuthenticationKind` 为 `$null`；`hotspot.ps1` 第 136 行无条件 `.ToString()` 抛 `You cannot call a method on a null-valued expression`。脚本 `$ErrorActionPreference='Stop'`，异常发生在组装结果 JSON 时 → 无 JSON 输出、exit 1 → Hub 报“开启移动热点失败”，`-Action status` 同样失败 → 界面一直以为热点关闭，其实 5GHz 热点已成功 On（诊断机实测 `TetheringOperationalState=On`, `FiveGigahertz`, 192.168.137.1）。
- 修复 `tools\experiments\hotspot.ps1`：组装 JSON 时对 `TetheringOperationalState`、`Band`、`AuthenticationKind` 全部 null 安全（`authentication` 在 Win10 可为 null，后端不消费该字段）。其余 WinRT 调用（`TetheringWiFiBand`/`TetheringOperationalState`/manager）在 Win10 19045 正常，未改。
- 验证：本机 WinPS 5.1 `hotspot.ps1 -Action status` → exit 0，输出标准 JSON（`state`/`band`/`authentication`）；WinPS 5.1 模拟缺失 `AuthenticationKind` 的对象 → `authentication:null`，不再异常；真实解压 0.5.6 单包 → `/api/status.hotspot.state=Off`（本机实际 Off）、`supported=true`、固件 3/3、receiver start→healthy。
- **单包瘦身**：移除未被 Hub 使用的 `stadiacast-provision.exe` 与 `stadiacast.exe.orig`（保留 `stadiacast.exe`）；BLE 配网桥从 `stadiacast.exe` 提取 `stadiacast.ble_provisioner` 实测成功。0.5.6 完整单包从 108MB 降到 **73.5MB**（解压 146.6MB）；已有 0.5.5 的电脑只需 12.5MB 更新包覆盖。

## 0.5.5 — 2026-12-18

### 无线 code 2 的真实原因：`--mic-device` 需要 ffmpeg，而单包没带
- 用户 0.5.4 截图已显示透传后的真实错误：`stadiacast: --mic-device decodes the microphone with ffmpeg, and none was found on PATH`。
- 本机复现：把 PATH 缩减到只含 Windows/System32 后，带 `--mic-device` 的 stadiacast → exit 2 完全同样的信息；去掉 `--mic-device`（保持 `--mic off`）→ 正常 ready。0.5.4 的条件只看“VB-CABLE 端点存在”，没有检查 ffmpeg；而 0.5.4 单包仍未包含 `tools/ffmpeg`（此前以为可选）。本机 PATH 恰好有 WinGet 的 ffmpeg，掩盖了问题。
- 修复：
  - **`--mic-device` 仅在 VB-CABLE 活动播放端点存在 且 运行时 ffmpegDir 找得到 时才传**；否则省略（`--mic off`，实测可正常启动），并在日志说明原因。用户的 0.5.4 环境正是“VB-CABLE 端点存在、ffmpeg 不存在”，所以这次会直接跳过该可选参数，code 2 消失。
  - **不把 165MB ffmpeg 塞进单包**：保持单 zip **108.0MB**（解压 181.5MB），下载更快；麦克风/耳机音频是可选能力，当前 Hub 不使用；如以后需要，可自行把 `ffmpeg.exe` 放到 `runtime\tools\ffmpeg\bin\`（Hub 会自动加入 PATH 并恢复 `--mic-device`）。
  - 仍保留 0.5.4 的全部修复：清理残留 stadiacast、端口预检 + 占用者、错误 detail 透传、单包。
- 验证：
  - 直接测试（PATH 仅 Windows，无 ffmpeg）：带 `--mic-device` → 复现用户截图中的 exit 2；**不带 `--mic-device` → ready**。
  - 直接测试（PATH 仅 Windows + `runtime\tools\ffmpeg\bin`）：带 `--mic-device` → ready，`mic_device=CABLE In 16ch...`（可选路径可用）。
  - 最终单 zip（无 ffmpeg，108MB）真实解压 → alt server：runtime=true、固件 3/3、tools=true；`/api/receiver/start` → `ok=true · running=true · healthy=true`（此 PC 的 VB-CABLE 端点存在，因 runtime 找不到 ffmpeg 自动省略 `--mic-device`，正好覆盖用户场景）；stop 正常。Build 0 warning/0 error；JS syntax 通过。
- 仍未验证：真实干净电脑 UAC 驱动安装、真机固件写入/回滚、真实“VB-CABLE 不存在”机器（省略分支已用无 ffmpeg 路径与直接启动验证）。

## 0.5.4 — 2026-12-18

### 启动无线链路失败 “Stadiacast 接收端启动后退出（code 2）”
- **排查结论（故障注入实测）**：`code 2` 是 stadiacast 自己拒绝启动，常见三类：
  1. **TCP 443 被占用**：独占占用 443 后启动 → exit 2，`cannot listen on 0.0.0.0:443 (https): TCP port 443 is taken by another program...`。
  2. **UDP 40000 被占用**：独占占用 40000 → exit 2，`UDP (display link) port 40000 is taken by another program`。
  3. **VB-CABLE 音频端点未生效**：传了不存在的 `--mic-device` → exit 2，`no playback device matches 'CABLE In 16ch (VB-Audio Virtual Cable)'`。刚装完 VB-CABLE 但还没重启 Windows 时最像这种情况（驱动已进注册表、音频端点还没上线）。
  - 另测：TCP 8008 被占 → stadiacast 不会 exit 2，而是缺控制端口运行，Hub 15s 超时。无 `ffmpeg` 时 runtime pack 可正常启动，不是 ffmpeg 问题。
  - **0.5.3 的 UI 把 stadiacast 的 stderr/tail 丢了**：服务端 `detail` 有真实原因，但 `api.js` 的 `ApiError` 只取了 `message`，toast 只显示“code 2”。现已把 `detail` 透传到 `ApiError.detail`，无线启动失败 toast/操作日志显示真实错误行。
- 修复：
  - 启动前**无条件清理所有 stadiacast 进程树**（之前 `existing.Running=false` 时不清理；残留 stadiacast 占着 443/40000 会让新实例 exit 2）。
  - 启动前端口预检 TCP 443/80/8008、UDP 40000/40001；冲突时返回 409，并尽力查出占用者（`PID · 进程名`）和中文提示，不再盲目启动。UDP 53/123 因 Windows 共享绑定可能误报，未纳入硬拦截，交由 stadiacast 自身处理并在 detail 中如实报错。
  - `--mic-device` 改为**仅在检测到活动 VB-CABLE 播放端点（注册表 MMDevices\Audio\Render，DeviceState=1，友好名含 `CABLE In 16ch`）时传**；`--mic off` 时省略该参数 stadiacast 仍能正常启动（实测）。刚装 VB-CABLE 未重启也不再阻断接收端。
  - 将 stadiacast 常见退出原因翻译成明确标题（443/80/40000/40001/音频设备/端口占用），detail 保留原始输出。
- **单包交付**（用户要求）：不再分应用包+运行时包。`StadiaHub-v0.5.4-win-x64.zip` 一次解压 = 程序 + `runtime/`（便携 Python、firmware_lab、stadiacast、有线桥、驱动安装器）。旧 v0.5.3 的双包保留在历史 Release，不再需要。
- 验证：修复后用 runtime pack 启动 `/api/receiver/start` → `ok=true`、`running=true`、`healthy=true`、PID 67972；`/api/receiver/stop` 清理成功；独占占 443 后启动 → `409`「启动端口被占用：HTTPS（TCP 443）— PID 56416 · python」；不带 `--mic-device` 的 stadiacast 可 ready；build 0 warning/0 error，JS syntax 通过，overview 10 / link 56 / telemetry 13 / DNS 16 PASS。**未验证**：真实缺 VB-CABLE 端点的机器（这里只能测省略参数的启动路径）、真实干净电脑 UAC 驱动安装、真机固件写入/重启/回滚。驱动刚装完仍建议重启 Windows（ViGEmBus 等需要生效）。

## 0.5.3 — 2026-12-18

### 设置页：驱动装完不再需要重启才更新；黄色提示不再竖排
- 驱动卡片 READY/MISSING 改为优先取刚拉到的 `/api/drivers/status` 快照（刚探测的 `vigem/hidhide/vbcable`），不再被全局 `/api/status` 的旧缓存覆盖；安装轮询结束后卡片立即刷新。用 Playwright 模拟“全局 status 仍为 MISSING、drivers/status 已 READY”验证：三张卡显示 READY。
- 黄色“未找到运行期目录”提示之前是 **flex 容器直接塞文本 + `<b>`**，中文被拆成一字一行。现用 `.driver-setup-note > span` 包住文本并 `overflow-wrap:anywhere`；实测提示块宽 845px、高 75px（横向正常换行）。截图 `docs/screenshots/settings-driver-warning-v053.png`。
- 黄色是**运行时缺失**警告，与驱动安装无关；把运行时放到 `<程序目录>\runtime` 后会消失（驱动装完不复位它是正确的）。措辞改为明确指向 `runtime` 文件夹与 `--runtime-dir/STADIAHUB_RUNTIME_DIR`。

### 固件页为什么烧录不可用（三张图的原因与修复）
- 之前“固件库已刷新：3 个镜像”把 3 个**定义**当成 3 个可用镜像（实际 0 个文件）；卡片 0 B、`需核验哈希`，再点“校验所选镜像”会被误导成哈希失败。现在：显示 `可用数 / 总数`；缺失卡片标 `镜像文件缺失 · 需 runtime` 并加虚线警告样式；校验按钮对缺失镜像直接说“镜像文件缺失（不是哈希不匹配）”；预检 detail 写出文件名与需要 `runtime\firmware_lab`；有文件时按真实 SHA 自动显示 `校验通过`（仍可手动校验）。
- **缺失工具/镜像的根因是运行时未就位**：`firmware_lab`（24.2MB）、`stadiatool`、`sdp`、`zadig`、Python 都在运行时；之前 GitHub 只有 ~13MB 的应用包，没有这些。0.5.3 提供独立运行时包 `StadiaHub-runtime-v0.5.3-win-x64.zip`（96.9MB）：便携 Python 3.13.13（82.9MB，含 ctypes/ssl/加密/bleak/hid/usb 等）、`firmware_lab`、`stadiacast`、`tools/stadiacast-125hz`。解压到程序目录（形成 `<程序目录>\runtime`）后：`/api/firmware/status` = 3/3 可用，`stadiatool/sdp/zadig/python` 全 true；`/api/firmware/preflight` 镜像 `pass`（SHA 匹配白名单：dual `fa6e505a…`、wired_only `666023c3…`、stock `4545a7bc…`）、工具链 `pass`，`trustedHash=true`；无设备时 `writeEligible=false`（不造假）。
- 便携 Python 接入：`RuntimePaths.PythonExe/PythonwExe` 优先 `runtime\python\python[w].exe`，回退 `.venv\Scripts`；`WiredBridgeController`、`ProvisionController`、`RawHidMeasureService`、`WiredBatteryService`、`FirmwareWriteService`、`GetTools()` 全部改用它；驱动脚本 HidHide 白名单也加入便携 Python。`stadia_battery.py` 之前漏进 dist，现已由 csproj 拷贝。
- **截图 2/3 的其余提示不是 bug**：
  - “型号与序列号：未能解析…请先在普通 USB 模式运行预检”：截图里设备在 **SDP 模式**，读不到序列号。正确顺序：普通 USB 连接 → 运行预检记录序列号 → 再进入 SDP → 预检 → 写入。UI 现在在 SDP 无序列号、普通模式预检后、工具缺失时给出下一步指引；「刷机前必读」补全了 SDP 按键步骤与退出方法（拔线正常重插）。
  - “备份与回滚：block / 永久解锁风险：warn”：这是有意的安全门禁，不会取消。没有完整 Flash 备份与实测回滚，写入前必须勾选“没有完整备份”确认；首次刷定制固件才需勾选永久解锁 + 不可逆确认，已解锁过或仅恢复原厂不要勾选。`permanent` 必须从 SDP 发起。
  - 警告保留，但技术门禁（镜像白名单、SDP 阶段、零售版 99 前缀序列号、驱动、工具链）全过后 `writeEligible=true` 才开放「实验性写入…」。
- **仍未验证**：真机 SDP/Flashloader 写入、FIELD_RETURN eFuse、写入后重启、回滚（我们无设备在机）；真实干净电脑的 UAC 驱动安装；运行时包下的无线/BLE/有线实际启动与长稳。请以 `%LOCALAPPDATA%\StadiaHub\logs` 的固件会话日志/`drivers-install-result.json` 回传。
- 运行时包未含：`tools/ffmpeg`（165MB，接收端可选音频路径）、`logs`（412MB）、`drivers`（应用已随包）、旧 `.venv`（由便携 Python 取代）。完整说明见 `docs/PORTABILITY.md`。

## 0.5.2 — 2026-12-18

### 驱动还是装不上：真正原因是 PowerShell 5.1 编码（BOM 丢失）
- 0.5.1 修改 `install-drivers.ps1` 后文件变成 **UTF-8 无 BOM**；Hub 用 Windows PowerShell 5.1（`powershell.exe`）执行该脚本，5.1 在无 BOM 时按系统 ANSI（中文 GBK）读取，含中文的字符串字面量被拆成乱码 token → **解析直接失败**（本机复现：`Unexpected token '闇€瑕佺鐞嗗憳...'`、`Try statement is missing Catch`）。脚本没运行、结果 JSON 没生成，UI 一直等，用户看到 UAC 一闪而过、安装无反应。0.3.1–0.5.0 的旧脚本原本有 BOM，是 0.5.1 编辑时丢的。
- 修复：给 `install-drivers.ps1`、`reset-hotspot-ics.ps1`、`repair-handshake.ps1`、`alias-fallback-dns.ps1` 恢复 **UTF-8 BOM**；Windows PowerShell 5.1 直接执行验证通过（结果 JSON `ok=true, alreadyInstalled=true`，exit 0）；5 个脚本在 5.1 下 AST parse 全部 0 错误。另加：安装前 `Unblock-File`、`Start-Process -WorkingDirectory` 指向安装器目录（VB-CABLE 需要同目录文件）；HidHideCLI 路径改用 `$env:ProgramFiles / ProgramW6432 / ProgramFiles(x86)` 查找，不再写死 `C:\Program Files`。
- 保留 0.5.1 的随包驱动安装器（33 文件 / 17MB）与 clean-path 解析。

### 全局相对路径审计（不再依赖 D:\google stadia / 安装位置）
- **运行时发现**（`RuntimePaths.Create`）：删除 `DefaultRuntimeDir = D:\google stadia` 作为默认；顺序改为 显式 `--runtime-dir` → `STADIAHUB_RUNTIME_DIR` → `<程序目录>\runtime` → `<程序目录>\..\runtime` → `<程序目录>\..\..\runtime` → `<repo>\runtime` → `<repo>\..\runtime` → 旧的 `D:\google stadia`（仅最后兼容）→ 旧归档路径。`RuntimeDir` 取第一个存在目录。
- 助手路径解析：`RuntimePaths.ResolveAssetPath/AssetPath` 优先 `<程序目录>`，回退 repoRoot/cwd；用于 `hotspot.ps1`、`reset-hotspot-ics.ps1`、`install-drivers.ps1`、`wifi_provision_bridge.py`、`raw_hid_probe.py`、`stadia_battery.py`。`wired_bridge.py` 的 `MODE_FILE/LOG_FILE/server_log` 改为 `STADIAHUB_RUNTIME_DIR` 或脚本相对 `../../`；`WiredBridgeController` 与 `ProvisionController` 传入该环境变量。`wifi_provision_bridge.py` 的 stadiacast 路径改为 env/相对查找，不再写死 D:。`settings.js` 的提示改为“程序目录/同级 runtime”。
- 验证（便携布局模拟）：dist 解压到临时目录，旁边创建 `runtime` junction → 启动 alt server（无 `--runtime-dir`）→ `runtimeRoot=<temp>\StadiaHub-v0.5.2\runtime`、`runtimeAvailable=true`、`installersAvailable=true`、`installersRoot=<app>\runtime\drivers`、`helperAvailable=true`。移除 junction 后目标 `D:\google stadia` 完好。
- 仍未做/限制：`D:\google stadia` 的运行时本体（stadia 接收端/venv/工具）**没有随发行包附带**；`.venv\pyvenv.cfg` 的 `home` 仍指向 `C:\software\miniconda3`（不能直接跨机），完整便携运行时需下一步。代码里旧 `D:\google stadia` 只作为最后的兼容候选；源码树和开发测试脚本仍有 D: 示例路径。详见 `docs/PORTABILITY.md`。

## 0.5.1 — 2026-12-18

### 修复“换一台电脑 → 缺少驱动环境 → 检查并补齐驱动失败”
- 根因（代码/包核对）：
  1. **GitHub v0.5.0 的 zip（1.9MB）没有带任何驱动安装器**，只有 8.5KB 的 `install-drivers.ps1`。`DriverController` 只会在 `RuntimeRoot\drivers\...` 找本机已有的 ViGEmBus/HidHide/VB-CABLE 安装器；新电脑没有 `D:\google stadia` → `installersAvailable=false`、`missingInstallers=[三项]`，`/api/drivers/install` 直接返回 500 “缺少驱动安装器…”，**根本不会弹 UAC**。
  2. **代码里没有下载器**：`install-drivers.ps1` 只会 `Start-Process` 本地安装器，不访问网络。所谓“请求管理员权限后下载失败”其实是“安装器不在包里、也没有下载逻辑”。
  3. UI 在弹确认框前只列了缺失驱动，没有显示 `missingInstallers / error`；按钮写着“确认并请求管理员权限”，容易误以为已进入下载/UAC 流程。
  4. 另一个独立缺口：发行版仍不带 `D:\google stadia` 运行时（703.8MB，其中日志 411.9MB；有效约 292MB；`.venv/pyvenv.cfg` 指向 `C:\software\miniconda3`）。新电脑没有这个目录时，即使补齐驱动，无线接收端/BLE 配网/有线桥接/固件工具也不可用。
- 修复：
  - 把本机 `D:\google stadia\drivers` 的官方安装器原样打包进仓库与发行包：`tools\drivers\installers\{ViGEmBus,VBCABLE,HidHide}`，共 **33 个文件 / 17.0MB**（含 VB-CABLE 全套依赖文件），csproj 自动复制到 `dist\tools\drivers\installers\`。
  - `DriverController` 现在按 **运行期目录 → 随包目录（AppContext.BaseDirectory\tools\drivers\installers）→ 源码目录** 的顺序解析完整安装器集；`HelperPath` 同样优先 RepoRoot、再回退 AppContext.BaseDirectory；启动 elevated script 时新增 `-InstallersRoot`。`install-drivers.ps1` 用 `-InstallersRoot` 定位三个安装器（默认回退 RuntimeRoot\drivers）。
  - 新增 `/api/drivers/status` 字段：`runtimeAvailable`、`installersRoot`；设置页显示“安装器已随包提供，无需联网下载”或“缺少安装器”的明确提示，并在 runtime 缺失时警告“驱动可装，但无线/有线仍需运行期资产”。安装器缺失时不再诱导 UAC，而是弹“无法自动补齐驱动”的原因说明。
- 验证：
  - 干净路径模拟（把 dist 解压到临时目录 + 指定不存在的 `--runtime-dir` + 独立 data-dir 启动 alt server）：`installersAvailable=true`、`helperAvailable=true`、`missingInstallers=[]`、`installersRoot=<temp>\StadiaHub-v0.5.1\tools\drivers\installers`、`runtimeAvailable=false`。→ 新电脑无需下载即可找到三个安装器；本机驱动已就绪，所以 missing 为空。
  - `install-drivers.ps1` PowerShell AST 解析 0 错误；JS `node --check` 通过；`dotnet build` 0 warning/0 error；安装器全部进入构建输出。
  - **未验证**：在真正缺驱动的干净电脑上点完整 UAC → 三个安装器静默安装 → HidHide 白名单 → 重启；这需要另一台机器实测（请把 `%LOCALAPPDATA%\StadiaHub\logs\drivers-install-result.json` 与 `.json.log` 发回）。运行时资产打包仍未做（见 0.5.0/边界），另一台电脑仍需自备 `D:\google stadia`；0.5.1 起界面会明确提示。

## 0.5.0 — 2026-12-18

### 概览主速率改为“实际硬件回报率”（wired_bridge 实时统计）
- 用户要求“这个地方就应该按实际的来，是多少就是多少”：不再让 250Hz 的 Hub 采样率占据主数字。
- 给运行期 `D:\google stadia\tools\stadiacast-125hz\wired_bridge.py` 增加**只读统计**：每收到一份合法 11 字节 HID 报告记录一个间隔，最近 600 个间隔滚动计算，每 0.5s 原子写入 `%LOCALAPPDATA%\StadiaHub\logs\wired-hid-rate.json`（pid/state/observedHz/windowReports/windowMs/median/P95/min/max/total/updatedAt）；不改 HID 读取与 ViGEm 转发路径。备份 `wired_bridge.py.bak-pre-hidstats-20261218`，补丁存 `tools/runtime-patches/wired_bridge_hid_stats.patch`。
- 后端 `WiredBridgeController` 启动 bridge 时下发 `STADIAHUB_WIRED_HID_STATS`；`/api/status.link.wiredBridge.hidRate` 输出实时统计（仅当前 bridge PID、state=reading、3s 内更新才算 live）；新增 `WiredHidRateStatus` 模型。
- 概览：**USB 有线且有实时 bridge 统计时，主卡片标题 = `RAW HID · REPORT RATE`，大数字 = wired_bridge 当前实际收到的 Raw HID 窗口均值**（chip `LIVE`；副标题=窗口份数/时长；下方=中位/P95；sparkline=最近观测序列）；实测口径写明“这是 wired_bridge 实收的 Raw HID 回报率（会随循环/负载变化），不是 XInput 采样率；控制器原始独占直读约 979.5Hz；Hub XInput 采样率 X Hz（上限 250）仅用于画面/3D”。硬件行显示「实时 X Hz（bridge 实收） · 窗口 600 份 / 0.70s · 独占直读 979.5Hz」。
- 无实时 HID 统计（无线/未插 USB/桥接未运行）时，主卡片回退为 `HUB XINPUT SAMPLE RATE · AVG`，并明确标注“当前无实时 Raw HID 统计 / 上限 250Hz / 不是硬件回报率”；硬件行显示“上次独占实测 979.5Hz”并标明非实时。USB 插上并开始读取后，主数字自动切换为实际 Raw HID 回报率。
- 测试：`overview_rate_tests.py` **10 项 PASS**（有线 live：主数字 979.8Hz / LIVE / 实时窗口 600 份 / 不混淆 XInput；无 live：回退 XInput 采样率并标上限 250；0 console error）；`link_ui_tests.py` 56 项、`TelemetryMetricTests` 13 项、`DnsLogCountTests` 16 项通过；bridge stats 写入器离线合成 980.4Hz 验证通过。
- **真机插线验证与两处修正**：
  - 第一次 live 失败：venv `pythonw.exe` 是启动器（Hub 跟踪的 PID），真正写 stats 的是它的子解释器进程；加 `parentPid` 后 live 成功（03:15:43：903.6Hz）。
  - 随后发现把 JSON 同步写在 HID 读循环里会偶发 100–431ms 卡顿，实测掉到 546–700Hz 且 stats 过期导致 live 反复 false；改为独立 daemon writer 线程（HID 循环只记间隔）+ 0.5s 异步写。修复后稳定 live：03:17:38–44 817.5–868.3Hz（max gap 4–8ms）；UI 实际显示 `RAW HID · REPORT RATE` 870.8 → 809.8 → 863.3 → 857.1Hz；窗口 600 份 / 0.70s，中位 1.002ms，P95 2.036ms；硬件行 `实时 857.1 Hz（bridge 实收）… 独占直读 979.5Hz`。截图 `docs/screenshots/overview-actual-rawhid-v050-live.png`。
  - **bridge 实收 ~820–900Hz 低于独占直读 979.5Hz**（Python bridge 循环/系统调度丢报）；主数字现在显示的是这个实际收到值，不是目标/上限；独占直读值作为硬件参考并列显示。若要让实时也接近 980Hz，需优化 bridge 循环（未做）。
- 边界：实时主数字依赖本机运行期 bridge 已打补丁（安装包尚未内置/自动应用）；无线模式没有 Raw HID 连续统计，仍显示带标注的 Hub XInput 采样率；bridge 实收与独占直读的差值已如实标注。

## 0.4.1 — 2026-12-18

### 把“有线 1000Hz 硬件回报率”和“Hub 250Hz XInput 采样率”彻底分开
- 用户质疑：有线手柄标称 1000Hz，为什么概览只显示 ~250Hz？核实：**不是伪造**，但旧标题会误导。
  - **硬件 USB Raw HID**：最近一次独占实测 **979.5Hz**（3918 份 / 4.00s，中位 0.998ms，P95 1.172ms，P99 1.993ms，>5ms 0 次；23:58 测量）。`wired_bridge.py` 确实每收到一份 11 字节 HID 报告就调用一次 `vigem_target_x360_update`。
  - **XInput 虚拟手柄层**：新增只读探针 `tools/verify/XInputRateProbe`。本机 1kHz 轮询时读到 995.5 次/s，但只有 **2139/3982 次**（约 535 个新 `PacketNumber`/s，变化间隔中位 1.00ms、P95 5.00ms）；250Hz 轮询 1000 次，918 次是新包（约 230/s）。→ 通过 XInput 路径不可能稳定显示 1000Hz。
  - **Hub 采样率**：`SettingsService/TelemetryService` 上限写死 250Hz（设置项 30–250），所以概览显示约 230–250Hz；这是 Hub 对 XInput 的采样率，不是手柄硬件回报率。数据仍逐帧实时采样、真实时间戳，不是合成值。
- 界面修正（不再让 250 被当成硬件回报率）：
  - 概览卡片改名 **`HUB XINPUT SAMPLE RATE · AVG`**；chip 显示 `AVG · 设置 250 Hz · 上限 250`；title/“实测口径”明确“不是手柄硬件回报率；USB Raw HID 约 980Hz”。
  - 概览新增 **`硬件 Raw HID 回报率（USB 有线）`** 行：读取 `/api/rawhid/latest`，显示上次独占实测的 Hz/中位/P95/份数/时间；带「去输入实验室实测 →」按钮。该值明确标“上次独占实测”，非连续采样；测量时虚拟手柄暂停数秒。
  - Input Lab 的指标改称 `XINPUT SAMPLE RATE · HUB`，测量口径说明指向 Raw HID 面板才是硬件回报率；Raw HID 的“未确认恢复”提示改为仅在 bridge 原本运行且未确认恢复时提示“若未恢复请到连接中心确认”。
- 新增 `tools/verify/XInputRateProbe`（只读，不写 bridge/receiver）与 `tools/verify/overview_rate_tests.py`（静态页面 + mock API/SSE，**7 项 PASS**：标题/上限/“不是硬件回报率”口径、Raw HID 行、实时采样值、跳转输入实验室、0 console error）；实测记录见 VERIFICATION §1.29，截图 `overview-rate-clarity-v041.png`。未提高采样上限：XInput 层实测仅约 535 新包/s，提高到 1000 只会增加负载而无法还原 1000Hz 原始报告；连续 1000Hz Raw 遥测需改造 bridge/采集链路，未做。

## 0.4.0 — 2026-12-18

### 连接中心重做为 4 步向导（清晰步骤 + 更大更粗的字体）
- 主界面只剩一条主线：**1 保护代理 → 2 启动无线链路 → 3 BLE 配网（仅首次/改密码后）→ 4 完整重启手柄**。顶部动态显示“现在该做什么”，当前步骤高亮；状态仍由 SSE 实时驱动。
- 明确的配网/重启规则写进界面：**BLE 配网成功后必须完整断电重启一次**（长按约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒）；只短按不会可靠进入 Stadia 握手。配网只写 Wi-Fi 凭据，不等于已连接。
- **改热点密码不再需要手动点“修复无线 DNS”**：当热点开启时，保存新名称/密码后自动执行 `configure → reset-ics（UAC 一次）→ hotspot start`；热点关闭时下次「启动无线链路」自动重置。界面随即把第 3 步标成“需要重新配网”，提示“BLE 配网 → 完整断电重启”。
- 删除没有独立价值的按钮与说明：刷新、启用/恢复代理保护、开关热点、启停接收端、停止有线桥接、长段管线/代理/接收端说明与重复 chips。只保留：启动/停止无线链路、BLE 配网、USB 桥接（仅未运行时）、保存热点设置、显示/隐藏密码、握手自检、重置热点服务（UAC，移到「热点设置与排障」折叠区，仅排障用）。
- 字体与排版：Link 页面独立使用微软雅黑 UI + 500 字重正文；副标题 15px、步骤正文 14px/1.75、步骤标题 19px/700、主按钮 15px/700、卡片标题 30px/700；全局最小可见文字 12px；按钮高度 42–46px；2×2 步骤卡片、更多留白与行距，去掉 6–10px 的细密小字。
- 其他：USB 状态收进一条说明；BLE 成功后的返回消息改为完整断电重启指引；热点配置返回消息写清“改密码后必须重新配网 + 完整重启”。
- 验证：新增 `tools/verify/link_ui_tests.py`（静态服务器 + mocked API，不触碰真实热点/手柄）**56 项 PASS**：离线、等待手柄、Wi-Fi 已连但未握手、无线已连接、USB 已连接、直接 BLE 配网、改密码自动 ICS 重置顺序、二次配网、握手自检弹窗、字体审计与无横向溢出；`DnsLogCountTests` 16 项、`TelemetryMetricTests` 13 项保持 PASS；JS `node --check` 通过；截图 `docs/screenshots/link-redesign-v040-*.png`。

## 0.3.2 — 2026-12-18

### 遥测指标口径纠正（真实数据，但旧显示让它看起来“固定”）
- 用户质疑概览长期显示 `250.0 Hz / 4.0 ms / 420 样本 / 0.9 ms` 是假数据。核实：**不是伪造**，数值来自真实 XInput 帧时间戳与页面到达时间；但旧显示有三处误导：
  1. `420 样本` 实际是滚动窗口上限 `SERIES_LIMIT=420`（250Hz 下约 1.68s），到顶后永远显示 420；未标“滚动窗口”，也没显示持续增长的会话帧数 → 看起来固定。
  2. `250.0 Hz` 旧算法是 `1000 / 中位周期(4.0ms)`；中位数忽略偶发长间隔。连接时独立实测：798 帧 / 3.41s ≈ **234.8Hz**，真实均值低于 250.0；`TARGET 250` 是设置值，不是实测。
  3. `4.0ms`、`0.9ms` 各保留 1 位小数且本机稳定；实际 JITTER 0.41–0.54ms、延迟 0.4–0.9ms、P95 2.0ms 在变化。`0.9ms` 是“采样时间戳 → 页面收到”的**单向观测**，不是手柄/游戏端到端延迟。
- 修复：`summarize.rate` 改为窗口内实际平均（`1000 × 间隔数 ÷ 时间跨度`），新增 `medianRate`、`windowMs`；概览标题改为 `TELEMETRY RATE · MEAN`、大数字为实测平均；副标题改「滚动窗口 N 间隔 · 会话 N 帧」，中位/σ 另列；延迟副标题改「采样时间戳 → 本机界面（单向）」；新增可见「实测口径」说明与悬停解释；Input Lab 同步口径；无实时样本时全部 `—` 并清空旧窗口。
- 顺带修复新会话**首帧漏计**（`resetSessionInternal` 后仍对旧 session 对象 `samples += 1` 的 off-by-one）：会话帧数现在与真实帧一一对应。
- 测试：新增 `tools/verify/TelemetryMetricTests.mjs`（13 项 PASS）：偏态间隔 23×4ms+2×20ms 下 medianRate=250.0 但均值 rate=189.4；窗口上限 420 而会话帧数继续增长到 526；断开后 metrics/session 全部清零。原有 16 项 DNS/liveness 断言保持 PASS。

## 0.3.1 — 2026-12-18

### 实时反馈 / 禁止假在线与陈旧数据
- 用户关闭热点后，概览仍显示“无线在线 / 电量 53% / LIVE FEED / 旧输入事件”。根因：stadiacast 的 controller 会话在热点消失后仍保留（`last_seen_s=179s`、`display=input`），ViGEm 虚拟手柄也继续输出全 0 的 XInput 帧；旧 `mode` 只看 `ControllerCount>0`，没有用热点/客户端/心跳新鲜度门控。
- 新增 `ControllerLiveness.IsWirelessLive(receiver, hotspot)`：要求 receiver healthy+running、ControllerCount>0、**hotspot On、clientCount>0** 且 `last_seen_s ≤ 6s`；`IsRealUsbStadia(DeviceObservation)` 要求真实 USB normal 阶段。`ReceiverProbe` 解析 `last_seen_s`。
- `StatusService` 用上述门控：离线时 `controller.connected=false`、`mode=offline`、电量清空、receiver 暴露的 controller/gamepad count 归零、虚拟手柄 present=false；真实有线（DeviceProbe normal + XInput）仍正常显示 wired。
- `TelemetryService` 仅当 wirelessLive 或真实 USB 存在时才采信 XInput；否则输出 idle 帧（connected=false/source=none）。修复“热点关了还 250Hz 采到 0 值幽灵手柄”的问题。
- 前端：`describeConnection` 不再用 `receiver.healthy` 兜底判定无线；断开时清空 event tape / rate windows / history；`LIVE` 标签与 3D stage `LIVE FEED` 切换为 `NO SIGNAL`；事件区显示“手柄未连接 · 无实时输入事件（旧会话数据已清空）”。
- 验证：隔离后端对当前真实 ghost 状态（热点 Off、receiver 仍 controllers=1/last_seen≈179s、ViGEm XInput 仍在）→ `mode=offline, controller=false, battery=null, ctrlCount=0, gamepads=0, virtualPad=false`；`/api/telemetry` → `connected=false, source=none`。新增 9 条 liveness 断言 + 7 条 DNS 断言，共 16 项全部 PASS。

## 0.3.0 — 2026-12-18

### 根治“重启无线链路后手柄 DNS 不再到达接收端”
- 复现与定位（§1.24）：01:15 普通「停止→启动无线链路」后，接收端/热点均正常、手柄回连（.177，ping 通），但 `dns.jsonl` 再无来自手柄的查询；对比 00:56、01:09、01:24 三次成功，全部发生在重启 `icssvc` 之后。根因是 Windows ICS/tethering 的客户端 DNS 状态在链路重启后仍是旧的，单纯重绑热点不够。
- 新增 `HotspotController.ResetIcsAsync` + `POST /api/hotspot/reset-ics`：通过 UAC 提权运行随包分发的 `tools/network/reset-hotspot-ics.ps1`（保留接收端、清热点适配器 DNS、重启 `icssvc`、热点置 Off）；处理 UAC 取消（403）、超时（504）、失败信息。
- 「启动无线链路」新流程：guard → receiver（必要时）→ 等 2.6s → **UAC 重置 ICS** → 启动热点。若 UAC 取消则回退普通启动并明确警告；`hotspot-toggle` 启动与 `receiver-toggle` 在热点已开时同样走 icssvc 重置 + 热点重启。热点面板新增「修复无线 DNS（UAC）」按钮（接收端保持在线、重开热点）。
- 同时合入之前未部署的小修：握手自检按 dns.jsonl 最后一次 `start` 清零并按 192.168.137.x 统计（附零依赖测试 `tools/verify/DnsLogCountTests`，7 项 PASS）；Clearcut 重试/完整断电重启指引写入提示与自检 advice；提示文案更新。
- 更正记录：01:14 的 wired_bridge 未自动恢复是用户 01:14:02 主动点击「停止 USB 有线桥接」触发的预期抑制，不是 auto-heal 故障；手动 Start 后正常。
- **端到端验收**：首次自动执行发现脚本在热点 Off 时因 `192.168.137.1` 不存在而失败（已修：按 Wi-Fi Direct 适配器描述找接口 / 无适配器仍重启 icssvc）；01:29:05 重新停止→启动，自动 UAC 重置成功（receiver PID 41912 未变），01:30:23 `wireless` 再次连通，电量 53%，代理 204/200（§1.25）。

## 0.2.9 — 2026-12-18

### 无线连通后的可靠性修复
- **wired_bridge 自动恢复**：外部脚本/崩溃杀掉 pythonw 后，`WiredBridgeController.GetStatus()` 会在 12s 限频内自动重新拉起（1.2s 延迟），不再出现“插 USB 没反应”；`StopAsync`、Dispose 与 RAW HID 测量期间会抑制自动恢复，手动 Start 恢复。背景：回退测试原 restart 脚本时它杀掉了桥接，导致插 USB 不显示（§1.20）。
- **无线电量接入概览**：`ReceiverProbe` 解析 `controllers.*.session.display.battery_percent`；无线在线时 `StatusService.Controller.BatteryPercent` 回填该值（实测 58%），`overview.js` 的 POWER CELL 显示 `WIRELESS LINK / 无线会话 · 电量来自接收端`，不再 `NO FEED`。
- **握手自检修正**：接收端未传 `--controller-ip` 时 helper 的 `from_controller` 恒为 false，旧自检误报 0 条。现在按 `src=192.168.137.x`（排除主机 .1）统计；隔离后端实测 9 条（最近 00:57:13），不再把已到达的 DNS 查询算成 0。
- **启动顺序对齐原脚本**：前端 receiver 启动后等待 2.6s（DNS sink 绑定 UDP 53）再启动/重绑热点；此前只有 rebind 路径带等待。

## 0.2.8 — 2026-12-18

### 修复重复接收端与点击监听泄漏
- 现象：一次“启动无线链路”后出现 **3 个 stadiacast 主进程**（3 套 dns_sink/sntp 子进程，3 个 UDP 53 绑定）；只有一套能占用 443/8008，其余成为孤儿进程，DNS 日志/诊断被污染。根因是页面重复挂载时 `root.addEventListener('click', …)` 从未在 `cleanup()` 中移除，旧闭包各自的 `busy` 互不共享；同一点击触发多份 `start-wireless`。
- 修复：`link.js` 的点击/提交监听全部登记 unsub 并在 cleanup 移除；同时修复 `firmware.js`、`settings.js` 同样的点击监听泄漏。
- 后端 `ReceiverController` 增加 `SemaphoreSlim _lifecycleGate`，串行化 Start/Stop；并发调用只启动一套接收端，第二次会看到 healthy 直接返回“已经在线”。`StopCoreAsync` 仍清理全部 stadiacast 进程作为兜底。
- 实测：静默冷启动后并发 3 次 `POST /api/receiver/start` → 仅 1 个 `--preset live` 主进程 + 1 dns_sink + 1 sntp_server；UDP 53 只有单个 stadiacast helper + ICS。随后按 receiver→hotspot 顺序重建链路成功，guard=true/TUN=false。

## 0.2.7 — 2026-12-18

### 无线握手自检
- 新增 `GET /api/handshake/diagnose` 与连接中心「握手自检」按钮：只读检查接收端、热点客户端、UDP 53 / TCP 443·80·8008 监听、DNS 重定向探针、`from_controller` 查询数与 controllers；输出分层结论和下一步建议。
- 实测（hotspot On + receiver healthy + client=0）：5 项基础检查 pass、DNS 探针 pass（time.google.com → 192.168.137.1）、3 项等待 warn；结论“热点上没有客户端”；模态框 8 项检查、Console 0 error，截图 `docs/screenshots/handshake-diagnose-v027.png`。
- 在“手动启动接收端且热点已在运行”的分支中自动执行 `hotspotRebind`，避免再次留下 DNS 顺序陷阱；「启动无线链路」已有同样的自动重绑。

### 有线电量真实读数
- 修复“插着 USB 充电但 Hub 电量显示 — / NO FEED”：新增 `WiredBatteryService` + `tools/probe/stadia_battery.py`，经现有 venv 的 libusb 读取 Stadia HID 电量控制报告（与归档 `status_helper.py` 同款），缓存 8 秒、失败 12 秒退避，不阻塞 `/api/status`。
- 实测充电中 `controller.batteryPercent=61`、`charging=true`、首次请求约 690ms、缓存后 5–9ms；概览 POWER CELL 将显示 61% 与 CHARGING。

## 0.2.6 — 2026-12-18

### 配网后“已连 Wi-Fi、未握手”的可诊断状态
- 连接中心新增握手提示：接收端在线、controllers=0 但热点 clientCount>0 时，显示“Wi-Fi 已关联，但接收端还没有收到无线手柄”，并给出准确唤醒步骤（长按 Stadia 约 4 秒关机 → 短按约 1 秒开机 → 等待两次短震动与稳定灯）。
- **修复归档已记录的 DNS 顺序陷阱**：若接收端在热点已开启之后才启动/重启，本机 DNS 正常但热点客户端查询不再到达 helper。新增 `HotspotController.RebindAsync`（`POST /api/hotspot/rebind`）：**只 Stop→Start 热点、不停止接收端**；「启动无线链路」在 receiver+hotspot 均已运行时自动执行重绑；热点卡片新增「重绑热点（修 DNS）」按钮。
- 实测重绑：保持接收端进程不变（healthy=true），热点 Stop→Start 约 11.5 秒，随后客户端自动重连（clientCount 1）；等待手柄唤醒/握手。
- 接收端状态同步改为“Wi-Fi 已关联 N 个客户端 · 等待 Stadia 握手”；`N CTRL · N PAD` 持续显示真实通道计数。
- BLE 配网成功后的 toast 改为明确的关机/开机序列，不再只说“按 Stadia 键唤醒”。
- 真机观察：BLE 配网 UI 显示成功，热点 clientCount=1 且邻居 MAC 属 Google OUI (192.168.137.30 / F0-EF-86-24-1D-1D)；但 stadiacast controllers=0/gamepads=0、DNS 无查询 → 尚未握手。这证明配网与 Wi-Fi 关联成功，不冒充无线输入已通过。

## 0.2.5 — 2026-12-18

### 修正“有线虚拟手柄被误标为无线在线”
- `ReceiverProbe` 现在解析 stadiacast `/_status` 的 `controllers` 与 `gamepads` 对象（v1.4.0 实际返回 `{}` 形式；旧代码只处理数组/数字，导致计数恒为 0）。
- `ReceiverStatus` 新增 `controllerCount` / `gamepadCount`；`link.mode` 仅在接收端 healthy **且 controllers > 0** 时为 `wireless`，不再因为 receiver/hotspot 在运行就把有线桥的 XInput 标成无线。
- 连接中心显示 `N CTRL · N PAD`；接收端在线但 `controllers=0` 时显示“尚未接入无线手柄”。实测用户尝试无线时：hotspot On + receiver healthy + `controllers=0`、`gamepads=0`、hotspot clientCount=0 → mode 正确为 offline/wired，而非“无线在线”。
- 该修复在测试后端与发布目录实测；当前仍未有真实无线手柄接入证据（需要橙灯 BLE 配网/唤醒）。

## 0.2.4 — 2026-12-18

### 实验性固件写入引擎（强门禁，真机写入未验证）
- 新增 `FirmwareWriteService` 与 `GET /api/firmware/flash/status`、`POST /api/firmware/flash`：镜像白名单、零售序列号复述、`acknowledgeNoBackup`、永久解锁时 `acknowledgeIrreversible`，并要求 PnP 已处于 SDP / Flashloader；前端新增仅技术前置通过才可点的「实验性写入…」按钮与多确认弹窗。
- 后台顺序复刻归档 `flash_oneclick.ps1`：`win_sdp_overrun.py`（永久模式显式喂入 REOPEN）→ `stadiatool.py flashloader` → `stadiatool.py flash_firmware` → 等待普通 USB 重启；全程日志/步骤状态可轮询，失败即停不自动重试。
- 安全：普通模式 / 未确认 / 无效序列号等均被后端拒绝；写入中 `/api/app/shutdown` 返回 409，WPF 弹窗拒绝退出，避免写入进程被孤立。
- **尚未完成真机 SDP 写入与回滚验收**；设备当前已被用户拔出（PnP 无 Stadia），因此本轮只验证了门禁与 UI 禁用态，实际解锁/写入/重启路径未执行。归档的一键脚本是唯一流程依据，风险自负。

## 0.2.3 — 2026-12-17

### Raw 17 键补测（Guide / Capture / Assistant）
- XInput 只能暴露 14 个通道；新增 Raw HID 按钮模式，补测 Guide、Capture、Assistant 三个 raw-only 键。
- 输入实验室 → 按键矩阵新增「Guide / Capture / Assistant 补测」面板：暂停有线虚拟手柄约 15 秒，独占读取 USB 原始报告并解码全部 17 个通道；观察到的新通道自动并入本轮逐键验收与报告。
- 探针 `--mode buttons` 的位映射与 `wired_bridge.py` 一致（hat 0–7、sys bits、btn bits）；离线合成报告测试覆盖 10 组全部通过。
- 实验流程：弹出说明 → 倒计时/提示 → 结果弹窗显示 N/17 与 raw-only 命中次数 → 自动恢复 bridge。实测无按键窗口为 0/17、bridge 恢复 true；解码与合并逻辑已验证，**真机按下 Guide/Capture/Assistant 的 raw 命中仍待用户操作验证**。

## 0.2.2 — 2026-12-17

### Raw HID 实测与计量口径
- 输入实验室新增「原始 HID 报告实测」面板：独占读取 USB 原始报告 4 秒，测量真实回报率、中位/P95/P99 间隔与 >5ms 空档数。
- 新增 `GET /api/rawhid/latest`、`POST /api/rawhid/measure`；`tools/probe/raw_hid_probe.py`（venv Python + hidapi）。
- 为解决 HID 共读竞争（曾观测 482–696Hz 不稳定），测量会短暂暂停 Hub 自有 wired bridge（约 5–7 秒），完成后无论成功失败都自动恢复。
- 增加 `idleTailMs` 停滞检测与后端一次自动重试，避免把“前 0.7 秒有报告、后半段停滞”的假低速率（178Hz）当硬件结果。
- **真机实测：~976–981Hz，中位 ~0.999ms，P95 ~1.14ms，P99 ~2.01ms，0 次 >5ms**；Hub 采样率 250Hz 与 SSE 到达率 250Hz 保持独立显示，不混淆口径。
- 截图：`docs/screenshots/lab-rate-v022.png`。

## 0.2.1 — 2026-12-17

### 驱动管理
- 设置页「检查并补齐驱动」：三项已就绪时为纯 no-op（不弹 UAC、不改系统）；缺失时经 UAC 运行 Hub 管理的 `tools/drivers/install-drivers.ps1`，仅补缺失的 ViGEmBus / VB-CABLE / HidHide，并配置 HidHide 白名单 + cloak + 原始 HID 隐藏。
- 新脚本不写自启动、不建桌面快捷方式、不启动 Stadia 进程；结果写入数据目录 `logs/drivers-install-result.json(.log)` 并由状态轮询吸收。
- 新增 `GET /api/drivers/status` 与 `POST /api/drivers/install`（UAC 取消返回 403 且不改系统）。就绪路径已实测；缺失驱动的 UAC 安装路径待新机/专项回归。
- v0.2.1 WPF 实际启动验证：正常窗口 1500×960（未自动最大化）、真机有线在线、`health=0.2.1`、PnP 身份/预检、驱动按钮与 `.toast` 全部通过，Console 0 error；真实截图见 `docs/screenshots/*-v021.png`。

## 0.2.0 — 2026-12-17

### 真机与连接
- **USB 有线桥接纳入 Hub**：App 启动后自动调用 `/api/wired/start`，不再需要旧 VBS 启动脚本；连接中心新增受控开关与状态。
- **崩溃/重启接管**：`wired-bridge.pid` 记录 PID + 启动时间，验证匹配后接管上次遗留桥接；关闭 Hub 清理。
- **虚拟手柄模式生效**：`preferredGamepadMode` 在下一次有线桥/接收端启动时写入 `gamepad_mode.txt`；设置页措辞同步修正。
- 真机验证：HUB 识别实体 Stadia（USB `VID_18D1&PID_9400`，序列号 `99180YCAC5PS7C`）为 XInput slot 0，真实轴值进入 3D/遥测。

### 设备身份与固件预检
- 新增**原生 SetupAPI PnP 设备探测**（不依赖 PowerShell/WMI）：识别 normal / SDP / Flashloader 阶段，解析序列号、友好名；规避本机 `Get-PnpDevice`/CIM 30 秒级阻塞。
- 固件页显示真实设备身份与阶段；`/api/firmware/device` 与 `/api/firmware/preflight` 上线。
- 只读预检合并：镜像 SHA 白名单、PnP 阶段、零售序列号/DVT 检查、三项驱动、四项刷机工具、eFuse 不可逆警告、备份/回滚缺口；后端硬编码 `canWrite=false`，UI `READ-ONLY`。
- 发现并修正归档 wired-only 哈希转写错误（真实值为 `666023c3…07bcfdb3…`）。

### 界面与设置
- 修复 1440p 缩放环境下首次启动被系统自动最大化的问题；初始窗口按工作区 clamp、居中。
- 自定义最大化保留任务栏；最小化/恢复/关闭实测；标题栏拖动交给 WebView2 官方 NonClientRegion（`app-region: drag`）。
- 设置页新增只读「驱动环境」卡片（ViGEmBus / HidHide / VB-CABLE）。

### 验证与文档
- 真机交互：14/17 键覆盖、双扳机 255、左摇杆 ±1、右摇杆至 0.99；raw HID 旁路探针识别出共读竞争，未把不稳定速率当结论。
- 新增架构、API、验证记录、路线、截图与 `docs/screenshots` 真机样例。

## 0.1.0 — 2026-12-17

- 单应用 WPF + WebView2 + 本地引擎骨架；代理共存保护（暂停 TUN + 系统代理）；热点/接收端/BLE 配网编排；Sculta 3D 手柄；输入实验室；固件库只读；打包与文档。
