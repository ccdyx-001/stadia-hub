# Windows 移动热点 + Clash Verge TUN 共存问题研究报告

- **日期**：2026-12-17（本报告主要依据 22:13–22:40 +08:00 的只读快照、日志与源码核对）
- **机器/环境**：`DESKTOP-OIFKLLT`，Windows 11；Intel Wi‑Fi 6E AX211；`WLAN` = `home-WiFi-5G`；Windows 移动热点 SSID `CCDYX`（5 GHz / WPA2）
- **代理**：Clash Verge 2.4.3；`verge-mihomo.exe`（内核 v1.19.15，Go 1.25.3，构建时间 2025-10-14）；混合端口 7897；系统代理与 TUN 当前由 Clash Verge 管理
- **范围**：只读分析。本报告的只读检查没有修改网络设置、Clash 配置、热点、进程、注册表或防火墙；文中标注“实验/命令”的内容是给主工程师在受控窗口执行的候选操作，**除明确写出的只读观测外均未由本报告执行**。日志中的节点名、机场名、订阅 URL、凭据均已省略；本报告不包含任何代理节点密码或订阅链接。

---

## 0. 结论摘要（先看这一节）

1. **这是 TUN 与 Windows 移动热点 / ICS / Wi‑Fi Direct 的交互问题，而不是“移动热点单独必然让所有流量断网”。** 22:20 的只读快照中，**TUN Off + 热点 On + 系统代理 On** 时：直连 Baidu 200，显式代理 Baidu 200、Google `generate_204` 204。主工程师 22:20–22:32 的受控测试也显示该状态下代理/直连大多可用。**TUN 是使故障出现的关键共因**：12/16 历史实验和今天的受控测试都显示，TUN 开启且热点开启时出现大量直连/代理超时；关闭热点可恢复 TUN。反之，**只停 stadiacast 不停热点不恢复**，所以 443 占用不是“所有代理超时”的根因。
2. **今天观察到的并不是“100% 每个目的地都超时”，而是随目标、节点、时刻和状态切换而变化的超时/部分可用**：22:22 TUN+热点同时在线时，直连 Google（经 TUN）返回 204、`223.5.5.5` 返回 404，但直连 Baidu 超时/空响应、显式代理 Baidu 超时；同一时刻显式代理 Google 返回 204。因此后续实验必须**固定一个已验证的代理节点**，同时记录直连、显式代理、系统代理和日志，不能只用单次 “curl 某个站” 下结论。
3. **根因尚未钉死到单一内核层**。目前证据最支持的是：**TUN 的默认路由/NLA Internet 身份与 ICS/Wi‑Fi Direct 的多宿主状态叠加，触发 ICS/网络策略重配置、WFP 事务延迟或出站路径异常**，而不仅是 DNS 或 443。重要证据：
   - TUN 开启时 `GetInternetConnectionProfile()` 返回 **Meta**（主工程师观测）；用 Meta profile 调 `CreateFromConnectionProfile()`/`StartTetheringAsync` 失败，必须传入物理 `WLAN` profile 才能开启热点。`Get-NetConnectionProfile` 中 Meta 是 `Public`、WLAN 是 `Private`。
   - WFP Operational 中 14 条 **1030 Transaction Watchdog Timeout** 与 TUN/热点启停高度对齐（22:13:59、22:15:45、22:17:38、22:21:09/10、22:23:21/23/25、22:25:28/59、22:32:23/31/38、22:36:40），Owning Process 4172 是承载 **BFE + mpssvc** 的 `svchost`，阈值 500 ms，实际事务 500–2610 ms。事件本身说明“可能造成临时网络中断”，但它是 BFE 现象，**不是** Clash 的 strict-route 过滤器（当前 `strict-route:false`，源码中此路径不会安装 WFP 过滤器）。
   - TUN 的 `auto-detect-interface` monitor 日志在 22:13:56、22:21:06、22:23:20、22:25:57 均显示 **`=> WLAN`**，没有一次显示选中 Meta 或 Wi‑Fi Direct。因此“monitor 直接把 Meta 当出口”这一简单假说**目前没有证据**，但还不能排除按目的地选路/绑定失败或 Windows 内部路由行为。
4. **时间顺序也指向热点启动后的交互**：22:13:56 TUN 启动（热点尚未启动），22:15:44 Wi‑Fi Direct 热点才启动（WLAN AutoConfig 8001/8005/8006）；日志中 `dial` 失败条目从 22:14 的 11 条升至 22:16 的 632 条（含重试/重复，不是独立连接数）。22:17:33 关 TUN 后，22:20 实测恢复；22:21:06 再开 TUN 后超时又出现。今天没有一次成功的“TUN + Windows 热点稳定运行”样本。
5. **当前最稳妥的即时方案**：**关闭 TUN，保留系统代理设置（7897）和热点**。22:20 的只读快照已确认在系统代理开启的状态下，直连 Baidu 与显式走 7897 的 Baidu/Google 可用；系统代理下的浏览器/应用路径还需按第 5 节验收，但这是目前最少改动、可立即尝试的方向。它只覆盖遵守 Windows 系统代理的应用/浏览器；不覆盖 UDP、不读系统代理的 CLI/服务/游戏/自研程序。要“全流量 TUN + 无线手柄”仍然需要下面的 TUN 调优或替代网络路径。
6. **推荐的主攻方向**：
   - **先做 TUN 调优的针对性实验**：`tun.route-address` 用 `0.0.0.0/1 + 128.0.0.0/1` 替代 Meta 的 `0.0.0.0/0`（让 WLAN 仍是系统唯一默认路由）、同时关闭 IPv6；以及 `interface-name: WLAN` + `auto-detect-interface:false`（需配 debug 日志验证）。若这样能让 TUN+热点工作，这是成本最低的真实共存方案。
   - **结构性最干净的路径**：不用 Windows 移动热点，改用**独立 5 GHz AP/路由器**，仅对控制器下发 PC 的局域网 IP 为 DNS（OpenWrt/dnsmasq、支持按客户端 DHCP DNS 的路由器或旅行路由器）。这样完全绕开 ICS/Wi‑Fi Direct，TUN 可保持开启；代价是硬件/路由器配置/重新给手柄配网。
   - **Ethernet uplink + Windows 热点** 是极有价值的判别实验（消除 AX211 STA+AP 同射频、消除 WLAN/Meta/WFD 多默认路由歧义）；如果它成功，可继续用 Windows 热点；如果仍失败，则问题在 ICS/TUN 而非 Wi‑Fi 射频。
7. **443 是独立问题**：停 stadiacast 不修代理超时，但 stadiacast 的 `0.0.0.0:443` 确实会挡住 Steam++ 等本地 443 服务。`--bind 192.168.137.1` 可缩小监听范围，但 1.4.0 源码中 **`--bind` 不控制 DNS/SNTP 子进程**（它们仍是 `0.0.0.0:53`/`123`），且会让 `/_shutdown` 的 loopback 限制失效风险；需要单独验证。

---

## 1. 已确认事实与证据

### 1.1 版本、配置与当前运行态

- Clash Verge `clash-verge.exe` 文件版本 2.4.3；`verge-mihomo.exe` 文件版本资源为空，但从二进制构建信息提取到：
  - `v1.19.15`
  - `go1.25.3`
  - `vcs.revision=c5fe3670eff8ac030702959099505522aa7c0caa`
  - `vcs.time=2025-10-14T17:35:29Z`
  - Clash Verge 2.4.3 发布说明同样写明 “Upgraded Mihomo(Meta) core to v1.19.15”（<https://clashvergerev.com/en/releases/v2.4.3>）。
- 22:17:34 生成的 `%APPDATA%\io.github.clash-verge-rev.clash-verge-rev\clash-verge.yaml` 中 TUN/DNS 相关有效内容（无凭据）：

  ```yaml
  ipv6: true
  dns:
    enable: true
    ipv6: false
    enhanced-mode: fake-ip
    fake-ip-range: 198.18.0.1/16
    respect-rules: true
    proxy-server-nameserver:
      - https://dns.alidns.com/dns-query#DIRECT
      - https://doh.pub/dns-query#DIRECT
    nameserver:
      - https://dns.alidns.com/dns-query#DIRECT
      - https://doh.pub/dns-query#DIRECT
    fallback:
      - 1.1.1.1
      - 8.8.8.8
    fallback-filter:
      geoip: true
      geosite: [gfw]
      domain: [+.google.com, +.facebook.com, +.youtube.com]
  tcp-concurrent: true
  tun:
    enable: false
    stack: gvisor
    auto-route: true
    strict-route: false
    auto-detect-interface: true
    dns-hijack: [any:53]
  ```

  注意：`verge.yaml` 中 `enable_dns_settings: false`，因此 `dns_config.yaml` **不是**当前生效的 DNS 配置；上面这段是生成后的有效值。生成配置未设置 `dns.listen`，所以 Clash 没有本地 53 监听；TUN 通过给 Meta 网卡设置 DNS `198.18.0.2` 接管解析。
- `verge.yaml` 在 22:20 时 `enable_tun_mode: false`、`enable_system_proxy: true`。
- **运行态与文件布尔值可能不一致**：22:21:08 服务日志已出现 TUN 启动且 22:22:18 `Meta` 已存在，但 22:22:50 读文件仍是 `enable_tun_mode: false`/`tun.enable: false`（mtime 22:17）；主工程师确认是通过 Mihomo PATCH 临时启用 TUN。因此**判断 TUN 是否开启要看 `Get-NetAdapter/Get-NetRoute` 和服务日志，不能只看 verge.yaml/clash-verge.yaml**。
- 当前 launch 脚本（`D:\google stadia\scripts\start-stadiaremote-启动.vbs`、`restart-stadiaremote-重启.vbs`）使用 `--preset live --advertise-ip 192.168.137.1 --dns-upstream 192.168.10.1 --gamepad vigem` 等参数，**没有** `--bind` 或 `--http-ports`，即默认 `0.0.0.0:443,80,8008` 与 DNS 子进程 `0.0.0.0:53`。

### 1.2 本次只读快照的时间线

| 时间（+08:00） | 事实 | 来源 |
|---|---|---|
| 2026-12-16（历史） | 热点 On + TUN On + stadiacast 运行：直连/显式代理 Google、Baidu 均 TLS 超时；只停止 stadiacast（热点仍 On）仍全部超时；再停止 Windows 热点后，直连 Google 204、显式代理 Google 204、Baidu 200 | 归档 `0.0.1/docs/07-代理冲突根因与应急停用记录.md`、`docs/evidence/proxy-incident-2026-12-16.json` |
| 22:13:56–57 | TUN 启动：`Meta(198.18.0.1/30, fdfe:dcba:9876::1/126)`，MTU 9000，auto route true，gVisor；`[TUN] default interface changed by monitor, => WLAN` | 服务日志 |
| 22:15:44 | Wi‑Fi Direct 热点开始：WLAN AutoConfig 8005/8001/8006，`WFD_GROUP_OWNER_PROFILE`，SSID `CCDYX`，BSS 802.11ax/WPA2 | 系统日志 WLAN-AutoConfig/Operational |
| 22:15:45 | WFP 1030 Transaction Watchdog Timeout，PID 4172（BFE/mpssvc），txn 1343 ms，阈值 500 ms | WFP/Operational |
| 22:14 → 22:16 | 服务日志 `dial` 失败条目 11 → 632（含重试/重复，不是连接数）；同期大量 DIRECT 与节点端点 `i/o timeout` | 服务日志聚合；节点名省略 |
| 22:17:33–36 | 关闭 TUN（Config applied）；22:17:38 又一条 WFP 1030 | 应用日志 + WFP |
| 22:19:44–22:20:27 | **TUN Off，热点 On**：WinRT `state=On, 5GHz, WPA2, clientCount=0`；WLAN `192.168.10.96/24`，Wi‑Fi Direct #2 `192.168.137.1/24`；系统代理 `ProxyEnable=1, ProxyServer=127.0.0.1:7897`。22:20 实测：直连 Baidu 200；显式代理 Baidu 200、Google `generate_204` 204；`Get-DnsClientServerAddress` 中 WLAN DNS 为 `192.168.10.1`（无 Meta） | 本次只读命令 |
| 22:21:06–08 | TUN 再次启动；monitor `=> WLAN`；22:21:09/10 WFP 1030 | 服务日志 + WFP |
| 22:22:18–31 | **TUN On + 热点 On** 快照（见 1.3）；DNS 返回 fake IP；直连 Google 204、`223.5.5.5` 404 可通，直连 Baidu 空响应/HTTPS 超时，显式代理 Google 204 可通、显式代理 Baidu 超时；服务日志继续出现 DIRECT 与代理端点超时 | 本次只读命令 + 服务日志 |
| 22:23:20–22:25:59 | monitor 再次报告 WLAN；WFP 1030 继续出现 | 服务日志 + WFP |
| 22:32:23 | WLAN AutoConfig 8003：Wi‑Fi Direct #2 断开，热点被关闭；22:32:23/31/38 有 WFP 1030 | 系统日志 |
| 22:39–22:40 | 收尾快照：Meta 适配器消失，热点 Off，仅 WLAN 默认路由；无 TUN 运行态 | 本次只读命令 |

主工程师 22:20–22:32 的受控测试（转述，不在本报告重复执行）：通过 Mihomo PATCH 在热点 On 时启用 TUN，出现大量国内域名/Microsoft 域名的 `dial DIRECT ... i/o timeout`，但部分 curl 仍可通；TUN Off + 热点 On 时显式代理 Google/GitHub/Baidu 与直连国内站点大多可用；`interface-name` + `auto-detect-interface:false` 的尝试出现“Baidu 直连可通、Google 代理失败”，结果不确定。这些结果与上面的时间线一致：**故障是路径/目标/时刻相关的，不能视为所有流量绝对中断**。

### 1.3 TUN 开启时的路由、DNS 与接口（22:22 快照）

| 接口 | ifIndex | IP / 配置 | IPv4 默认路由 | 接口 metric | 备注 |
|---|---:|---|---|---:|---|
| WLAN（AX211） | 5 | `192.168.10.96/24`，网关/DNS `192.168.10.1` | `0.0.0.0/0 via 192.168.10.1`，route metric 0 | 35 | 可见公网 IPv6 地址与 `::/0` via `fe80::...` |
| 本地连接* 10（Wi‑Fi Direct #2） | 20 | `192.168.137.1/24` | **无默认路由** | 25 | Up，0 bps；802.11，非 `IfTypePropVirtual` |
| Meta（Wintun） | 44 | `198.18.0.1/30`；DNS `198.18.0.2`、`fdfe:dcba:9876::2` | `0.0.0.0/0 via 198.18.0.2`，route metric 0 | null / 0（强制） | IPv6 `::/0 via fdfe:dcba:9876::2`；MTU 9000；IPv6 默认比 WLAN 更优 |

- `Get-NetRoute -AddressFamily IPv4` 当时只有两条 `0.0.0.0/0`：Meta（metric 0）和 WLAN（route 0 + interface 35）。这条双默认路由状态是后续“半默认路由”实验的依据。
- 22:22:31 `Resolve-DnsName -DnsOnly`：`www.google.com → 198.18.0.12`、`www.baidu.com → 198.18.0.13`、`api.ip.sb → 198.18.0.23`：**fake-IP DNS 本身能工作**，所以不能把全部超时归因于“DNS 完全无法解析”。但 DNS 路径仍可能是间歇/局部问题（22:21 日志有 `dns resolve failed`，`fallback` 里的 `1.1.1.1/8.8.8.8` 在 `respect-rules:true` 下没有 `#DIRECT`，日志显示走代理组查询，见 1.5）。
- `Get-NetConnectionProfile`：Meta = `Public`，IPv4/IPv6 connectivity 均 `LocalNetwork`；WLAN = `Private`、`Internet`。主工程师另测到 TUN 开启时 WinRT `GetInternetConnectionProfile()` 返回 `Meta`；用 Meta profile 建 Tethering 管理器失败，传入 `home-WiFi-5G` 的物理 WLAN profile 才成功。这是 NLA/ICS 侧最值得注意的事实。
- 服务日志中 `[TUN] default interface changed by monitor, => WLAN` 出现在 22:13:56、22:21:06、22:23:20、22:25:57；**没有** `=> Meta`、`=> 本地连接* 10` 或 `default interface lost` 的记录。注意 monitor 只在变化时打印，不能单凭日志证明每个连接的最终出口。

### 1.4 防火墙/服务/事件事实

- `SharedAccess`（ICS）与 `icssvc`（Windows 移动热点服务）均 Running；`SharedAccess\Parameters\ScopeAddress=192.168.137.1`；热点由 Wi‑Fi Direct #2 承载。
- Windows 防火墙三个 profile（Domain/Private/Public）均 Enabled；Public 策略为 `BlockInbound, AllowOutbound`。**当前 `C:\software\Clash Verge\verge-mihomo.exe` 没有专用的入站或出站放行规则**；只有旧的另一个 mihomo 路径（`%LOCALAPPDATA%\Programs\maomaoyunapp\...\mihomo-windows-386.exe`）两条入站规则，以及 `stadiacast.exe` 的两条入站 Private/Public 规则。没有发现匹配 mihomo/clash/stadiacast 的出站 Block 规则。
- 最近 40 分钟 Security 日志没有 5152/5157（WFP 阻止审计）事件；FirewallDiagnostics 日志 0 条。即**没有直接证据显示 Windows 防火墙丢弃了 Mihomo 出站包**；但这不等于已排除 WFP 层交互（见 1.3 WFP 事件与第 2 节）。
- WFP Operational 1030（22:00 后共 14 条）：ProcessId 全为 4172；该 PID 同时承载 `BFE` 与 `mpssvc`；WatchdogTimeout=500 ms，TxnTime 500–2610 ms，CommitTime 63–360 ms。事件文本为：“The filtering engine has exceeded the configured threshold to process a transaction. This could indicate a suboptimal policy configuration that may cause temporary network outages.”（微软 Q&A 也把它与实际网络中断联系起来：<https://learn.microsoft.com/en-us/answers/questions/1051969/getting-lots-of-transaction-watchdog-timeouts>。）它与每次 TUN/热点/网络策略变更同步，但**Owning Process 是 BFE 本身，不是 verge-mihomo，也不是第三方 WFP callout**；它可能是共因/后果/伴随现象，尚不能当作根因证明。
- 22:22 直连 Baidu 得到 `Empty reply from server`、直连 Google 204、直连 `223.5.5.5` 404；22:22:57 日志又有 `cn.bing.com`/Microsoft 的 IPv4+IPv6 超时。可见失败并非单一“全断”模式，排除/定位时应按目的地与路径区分。

### 1.5 从 v1.19.15 源码确认的机制（不是猜测）

以下源码均已在本机解包 `MetaCubeX/mihomo` **v1.19.15** 与 `MetaCubeX/sing-tun` **v0.4.8** 核对，链接为对应版本文件：

| 机制 | 源码事实 | 对本问题的含义 |
|---|---|---|
| TUN 支持的键 | `config.go` 的 `RawTun` 定义；`constant/tun.go` 的 `StackTypeMapping` 只有 `gvisor`/`system`/`mixed`。**v1.19.15 没有 `mips`、没有 `lwip`、没有 `dns-mode`** | 不要照抄当前主分支文档里的 `mips`/`dns-mode` 到本机；当前用 `gvisor` 是合法的。 |
| Windows auto-route | `sing-tun/tun_windows.go`：`auto-route` 时对每个 `BuildAutoRouteRanges` 结果 `AddRoute(range, gateway, 0)`；Windows 的 `autoRouteUseSubRanges` 为 false（仅 Darwin true），默认就是 `0.0.0.0/0` 与 `::/0`；随后强制 `UseAutomaticMetric=false, Metric=0` | 直接解释 22:22 的两条 0.0.0.0/0 与 Meta metric 0；也说明“半默认路由”只能主动用 `route-address` 才会出现。 |
| strict-route | `tun_windows.go` 的 WFP 代码块只在 `AutoRoute && StrictRoute` 时执行；当前 `strict-route:false` | 当前 TUN 没有安装 Mihomo 的 WFP block/permit 过滤器；WFP 1030 不能归因于 strict-route。**不要用 `strict-route:true` 作修复尝试**（只会增加过滤器与故障面）。 |
| auto-route 的 DNS | `tun_windows.go`：AutoRoute 且未禁用 DNS hijack 时，给 Meta 设置 DNS 为 TUN 网关地址（本次为 198.18.0.2 / fdfe:...::2） | 与快照一致；DNS 先进入 TUN，再由内部 DNS 处理，不是系统直接问 WLAN DNS。 |
| auto-detect-interface 选路 | `listener/sing_tun/server.go` 的 `cDialerInterfaceFinder`：先 `iface.ResolveInterfaceByAddr(destination)`（按本机接口的**直连子网前缀**做最长匹配），否则用 `defaultInterfaceMonitor.DefaultInterface()`；若选中名字等于 TUN 名会警告并退回 unspecified 地址重试。`component/dialer/dialer.go` 若 `DefaultInterface` 为空才调用 finder；`hub/route/configs.go` 把顶层 `interface-name` 写入 `dialer.DefaultInterface`。 | 对公网目标通常是 WLAN；对 `192.168.137.x` 会选 Wi‑Fi Direct #2；对 TUN 网段会避开 TUN。顶层 `interface-name` 会优先于自动探测；官方文档也建议多出口手动指定（`auto-detect-interface` 与 `interface-name` 冲突）。 |
| Windows default-interface monitor | `sing-tun/monitor_windows.go`：遍历 IPv4 默认路由，跳过 `IfTypePropVirtual`/loopback 和 ZeroTier 伪造网关，按 `route.Metric + interface.Metric` 取最小；`Get-NetAdapter` 显示 Wi‑Fi Direct #2 的 ifType 是 Native 802.11（不是 PropVirtual），因此理论上若 WFD 出现默认路由且 metric 更低，monitor 可以选它。 | 需看 monitor 日志/调试日志验证；目前日志都是 WLAN。WFD metric 25 < WLAN 35，所以“WFD 若短暂拿到默认路由”仍是可测风险点，但 22:22 路由表中 WFD 没有默认路由。 |
| route-exclude-address | `sing-tun/tun_rules.go` 的 `BuildAutoRouteRanges`：若提供 `route-exclude-address`，从 auto-route 范围中 `RemovePrefix` 后再装路由；Windows 上会把 `0.0.0.0/0` 拆成多个避开这些 CIDR 的更具体路由。 | Windows 上可用；可排除 `192.168.137.0/24`、局域网和代理节点 IP。**不要排除 `198.18.0.0/15` 或 TUN 的 `/30` 地址**（会破坏 fake-IP/TUN 自身）。拆分路由会增加路由条数，需观察 WFP/事务影响。 |
| include/exclude-interface | `sing-tun` v0.4.8 中这两个选项只在 Linux 的 auto-redirect 实现中被消费；Windows 路径没有使用。 | **不能把 `tun.include-interface`/`exclude-interface` 当作 Windows 上的出口/热点隔离修复。** |
| 系统代理与 TUN | Clash Verge 生成 `mixed-port: 7897` 与 TUN 可以同时开启；TUN 通过虚拟网卡截流量，系统代理让应用把 HTTP 请求送到 127.0.0.1:7897；两者不是自动互斥，但有些历史 issue 报告同时开启更易出问题。 | 当前配置同时开了系统代理和 TUN（主工程师 PATCH 启用 TUN），应在一轮干净实验中单独验证 `system proxy off`，不要同时改动多个变量。 |
| DNS 回退 | 当前 `respect-rules: true`、`nameserver` 带 `#DIRECT`，但 `fallback` 的 `1.1.1.1`/`8.8.8.8` 没有 `#DIRECT`；按 Mihomo 规则，DNS 连接遵守路由规则，日志确实显示 `mihomo --> 1.1.1.1:53/8.8.8.8:53 match ... using <代理组>`。 | 这不是 TUN 全断的根因，但会让 fallback DNS 依赖代理健康，增加超时噪声。属于可做的配置卫生项，需单独验证。 |

**关于官方文档版本**：当前主分支 TUN 文档（<https://wiki.metacubex.one/config/inbound/tun/>）已有 `mips`、`dns-mode` 等较新选项；它们**不属于 v1.19.15**。本报告的“精确支持键”以上面的 v1.19.15 源码为准。

---

## 2. 机制分析：事实、假设与判别

> 结论先行：**没有足够证据把根因钉死在某一层**。下面按证据强度排序；“已排除”仅指排除其为唯一原因，不代表它对控制器问题无关。

### H1（最支持）TUN 默认路由/NLA Internet 身份 + ICS/Wi‑Fi Direct 重配置冲突

**事实支撑**

- TUN 开启时存在两个默认路由（Meta metric 0、WLAN 35）；Meta 是 NLA 眼中的 `GetInternetConnectionProfile()`，且网络类别为 Public；WLAN 是 Private/Internet。主工程师已观测到 WinRT 用 Meta profile 开热点失败、物理 WLAN profile 才成功。
- 每次 TUN/热点启停都紧邻 WFP 1030；22:15:44 热点启动后，22:16 日志 dial 失败暴增；关闭热点后 TUN 恢复。
- TUN Off + 热点 On 不出现全断；TUN On + 热点 Off 过去可用（12/16 恢复后）。这符合“TUN 让 Windows 看到错误的 Internet 接口/路由，而 ICS/热点启动时对该状态做 NAT/策略绑定”的交互，而不是单纯 Wi‑Fi 驱动坏了。
- 当前 TUN 版本在 `strict-route:false` 下不安装自己的 WFP 过滤器；WFP 1030 的拥有者是 BFE，符合“系统网络策略事务被拖慢”的旁证。

**尚未证明的地方**

- 没有拿到 **ICS 实际选中的 public/private interface** 证据（`HNetCfg.HNetShare` COM 读取在本报告普通权限下返回 E_ACCESSDENIED；需要主工程师用管理员或 GUI 查看）。NLA 返回 Meta 不等于 ICS NAT 必然绑定 Meta。
- TUN 单独开启时 Meta 同样是优先默认路由（12/16 关闭热点后 TUN 可工作的历史结果、以及源码/tun 路由行为都指向这一点）；所以“Meta 是默认路由”本身不足以导致故障，必须有热点的 ICS/WFD 状态叠加。
- WFP 1030 可能只是网络适配器/策略增删的**结果**；且事件是短时（事务 0.5–2.6 s），不能单独解释几十分钟持续超时。

**如何判别/利用**

- 读取 ICS 共享绑定（见 §3.4）。若 public 是 Meta 而非 WLAN，H1 大幅增强；若是 WLAN，仍可能是 NLA/WFP 重配置，但“绑定错接口”被排除。
- **半默认路由实验**：把 TUN 的 `0.0.0.0/0` 改为 `0.0.0.0/1 + 128.0.0.0/1`，并关闭 IPv6。若 `GetInternetConnectionProfile()` 恢复为 WLAN/热点恢复正常，直接支持 H1 并给出低风险修复。
- 等待 60–120 s 无新 WFP 事件后重测，若仍失败，WFP 短时超时不是充分原因；若恢复只出现在事件平息后，支持 H1/WFP。

### H2（有道理但当前反证多）出口接口/绑定错误（auto-detect、IP_UNICAST_IF、ICS 下路由选择）

**事实支撑**

- 源码里 `auto-detect-interface` 会先按目的地址匹配本机直连子网，再回退到 monitor 的默认接口；`interface-name` 会绕过 finder。出站绑定用的是 Windows `IP_UNICAST_IF` / `IPV6_UNICAST_IF`。
- Wi‑Fi Direct #2 的 interface metric 是 25，低于 WLAN 35；若某时刻它获得了默认路由，Windows 监控器/路由可能偏向它；WFD 的 ifType 是 802.11，不会被 monitor 的虚拟类型过滤掉。
- 主工程师测试 `interface-name`+`auto-detect-interface:false` 后，Baidu 直连可通而 Google 代理失败；如果显式绑定确实生效，说明代理失败可能有另外的原因（节点不可达、代理服务器 IP 路由、DNS），也说明“自动选错接口”不是唯一解释。

**反证/限制**

- 所有观测到的 monitor 日志是 `=> WLAN`，没有 WFD/Meta。
- 22:22 路由表里 WFD 没有默认路由；WLAN 仍是正常物理网关。
- `interface-name` 改动后 Baidu 直连立即好转，说明固定 WLAN 可能有部分帮助，但还不足以让代理路径稳定。

**如何判别**

- 把 core 日志调到 `debug`（Mihomo 源码中有 `[TUN] Auto detect interface for <IP> --> <name>` 调试行），对同一目标/节点抓 `same name with tun`、`empty name`、`failed`。若出现非 WLAN，H2 确认；若全部 WLAN，这层被排除。
- `curl --interface 192.168.10.96` 与普通请求对比；`pktmon`/Wireshark 看 SYN 是否从 WLAN 发往代理 IP、是否收到 SYN‑ACK。
- 固定节点后重跑 lead 的 `interface-name` 测试；同时对比 TUN Off 与 On，排除节点自身问题。

### H3（可能，证据弱）Windows 防火墙 / 第三方 WFP 过滤器阻挡 `verge-mihomo`

**事实**

- 当前 core 没有专属入站/出站允许规则；Windows 防火墙开启。GitHub #2433 多个用户用“在允许应用通过防火墙中放行 verge-mihomo 的公用/专用”或“关闭公用网络防火墙”解决了 TUN 断网；#2433 还出现过“不能和系统代理同时开”的评论（该 issue 环境与本次不完全相同）。
- 但本机 Public profile 是 `AllowOutbound`，没有匹配 core 的出站 Block；Security 5152/5157 没有记录；现有系统代理直连/代理在 TUN Off 时工作。Mihomo `system`/`mixed` 栈按官方文档在防火墙开启时需要放行 core，这一点与 gVisor 不同。

**如何判别**

- 用管理员为 `C:\software\Clash Verge\verge-mihomo.exe` 添加专用入站/出站 Allow 规则（或仅临时在受控测试中允许应用），再测 TUN+热点。若立刻恢复，H3 确认；若无效，回滚规则。
- 只为本次测试临时关闭防火墙、随后立即恢复，可作为高干扰备选；不建议长期关闭。
- 用 `pktmon`/WFP 审计（如启用 5157）判断是否包被 ALE 丢弃；不要先无证据改系统安全。

### H4（次要/放大因素）IPv6 与 MTU / gVisor 协议栈

**事实**

- TUN 同时注入 IPv6 `::/0` metric 0；WLAN 也有 IPv6 默认路由；系统有 IPv6 DNS。当前 DNS `ipv6:false` 只抑制 AAAA 解析，**不**阻止 IPv6 路由。
- Meta MTU 9000，WLAN 1500；当前 `stack: gvisor`，而 v1.19.15 还支持 `system`、`mixed`。
- 日志中直连失败同时包含 IPv4 与 IPv6 地址，说明 IPv4 也坏，不能全归因 IPv6。
- 官方文档：Windows 防火墙开启时，`system`/`mixed` 栈可能无法工作，需要允许内核通过防火墙；`gvisor` 是当前默认。

**如何判别**

- 单独 `ipv6: false`（TUN 不再建立 IPv6）后重测；单独 `mtu: 1500` 后重测；单独切 `mixed`/`system`（先加防火墙 Allow）后重测。若只有某一项有效，才归因于它。
- 包捕获看 TCP 握手/重传/MSS；`ping -f -l` 辅助判断 PMTU；但不应先用 MTU 猜测替代接口/路由证据。

### H5（可能的环境因素）AX211 STA+AP 同射频 / Wi‑Fi Direct 驱动层

**事实**

- 同一张 Intel AX211 同时作为 WLAN STA（连 home-WiFi-5G，613‑649 Mbps）与 Wi‑Fi Direct GO（热点 CCDYX，5 GHz，802.11ax）；热点单独可工作。
- TUN 本身不改变空口，但它让主机的所有出口流量都经过同一 WLAN 接口，可能与热点 AP 共享射频/队列；当前没有 NPcap/驱动计数器证据证明这是瓶颈。
- 若问题只在 TUN+热点出现，且 Ethernet uplink 或独立 AP 能解决，则支持射频/虚拟适配器相关；若 Ethernet uplink 仍失败，则更像 ICS/TUN/Windows 协议栈问题。

### H6（重要但非“全断”根因）DNS/fake‑IP 与控制器 53 端口/DNS 路径

**事实**

- 22:22 `Resolve-DnsName` 成功返回 fake IP，说明 TUN DNS 至少在这时工作；但也有大量 DNS 相关超时（`dns resolve failed`、fallback 经代理）。
- 生成配置没有 `dns.listen`；Windows TUN 的 DNS 是 198.18.0.2；`dns-hijack: any:53` 会处理进入 TUN 的 DNS。按 v1.19.15 对应文档，Windows 不能自动劫持发往局域网的 DNS 请求。
- Stadiacast 1.4.0 的 DNS helper 默认监听 `0.0.0.0:53`；其 HTTP/HTTPS/UDP RTC 受 `--bind` 控制，但 DNS/SNTP helper 不受 `--bind` 控制。DNS helper 设置 `SO_REUSEADDR`；历史上“先 helper 再开热点才正常”的敏感性很可能与 Windows 下多 socket 绑定/ICS DNS 抢占有关。**TUN 下即使代理正常，若控制器 DNS 被 ICS/TUN 截走或 helper 未拿到查询，手柄仍连不上**。
- Fake-IP 只影响主机系统解析：控制器查询 `*.googleapis.com` 期望拿到 `192.168.137.1`；如果 ICS 把控制器 DNS 转发到系统/TUN DNS，控制器可能收到 `198.18.x`，从而连错地方。

**如何判别**

- 控制器在线时同时看 `Get-NetUDPEndpoint -LocalPort 53`、stadiacast `dns.jsonl` 和 `/_status`；用 `Resolve-DnsName <name> -Server 192.168.137.1` 验证本地 sink；若没有查询到达 helper，先解决 DNS 绑定/启动顺序，再谈 TUN 修复。
- 不要把 `dns.listen: :53` 打开（会与 stadiacast 更直接冲突）；可在隔离环境测试把 `dns-hijack` 限制为 TUN 自身 DNS 地址，见实验。
- 对控制器路径，独立 AP 方案更容易保证：路由器 DHCP 直接指定 PC 为控制器的 DNS，DNS 查询不经过 Windows 默认 DNS/TUN。

### H7（已可排除为唯一原因）

| 假说 | 反证/事实 |
|---|---|
| 热点单独开启必然全断 | 22:20 TUN Off + 热点 On：直连 Baidu 200、显式代理 Google 204/Baidu 200；主工程师受控测试也大多可用。 |
| stadiacast 占用 443 导致所有代理超时 | 12/16 停止 stadiacast 后热点仍 On，仍全部超时；停止热点即恢复。443 是并行冲突，不是全断主因。 |
| Clash `strict-route` 安装 WFP 过滤器造成全断 | 当前 `strict-route:false`；v1.19.15 源码只在 true 时添加 WFP 过滤器；WFP 1030 owner 是 BFE。 |
| DNS 完全失败是唯一根因 | 22:22 `Resolve-DnsName` 实际返回 fake IP，且部分域名/代理可用；但 DNS 间歇/控制器 DNS 仍是重要分问题。 |
| auto-detect monitor 在本次始终选了 TUN | 所有已读日志都是 `=> WLAN`；可能是 per-destination finder 或绑定层问题，需要 debug 日志确认，不能直接断言。 |
| 防火墙 Public profile 默认拦截出站 | `Get-NetFirewallProfile`/`netsh advfirewall show publicprofile`：Public 为 `BlockInbound,AllowOutbound`；未发现 core 的出站 Block 规则或 5152/5157 事件。仍需测试显式放行规则，因为 #2433 有真实成功案例。 |

---

## 3. 可测试实验与命令（均未由本报告执行）

> 以下给主工程师使用。**一次只改一个变量；每次切换后等 60–90 秒**，记录时间、适配器/路由/DNS/系统代理、服务日志和测试结果。测试前备份 `%APPDATA%\io.github.clash-verge-rev.clash-verge-rev` 中 `verge.yaml`、`config.yaml`、`clash-verge.yaml`、`profiles.yaml`、当前 profile 的 merge/script 文件；测试结束恢复原状。不要把任何订阅 URL 或节点凭据贴进日志/报告。

### 3.0 必备的只读快照命令

```powershell
# 在 PowerShell 7 / Windows PowerShell 均可；以下均只读。
$p = Join-Path $env:APPDATA 'io.github.clash-verge-rev.clash-verge-rev'
Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz'

# 1) 适配器、IP、默认路由、接口 metric
Get-NetAdapter -IncludeHidden |
  Where-Object { $_.Status -eq 'Up' -and ($_.Name -match 'WLAN|Meta|本地连接\* 10') } |
  Format-Table ifIndex,Name,InterfaceDescription,ifType,Status,LinkSpeed
Get-NetIPAddress -AddressFamily IPv4 |
  Where-Object { $_.AddressState -eq 'Preferred' -and $_.InterfaceAlias -match 'WLAN|Meta|本地连接\* 10' } |
  Format-Table InterfaceIndex,InterfaceAlias,IPAddress,PrefixLength
foreach ($family in 'IPv4','IPv6') {
  Get-NetRoute -AddressFamily $family -ErrorAction SilentlyContinue |
    Where-Object { $_.DestinationPrefix -in @('0.0.0.0/0','0.0.0.0/1','128.0.0.0/1','::/0') -or $_.DestinationPrefix -match '^198\.18|^192\.168\.(10|137)' } |
    Sort-Object DestinationPrefix,InterfaceMetric |
    Format-Table ifIndex,AddressFamily,DestinationPrefix,NextHop,RouteMetric,InterfaceMetric
}
Get-NetIPInterface -AddressFamily IPv4 |
  Where-Object { $_.InterfaceAlias -match 'WLAN|Meta|本地连接\* 10' } |
  Format-Table ifIndex,InterfaceAlias,ConnectionState,AutomaticMetric,InterfaceMetric
Get-DnsClientServerAddress |
  Where-Object { $_.InterfaceAlias -match 'WLAN|Meta|本地连接\* 10' } |
  Format-Table InterfaceIndex,InterfaceAlias,AddressFamily,ServerAddresses
Get-NetConnectionProfile | Format-Table InterfaceIndex,InterfaceAlias,Name,NetworkCategory,IPv4Connectivity,IPv6Connectivity

# 2) 热点（只读 action=status；该 helper 的 start/stop 不应在分析阶段运行）
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File `
  'D:\Desktop\examples\手柄\stadia-hub\tools\experiments\hotspot.ps1' -Action status

# 3) 系统代理与端口/进程
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' |
  Select-Object ProxyEnable,ProxyServer,ProxyOverride,AutoConfigURL | Format-List
Get-NetTCPConnection -State Listen |
  Where-Object { $_.LocalPort -in 7897,7898,7899,9097,53,80,443,8008,40000,40001 } |
  Sort-Object LocalPort | Format-Table LocalAddress,LocalPort,OwningProcess
Get-CimInstance Win32_Process |
  Where-Object { $_.Name -match 'verge-mihomo|clash-verge|stadiacast' } |
  Select-Object Name,ProcessId,ParentProcessId,ExecutablePath

# 4) 最近 15 分钟 WFP 1030 与 WLAN 承载事件
Get-WinEvent -FilterHashtable @{LogName='Microsoft-Windows-WFP/Operational'; Id=1030; StartTime=(Get-Date).AddMinutes(-15)} -ErrorAction SilentlyContinue |
  Sort-Object TimeCreated |
  ForEach-Object {
    $x=[xml]$_.ToXml(); $m=@{}; foreach($d in $x.Event.EventData.Data){$m[$d.Name]=$d.'#text'}
    '{0:HH:mm:ss} PID={1} txn={2}ms commit={3}ms threshold={4}ms' -f $_.TimeCreated,$m['ProcessId'],$m['TxnTimeInMSec'],$m['CommitTimeInMSec'],$m['WatchdogTimeoutInMSec']
  }
Get-WinEvent -FilterHashtable @{LogName='Microsoft-Windows-WLAN-AutoConfig/Operational'; StartTime=(Get-Date).AddMinutes(-30)} -ErrorAction SilentlyContinue |
  Where-Object { $_.Id -in 8001,8003,8005,8006 } |
  Sort-Object TimeCreated | ForEach-Object { '{0:HH:mm:ss} Id={1} {2}' -f $_.TimeCreated,$_.Id,($_.Message -replace '\s+',' ') }
```

### 3.1 E1：固定节点后的 2×2 状态矩阵（先做这个，排除节点/环境噪声）

**目的**：确认故障是否只在 TUN+热点 同时存在时出现；区分直连路径、显式代理路径、系统代理路径和节点端问题。

- 在 Clash Verge 中**固定一个已知可用节点**（不要用自动测速/自动切换组；节点名不上报），必要时用同一节点做 TUN Off 基线。先确认能通过 `127.0.0.1:7897` 访问 Google 204、GitHub、Baidu。
- 状态矩阵（TUN 和热点可分别由主工程师现有受控开关切换；系统代理单独记录）：

  | 状态 | TUN | 热点 | 系统代理 | 说明 |
  |---|---|---|---|---|
  | A | On | Off | Off | TUN 基线（应先确认可用） |
  | B | On | On | Off | 关键组合，排除系统代理叠加 |
  | C | Off | On | On | 当前已知可用的应急状态 |
  | D | Off | Off | Off | 纯直连基线 |

- 每个状态等待 60–90 s 后执行同一组测试，各重复 3 次：

```powershell
# 直连（不读取系统代理）；结果只看 http_code/time/errmsg，不写出节点信息
foreach ($u in @('https://www.baidu.com/','https://www.qq.com/','https://www.google.com/generate_204','https://223.5.5.5/')) {
  & curl.exe --noproxy '*' -sS -o NUL -m 10 --connect-timeout 5 `
    -w "DIRECT $u => http=%{http_code} connect=%{time_connect}s total=%{time_total}s err=%{errormsg}\n" $u
}
# 显式经过本地代理（不打印账号/节点）
foreach ($u in @('https://www.google.com/generate_204','https://github.com/','https://www.baidu.com/')) {
  & curl.exe -x 'http://127.0.0.1:7897' -sS -o NUL -m 15 --connect-timeout 5 `
    -w "PROXY  $u => http=%{http_code} connect=%{time_connect}s total=%{time_total}s err=%{errormsg}\n" $u
}
# 系统代理（必须有不走 TUN 的路径作对照；例如用浏览器访问）
Resolve-DnsName www.google.com -Type A -DnsOnly -ErrorAction SilentlyContinue |
  Where-Object {$_.IPAddress} | Select-Object -First 3 Name,IPAddress
```

- **观察**：A 应正常；B 若明显变差且 C 基本正常，锁定 TUN×热点；若 B 与 A 一样或失败不随状态变化，先查固定节点/CDN/上游。记录新出现的 WFP 1030 时间和日志里的 `dial DIRECT` / 节点端点错误（不要复制节点名/URL）。
- **回滚**：每状态测试后切回 TUN Off/热点 Off；关闭所有手动启动的测试任务。不要通过系统代理设置重置来“清理”。

### 3.2 E2：用 debug 日志验证每条连接的出口选择（H2）

Mihomo v1.19.15 源码只有 debug 级才会打印 `[TUN] Auto detect interface for <dest> --> <iface>`。在 TUN+热点出现失败时把 core 日志调到 `debug`（Clash Verge 的日志级别设置或临时 overlay；测试后恢复 `info`），重现 10–20 秒请求，读取：

```powershell
$p = Join-Path $env:APPDATA 'io.github.clash-verge-rev.clash-verge-rev'
Get-Content (Join-Path $p 'logs\service\service_latest.log') -Tail 500 |
  Select-String -Pattern 'Auto detect interface|same name with tun|empty name|failed, return|default interface changed' |
  Select-Object -Last 50
```

- **若**出现 `=> WLAN` 且无 `same name`/`failed`：monitor 和 address-based finder 至少选对了 WLAN，H2 的“简单 auto-detect 选 TUN”被排除；应查 Windows 实际绑定/路由、ICS/WFP（E3–E5）。
- **若**出现 `=> 本地连接* 10`、`=> Meta`、`same name with tun`、`<invalid>`：H2 得到直接证据；记录目标 IP（不要把节点 IP 写入报告）并尝试 E4 的显式 `interface-name`/`route-exclude-address`。
- 同时观察 `curl --interface 192.168.10.96`：若强制 WLAN 源地址后直连恢复，而普通请求失败，提示绑定/路由层异常。

### 3.3 E3：TUN 半默认路由 + 关闭 IPv6（针对 H1；最有希望的低风险调优）

目标：让 Meta 不再占用 `0.0.0.0/0`，让 Windows/NLA 仍把 WLAN 视为唯一默认路由，同时用 `/1` 路由把公网流量送进 TUN。

**先备份**，再在 Clash Verge 的**全局扩展配置/Merge**（或当前 profile 的 merge，避免直接改生成的 `clash-verge.yaml`）加入覆盖。下面的片段把 `tun.enable` 显式设为 `true` 作为测试状态；若你通过 Clash Verge UI 或已有的 Mihomo PATCH 控制 TUN 开关，可去掉 `enable` 行，或测完删除/恢复整段覆盖。**Clash Verge 的 TUN 开关还受其 `verge.yaml`/UI 状态控制，仅改 Merge 是否会自动建/删 Meta 尚未实测；执行后必须用 `Get-NetAdapter`/`Get-NetRoute` 验证实际生效，不生效就使用已验证的 PATCH/重载路径，并把同样的字段放进运行时配置。** 示例（按本机当前 v1.19.15；不要同时改其他项）：

```yaml
# 只测试半默认路由 + 去 IPv6：只覆盖本段外的原配置保留
ipv6: false
tun:
  enable: true
  stack: gvisor
  auto-route: true
  strict-route: false
  auto-detect-interface: true
  route-address:
    - 0.0.0.0/1
    - 128.0.0.0/1
  dns-hijack:
    - any:53
```

- 如果 Merge 的 `tun` 合并方式/验证不接受只写部分字段，改用完整块（保留原 `dns` 不动）；若仍不接受，在备份后临时直接修改 `config.yaml` 的 `tun` 块（Clash Verge 可能重写 `config.yaml`，所以不要作为长期方案），重启/重载后验证。
- **验证配置是否真的生效**：
  - `Get-NetRoute -AddressFamily IPv4 | ? DestinationPrefix -match '^(0\.0\.0\.0/0|0\.0\.0\.0/1|128\.0\.0\.0/1)$'` 应看到 WLAN 0.0.0.0/0（metric 0/35），Meta 只有两条 `/1`（metric 0）；Meta 不应再有 0.0.0.0/0。
  - `Get-NetRoute -AddressFamily IPv6 | ? DestinationPrefix -eq '::/0'` 只剩 WLAN；Meta 不再有 fdfe IPv6 地址/路由。
  - 检查服务日志没有 `invalid route`/配置验证失败。
- 在热点 On 下按 E1 重新测试；同时重新运行 `Get-NetConnectionProfile` 和（若可）`GetInternetConnectionProfile()`：若 Meta 不再是 Internet 连接、且请求恢复，直接支持 H1 并可能作为修复。
- **回滚**：删除 Merge 覆盖项，恢复 `ipv6:true`（原值）和原 `tun` 块；确认 Meta 重新为 0.0.0.0/0、WLAN 默认路由仍在；TUN 关闭后检查 WLAN 路由未丢失。
- 风险：`route-address` 将默认路由拆成两条；`route-exclude-address` 同时存在时会进一步拆分；Windows 可能仍显示多个默认路由/策略变化。若验证失败或出现路由循环，立刻回滚。不要把它与 `route-exclude-address`、`interface-name` 一起改；先看单变量结果。

**变体（前一实验不做时可直接试）**：只做 `ipv6:false` + `tun.mtu: 1500`，其他保持现状，观察是否减轻（H4）。若半默认路由成功，后续可进一步加入 `route-exclude-address` 排除 `192.168.137.0/24`、LAN 与代理节点 IP。

### 3.4 E4：显式 `interface-name` / 排除 IP / 固定节点

```yaml
# 与 tun.auto-detect-interface:false 配对；接口名必须与 Get-NetAdapter 的 Name 完全一致
# enable/生效方式同 §3.3 的注意事项：测完恢复，验证实际路由与接口
interface-name: WLAN
tun:
  enable: true
  stack: gvisor
  auto-route: true
  strict-route: false
  auto-detect-interface: false
  dns-hijack: [any:53]
```

- 重启/重载后 `Get-NetRoute` 仍应见 Meta 0/0；调试日志中不再有 `Auto detect interface` 行（因为 finder 未启用），但可验证请求是否恢复。若只代理路径失败，在**同一固定节点**上对比 TUN Off 与 On，并查看节点端点是否超时（这可能是节点/CDN，不是接口）。
- 若直连/代理仅在加 `route-exclude-address` 后恢复，可测：
  ```yaml
  tun:
    route-exclude-address:
      - 192.168.137.0/24
      - 192.168.10.0/24
      - 10.0.0.0/8
      - 172.16.0.0/12
      - 192.168.0.0/16
      - 100.64.0.0/10
      - 169.254.0.0/16
      - <代理节点服务器公网 IP 1>/32
      - <代理节点服务器公网 IP 2>/32
  ```
  从服务日志/本地 DNS 查节点实际 IP；**不要把节点 IP 写进报告或聊天**。确认未排除 `198.18.0.0/15`、TUN `/30`、WLAN 网关；若排除后仍失败，则不是“出站回环/路由抢占”而是更底层问题。
- 回滚：撤销 Merge 中覆盖项；确认 `interface-name`、`auto-detect-interface`、`route-exclude-address` 全部恢复；TUN 重载。

### 3.5 E5：ICS 共享绑定（H1 的直接证据）与 NLA

- 普通权限 `HNetCfg.HNetShare` 读取被拒绝；用**管理员 PowerShell**只读访问（不要调用 `EnableSharing`/`DisableSharing`）：

```powershell
# 仅读；在管理员 Windows PowerShell 5.1 中运行；仅当需要确认 ICS public/private 时。
$share = New-Object -ComObject HNetCfg.HNetShare
foreach ($c in $share.EnumEveryConnection) {
  $p = $share.NetConnectionProps($c)
  $cfg = $share.INetSharingConfigurationForINetConnection($c)
  '{0} | Guid={1} | SharingEnabled={2} | SharingType={3}' -f $p.Name,$p.Guid,$cfg.SharingEnabled,$cfg.SharingType
}
```

  `SharingType=0` 是 Public，`1` 是 Private（以 COM 枚举为准）。也可用 `ncpa.cpl` → 适配器属性 → 共享 标签页**只读查看**，不要改。记录 TUN On/热点 On、TUN Off/热点 On 两种状态下的 public/private 连接。
- 若 TUN On 时显示 `Meta` 为 Public、`本地连接* 10` 为 Private，H1 确认度大幅上升；若显示 `WLAN` 为 Public，仍保留 NLA/WFP 机制但排除“ICS 绑定 Meta”。
- 同时记录 `Get-NetConnectionProfile`、WinRT `GetInternetConnectionProfile()`（主工程师已有脚本可加只读输出）以及 `hotspot.ps1 -Action status`。**不要用 Meta profile 重新启动热点**；之前失败过，保持现有物理 WLAN profile 启动方式。

### 3.6 E6：WFP 事件时间关系与等待实验

- 每次启停 TUN/热点后，记录 WFP 1030 时间、txn 时长，并等待 90–120 s 让网络策略事务平息；再重复 curl。  
  - 若失败仅在最后一次 1030 后持续、而 90 s 后仍失败：WFP 1030 不是充分原因（最多是伴生/加剧）。  
  - 若每次请求只在 1030 附近 2–5 s 内失败，之后恢复：WFP 事务超时是直接因素，应重点减少 WFP 事务/重配置，而不是改 DNS。
- **不要长期修改 `txnwatchdog` 系统参数**；它需要管理员、影响全机，且治标不治本。只可作为受控诊断（如确需），测完恢复默认。
- 后续若出现失败，检查 `Get-NetFirewallProfile`、Security 5152/5157 是否新增；不要用关闭防火墙作为最终方案。

### 3.7 E7：显式放行 `verge-mihomo.exe`，再测 `mixed` / `system` 栈

1. 先只添加防火墙 Allow 规则并重测 TUN+热点（H3）：

```powershell
# 管理员 PowerShell；名称自定义，便于回滚
New-NetFirewallRule -DisplayName 'ClashVerge-Mihomo-TUN-Allow-In' `
  -Program 'C:\software\Clash Verge\verge-mihomo.exe' -Direction Inbound -Action Allow -Profile Any
New-NetFirewallRule -DisplayName 'ClashVerge-Mihomo-TUN-Allow-Out' `
  -Program 'C:\software\Clash Verge\verge-mihomo.exe' -Direction Outbound -Action Allow -Profile Any
# 回滚（按实际创建的名字）：
# Remove-NetFirewallRule -DisplayName 'ClashVerge-Mihomo-TUN-Allow-In','ClashVerge-Mihomo-TUN-Allow-Out'
```

   如果 `system`/`mixed` 栈测试仍需要，另给 `C:\software\Clash Verge\clash-verge-service.exe` 和/或 `clash-verge.exe` 放行（先只加 mihomo，明确变量）。不要关闭全部防火墙。
2. 只在上述规则生效、TUN Off/热点 Off 时切 `tun.stack: mixed`（Windows/macOS 默认；TCP system、UDP gvisor），重载 TUN，再启热点测试；无效再试 `system`，最后回 `gvisor`。  
   - 官方 v1.19.15 对应文档明确提醒：开启防火墙时 `system`/`mixed` 可能无法使用，需要放行内核；当前 Windows 防火墙全部开启，所以**不能跳过步骤 1 直接切栈**。
   - 回滚：改回 `gvisor`；确认 TUN 重新 up；保留/移除防火墙规则按测试结论决定。

### 3.8 E8：MTU / IPv6 单变量

- 单独 `ipv6: false`：确认 Meta 不再有 IPv6 地址/`::/0`，WLAN IPv6 不变；重测。
- 单独 `tun.mtu: 1500`（必要时 1280）：重载 TUN，确认 `Get-NetIPInterface`/`Get-NetRoute` 的 MTU 生效；重测。  
- 回滚：去掉覆盖项回 9000/原 `ipv6:true`。不要把 MTU 512 等极端值直接用于正式环境。

### 3.9 E9：控制器 DNS/443 路径验证（不能只看主机 curl）

在 stadiacast 已运行（启动顺序：先 receiver/DNS，再开启/重绑热点）且 TUN 已开时：

```powershell
# 只读：谁占着 53/123/443/80/8008/UDP 40000+？
Get-NetUDPEndpoint -LocalPort 53,123,40000,40001 -ErrorAction SilentlyContinue |
  Select-Object LocalAddress,LocalPort,OwningProcess
Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue |
  Where-Object { $_.LocalPort -in 53,80,443,8008 } |
  Select-Object LocalAddress,LocalPort,OwningProcess
Get-Process -Id (Get-NetUDPEndpoint -LocalPort 53 -ErrorAction SilentlyContinue).OwningProcess -ErrorAction SilentlyContinue |
  Select-Object Id,ProcessName,Path
# 从 PC 验证 stadiacast DNS sink（应在 helper 日志出现 query；不应得到 198.18.x）
Resolve-DnsName play.googleapis.com -Server 192.168.137.1 -Type A -ErrorAction SilentlyContinue
Resolve-DnsName clients3.google.com   -Server 192.168.137.1 -Type A -ErrorAction SilentlyContinue
# 控制面（保持默认 --bind 0.0.0.0 时；若改了 --bind，见 §6）
curl.exe -sS -m 5 http://127.0.0.1:8008/_status
```

- 观察：stadiacast `dns.jsonl` 是否出现来自 `192.168.137.x` 的 `query`；`/_status` 是否有 `controllers`；`stadiacast` 日志是否出现 `tcp_accept`、`offer_accepted`、`rtc_pair_selected` 与 `game=game-started`。若只有主机 curl 通、控制器没有 DNS/HTTPS 到达，先修 DNS 归属与 `--bind`/启动顺序，不要把时间耗在 TUN 出站。
- 若 TUN 下 stadiacast 的 DNS helper 被 ICS 或 TUN 抢占：参考 §6：不要在 Clash 里开 `dns.listen`；保持 receiver 先启动再重绑热点；必要时用独立 AP 或单独 helper 绑定 `192.168.137.1:53`（需改代码/手工起 helper）。

### 3.10 E10：包捕获（建议在有明确分歧时做）

用 Wireshark/Npcap 或内置 `pktmon`（管理员）同时观察 WLAN 与 Meta，过滤代理节点 IP/端口和直连目标。**不要把含节点 IP 的捕获原样提交**。重点看：

- SYN 是否从 `192.168.10.96` 发往代理节点 IP:端口；是否出现在 Meta/TUN 或 WFD 上；是否有 SYN‑ACK/重传/ICMP 不可达。
- 若请求在 WLAN 发出但无响应：查上游、ICS/WFP；若只在 Meta/WFD 上出现：H2（出口错/回环）成立。
- `pktmon` 可用 `pktmon start --capture --comp nics --pkt-size 256 --file-name ...`（命令以 `pktmon help` 为准），复现后 `pktmon stop`、`pktmon format ... -o ...`；WFP 丢包可结合 WFP/防火墙日志。此为高成本诊断，不建议先于 E1–E3。

---

## 4. 候选修复排序（按“同时实现无线手柄 + 有效代理”的收益/风险）

> 先区分“立即能用、但代理覆盖面有限”（系统代理）和“全流量 TUN 与无线共存”（需要调优或换拓扑）。

| 排名 | 方案 | 能解决什么 | 证据/现状 | 风险、代价、依赖 | 建议 |
|---:|---|---|---|---|---|
| 1 | **TUN Off + 系统代理 On + 热点 On** | 浏览器/遵守 WinINET/系统代理的应用通过 7897；无线手柄可继续用 5GHz 热点 | 22:20 实测直连 Baidu 200、显式代理 Baidu/Google 正常；主工程师 22:20–32 大体确认 | 低风险；无需管理员/重启；不覆盖 UDP、不读系统代理的 CLI/服务/游戏/自研程序；TUN 专属功能失效；443/DNS 冲突仍需 §6 处理 | **立即应急/主力备选**；先确认真实应用清单（浏览器+哪些软件） |
| 2 | **独立 5 GHz AP/路由器 + 仅控制器 DNS=PC** | 彻底避开 Windows Mobile Hotspot/ICS/Wi‑Fi Direct；TUN 可保持开启；结构最简单清晰 | 尚无本机实测；基于网络拓扑与源码分析，控制器只要求 5GHz、WPA2、PC 局域网 IP 的 DNS/443 | 需 5GHz AP/旅行路由器/OpenWrt；路由器需支持按客户端 DHCP/DNS（或 dnsmasq）；关闭 AP isolation；手柄重配网；PC WLAN IP 需固定（DHCP 保留）；无管理员/重启要求取决于路由器 | **结构上最推荐、最值得验证的长期修复**；见 §4.4 |
| 3 | **TUN 调优：半默认路由 `/1` + `ipv6:false`，并测试固定 WLAN 接口/route-exclude** | 让 WLAN 保留唯一 0/0、避免 NLA/ICS 把 Meta 当默认；显式 WLAN 出口避免 auto-detect 误选；减少 TUN 捕获 LAN/热点/节点 IP | H1/H2 假设的直接测试；低风险、可逆；目前尚无完整成功样本 | 需改 Merge/重载 TUN；可能影响 NLA/路由；不保证修复底层 WFP/ICS 问题；每次一个变量；需验证路由与控制器 | **最有希望的低成本 TUN 修复实验**；先 E3，再 E4；若均失败再考虑换拓扑 |
| 4 | **Ethernet uplink + Windows 移动热点**（或 USB 网卡） | 消除 AX211 同时 STA+AP、WLAN/WFD/Meta 多默认路由歧义；保留 Windows 热点 | 高度判别性：成功则说明射频/同卡是重要因素；失败则更像 ICS/TUN 问题 | 需要以太网口/线；Windows 热点“共享互联网连接自”要选以太网；仍使用 ICS，若根因是 ICS×TUN 则无效 | **若有以太网，优先做这个判别实验**；可能直接成为可用方案 |
| 5 | **独立 USB Wi‑Fi 网卡专门承载热点** | 避免 AX211 同射频 AP+STA；保留 Windows 热点 | 不确定 Windows 是否允许选择指定 Wi‑Fi 网卡做 WFD 热点；仍用 ICS | 需购买/配置 USB 5GHz 网卡；驱动、信道、供电；失败成本高 | 只有在 Ethernet 不可行且怀疑射频时再做；先查“移动热点使用哪张适配器”与 WLAN‑AutoConfig 8005 GUID |
| 6 | **TUN 其他调优**：`stack:mixed/system` + 核心防火墙放行；`route-exclude` 独立使用；`mtu:1500`；去 IPv6；清理 fallback DNS；关闭系统代理与 TUN 同时开 | 一一切换 H2/H3/H4 变量；可能直接解除 gVisor/防火墙/MTU 问题 | `system`/`mixed` 官方要求防火墙放行；本机无 core 规则和 5152/5157 证据；`mtu`/IPv6 证据弱 | `mixed/system` 中风险（防火墙/兼容性）；需管理员放行；`route-exclude` 路由拆分可能增加 WFP 活动；DNS fallback 清理只是降噪 | 按 E7/E8 顺序单变量验证；**不要 `strict-route:true`**；若半默认路由失败再试 |
| 7 | **升级/换内核/换代理客户端（如较新 Mihomo、sing-box 等）** | 若已知 Windows TUN/ICS/Wintun bug 在更新版本修复 | 未发现本机版本特定已修复 issue 证据；`verge-mihomo-alpha.exe` 存在但未测试 | 中风险（配置/订阅兼容、行为变化、alpha 不稳定）；需要回滚方案；无证据前不优先 | 作为最后手段；优先保留已安装稳定版，另份便携测试 |
| 8 | **模式互斥/显式切换（无线模式关闭 TUN；代理模式关闭热点）+ 有线 USB 回退** | 保证稳定可用；不能同时全量代理+无线，但“模式切换”是当前归档推荐 | 12/16 已应急；有脚本基础；部分自动启动/托盘尚未实现 | 低技术风险；用户体验需切换/确认；需加自动回滚；不满足用户“同时可用”的最高要求 | 作为保底方案；若用户接受系统代理，则 #1 已能“同时”，无需切换 |

### 4.1 (a) TUN 精确支持键与候选配置（v1.19.15 / Clash Verge 2.4.3）

**v1.19.15 支持（与本题相关）**

| 位置 | 支持的键 | 说明 |
|---|---|---|
| `tun` | `enable`, `stack`, `auto-route`, `strict-route`, `auto-detect-interface`, `dns-hijack`, `route-address`, `route-exclude-address`, `mtu`, `inet6-address`, `device`, `udp-timeout`, `endpoint-independent-nat` 等 | 详见 v1.19.15 `config/config.go` 的 `RawTun`；`stack` 仅 `gvisor/system/mixed`。 |
| 顶层 | `interface-name`、`ipv6` | `interface-name` 是全局出站接口，优先于 auto-detect；`ipv6:false` 会清除 TUN 的 IPv6 地址/路由。 |
| **不支持/无效果** | `mips`、`lwip`、`dns-mode`、Windows 上的 `include-interface`/`exclude-interface` | 属于更新主分支或 Linux-only；不要写入 2.4.3 配置。 |
| **`strict-route`** | 支持，但 Windows 开启会安装 WFP 过滤器 | 当前 false；**不建议**为共存打开；会额外造成 VirtualBox 等不兼容并扩大故障面。 |

**建议的测试顺序（每个单独验证，合并前记录基线）**

1. `interface-name: WLAN` + `tun.auto-detect-interface: false`，保留 gvisor；配合 debug 日志/pinned node。
2. `ipv6: false`（先单独，再与 3 合用）。
3. `tun.route-address: [0.0.0.0/1, 128.0.0.0/1]`（半默认路由；先不写 IPv6 route，因关闭 IPv6）。
4. `tun.route-exclude-address` 排除 `192.168.137.0/24`、局域网与代理节点 IP（确需时）。
5. `tun.mtu: 1500`（或 1280）。
6. 显式防火墙放行 `verge-mihomo.exe`；然后 `stack: mixed`，再 `system`，最后回 `gvisor`。
7. 若仍失败，可试 TUN-only（系统代理关）或 TUN `dns.enhanced-mode: redir-host`（可能影响 DNS/规则，必须先备份并小范围验证；未证实）。**不要**同时打开 `dns.listen: :53`（会和 stadiacast 抢 53）。

半默认路由的配置片段见 §3.3；显式接口见 §3.4；栈/防火墙见 §3.7。Clash Verge 的“全局扩展配置/Merge”可覆盖原配置，官方文档：<https://clashvergerev.com/guide/merge>；注意不要直接改 `clash-verge.yaml`，且不要用 Merge 覆盖 Clash Verge 明确禁止的 `mixed-port`/`log-level` 等。每次保存后在 `clash-verge-check.yaml`/服务日志确认验证成功和实际生成值。

### 4.2 (b) 关闭 TUN、保留系统代理：它到底满足什么

- **操作**：Clash Verge 中 `enable_tun_mode:false`（并确认 Meta 适配器消失/无 198.18 默认路由）；保留 `enable_system_proxy:true`（`ProxyServer=127.0.0.1:7897`）；热点继续 On。保持 `enable_dns_settings:false`，让系统按路由器 DNS 解析；stadiacast 的 DNS sink 继续在 192.168.137.1。
- **实测边界**：22:20 验证的是系统代理注册表开启状态下的**显式 `curl -x` 与直连**；尚未验证浏览器/自动系统代理路径，也未在该状态联调控制器。因此这里将其列为“最低风险、立即验证”的应急方案，而不是已完成的最终验收。
- **满足的应用**：Edge/Chrome 等使用系统 WinINET 代理的浏览器；多数 Electron 应用（默认 `session.setProxy` 读系统代理）；部分 WinHTTP/WinINET 应用；显式 `curl -x http://127.0.0.1:7897`、`git -c http.proxy=...`、支持 `HTTP_PROXY`/`HTTPS_PROXY` 的 CLI；PAC 可另配。
- **不满足/可能不满足**：
  - 完全不读系统代理的 CLI、服务、计划任务、部分游戏/启动器/反作弊、下载器、自研 socket 程序；
  - UDP/QUIC、WebRTC、非 HTTP(S) 协议（系统代理通常是 HTTP CONNECT，UDP 不走；SOCKS5 需应用支持）；
  - 需要 TUN 才能被捕获的游戏/平台（部分加速器/游戏会绕过系统代理）；
  - UWP/沙箱应用可能受 loopback 限制或自带网络栈（取决于应用）；
  - 无代理情况下直连 Google 仍不可用——这是预期，不是故障。
- **TUN Off 时的共存风险**：
  - stadiacast 的 `0.0.0.0:443` 仍可能与 Steam++ 等 443 加速器冲突 → 用 §6 的 `--bind`/`--http-ports` 或闪避；
  - 不再有 fake-IP/TUN DNS 劫持；控制器 DNS 完全由 stadiacast/ICS 负责；启动顺序仍敏感；
  - 之前日志中 TUN Off+热点 On 也有一些代理节点超时（22:19–20），故需用**固定可用节点**复测，不要把节点/健康检查超时误判为系统代理方案失败。

### 4.3 (c) 其他代理软件/协议栈模式

- **`tun.stack: mixed` / `system`**：v1.19.15 支持。`mixed`=TCP 走系统栈、UDP 走 gVisor；`system`=系统协议栈。Windows 防火墙开启时必须给 core 放行，否则官方文档明确说可能不可用。当前 `gvisor` 不需要放行。先按 E7 加规则再单变量切换；失败回 `gvisor`。有可能改变 Windows 内核/WFP 交互，但目前无本机证据。
- **DNS `enhanced-mode: redir-host`**：把 fake-IP 换成真实解析结果，可能使某些“对 198.18.x 处理异常”的程序恢复，但也可能把 DNS 污染/泄漏带回来，且对 TUN 路由错误无帮助；仅在已确认 fake-IP/198.18 处理是问题且完成备份时测试，不建议作为第一线。
- **关闭 `tcp-concurrent`**：当前 true，会尝试解析出的多个 IP；日志里节点端点有多个 IP；某些 IP 超时可能造成并发超时/重试放大。可做低风险 A/B，但不要把节点可用性问题误判为根因。
- **TUN `dns-hijack` 收窄/移除**：v1.19.15 的 `dns-hijack` 只处理进入 TUN 的 53 流量；系统 DNS 已指向 198.18.0.2。若怀疑劫持干扰，可在测试中把 `dns-hijack` 限制到 198.18.0.2:53/或移除后观察，但必须同时验证系统 DNS 仍被 TUN 接管；**不要**同时 `dns.listen: :53`（与 stadiacast 冲突）或关闭 DNS 后留下域名泄漏。高风险/需备份，不是首选。
- **换代理客户端/内核**：如较新的 Mihomo、sing-box、Clash Party 等，Windows TUN/ICS 行为可能不同；但本机稳定版本未证实有对应修复，且重配成本高。仅作为最后手段，先在便携副本或另一个用户配置中测试；不要直接替换正在使用的配置/服务。
- **不使用 TUN 的替代**：系统代理（§4.2）、浏览器扩展代理、PAC，只覆盖 HTTP(S)/SOCKS-aware 应用；没有系统级 UDP 捕获。

### 4.4 (d) 替代网络路径

#### D1. 独立 5 GHz AP/路由器 + 每客户端 DNS（最推荐的结构方案）

**目标拓扑**：`互联网 → 5GHz AP/路由器 → (WLAN) PC 192.168.10.96 + (WLAN) Stadia 控制器`。PC 不需要开启 Windows 移动热点；TUN 可以保持 On。

**步骤（由主工程师执行）**

1. 用一台支持 5GHz 的 AP/路由器/旅行路由器，提供 WPA2-Personal 5GHz SSID（避免 WPA3-only/band steering 导致手柄不认；关闭 AP isolation/client isolation，否则控制器无法访问 PC 的 443/DNS）。目前控制器已通过 BLE/配置流程连到 `CCDYX`；换 SSID 需重新配网（`stadiacast-provision` 或当前项目 `wifi-setup` 工具；无需重刷手柄）。
2. 路由器为控制器分配固定 IP 或 DHCP 租约，并**仅对控制器 MAC** 下发 DNS = PC 的 WLAN IP（例如 `192.168.10.96`）；PC 的 WLAN IP 也应 DHCP 保留。若家用路由器只能全局设置 DHCP DNS，**不要**把全 LAN 的 DNS 指向 PC（会影响其他设备的 Google 域名），改用支持 per-client DHCP/DNS 的 OpenWrt/dnsmasq/旅行路由器。可参考 stadiacast 官方文档的 network 方案：<https://github.com/jkfran/stadiacast/blob/v1.4.0/docs/setup.md>。
3. PC 保持连接该 AP（WLAN），**不启用** Windows 移动热点；启动 stadiacast，参数改为 `--advertise-ip 192.168.10.96 --dns-upstream 192.168.10.1`（当前 `--preset live --gamepad vigem` 等保留；如怕 443 冲突可加 `--bind 192.168.10.96 --http-ports 8008`，见 §6 的取舍）。`--controller-ip` 可设为控制器固定 IP（仅用于日志标记/接口选择时）或保留默认。
4. 确认 Windows 防火墙允许 `stadiacast.exe` 入站（当前已有 Private/Public 入站 Allow）；在 PC 上 `Resolve-DnsName play.googleapis.com -Server 192.168.10.96` 应返回 `192.168.10.96`；`dns.jsonl` 应记录来自控制器 IP 的查询；`/_status` 应出现 controller；日志应有 `tcp_accept`→`offer_accepted`→`rtc_pair_selected`→`game=game-started`。
5. 保持 Clash TUN On；验证直连/显式代理/系统代理和控制器输入同时工作。TUN 的本地 `192.168.10.0/24` 路由比 0/0 更具体，因此 PC 到控制器的本地回程不应被 TUN 捕获；若仍异常，用 `route-exclude-address: 192.168.10.0/24` 并确认 `Get-DnsClientServerAddress`/控制器 DNS 不落到 198.18.x。

**优点**：完全移除 ICS/Wi‑Fi Direct/192.168.137.1/`GetInternetConnectionProfile()==Meta` 这一整类变量；`--bind`/`--advertise-ip` 有明确归属；TUN 可留在 On。  
**代价/风险**：需要硬件或可配置路由器；路由器必须支持按客户端 DNS；AP isolation 关闭；5GHz/WPA2 兼容；重新配手；PC 的 WLAN IP 变动会导致 advertise/DNS 失效；PC 睡眠/路由器重启后需重连验证。

#### D2. Ethernet uplink + Windows 移动热点（高判别价值）

- 插网线到办公室/家庭路由器，PC 以 Ethernet 上网；在 Windows 设置 → 移动热点 → “共享我的 Internet 连接自”选择 Ethernet；可以保持 AX211 只做热点（不连 WLAN，或连但不用其作为主路由）。用 `Get-NetAdapter`/`Get-NetRoute` 确认只有 Ethernet + Meta + WFD 相关默认路由，不再有 WLAN 与 WFD 同卡、AX211 STA+AP；TUN 的 auto-detect 需选 Ethernet（看日志/必要时 top-level `interface-name: <以太网别名>` + auto-detect false）。
- 若 TUN+热点仍失败：说明问题不是 AX211 射频/STA+AP，而更可能在 ICS/TUN/Windows 策略（支持 H1）。若成功：可在不买 AP 的情况下用此拓扑；但需要网线/可能 USB‑Ethernet。
- 回滚：把移动热点共享来源改回 WLAN，拔网线/恢复 DCHP 路由；确认 WLAN 默认路由回来，TUN 关闭时正常。

#### D3. 独立 USB Wi‑Fi 网卡专门承载热点

- 如果 Windows 允许选择指定 Wi‑Fi 网卡作为 Mobile Hotspot 无线承载：让 AX211 继续连 home‑WiFi‑5G 做 uplink，USB 5GHz 网卡只做热点；检查 WLAN AutoConfig 8005/8001 的接口 GUID 是否对应 USB 网卡，`Get-NetAdapter` 是否出现对应的 Wi‑Fi Direct 虚拟适配器；再用 TUN 测试。
- 仍使用 ICS，若根因是 ICS×TUN 而非射频，不会解决；需要额外 USB 网卡/5GHz 驱动/天线/供电。当前无法保证 Windows 允许选定承载网卡，**优先级低于 D1/D2**。

#### D4. 其他网络形态

- **旅行路由器 WISP/AP 模式**：相当于 D1 的独立 AP；若路由器在 NAT 后（WISP），控制器无法直接访问 PC 的 443/DNS，需要端口转发/DNS 重写，不推荐；优先 AP/桥接模式与 PC 同二层。
- **有线 USB 手柄模式**：不需要热点；有线桥接可保留 TUN；满足游戏但不满足无线要求，作为保底。
- **在路由器/OpenWrt 上跑透明代理**：PC 与控制器在路由器下，由路由器代理；可完全避免 PC TUN，但部署复杂、失去 Clash Verge 的订阅/规则管理，不作为本报告首选。

### 4.5 (e) 其他可做事项

- **模式切换 + 健康检查/自动回滚**：若最终无法稳定共存，保留“无线模式关闭 TUN；代理模式关闭热点”的明确开关；启动无线前检查 TUN 状态、结束 stadiacast 后确认 443/53 释放、停止热点后确认 Meta 消失/默认路由回到 WLAN；不要默认开机自启无线模式。当前归档已有此思路；可补自动回滚。
- **系统代理 + 模式切换并用**：日常用 TUN Off + 系统代理（若应用覆盖足够）；需要全流量 TUN 时再关热点/切回；若必须无线全量，按 D1 改革拓扑。
- **配置卫生（低风险，非根因）**：
  - `fallback` DNS 的 `1.1.1.1/8.8.8.8` 在 `respect-rules:true` 下缺 `#DIRECT`，会走代理；如要降低 DNS 对代理的依赖，可在备份后改为带 `#DIRECT` 的 DoH/普通解析或删除 fallback，并观察日志。
  - `enable_dns_settings:false` 时不要误改 `dns_config.yaml` 以为生效；以 `clash-verge.yaml` 为准。
  - 不要把 `dns.listen: :53` 打开；不要在 `route-exclude-address` 里排除 fake-IP 段/TUN `/30`。
  - 不要用 `strict-route:true` 解决共存；它会加 WFP 过滤器，官方也警告可能使 VirtualBox 等异常。

---

## 5. 还缺什么现场诊断，以及“何时能确认成功”

### 5.1 必须补的现场诊断

| 缺口 | 为什么关键 | 最小获取方式 |
|---|---|---|
| **ICS 实际 public/private 接口** | 区分 H1（ICS 绑定 Meta）与“仅 NLA 误判”；当前只有 `GetInternetConnectionProfile()==Meta` 的间接证据 | 管理员 `HNetCfg.HNetShare` 只读枚举或 `ncpa.cpl` 共享标签；记录 TUN On/Off ×热点 On；勿改共享设置 |
| **每条连接实际选中的接口** | 直接验证 H2；当前 monitor 日志不足以证明每个请求 | core `log-level:debug`；检查 `[TUN] Auto detect interface for ... -->`、`same name with tun`；可配合 `curl --interface`、pktmon |
| **包是否从 WLAN 发出/是否有回包** | 区分“没发出去/发错接口/发出去被上游或 WFP 丢弃”；这是根因定性的分水岭 | Wireshark/Npcap 或 `pktmon` 捕获 WLAN+Meta；仅保存脱敏摘要；对照直连与显式代理 |
| **WFP 事件与失败的持续关系** | 1030 是 BFE 事务延迟；需要知道它是暂时原因还是伴随现象 | 记录精确时间；等待 90–120 s 无新事件后重测；检查 Security 5152/5157/防火墙日志 |
| **固定节点的基线** | 节点本身/自动选择/CDN 超时会产生类似日志；lead 的“Google 代理失败”可能来自节点 | 同一节点、同一目标，在 A/B/C/D 四状态各重复 3 次；不要依赖自动选择组 |
| **控制器 DNS/HTTPS 实际路径** | 主机 curl 正常 ≠ 控制器能连；53 端口/ICS DNS 是独立高发区 | `Get-NetUDPEndpoint -LocalPort 53`、stadiacast `dns.jsonl`、`--bind`/启动顺序、`/_status`、控制器接入后的状态 |
| **Ethernet uplink 结果** | 区分 AX211 同射频/STA+AP 与 ICS/TUN；决定是否需要独立 AP | 按 D2 接线测试；记录 adapter/route/auto-detect 日志 |
| **`ipv6:false` 与半默认路由后的 NLA/路由** | 验证 H1 和候选修复 | E3 中 `Get-NetRoute`、`Get-NetConnectionProfile`、WinRT `GetInternetConnectionProfile()`、热点启动状态 |
| **stadiacast `--bind` 行为** | `/_shutdown` loopback、DNS helper 仍 wildcard、Steam++ 443 兼容性 | 备份后单独测 `--bind`、`--http-ports 8008`；测本地/热点访问 `/_status` 与 `/_shutdown`；看 `Get-NetUDPEndpoint` |

### 5.2 各候选“可以宣布成功”的置信标准

- **系统代理方案（TUN Off）**
  - 热点 On、TUN Off（Meta 不存在/无 198.18 默认路由）时，固定节点连续 3 次/至少 10 分钟：显式代理 Google 204、GitHub 200、Baidu 200；系统代理下 Edge/Chrome 至少 2 个实际站点可打开；直连国内站点正常；控制器经 stadiacast 连接并产生输入（`/_status`、`game=game-started`、XInput 响应）；`443` 与其他加速器的冲突经 `--bind`/模式约定有明确解法；记录“哪些应用不走系统代理”作为已知边界。
  - 这是“浏览器/代理感知应用 + 无线手柄”的同时可用，**不是**“所有 TUN 应用”同时可用。
- **TUN 调优候选**
  - 同一节点、连续 3 个周期：TUN On + 热点 On，等 90 s 后直连/代理目标均成功；debug 日志显示所有公网目标 → WLAN（无 `same name with tun`/invalid）；包捕获看到 WLAN 出包/回包；控制器 DNS/443/DTLS/输入正常；热点关闭再开、TUN 重载后仍可复现；至少 30 分钟无 1030 后的持续失败；回滚能恢复原状；无路由泄漏/无法联网。
  - 仅“某一次 curl 成功”不算；必须覆盖控制器真实路径与代理路径。
- **独立 5GHz AP D1**
  - 控制器 5GHz 关联成功；路由器仅给控制器下发 PC DNS；`dns.jsonl` 有来自控制器 IP 的查询；`play.googleapis.com` 解析到 PC 的 LAN IP；TUN 全开时 PC 的代理、直连、控制器输入同时稳定运行 ≥30 分钟；PC 睡眠唤醒/路由器重启后能恢复；无 Windows 热点/ICS/WFD 状态。
- **Ethernet uplink D2 / USB AP D3**
  - D2：确认 Internet 共享来源 = Ethernet、AX211 不再 STA+AP、TUN auto-detect/显式接口用 Ethernet；其余同 TUN 调优验收。D3：WLAN AutoConfig 8005 的 GUID 确认属于 USB 网卡，其余同上。
- **`system`/`mixed` 栈 + 防火墙放行**
  - 先确认规则只放行目标 core、不长期关闭防火墙；切换后 TUN Up、直连/代理/控制器在热点 On 下通过；回滚 `gvisor` 可恢复；记录防火墙规则并保留可移除名称。
- **任何方案的反证**：若固定节点、TUN Off 基线也失败，先解决节点/上游；若热点 Off + TUN On 也失败，先解决 TUN/上游；若两台不同 AP/路径都失败，更像代理节点本身/订阅。

---

## 6. Stadiacast 443 冲突与 `--bind` / `--http-ports`（独立问题）

### 6.1 1.4.0 源码核对结果（重要）

| 参数/行为 | 1.4.0 实际行为 | 对共存的影响 |
|---|---|---|
| 默认监听 | HTTPS `0.0.0.0:443`（`--https-port 443`）；HTTP 默认 `80,8008`（`--http-ports`）；UDP RTC 从 40000 起、每控制器 2 个；DNS helper `0.0.0.0:53`（UDP+TCP）；SNTP helper `0.0.0.0:123` | 默认 443 与 Steam++ 等抢端口；53 与 ICS DNS 存在绑定顺序敏感性 |
| `--bind <addr>` | 传给 ReceiverConfig；**HTTP/HTTPS 和 RTC UDP 用该地址**；但 `_start_dns`/`_start_sntp` **没有把 `--bind` 传给 helper**（helper 仍默认 `0.0.0.0`） | `--bind 192.168.137.1` 不会把 DNS 缩到热点接口；不要把“53 问题”误以为被 `--bind` 解决 |
| `--http-ports 8008` | 只监听 8008（默认是 80,8008）；`''` 可关闭全部 HTTP 控制端口 | 释放 80，保留 8008 控制；**不释放 443**；官方 setup 文档说 443 是控制器唯一必需端口，80/8008 是本地控制端点；80/8008 被占用时接收器仍可继续 |
| `--advertise-ip` | 写入 ICE candidates 和 DNS sink 的 A 记录（如 `192.168.137.1`） | 必须等于控制器可达地址；独立 AP 时改成 PC 的 LAN IP（如 `192.168.10.96`） |
| `--dns-upstream` | 仅在该参数存在时启动 DNS sink；默认 upstream 192.168.1.1，当前用 `192.168.10.1` | 必须设为可达上游；独立 AP 时仍为路由器 LAN IP |
| `/_shutdown` | **只接受 loopback peer**；`_shutdown` handler 检查 `is_loopback(req.peer[0])` | 若 `--bind 192.168.137.1`，从 127.0.0.1 的常规管理请求可能到不了；用 `--bind` 后要验证；保底用现有 `stop-stadiaremote-停止.vbs`（终止全部 stadiacast.exe/helpers/wired_bridge） |
| DNS helper `SO_REUSEADDR` | `_UdpServer`/`_TcpServer` 设 `allow_reuse_address=True`；`_listening_sockets` 对 HTTP 也设 `SO_REUSEADDR` | Windows 下允许多个绑定/抢占语义；这能解释“先 stadiacast 再起热点才收到 DNS”的旧现象。保持“先启动 receiver/DNS→再启动/重绑热点”的顺序；每次重绑后验证 |

源码位置（v1.4.0）：`src/stadiacast/cli.py`、`src/stadiacast/receiver.py`（`_start_dns`、`_shutdown`）、`src/stadiacast/helpers/dns_sink.py`、`src/stadiacast/http_server.py`、`docs/setup.md`。

### 6.2 建议方案与取舍

1. **把 443 收窄到热点地址**：`stadiacast --preset live --bind 192.168.137.1 --advertise-ip 192.168.137.1 --dns-upstream 192.168.10.1 --gamepad vigem --http-ports 8008`（其余参数按现有脚本）。
   - 可能允许 Steam++/本地加速器在 `127.0.0.1:443` 或另一个地址上监听；但**若加速器绑定 `0.0.0.0:443`，仍可能冲突**（取决于其 socket 选项/绑定顺序；需要在“加速器先启动”和“stadiacast 先启动”两种顺序下测试）。
   - 管理面：`curl http://192.168.137.1:8008/_status`；`http://127.0.0.1:8008` 不再监听。`/_shutdown` 的 loopback 校验可能返回 403；测试后改用现有停止脚本（它按进程名结束全部 `stadiacast.exe`，包括 helpers）。如果必须有 loopback `/_shutdown`，则不要用 `--bind`，或需要改 stadiacast 源码增加独立 loopback 管理监听（当前 1.4.0 不支持）。
   - **不是** TUN 超时的修复；它只解决 443/管理面冲突。TUN 与 `--bind` 不直接冲突，但 DNS helper 仍 wildcard 0.0.0.0:53，需要 E9 验证 53 归属。
2. **只释放 80**：`--http-ports 8008`（不加 `--bind`）——保留 443/53 原行为，控制面只有 8008；如果 80 被别的服务占用，这样最稳妥；但 443 冲突仍在。
3. **模式互斥**：不用无线/加速器时停 stadiacast；已有 `stop-stadiaremote-停止.vbs` 与 `use_pc_hotspot.txt` 机制；确保停热点先/后才切换，避免忘关热点自启。
4. **独立 AP 场景的 `--bind`**：`--bind 192.168.10.96 --http-ports 8008` 可把 443 限制在 LAN IP；`127.0.0.1:443` 的加速器可能共存；同样会失去 loopback `/_shutdown`，需用停止脚本。`--advertise-ip 192.168.10.96`，上游 `192.168.10.1`。若路由器 AP 有客户端隔离，先关闭隔离。
5. **若想要 DNS 只绑定热点接口（当前 1.4.0 CLI 不支持）**：
   - 方案 A：修改/补丁 stadiacast 的 `_start_dns`，把 `--listen <cfg.bind>` 传给 helper（需要改源码/重打包；验证 DNS 启动顺序与 `SO_REUSEADDR`）。
   - 方案 B：启动 receiver 时**不传 `--dns-upstream`**（即不启动内置 DNS sink），单独运行 `stadiacast --helper dns_sink --listen 192.168.137.1 --port 53 --upstream 192.168.10.1 --redirect-ip 192.168.137.1 --log ... --redirect '*.googleapis.com' ...`。helper 的 `--helper` 入口内置；需要与 receiver 生命周期/重启/停止脚本同步，复杂度较高，不如独立 AP 方案。
   - **不要**用 Windows 防火墙阻断 53 来替代绑定修复（会影响主机 DNS/ICS）；不要同时启动 Clash `dns.listen: :53`。
6. **TUN/系统代理与 `--bind` 的交互**：
   - 主机上的 `--bind` 地址仍是本机地址；经代理（系统代理 127.0.0.1:7897 或 TUN）访问 `192.168.137.1:8008` 不应被代理；系统代理 bypass 当前包含 `192.168.*`（`ProxyOverride` 有 `192.168.*`），所以浏览器/curl 可能绕过代理直达；但 TUN 下 `192.168.137.0/24` 有更具体本地路由，应保持直连。
   - 若 `route-exclude-address` 包含 `192.168.137.0/24` 或 `192.168.10.0/24`，仍能到达本地 stadiacast；反之若不小心把本地 LAN 排错可能破坏控制器访问；以控制器实际测试为准。
   - 独立 AP 时把 `--bind` 设为 LAN IP 后，本地 PC 通过 `192.168.10.96:8008` 访问；若浏览器系统代理把 LAN 地址走了代理，确认 `ProxyOverride` 中 `192.168.*` 已存在（当前存在）。

---

## 7. 建议的下一步顺序（给主工程师）

**Top 3 next tests**：① E1 + E2（固定节点矩阵 + debug 接口选择）；② E3 半默认路由 + 去 IPv6（失败再 E4/E7 单变量）；③ D2 Ethernet uplink（有网线时）或 D1 独立 5GHz AP（结构性验证）。第 4 条是贯穿所有方案的控制器验收要求。

1. **先做 E1 + E2**：固定一个已知可用节点；在相同节点上跑 A/B/C/D 四状态各 3 次，同时开 debug 日志确认 `Auto detect interface` 是 WLAN 还是其他。没有这一步，后续任何“修复”都可能被节点/CDN/临时状态噪声误导。**如果 E2 显示确实是 WLAN**，可以停止纠结 auto-detect 误选，转做 H1 的 ICS/NLA/WFP 测试。
2. **再做 E3 半默认路由 + 去 IPv6**（先仅此变量），验证：
   - 路由表：WLAN 是唯一 `0.0.0.0/0`，Meta 只有 `/1` 路由；Meta IPv6 消失；
   - `GetInternetConnectionProfile()` 是否不再是 Meta；
   - 热点 On 后直连/显式代理/控制器是否稳定。
   若成功，继续调 `route-exclude-address` / MTU / 防火墙 / `stack` 做加固；若失败，再按 E4/E7 顺序做显式接口、防火墙 Allow、mixed/system。
3. **并行做结构性判别**：如果能接网线，做 **D2 Ethernet uplink + Windows 热点**；如果目标是长期稳定且能接受硬件，优先验证 **D1 独立 5GHz AP + 控制器专用 DNS**。若 D1 验证成功，TUN 可保持开启；若只想用 Windows 自带热点且 D2 也失败，则目前证据倾向“Windows ICS×TUN 的结构性不兼容”，应停止在 TUN 参数上无边界试错，改用 D1 或系统代理方案。
4. **控制器路径联调（E9/§6）**：无论哪种方案，都必须以“控制器握手+输入+代理同时可用”为验收，而不只是主机 curl。先确定 53/443 归属、启动顺序、`--bind`/`--http-ports`；TUN 调优后用 `--bind` 时注意 `/_shutdown` 失去 loopback 的保底开关。

**若只问“今天先怎么用”**：关闭 TUN，保留系统代理设置 7897 和热点，按 §6 处理 443。这是当前唯一已在本机实测到“无线热点打开时显式代理（7897）与直连同时可用”的状态；系统代理的浏览器/应用路径和控制器握手仍需按 §5.2 验收。主工程师 22:20–32 的结果也支持这一方向。

---

## 8. 关键参考与证据索引

### 本地

- `D:\Desktop\examples\手柄\0.0.1\docs\07-代理冲突根因与应急停用记录.md`（12/16 历史对照实验）
- `D:\Desktop\examples\手柄\0.0.1\docs\02-工作原理.md`（stadiacast 启动顺序、DNS、端口、手柄协议）
- `D:\Desktop\examples\手柄\0.0.1\docs\evidence\proxy-incident-2026-12-16.json`
- `D:\Desktop\examples\手柄\stadia-hub\research\proxy\live-evidence\routes-ipv4-tun-on.txt`（主工程师保存的 TUN On 路由表，包含 WLAN/Meta 双默认、198.18.0.0/30 等）
- `D:\Desktop\examples\手柄\stadia-hub\tools\experiments\hotspot.ps1`（WinRT 热点状态读取；其 start/stop 不应在只读分析中运行）
- 本机只读快照数据：22:13–22:40 的服务/应用日志、WLAN-AutoConfig、WFP Operational、当前适配器/路由/DNS/防火墙/进程查询；节点名/凭据/订阅 URL 已省略。

### 上游源码（已按版本核对）

- Mihomo v1.19.15：<https://github.com/MetaCubeX/mihomo/tree/v1.19.15>
  - 配置/TUN 字段：`config/config.go`（`RawTun`、默认值）、`constant/tun.go`（`StackTypeMapping`）
  - TUN 启动/monitor/auto-detect：`listener/sing_tun/server.go`、`listener/sing_tun/iface.go`
  - 出站接口与 Windows 绑定：`component/dialer/dialer.go`、`component/dialer/bind_windows.go`、`hub/route/configs.go`（`interface-name`）
- sing-tun v0.4.8：<https://github.com/MetaCubeX/sing-tun/tree/v0.4.8>
  - `tun_windows.go`（路由/DNS/WFP strict-route）、`monitor_windows.go`（默认接口算法）、`tun_rules.go`（auto-route 范围与 route-exclude）
- stadiacast v1.4.0：<https://github.com/jkfran/stadiacast/tree/v1.4.0>
  - `src/stadiacast/cli.py`、`receiver.py`、`http_server.py`、`helpers/dns_sink.py`、`docs/setup.md`
- Mihomo TUN 文档（主分支，注意可能领先于 v1.19.15）：<https://wiki.metacubex.one/config/inbound/tun/>；`meta-docs` 原始文件：<https://raw.githubusercontent.com/MetaCubeX/meta-docs/main/docs/config/inbound/tun.md>
- Clash Verge Merge 文档：<https://clashvergerev.com/guide/merge>；Clash Verge 2.4.3 发布说明：<https://clashvergerev.com/en/releases/v2.4.3>；代理绕过说明：<https://clashvergerev.com/guide/bypass>

### 社区/系统现象参考（非本机证明）

- Clash Verge issue #2433（TUN 后断网，移动热点/桥接开关恢复；评论提到公用防火墙放行 `verge-mihomo`、系统代理不要同开）：<https://github.com/clash-verge-rev/clash-verge-rev/issues/2433>
- Clash Party issue #655（TUN 节点超时；多名评论者说关/开热点或 Wi‑Fi 后 TUN 恢复；注意该 issue 本身混有节点/配置问题）：<https://github.com/mihomo-party-org/clash-party/issues/655>
- WFP 1030 与网络中断的用户报告/微软 Q&A：<https://learn.microsoft.com/en-us/answers/questions/1051969/getting-lots-of-transaction-watchdog-timeouts>；`netsh wfp` 文档：<https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/netsh-wfp>
- TUN 虚拟网卡与热点冲突的类似案例（用户问答，非微软官方结论）：<https://learn.microsoft.com/zh-cn/answers/questions/5979586/windows-11-25h2-26200-9168-tun>
- 社区关于 `auto-detect-interface` 把虚拟网卡选出导致断网的案例（macOS，仅说明该机制在真实环境可能发生）：<https://locdd.com/t/topic/110847>

---

## 附录 A：本报告引用的关键数字/断言与来源对照

| 断言 | 来源/核对 |
|---|---|
| 2.4.3 + 内核 v1.19.15 | `clash-verge.exe` 文件版本；`verge-mihomo.exe` 二进制构建字符串 `v1.19.15`/`go1.25.3`；Clash Verge 2.4.3 release notes |
| TUN routes: Meta 0.0.0.0/0 metric 0, WLAN 0.0.0.0/0 metric 0 + interface 35 | 22:22:18 只读 `Get-NetRoute`/`Get-NetIPInterface`；`live-evidence/routes-ipv4-tun-on.txt` |
| Wi‑Fi Direct #2 = ifIndex 20, 192.168.137.1/24, metric 25；WLAN ifIndex 5, 192.168.10.96/24, metric 35 | 22:22 只读命令；WLAN-AutoConfig 8001/8005 |
| Hotspot On/5GHz/WPA2/clientCount 0 | 22:20:27 与 22:22:26 两次 `hotspot.ps1 -Action status` |
| WFP 1030 时间/时长/owner 4172=BFE/mpssvc | Microsoft-Windows-WFP/Operational 1030 XML 与 `Win32_Service` 映射 |
| TUN On 时 monitor 日志为 WLAN | `service_*.log` 中 `[TUN] default interface changed by monitor, => WLAN`；无 Meta/WFD 记录 |
| `auto-route` 在 Windows 为 0/0；strict-route 才装 WFP 过滤器；`stack` 仅 gvisor/system/mixed | 解包 v1.19.15/v0.4.8 源码核对（见 §1.5）；`constant/tun.go`、`tun_windows.go`、`server.go` |
| `--bind` 不传 DNS/SNTP helper；`--http-ports 8008` 仅替换 HTTP 控制端口；`/_shutdown` 只接受 loopback | stadiacast v1.4.0 `receiver.py`/`cli.py`/`http_server.py` 源码；`docs/setup.md` |
| TUN Off + 热点 On 22:20 实测结果 | 本报告只读命令：直连 Baidu 200，显式代理 Baidu 200/Google 204；系统代理已开启 |
| TUN On + 热点 On 22:22 探测结果 | 本报告只读命令：DNS 返回 198.18.x；直连 Google 204/223.5.5.5 404；直连 Baidu 超时/空响应；代理 Baidu 超时/代理 Google 204 |
| 未发现 core 专属防火墙规则、无 5152/5157、Public AllowOutbound | `Get-NetFirewallApplicationFilter`/`Get-NetFirewallRule`/`Get-NetFirewallProfile`、`netsh advfirewall show publicprofile`、Security 日志检索 |

## 附录 B：最小状态记录模板（便于主工程师填表）

| 时间 | TUN (适配器/默认路由) | 热点 | 系统代理 | 固定节点 | 直连结果 | 显式代理结果 | DNS (fake/real) | 新 WFP 1030 | 备注/日志摘要 |
|---|---|---|---|---|---|---|---|---|---|
|  |  |  |  |  |  |  |  |  |  |

> 记录时只写状态与脱敏后的错误类别（`dial DIRECT timeout`、`node endpoint timeout`、`dns resolve failed` 等），不要写节点名、订阅 URL、节点服务器 IP 或凭据。若必须定位节点，用临时编号（Node-A/Node-B）并在报告外保存映射。
