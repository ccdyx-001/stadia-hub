# 相对路径与换机运行审计（0.5.2）

这台开发机原来的运行时在 `D:\google stadia`；目标是把 **程序、助手脚本、驱动安装器** 都改成“在程序目录/相对位置找”，这样换一台电脑只要把运行时放到程序旁边即可。

## 1. 驱动器安装为什么在 0.5.1 还是失败

**不是路径不是相对的问题（当时安装器已在随包目录），是 PowerShell 5.1 的编码问题：**

- Hub 以 `C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe`（5.1）运行 `tools\drivers\install-drivers.ps1`。
- 0.5.1 编辑该脚本后 **UTF-8 BOM 丢失**。Windows PowerShell 5.1 对无 BOM 的 .ps1 按系统 ANSI（中文 GBK）解码，中文提示字符串被拆成非法 token。
- 本机复现：
  - `At ...install-drivers.ps1:161 char:35 ... Unexpected token '闇€瑕佺鐞嗗憳鏉冮檺...'`
  - `Try statement is missing its Catch or Finally block`
  - `exit=`（未进入脚本；没有 `drivers-install-result.json`，UI 只能等超时）。
- 旧 0.3.1–0.5.0 的脚本原本带 BOM；0.5.1 修改时丢失，这是我引入的回归。`reset-hotspot-ics.ps1` 等也无 BOM，已一并补。
- 修复：所有含非 ASCII 的 `tools/**/*.ps1` 加回 UTF-8 BOM；**Windows PowerShell 5.1 直接执行验证通过**：`exit=0`，结果 `ok=true, alreadyInstalled=true`，日志/JSON 正常写入；5 个脚本 5.1 AST parse 全 0 错误。
- 安装流程加固：`Unblock-File`（解除 MOTW 拦截）、`Start-Process -WorkingDirectory` 指向安装器目录（VB-CABLE 依赖同目录 .sys/.inf）、HidHideCLI 用 `$env:ProgramFiles` 系列变量找，不再写死 `C:\Program Files`。

## 2. 已改成相对/可配置的绝对路径

| 位置 | 之前 | 0.5.2 |
|---|---|---|
| `RuntimePaths.DefaultRuntimeDir` | 写死 `D:\google stadia` 并作为首选 | 删除；按 `--runtime-dir` → `STADIAHUB_RUNTIME_DIR` → `<app>\runtime` → `<app>\..\runtime` → `<app>\..\..\runtime` → `<repo>\runtime` → `<repo>\..\runtime` → 旧 `D:\google stadia`（仅最后兼容）→ 旧归档 查找 |
| 助手脚本路径（hotspot / ICS reset / drivers / BLE / Raw HID / battery） | `RepoRoot\tools\...`（依赖 cwd/启动位置） | `ResolveAssetPath`：`<程序目录>` 优先，再 repoRoot、cwd；`HotspotHelperPath` 同样回退 |
| `wired_bridge.py` 的 `MODE_FILE/LOG_FILE/server_log` | 写死 `D:\google stadia\...` | `STADIAHUB_RUNTIME_DIR`（Hub 传入）或脚本相对 `../../` |
| `wifi_provision_bridge.py` 的 stadiacast 路径 | 先写死 D:，再 repo research | env `STADIAHUB_STADIACAST_EXE` → `STADIAHUB_RUNTIME_DIR\stadiacast\*\stadiacast.exe` → 相对路径（移除 D: 写死） |
| `install-drivers.ps1` 的 HidHideCLI | 写死 `C:\Program Files\...` | `$env:ProgramFiles` / `ProgramW6432` / `ProgramFiles(x86)` 依次查找 |
| `settings.js` 运行期缺失提示 | 写死 `D:\google stadia` | 提示放到程序目录/同级 `runtime`，或 `--runtime-dir` / `STADIAHUB_RUNTIME_DIR` |

## 3. 验证

- **便携布局模拟**：把 `dist\StadiaHub-v0.5.2` 解压到临时目录，在程序目录旁创建 `runtime` junction → 启动 alt server（不传 `--runtime-dir`）：
  - `/api/drivers/status`：`runtimeRoot=<temp>\StadiaHub-v0.5.2\runtime`、`runtimeAvailable=true`、`installersAvailable=true`、`helperAvailable=true`、`installersRoot=<app>\runtime\drivers`。
  - 删除 junction 后 `D:\google stadia\stadiacast` 仍完好（未误删目标）。
- **无 runtime 布局**（0.5.1 曾验证）：dist 解压到临时目录 + `--runtime-dir <不存在>` → `installersAvailable=true`、`helperAvailable=true`、`missingInstallers=[]`、`runtimeAvailable=false`。
- **PowerShell 5.1**：`install-drivers.ps1` 实际执行 no-op 成功；所有 5 个 tools .ps1 parse 0 错误。
- 构建 0 warning/0 error；JS syntax 通过；`overview_rate_tests` 10、`link_ui_tests` 56、`TelemetryMetricTests` 13、`DnsLogCountTests` 16 通过。

## 4. 还没解决（必须知道）

1. **0.5.6 起单包交付（73.5MB；解压 146.6MB）**：`StadiaHub-v0.5.6-win-x64.zip` 已把应用与 `runtime/` 合并（便携 Python 3.13.13、`firmware_lab`、仅 `stadiacast.exe` 的 `stadiacast`、`tools/stadiacast-125hz`）；解压一次即可，不再需要单独的运行时包。应用优先用它，`.venv` 只是旧布局回退。已装 0.5.5 的只需 12.5MB `StadiaHub-v0.5.6-update-win-x64.zip` 覆盖。
2. **单包未含**：`tools/ffmpeg`（165MB，可选音频；0.5.5 起缺它时自动省略 `--mic-device` 仍可启动；需要时放 `ffmpeg.exe` 到 `runtime\tools\ffmpeg\bin`）、`logs`（412MB）、`drivers`（应用已随包）、旧 `.venv`；也没有研究归档。
3. 老运行期脚本（`launcher_125hz.py`、`status_helper.py`、旧 `scripts/*.ps1`）仍有写死 D: 路径；Hub 当前不调用它们，未改。`install-drivers.ps1` 的 HidHide 白名单同时支持 `runtime\python` 与 `.venv`。
4. 真正缺驱动的电脑上完整 UAC → 三个静默安装器 → HidHide 白名单 → 重启流程仍需实测；0.5.2 已修掉 BOM 导致的脚本完全不执行，0.5.3 保留每步退出码日志。
5. **固件写入仍未真机端到端验收**：没有完整 Flash 备份与回滚演练；需按固件页顺序：普通 USB 预检记录序列号 → SDP → 预检 → 显式确认 → 写入。运行时到位后镜像/工具链/哈希都是 pass，但真实写入/重启/回滚需自担风险并回传日志。
6. **无线 code 2**：0.5.4 已实现自动清理残留 stadiacast、端口预检（TCP 443/80/8008、UDP 40000/40001）与占用者提示、stadiacast 错误 detail 透传；0.5.5 进一步确认实际触发为 `--mic-device` 需要 ffmpeg，现在只在该参数同时满足“VB-CABLE 端点 + 运行时 ffmpeg”时传入（否则 `--mic off` 启动，不塞 165MB ffmpeg）。若仍失败，先重启 Windows（驱动生效）并查看 toast 详细原因；IIS 等其它程序占 443 需关闭该程序。
