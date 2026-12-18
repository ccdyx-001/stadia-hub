# 彻底卸载 Stadia Hub

## 一键卸载

1. **先正常关闭 StadiaHub 窗口**（点 X）。正常退出会停止接收端/热点，并恢复共存保护暂停的 Clash TUN 与系统代理。忘记关也没关系：卸载器会先尝试正常关闭，再结束残留进程。
2. 打开安装目录，运行 **`StadiaHubUninstall.exe`**（v0.5.7 起随完整单包/更新包提供）。
3. UAC 点「是」；SmartScreen 提示时选「更多信息 → 仍要运行」。
4. 核对列出的安装目录、数据、驱动、防火墙规则等；按需调整勾选；点 **「开始彻底卸载」** 并在警告框确认。
5. 完成后退出；若提示重启，重启一次让驱动移除生效。
6. 日志：`%TEMP%\StadiaHub-Uninstall.log`。

如果安装目录里卸载器自身/个别文件仍被占用，它会安排在窗口退出 2 秒后 `rmdir` 清理；日志会记录。

## 卸载器清理清单

1. 正常关闭 StadiaHub → 结束残留 `StadiaHub` / `StadiaHub.Server` / `stadiacast` / `wired_bridge` / 相关 Python 进程。
2. 调用包内 `hotspot.ps1 -Action stop` 关闭移动热点；运行 `reset-hotspot-ics.ps1` 重置热点适配器 DNS 并重启 ICS/icssvc。
3. 读 `%LOCALAPPDATA%\StadiaHub\proxy-guard.json`：恢复被修改的系统代理（ProxyEnable/ProxyServer/ProxyOverride）；若 TUN 曾暂停，尝试经 Clash Verge named-pipe 恢复 TUN（失败会提示手动开 TUN）。
4. 自启动/快捷方式/计划任务/防火墙：
   - `HKCU\...\Run` 的 `StadiaHub` 与路径匹配的 Run 值；
   - 桌面/开始菜单/启动文件夹中指向 StadiaHub/stadiacast/google stadia 的快捷方式与启动文件；
   - 名称或动作匹配的计划任务；
   - 名称含 `StadiaHub`/`stadiacast` 或应用路径匹配的 Windows 防火墙规则；
   - `HKCU/HKLM\Software\StadiaHub`（若存在）。
5. HidHide：`--cloak-off`、`--dev-unhide` Stadia 隐藏设备、`--app-unreg` StadiaHub/runtime 白名单。
6. 如勾选“卸载驱动”：HidHide 与 ViGEmBus 用 `msiexec /x {GUID} /qn /norestart`；VB-CABLE 用 `VBCABLE_Setup_x64.exe -u -h`。GUID 动态取自注册表；返回 3010/1641 提示重启。
7. 删除 `%LOCALAPPDATA%\StadiaHub`、`%TEMP%` 下 `stadiacast-*` 等。
8. 可选：删同目录旧版 `StadiaHub-v*` / `StadiaHub-runtime-v*` / `runtime-pack-*` 与 `StadiaHub-*.zip`（默认勾选）。
9. 可选：删旧版外部运行期 `D:\google stadia`（**默认不勾**）。
10. 删除整个安装目录（含 `runtime\`：Python、`firmware_lab` 三张镜像与 stadiatool/sdp/zadig、`stadiacast`、有线桥、驱动安装器、卸载器自身）。

## 勾选项

| 选项 | 默认 | 说明 |
|---|---|---|
| 删除用户数据与日志 | ✅ | `%LOCALAPPDATA%\StadiaHub`（设置、日志、proxy-guard.json） |
| 卸载驱动 ViGEmBus / VB-CABLE / HidHide | ✅ 检测到时 | **系统级共享驱动**，可能被其它软件使用。如共用请取消；取消后仍清除 HidHide 对 Stadia 的隐藏/白名单 |
| 清理自启动/快捷方式/计划任务/防火墙 | ✅ | 即使从未开启开机启动也会扫描清理残留 |
| 关闭热点/重置 ICS/恢复代理 TUN | ✅ | 只恢复 StadiaHub 改动前的状态，不改你的 WLAN/代理节点 |
| 同时删除同目录旧版与 zip | ✅ | 仅删安装目录同级匹配项，不动其它位置 |
| 删除 `D:\google stadia` | ❌ | 旧版外部运行期；确认没有别的 Stadia 工具使用再勾 |

## 不会被“变没”的（如实说明）

1. **手柄里已刷入的固件**：不是 Windows 文件，卸载器不会恢复。想回原厂请在卸载**之前**用固件工坊刷「原厂固件」（真机写入仍是实验性、无完整备份）。
2. **Windows 移动热点配置（SSID/密码）**：属于系统设置；卸载器会关闭热点并重置 ICS/DNS，但不会删除热点名称/密码；可在 Windows 设置里修改/重置。
3. **驱动卸载后的重启**：按提示重启，否则驱动可能未彻底退出。
4. **你手动复制到其它位置的文件/zip**：只删安装目录、同级匹配项（勾选时）与 `D:\google stadia`（勾选时）；旧 GitHub release 资产不会自动删。
5. **Windows 自己的记录**：事件日志、Prefetch、MUI 缓存、还原点等系统审计数据不主动清理。

## 手动兜底

1. 正常关闭 StadiaHub；必要时 `taskkill /IM StadiaHub.exe /F`、`taskkill /IM stadiacast.exe /F`。
2. 设置 → 应用卸载 ViGEmBus / HidHide / VBCABLE；管理员 PowerShell：
   - `msiexec /x '{HidHide-GUID}' /qn /norestart`
   - `& 'C:\Program Files\VB\CABLE\VBCABLE_Setup_x64.exe' -u -h`
   - `msiexec /x '{ViGEmBus-GUID}' /qn /norestart`
   （GUID 以本机注册表 Uninstall 项为准）
3. 删 `%LOCALAPPDATA%\StadiaHub`、安装目录、`HKCU Run\StadiaHub`、防火墙 `StadiaHub Handshake*` / `stadiacast` 规则。
4. 在 Clash Verge 确认 TUN；在 Windows 设置关闭移动热点。

## 验证与边界

- WinPS 5.1 解析 0 错；`-DryRun` 正确识别 3 驱动 / 14 防火墙规则 / 6 HidHide 白名单 / 1 隐藏设备 / 388MB 数据；`-FilesOnlyTest` 在 %TEMP% 沙箱删除模拟安装目录与数据成功；`-TestUi` 表单冒烟正常；真实解压 0.5.7 单包后推导安装目录正确、version=0.5.7、receiver 可启动。
- **未在开发机执行真实卸载**（会拆掉本机驱动/运行环境）；真实一键卸载、驱动静默移除、代理/TUN 恢复与重启路径需另一台电脑实测并回传 `%TEMP%\StadiaHub-Uninstall.log`。
