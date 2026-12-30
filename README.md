# ClashUwpUI — Windows 10 原生 UWP 前端 + Mihomo 内核

面向 Windows 10 的代理管理器：界面是原生 XAML + C# 的 UWP 应用（Segoe MDL2 Assets、Early Fluent Design 的 HostBackdrop Acrylic / Reveal / 4px 网格），内核是随包分发的官方 [MetaCubeX/mihomo](https://github.com/MetaCubeX/mihomo)（本包为 v1.19.36，x64）。没有自建代理协议或假节点，代理、规则分流、延迟测试、订阅配置全部由真实 Mihomo 内核执行；功能参考本机 Clash Verge Rev 的订阅/节点/模式/连接/规则/日志/系统代理用法。

仓库：<https://github.com/liqirui1145/clashuwpui>

许可：本项目以 **GNU General Public License v3.0（GPL-3.0）** 发布，详见 [LICENSE](LICENSE) 与 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

- 真实订阅导入：远程 URL 下载 + YAML 校验，或本地 Clash / Mihomo YAML 文件；支持更新、启用、删除。
- 首页仪表盘（1.2 起）：参考 Clash Verge 首页的信息布局，用 UWP 原生卡片重排——当前配置、网络设置（系统代理 / TUN 开关）、代理模式单选、运行状态、流量统计（自绘折线图 + 速度/累计/连接/内核内存）。
- 节点管理：按策略组列出成员（含嵌套组）的**卡片网格**（宽屏 4 列、中屏 3 列、小窗 2 列、窄屏单列），点击切换；对当前组做整体延迟测试。
- 模式：Rule / Global / Direct 实时经外部控制器下发。
- 系统代理：写入当前用户 WinINET（Internet Settings），首次开启前备份，关闭或退出时恢复。
- 连接与规则：实时活动连接、关闭全部连接；规则列表、运行日志。
- 设置：混合端口、日志级别、延迟测试地址、允许局域网、IPv6、统一延迟、系统代理绕过列表，保存并重启内核生效。
- TUN 模式：由 Mihomo 创建虚拟网卡接管整机 TCP / UDP 流量，内置 wintun.dll 0.14.1；可选 gVisor / system / mixed 协议栈；启用时请求管理员权限（UAC）。1.7.4 起 TUN 开启时后台统一接管配置里的 DNS：fake-ip、`respect-rules: false`、国内直连上游，并移除订阅里会经代理回环的 `fallback` / `fallback-filter` / `nameserver-policy` 与强制关闭 DNS IPv6 应答，避免节点慢或故障时 DNS 查询被取消/超时刷爆日志并拖垮连接；**1.8.2 起重写 TUN 控制面**：启动前/管理员退出时清理属于本应用的幽灵 Wintun 设备（按注册表 `Connection\Name = ClashUwpUI*` 识别、`pnputil /remove-device` 删除并轮询确认消失，不再按永远匹配不到的 FriendlyName `Meta Tunnel` 清理）；运行期状态机每 2 秒探测网卡，首次尝试 6 秒快速探测（新提权后台首次创建可能静默失败，重启一次即约 1 秒就绪），之后每次 20 秒（大于 sing-tun 约 15 秒内部重试周期，避免提前杀内核制造更多残留），网卡丢失观察 6 秒，每次启用最多自动恢复 3 次，连续稳定 60 秒重置计数；`state.json` 暴露 `tun_phase` / `tun_error`，首页 TUN 状态显示“正在启动 / 已启用 / 启动失败：原因 / 已关闭”；数据面仍为 mihomo/sing-tun gVisor 用户态栈，没有自写 TCP/IP。修复手记见 [docs/tun-fix-journal-1.8.2.md](docs/tun-fix-journal-1.8.2.md)。
- 托盘常驻（1.3 起）：关闭 UWP 主窗口后后台宿主与 mihomo 继续运行，系统托盘保留图标；点击打开主界面，右键可切换系统代理 / TUN / 退出。重新打开 UWP 会复用已在运行的后台实例。1.7.6 起托盘“退出”在优雅关闭内核、恢复系统代理并写出 `stop.flag` 后，会同时关闭 UWP 主窗口并结束主程序进程（`ClashUwpUI.exe`），不再留下停在“已停止”状态的窗口。
- 90° 纯直角界面：所有卡片、徽标、设置块 XAML `CornerRadius=0`；`SquareCornerService` 在 1809+ 运行时把原生 `Control.CornerRadius` 也归零。
- 低内存：后台裁剪发布（单文件约 16 MB）+ Workstation GC + 周期性工作集回收；托盘常驻（关闭主界面后）后台+mihomo 实测合计工作集约 37.6 MB。
- 首页信息卡（1.4 起）：首页下方新增三块——**IP 信息**（经 Mihomo 混合端口出站查询 ipwho.is：国家/地区、出口 IP 默认打码可点眼睛显示、服务商、组织、位置、自治域、时区、经纬度；每 5 分钟自动刷新，可手动刷新）、**Clash 信息**（内核版本、系统代理地址、混合代理端口、运行时间、规则数量，实时更新）、**系统信息**（操作系统与构建号、开机自启开关、运行模式（标准/管理员）、应用版本、开源许可）。
- IP 纯净度检测（1.6 起，替换 1.5 的“网络体检”）：首页通栏卡片——后台多源采集出口 IP 的类型、匿名标记、滥用风险、DNSBL、RPKI 与定位证据，输出 0–100 本地评估分与 A+/A/B/C/D/F 等级（等级线与评分思路参考 cleanip.io/scoring，非 CleanIP 官方分数）。本地计分规则：网络类型起评（住宅/宽带 92、移动 88、企业 80、机房/托管 56、未知 64）；代理/VPN/Tor 标记（非机房 -16/-20/-35，机房地址被数据源统一标成代理不重复扣分）；proxycheck 滥用风险分（≥75 -18、≥50 -12、≥25 -6）；DNSBL 命中（邮件类 bl.spamcop.net -5，其余每个 -10，总上限 -25）；RPKI 经有效验证为无效时 -8；来源间国家不一致 -6；同州/省内的城市级地理库差异只提示不扣分；未取到或未命中的来源不计分也不虚加干净分。有效来源不足 3/5 或无法确认网络类型时显示“证据不足，暂不评分”。各来源自动重试（ip-api/proxycheck/RIPEstat 3 次、DNSBL 每区 2 次）；每 5 分钟自动复检，可手动“重新检测”。
- 关于页（1.7 起）：左侧导航末尾新增“关于”——应用版本、界面框架、代理内核、后台宿主、系统要求与开源许可；GitHub 仓库 / Releases / Issues 链接（可直接点击打开）与“复制仓库地址”按钮；数据来源与声明（IP 信息、IP 纯净度检测的数据源与口径、第三方组件许可、AI 辅助开发声明）。首页在 1.7 去掉了标题下的概览副标题、IP 纯净度卡底部的口径长说明、IP 信息卡底部小字与页面底部版本文字，这些信息集中到“关于”页。
- 快捷工具（1.7.5 起）：设置页新增“快捷工具”分区，提供 **Steam++（Watt Toolkit）** 一键启动入口——后台优先按“开始”应用（`Get-StartApps` → `shell:AppsFolder\<AppID>`，覆盖 Microsoft Store 版与常见桌面版）唤起，其次检查常见安装目录 / App Paths / 卸载注册表 / 开始菜单快捷方式（桌面版）；未检测到安装时自动打开官网 `https://steampp.net/` 下载页。1.7.6 起该行描述下方追加作者说明文字（入口目的、能加速 GitHub 等但不能加速 X / 谷歌系 / Meta 系 / Telegram 等），并在“启动”旁提供“删除此框”按钮：点击后整个“快捷工具”分区从设置页隐藏，持久化在 `settings.json` 的 `QuickToolsHidden`（改回 `false` 后重启应用，或发送 `set_quick_tools_hidden` 且 `hidden=false` 可恢复）。**1.9.2 起**：这段作者说明不再内联显示，改为首次进入“设置”页时以 UWP `ContentDialog` 原样弹出，底部只放“不再提示”按钮；点击后写入 `settings.json` 的 `QuickToolsNoticeDismissed`（同时写入 UWP `LocalSettings`），之后无论重启都不再弹出，可发送 `dismiss_quick_tools_notice` 命令置位。
- 解锁测试（1.9 起）：左侧导航新增“测试”模块，页面为“解锁测试”——两列自适应卡片（窄屏单列）展示 10 个检测项：哔哩哔哩大陆、哔哩哔哩港澳台、Bahamut Anime、ChatGPT iOS、ChatGPT Web、Disney+、Gemini、Netflix、Prime Video、Youtube Premium。支持“测试全部”与每张卡片单独重测；后台经 mihomo 混合端口（`127.0.0.1:<mixed-port>`）出站、按当前规则与节点检测，最多 4 项并发、单项 20 秒超时、网络错误自动重试一次；结果显示“支持 / 不支持 / 仅自制剧 / 即将上线 / 测试失败 / 待测试 / 测试中…”以及地区代码，并持久化到 `unlock-results.json`。

## 交付物与目录

| 路径 | 说明 |
| --- | --- |
| `dist/ClashUwpUI_1.9.2.0_x64.appxbundle` | 已签名的 UWP 安装包（.NET Native AOT；内含 UWP 前端、裁剪后的 `Backend\ClashUwpUI.Backend.exe`（约 16 MB）、`mihomo.exe`、`wintun.dll`、`geodata\*`） |
| `dist/Dependencies/x64/` | .NET Native Framework / Runtime 2.2、VCLibs 框架依赖 |
| `dist/ClashUwpUI-Dev.cer` | 本地开发签名证书公钥 |
| `dist/Install.ps1` | 一键安装脚本（信任证书、装依赖、注册/更新包并启动） |
| `src/ClashUwpUI/` | UWP 工程源码 |
| `backend/ClashUwpUI.Backend/` | Win32 后台宿主源码（.NET 10、YamlDotNet），负责加载配置、托管 mihomo、订阅下载、系统代理、文件桥接 |
| `backend/payload/` | 官方 `mihomo.exe`、`wintun.dll`（wintun 0.14.1 amd64）、`wintun.LICENSE.txt` 与 `geodata\`（Country.mmdb、geoip.dat、geosite.dat） |
| `tools/build.ps1` | 离线工具链下的 UWP Release 构建脚本 |
| `LICENSE` | GNU GPL v3 全文（与随包 mihomo v1.19.36 的 LICENSE 一致） |
| `THIRD-PARTY-NOTICES.md` | 第三方组件许可（mihomo、Wintun）、GPL-3.0 选择依据、DeepSeek 协议核查与 AI 辅助生成声明 |

## 一键安装 / 启动

右键 PowerShell 运行：

```powershell
powershell -ExecutionPolicy Bypass -File D:\ClashUwpUI\dist\Install.ps1
```

脚本会请求一次管理员权限，把 `dist/ClashUwpUI-Dev.cer` 导入本机“受信任人”存储，安装 `Dependencies\x64` 里的框架包（系统已有更高版本时跳过），再注册 `.appxbundle` 并启动应用。

- 检测到已安装的同一应用时先尝试原位更新；**同版本号不同内容**会被系统拒绝（0x80073CFB），此时回退为卸载重装，卸载会清掉 `LocalState`（已导入的订阅配置、设置、节点选择）。想保留数据请先把清单 `Identity.Version` 提升到更高版本号再构建（原位更新），或先自行备份 `LocalState\Backend`。`Remove-AppxPackage -PreserveApplicationData` 只对以部署模式（松散文件）安装的包有效，对已安装的 appxbundle 会报 0x80073CFA，因此脚本不使用它。
- `dist/ClashUwpUI.exe` 是 .NET Native AOT 产出的原生主程序，但属于 UWP 包身份应用，必须通过包注册/安装后由系统激活；可安装资产是 `.appxbundle` + `Dependencies\x64`，不是裸 exe。
- 开发证书为自签名本地证书，未入公共信任链；在别的机器上安装时脚本会把 `ClashUwpUI-Dev.cer` 导入该机 `LocalMachine\TrustedPeople`。
- 启用 TUN（或应用启动时 TUN 已开启）时，后台宿主会用 `runas` 请求管理员权限（UAC 确认），获批后由管理员实例托管 mihomo；取消授权时 TUN 回落为关闭、应用继续以标准权限运行。关闭 TUN 不需要降权。

## 目录与数据

运行时数据全部在包数据目录：

```
%LOCALAPPDATA%\Packages\ClashUwpUI_drxdpw8qqsy8r\LocalState\Backend\
  incoming\             UWP 暂存的本地 YAML
  profiles\             下载/导入的 Clash YAML（按档案 ID 命名）
  mihomo\               后台生成的 merged config.yaml（交给 mihomo -f）
  state.json            给 UWP 的原子状态快照（不含订阅 URL/token）
  settings.json         设置与系统代理开关
  profiles.json         档案列表；远程档案的完整订阅 URL 存在这里，供“更新”使用
  sysproxy_backup.json  系统代理开启期间的原 HKCU 值备份；关闭/退出时删除
  backend.log           后台宿主与 mihomo stdout 日志（只记录主机名，不打印完整订阅 URL）
  cmd-*.json / ui.heartbeat   文件桥接命令与界面心跳
  elevate.attempt     非管理员实例请求管理员接管时写入的时间戳（20 秒内去重，避免重复弹 UAC）
  stop.flag            托盘菜单“退出”后写入；UWP 轮询看到它就不再自动拉起后台；重新打开 UWP/后台启动时清除
  （可选）注册表 HKCU\Software\Microsoft\Windows\CurrentVersion\Run 的 `ClashUwpUI` 值：首页“系统信息”卡开启“开机自启”后写入，关闭或退出应用不会删除，需在卡片中关闭
```

订阅 URL 属于敏感信息：`state.json`、`backend.log` 和界面日志都不含 token；`profiles.json` 需要保存完整 URL 才能更新订阅，请勿把该目录或本机导入后的截图外传。卸载应用或 `Install.ps1` 回退重装会删除上述数据。

## 架构

```
UWP 前端（AppContainer）
  MainViewModel ── IClashBackend ── ClashBackendBridge
                                      │ 写 cmd-*.json / incoming\*、读 state.json、写 ui.heartbeat
                                      ▼
                         %LOCALAPPDATA%\Packages\ClashUwpUI_...\LocalState\Backend\（文件桥）
                                      ▲
Win32 全信任后台宿主 ClashUwpUI.Backend.exe（单一实例 Mutex，--watchdog，Win32 托盘常驻）
  ├─ 订阅 HTTP 下载（直连 → 重试 → 系统代理回退）
  ├─ YAML 校验与合并（YamlDotNet RepresentationModel）
  ├─ 启动/重启/守护 mihomo.exe（REST 控制器带随机 secret）
  ├─ Win32 系统托盘（隐藏窗口 + Shell_NotifyIcon，纯 P/Invoke；菜单命令写 cmd-*.json）
  └─ WinINET 系统代理（HKCU Internet Settings + InternetSetOption 刷新）
                                      │
                                      ▼
                         mihomo.exe v1.19.36
                           mixed 监听 127.0.0.1:17890，controller 127.0.0.1:19090
```

- **为什么用文件桥**：UWP AppContainer 访问 `localhost` 回环默认被隔离，而 FullTrustProcessLauncher 启动的 Win32 进程没有这个限制；让后台宿主去访问 mihomo 控制器，UWP 只读写自己 `LocalState` 下的文件，不依赖回环豁免，也不受 AppContainer 网络隔离影响。
- **启动方式**：桥接调用 `FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync("watchdog")`；`watchdog` 是清单 `desktop:ParameterGroup` 里定义好的参数组（`--watchdog`），**该重载的参数是参数组 ID，不是命令行**。后台没有收到 `--state-dir` 时，从自身安装路径（`...\WindowsApps\ClashUwpUI_<ver>_x64__<publisherId>\Backend\`）推导出包 FamilyName，定位到自己的 `LocalState\Backend`。
- **端口**：默认混合端口 17890、控制器 19090（与本机 Clash Verge 的 7897/9097 等无冲突）；被占用时后台自动改用空闲端口并保存。控制器只监听 `127.0.0.1`，secret 随机生成并保存在 `settings.json`。
- **配置合并**：删除订阅中的 `port`、`socks-port`、`redir-port`、`tproxy-port`、`listeners`、`external-controller-tls/unix/pipe`，强制写入本应用的 `mixed-port`、`allow-lan`、`mode`、`log-level`、`ipv6`、`unified-delay`、`external-controller`、`secret`、`cors`，按设置写入 `tun.enable` / `tun.stack` / `tun.auto-route` / `tun.auto-detect-interface` / `tun.strict-route` / `tun.dns-hijack`，并设置 `profile.store-selected=true` 让节点/模式选择在重启后保留。`profile.fake-ip` 由订阅决定时按该档案实际配置保留。
- **命令**：`refresh`、`refresh_ip`、`purity_check`、`unlock_test_all`、`unlock_test_item`、`clear_logs`、`set_mode`、`set_system_proxy`、`set_tun`、`set_quick_tools_hidden`、`dismiss_quick_tools_notice`、`set_autostart`、`quit`、`select_group`、`select_proxy`、`test_group`、`close_all_connections`、`apply_settings`、`restart_core`、`import_profile_url`、`import_profile_local`、`update_profile`、`select_profile`、`delete_profile`。
- **IP 纯净度检测**：`state.json` 新增 `purity`（state/checking/ip/score/grade/summary/checked_at/location/type/coverage/low_confidence/auto_refresh_in/error/factors[{id,label,detail,status,delta}]）。后台线程在内核运行时自动执行（每 300 秒，手动命令 `purity_check`），所有请求经 `WebProxy(127.0.0.1:<mixed_port>)` 出站：`ipwho.is` 出口信息（已有 IP 信息卡的同源快照）+ `ip-api.com`（HTTP，proxy/hosting/mobile/reverse 等）+ `proxycheck.io`（risk/proxy/vpn/type）+ Google DoH `https://dns.google/resolve` 查询 4 个 DNSBL（zen.spamhaus.org、bl.spamcop.net、dnsbl.dronebl.org、all.s5h.net，DoH 返回 NXDOMAIN 视为未收录，127.255.255.x 视为无结论）+ RIPEstat（先 `network-info` 取实际广播前缀与起源 ASN，再 `rpki-validation` 校验）；失败来源自动重试并记为“未检测”。评分在本机计算，不调用 cleanip.io 官方 API（其 `/api/v2/{ip}` 需要 `X-API-Key`，无 key 返回 401）。
- **首页信息卡**：`ip_info` 与 `system_info` 写入 `state.json`。IP 查询由后台异步执行（不阻塞主循环），先经 mihomo 混合端口 `127.0.0.1:<mixed_port>` 出站访问 `https://ipwho.is/`，失败再直连回退；成功每 300 秒刷新，失败 60 秒后重试，界面“刷新”按钮发 `refresh_ip`。真实 IP 只写入本机 `state.json`（供界面显示/打码切换），不写入 `backend.log`。开机自启写入当前用户 Run 项，值为 `explorer.exe shell:AppsFolder\<PackageFamilyName>!App`。
- **托盘常驻与退出**：后台宿主启动后立即创建系统托盘图标（隐藏窗口类 `ClashUwpUITrayWindow`，纯 P/Invoke，不引入 WinForms）。关闭 UWP 主窗口不会结束后台：宿主继续轮询内核、写状态并保留托盘。托盘左键单击/双击打开主界面（`explorer.exe shell:AppsFolder\<Family>!App`），右键菜单：打开主界面 / 系统代理（勾选）/ TUN 模式（勾选）/ 退出 ClashUwpUI；悬停提示每 2 秒刷新“系统代理:开/关 · TUN:开/关”。菜单通过写命令文件与主循环通信：`set_system_proxy`、`set_tun`、`quit`。
  - `quit`：优雅关闭 TUN → 终止 mihomo → 恢复系统代理 → 写最终 state（`status=stopped`）→ 写 `stop.flag` → 删除托盘图标并退出。
  - UWP 轮询发现 `state.json` 超过 3 秒未更新且无 `stop.flag` 时自动重新拉起后台；检测到 `stop.flag` 则不再拉起。重新打开 UWP（`StartAsync`）或后端重新启动时清除 `stop.flag`，并复用/重建后台。订阅下载/更新期间状态刷新会被阻塞（最长约 30 秒/次并带重试），UWP 对这两类命令把自动重启判定推迟 100 秒；`apply_settings` 推迟 30 秒。
  - `set_tun`：托盘切换 TUN，非管理员实例启用时走与界面相同的 UAC 提权移交（旧实例退出并移除托盘，管理员实例接管后重建托盘）。
  - 后台被任务管理器强杀时不会写 `stop.flag`，UWP 开着会自动拉起。
- **状态快照**：`state.json` 为原子替换写入（临时文件 + rename，失败重试并带直接覆盖兜底），UWP 读取时以 `FileShare.ReadWrite | FileShare.Delete` 打开，避免与后台替换写入冲突。字段：`backend{status,error,core_version,pid,controller,mixed_port,uptime_seconds}`、`mode`、`system_proxy_enabled`、`quick_tools_hidden`、`quick_tools_notice_dismissed`、`settings{...}`、`active_profile_id`、`profiles[]`、`selected_group`、`groups[]{name,type,now,selectable,members[]{name,type,latency,alive,current}}`、`rules[]`、`rule_count`、`connections[]`、`connection_count`、`upload_total`、`download_total`、`logs[]{time,level,message}`、`tun_phase`、`tun_error`、`unlock{state,checking,error,items[]{key,name,status,region,detail,checked_at}}`。
- **系统代理**：写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings` 的 `ProxyEnable`/`ProxyServer`/`ProxyOverride`，并调用 `InternetSetOption(39/37)` 通知 WinINET。首次开启把原值备份进 `sysproxy_backup.json`；关闭时写回备份并删除备份文件；后台正常退出（含托盘“退出”与提权交接时的旧实例退出）也恢复。`_http` 控制器调用不使用任何系统代理。
- **注册表虚拟化**：打包的完全信任进程默认和 UWP 一样会把 HKCU 写入重定向到包私有 hive，外部进程看不到。清单因此声明了 `rescap:unvirtualizedResources` 能力并在 `<Properties>` 中设置 `desktop6:RegistryWriteVirtualization=disabled`（见 `Package.appxmanifest`），系统代理才真正写到当前用户真实注册表。该属性自 Windows 10 1903（18362）起支持；1709–1809 上它会被忽略，系统代理只落在包的虚拟注册表里，其他应用看不到（内核与 17890 混合端口的本地代理仍可正常使用）。
- **TUN 模式**：
  - 设置项 `TunEnabled` / `TunStack` 保存在 `settings.json`。开启时，非管理员后台宿主通过 `Process.Start(Verb=runas)` 重新启动自身（参数 `--state-dir <dir> --watchdog --elevated`）并退出；管理员实例等待最多 10 秒接管互斥量 `Local\ClashUwpUIBackend`。`elevate.attempt` 时间戳防止 20 秒内重复弹 UAC。
  - 管理员实例以 `tun.enable=true`、`tun.auto-route=true`、`tun.dns-hijack=[any:53, tcp://any:53]`、`tun.device=ClashUwpUI` 启动 mihomo；wintun.dll 0.14.1（amd64）随包放在 `Backend\`，由 mihomo 通过 `LoadLibrary("wintun.dll")` 加载。
  - DNS：TUN 开启时构建器保证 `dns.enable=true`，缺省补 `listen: 127.0.0.1:1053`、`enhanced-mode: fake-ip`、`fake-ip-range: 198.18.0.1/16`、`default-nameserver` 与 `nameserver`（订阅自带的 dns 字段保留，仅补缺与强制 enable）；基线配置内置同样的 DNS 与 fake-ip-filter。
  - 停止/重启内核（应用关闭、`restart_core`、`apply_settings`、切换/更新订阅等）前，若当前内核启用了 TUN，先 `PATCH /configs {"tun":{"enable":false}}`，随后轮询等待最多约 2.7 秒（300ms + 12×200ms）确认 `ClashUwpUI` 适配器从系统网络接口消失、路由回收，再终止 mihomo——避免强杀留下幽灵设备；若仍存在，下次启动前由管理员清理兜底。
  - 启动 TUN 前（以及管理员实例启动/退出时），管理员实例清理属于本应用的残留/幽灵 Wintun 设备：枚举 `SWD\WINTUN\*`，按注册表 `HKLM\SYSTEM\CurrentControlSet\Control\Network\{4D36E972-E325-11CE-BFC1-08002BE10318}\<GUID>\Connection\Name` 匹配 `ClashUwpUI*`（幽灵设备的 PnP FriendlyName 是 `Meta Tunnel`，不是 `ClashUwpUI`），用 `pnputil /remove-device` 删除并轮询确认消失。`Remove-PnpDevice` 对 `CM_PROB_PHANTOM` 设备无效；网卡名用 `ClashUwpUI` 避免与其他客户端（如 Clash Verge）的 TUN 冲突。
  - 运行期状态机（`CheckTunAdapterHealth`）：每 2 秒探测；首次尝试 6 秒未见网卡即重启内核（新提权后台首次创建可能静默失败，重启后通常约 1 秒就绪），之后每次 20 秒（大于 sing-tun 约 15 秒内部重试周期，避免在重试前杀内核）；网卡出现后丢失观察 6 秒；最多自动恢复 3 次，连续稳定 60 秒重置计数；阶段写入 `tun_phase`（disabled/elevating/starting/waiting/recovering/active/error）、原因写入 `tun_error`。
  - 运行时 `PATCH /configs {"tun":{"enable":true}}` 在 mihomo v1.19.36 上虽返回 204 并创建网卡，但不会配置 TUN 地址/路由（实测为 APIPA 169.254），因此**启用 TUN 必须通过带 TUN 配置重启内核**；`PATCH` 仅用于优雅关闭。
  - 状态快照新增 `backend.elevated`（是否管理员实例）、`settings.tun_enabled`、`settings.tun_stack`、`tun_phase`、`tun_error`；界面摘要显示 TUN 的真实阶段与失败原因。

## 界面清单

导航（1.2 起）：**首页、代理、订阅、连接、规则、日志、设置**；启动默认进入首页。（1.7 起导航末尾新增 **关于**，排在“设置”之后；1.9 起在“规则”后新增 **测试**。）原“模式设置”独立页面不再占用导航，模式切换放在首页的“代理模式”卡片（页面文件保留）。

全局外观（1.3 起）：所有自定义块（卡片、徽标、统计块等）改为 90° 纯直角（XAML `CornerRadius=0`）；`Services\SquareCornerService.cs` 在页面导航后遍历视觉树，把 1809+ 原生控件的 `Control.CornerRadius` 也设为 0（1709 上自动跳过）。页面关闭了 Frame 缓存（`NavigationCacheMode=Disabled`、`Frame.CacheSize=0`）以降低 UWP 内存。

- **首页**（1.6 起）：顶部为逐行配对的 2×2 卡片（窄屏单列，顺序：当前配置 → 代理模式 → 网络设置 → 运行状态）：第 1 行“当前配置”（配置名、当前节点、策略组、内核版本）|“代理模式”（Rule / Global / Direct 单选与当前模式）；第 2 行“网络设置”（系统代理、TUN 开关）|“运行状态”（内核状态/详情、TUN 状态、规则数）。四张卡都放在同一个 Grid 的配对行里并保持默认 Stretch，因此每行左右卡片底边严格对齐（不再出现一列空一截）。其下为通栏 **IP 纯净度检测** 卡：大号本地评估分（≥81 绿 / 46–80 琥珀 / <46 红）+ 等级框、摘要、出口 IP、位置/运营商、6 行证据（网络类型、代理·VPN、滥用风险、黑名单、路由·定位、证据覆盖；状态图标 + 文案 + 扣分角标）、来源覆盖与“上次检测……倒计时”信息、以及评分口径说明（参考 cleanip.io/scoring，非官方分）；右上角仅“重新检测”按钮。再下方是“流量统计”卡（自绘折线图，60 个采样约 30 秒窗口 + 6 个统计块，窄屏 2×3 / 宽屏 3×2）和三块信息卡：**IP 信息**（左）与 **Clash 信息**、**系统信息**（右列堆叠）——具体内容见 1.4 条目。（1.7 起首页不再显示标题下的概览副标题、IP 纯净度卡底部的评分口径长说明、IP 信息卡底部小字与页面底部版本行；评分口径与数据来源信息集中在“关于”页。）
- **代理**：顶部卡片包含策略组 ComboBox、当前生效节点、成员数与“测试延迟”按钮；下方 GridView 卡片网格，每张卡片显示节点名（最多两行）、协议徽标、延迟（按阈值着色：≤200ms 绿、≤500ms 琥珀、更高/超时红、未测灰）和“当前”标记。网格列数与卡片宽度由可用宽度计算：≥1000 四列、≥700 三列、≥440 两列，更窄单列。
- **订阅**：配置名称 + 订阅链接输入、导入订阅链接、配置档案列表（名称/类型/主机/更新时间/大小/当前标记）、更新所选订阅、启用所选配置档案、删除所选配置档案、导入本地 YAML（FileOpenPicker）。导入/更新会把该档案设为当前配置并重启内核加载。
- **连接**：累计流量卡、当前活动连接列表（目标/协议/流量/规则/链路）、关闭全部连接。
- **规则**：当前配置的规则列表（类型/载荷/出口策略），显示前 500 条并标注总数（订阅实测 522 条）。
- **测试（1.9 起）**：解锁测试页。10 张流媒体/AI 服务卡片（两列自适应，窄屏单列），每张显示服务名、状态徽标、地区代码、测试时间与单独的刷新按钮；右上角“测试全部”。检测逻辑全部在后台：使用浏览器 UA 经 mihomo 混合端口出站，按当前规则与节点请求各服务自己的接口/页面并解析（B 站 playurl code、Bahamut deviceid/token、ChatGPT iOS 响应文本、ChatGPT Web `cookie_requirements` + Cloudflare trace、Disney+ 设备/令牌/GraphQL 与主页面回退、Gemini 页面 `,2,1,200,"XXX"` 标记、Netflix Fast.com API 与 title 页面兜底、Prime Video `currentTerritory`、YouTube Premium 页面文本与地区提取）；结果写入 `state.json` 的 `unlock` 并持久化到 `unlock-results.json`。
- **日志**：只读、可滚动 TextBox；CommandBar 提供“复制日志”“清空日志”；最多保留最近 300 条（后端日志与 UI 操作日志合并），复制只写系统剪贴板且不覆盖真实日志。
- **设置**：MDL2 设置行（标题 + 说明 + 控件）；混合端口、日志级别、延迟测试地址、允许局域网、IPv6、统一延迟、**TUN 模式开关与 TUN 协议栈 ComboBox（gVisor / system / mixed）**、系统代理绕过列表；“应用并重启内核”“重启内核”；只读内核信息卡（内核版本、控制器地址、PID、控制器端口）。设置行自身宽度不足 560 epx 时控件换行到说明下方；页面外层按 320 / 720 / 1024 断点调整边距与滚动区域。首次进入本页（1.9.2 起）会以弹窗展示 Steam++ 入口说明，点“不再提示”后永久关闭。
- **关于**（1.7 起）：应用信息（版本、UWP/XAML/C# · 最低 Windows 10 1709 / 16299 · x64、mihomo v1.19.36、.NET 10 后台、GPL-3.0）；项目与反馈（GitHub 仓库 / Releases / Issues 三个可直接点击的链接 + “复制仓库地址”按钮与复制结果提示）；数据来源与声明（IP 信息 ipwho.is；IP 纯净度检测的本地多源评估及口径说明；第三方组件许可；AI 辅助开发声明）。

（旧版“模式设置”页文件仍保留在工程中，导航中已由首页模式卡片取代。）

## 构建

### UWP 前端

环境要求：

- Windows 10 1709 或更高（本机用 Windows 10 22H2 19045 验证）。
- Release 产物使用 `.NET Native` AOT 编译；依赖 `Microsoft.NET.Native.Framework 2.2`、`Microsoft.NET.Native.Runtime 2.2`、`Microsoft.VCLibs.140.00`（随 `dist\Dependencies\x64` 提供）。
- 本机工具链已展开在 `D:\ClashUwpUI\tools\`（无需在 C 盘安装完整 Visual Studio）：
  - `tools\msbuild`：MSBuild 17.14、Roslyn、NuGet 资产解析目标、UWP XAML/Appx 打包目标；
  - `tools\WindowsKits\10`：Windows 10 SDK 19041（UWP 托管组件、XAML 编译器、makeappx、signtool、cdb）；
  - `tools\dotnetcoreuwp`：Microsoft.Net.CoreUWP 提取出的 .NETCore v5.0 引用程序集；
  - `tools\sdk-sdks\ExtensionSDKs\Microsoft.VCLibs\14.0`：VCLibs 扩展 SDK；
  - `tools\nuget-packages`：NuGet 缓存。
- 首次恢复 NuGet 包需要访问 nuget.org；恢复后 `tools\build.ps1` 可离线构建。

```powershell
powershell -ExecutionPolicy Bypass -File D:\ClashUwpUI\tools\build.ps1
```

构建脚本只负责 UWP 部分；它假定 `src\ClashUwpUI\Backend\` 里已经放好当前版本的后台 exe 与 mihomo 载荷（仓库中已就绪）。完整 VS 环境下也可用 `ClashUwpUI.sln` 选择 `Release | x64`。

项目使用 `Microsoft.NETCore.UniversalWindowsPlatform 6.2.14`，`TargetPlatformVersion=10.0.19041.0`，`TargetPlatformMinVersion=10.0.16299.0`。没有引用 `Microsoft.UI.Xaml`、Windows App SDK 或任何 WinUI 资源字典。Release 启用 `UseDotNetNativeToolchain=true`、`ProjectNProfileEnabled=true`、`RuntimeIdentifier=win10-x64`，`Properties\Default.rd.xml` 保留应用程序集全部成员。含后端载荷的 `.appxbundle` 约 41.5 MB（64 MB mihomo.exe + 裁剪后约 16 MB 的后台单文件 exe 等压缩而成）。

手工构建链额外为 `FullTrustProcessLauncher` 引用了 SDK 的 `References\10.0.19041.0\Windows.ApplicationModel.FullTrustAppContract\1.0.0.0\Windows.ApplicationModel.FullTrustAppContract.winmd`（见 `ClashUwpUI.csproj` 的 `ClashWindowsSdkRoot` 与 `Reference`）。

### 后台宿主（改了后端代码才需要）

需要 .NET 10 SDK。在本机已配置的环境变量（临时目录、NuGet 缓存、dotnet home 都在 D 盘）下执行：

```powershell
dotnet publish D:\ClashUwpUI\backend\ClashUwpUI.Backend\ClashUwpUI.Backend.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false -o D:\ClashUwpUI\backend\publish

Copy-Item D:\ClashUwpUI\backend\publish\ClashUwpUI.Backend.exe D:\ClashUwpUI\src\ClashUwpUI\Backend\ -Force
```

`mihomo.exe`、`wintun.dll` 与 `geodata\` 从 `backend\payload\` 复制到 `src\ClashUwpUI\Backend\`（第三方二进制不提交进 Git，见 `.gitignore`；发布页的安装包已包含）。内核来自官方发布页 <https://github.com/MetaCubeX/mihomo/releases>（`mihomo-windows-amd64-compatible-v1.19.36.zip`）；`wintun.dll` 来自 <https://www.wintun.net/builds/wintun-0.14.1.zip> 的 `bin\amd64\wintun.dll`（附 `wintun.LICENSE.txt`）；`geodata\Country.mmdb`、`geoip.dat`、`geosite.dat` 取自本机 Clash Verge 的数据目录，供离线 Geo 规则匹配使用。改完重新运行 `tools\build.ps1` 并安装。

后台源码：`Models.cs`（设置/档案/备份模型与 JSON 源生成上下文）、`SystemProxyManager.cs`、`MihomoConfigBuilder.cs`、`Program.cs`（宿主循环、命令处理、订阅、控制器客户端、状态快照）。

后台发布启用了裁剪与低内存选项：`<PublishTrimmed>true</PublishTrimmed>`、`<TrimMode>partial</TrimMode>`、`<JsonSerializerIsReflectionEnabledByDefault>true</JsonSerializerIsReflectionEnabledByDefault>`（.NET 10 裁剪默认禁用反射式 JSON，state/设置/档案序列化会失败；需显式开启并让 YamlDotNet 等在 partial 模式下保留）、`<InvariantGlobalization>true</InvariantGlobalization>`、Workstation GC（`ServerGarbageCollection=false`、`ConcurrentGarbageCollection=false`）。`<ApplicationIcon>Assets\app.ico</ApplicationIcon>` 让单文件 exe 带图标，托盘通过 `ExtractIconExW` 从 exe 提取。发布产物 `ClashUwpUI.Backend.exe` 约 16 MB（原先约 70 MB）。源码新增 `TrayIcon.cs`（Win32 托盘 + 菜单，纯 P/Invoke）、`NativeMemoryTrim.cs`（工作集回收）。

## 平台版本与防护逻辑

### 1. 最低版本依据

- `NavigationView`、`AcrylicBrush`（含 `BackgroundSource="HostBackdrop"`）、`RevealBrush`、`Grid.RowSpacing`、`StackPanel.Spacing` 均在 Windows 10 1709（SDK 16299 / UniversalApiContract v5）引入。
- 每页 `MinVersion=10.0.16299.0`；`MaxVersionTested=10.0.19041.0` 只表示最高测试版本，不抬高最低版本。
- 没有使用 1809 才加入的 `NavigationView.PaneDisplayMode`、1803 才加入的 `IsBackButtonVisible` / `PaneTitle` / `TintLuminosityOpacity`。`NavigationView` 使用 16299 就存在的 `CompactModeThresholdWidth="720"` / `ExpandedModeThresholdWidth="1024"` 与 Auto 自适应（Minimal → Compact → Expanded，宽屏时应用 HostBackdrop 亚克力）。启动时用 `ApplicationView.TryResizeView` 请求 1024×720，最小窗口 320×320。
- 新增的 FullTrust 后台、`rescap:runFullTrust` / `unvirtualizedResources`、`desktop:fullTrustProcess` 扩展均为打包应用既有能力；`desktop6:RegistryWriteVirtualization` 仅在 1903+ 生效（见“注册表虚拟化”）。

### 2. Acrylic 回退

1. `Materials.xaml` 的 Dark / Light 字典为导航背景键提供原生 `AcrylicBrush`（`BackgroundSource="HostBackdrop"`、`TintColor`、`TintOpacity`、不透明 `FallbackColor`），不含 Mica / DesktopAcrylicBackdrop。
2. 高对比度：`HighContrast` 字典用系统窗口色 `SolidColorBrush` 覆盖同名导航背景资源。
3. 节电模式 / 关闭透明效果：`AcrylicMaterialService` 监听 `PowerManager.EnergySaverStatusChanged`、`UISettings.AdvancedEffectsEnabledChanged`，满足条件时把导航背景键替换为当前主题的实色画刷，恢复后移除覆盖。`AdvancedEffectsEnabled` 访问前用 `ApiInformation.IsPropertyPresent/IsEventPresent` 检查。

### 3. Reveal 在 Win11 自动禁用

- `PlatformCapabilities` 从 `AnalyticsInfo.VersionInfo.DeviceFamilyVersion` 解码系统版本：`SupportsReveal` 仅在 Windows 10、build `16299–21999`、contract v5 存在、`RevealBrush` 类型存在且非高对比度时为真；Windows 11（`>= 22000`）禁用 Reveal。
- `RevealBehavior.Manage` 挂在 ListViewItem 样式上：容器 `Loaded` 后查找 `RevealLayer`，Win10 保留并由 VisualState 激活 Reveal；Win11 / 高对比度 / API 缺失时折叠 `RevealLayer`，悬停实色底、选中条、焦点环仍工作。

### 4. 图标、字体、主题

- 显式图标全部是 `Segoe MDL2 Assets` 的 Glyph；`SymbolThemeFontFamily` 覆盖为 MDL2，使导航/命令栏原生模板符号也锁定 MDL2。
- 正文 `Segoe UI`，按 UWP 字号层级建立 Caption 12/16、Body 14/20、BodyStrong 14/20 SemiBold、Subtitle 20/28、Title 28/36 SemiLight；Margin/Padding/Spacing 均为 4 的倍数。
- 跟随系统 Light / Dark；`AccentColorService` 读取 `UISettings` 强调色并监听变化，用于选中条与焦点环。

## 无障碍

- 交互控件设置 `AutomationProperties.Name` / `HelpText`，标题设置 `HeadingLevel`。
- 数值文本的读屏名称（1.7.7）：首页 IP 纯净度评分、纯净度等级、国家或地区代码、出口 IP 四个数值 TextBlock 不再用固定标签覆盖实际值，而是绑定带上下文的动态 `AutomationProperties.Name`（由 `MainViewModel` 的 `PurityScoreAccessibleText` / `PurityGradeAccessibleText` / `IpCountryCodeAccessibleText` / `IpAddressAccessibleText` 生成）。例如评分读作“纯净度评分：88 分”或“纯净度评分：暂无（证据不足）”，国家代码读作“国家或地区代码：CN”，IP 隐藏时读作“出口 IP 地址已隐藏，按“显示 IP”按钮可朗读具体地址”，点击显示后读作“出口 IP 地址：x.x.x.x”。
- 实时区域（1.7.7）：首页“内核状态”与 IP 纯净度结论（`PuritySummaryText`）TextBlock 设置 `AutomationProperties.LiveSetting="Polite"`，`HomePage` 在 `ViewModel.PropertyChanged` 中响应变化并显式对对应 TextBlock 触发 `AutomationEvents.LiveRegionChanged`，Narrator 等读屏器会朗读内核状态变化与纯度检测结论；关于页“已复制到剪贴板”提示同样设置 LiveSetting 并在复制后触发事件。
- 补充 HelpText（1.7.7）：Rule / Global / Direct 三个模式单选的用途说明；TUN 开关的用途与 UAC 提示；出口 IP 显示/隐藏眼睛按钮的说明；流量折线图已有“实时流量图 / 最近约 30 秒的上传与下载速率折线图”名称与说明。
- 装饰性图标继续全部排除在无障碍树外：纯度证据行的状态 FontIcon 与所有 MDL2 字形 TextBlock 均标记 `AccessibilityView="Raw"`；带名称的卡片 Border 作为 Group 暴露（当前配置 / 代理模式 / 网络设置 / 运行状态 / IP 纯净度检测 / 流量统计 / IP 信息 / Clash 信息 / 系统信息 / 应用信息 / 项目与反馈 / 数据来源与声明 / 策略组控制）。
- ListView 容器名称与说明在 `ContainerContentChanging` 时由 `Controls\ListItemAccessibility.cs` 显式赋值（= 项名称 / 副标题），因为打包 XAML 下 `ItemContainerStyle` 里的 `{Binding}` 不生效；模板内正文标为 `Raw` 避免重复朗读。实测节点项读作“节点名 + 协议 + 延迟”，配置档案项读作“名称 + 远程订阅/主机/更新时间/大小”，连接项读作“目标 + 协议 + 规则 + 链路”。
- 自定义 ListViewItem 模板含 2px 焦点环；原生 ToggleSwitch / ComboBox / RadioButton / TextBox / CommandBar 保留 UWP 的 Tab 与键盘行为；高对比度下全部改用系统窗口色 / 文本色。

## 已验证行为（Windows 10 19045 x64）

- `tools\build.ps1` 构建 Release（.NET Native AOT）成功；`Install.ps1` 安装、注册并启动。
- 1.2.1.0 界面重排版实测（Windows 10 19045）：从 1.2.0.0 原位升级保留订阅数据；启动默认进入“首页”并显示当前配置、系统代理/TUN 开关、模式单选、运行状态与流量统计卡片。
- 首页实时数据：绕开系统代理，用原始 socket 经 `127.0.0.1:17890` 限速下载本地 10 MB 文件（mihomo 处于 Direct 模式），UI 显示“下载速度 3.39 MB/s、活动连接 8、上传量 1.2 KB、下载量 18.56 MB、内核内存 30.91 MB”，折线图纵轴刻度自动变为 5.00 MB/s；后台 `upload_speed`/`download_speed`/`memory_usage` 同步更新，空闲后速率回到 0 B/s。速率由后台对 `/connections` 的累计字节按约 0.9 秒采样差分得到；内存取 mihomo 进程 `WorkingSet64`。
- 首页模式单选：点击“直连”后状态 `mode=direct`，再点击“规则”恢复 `mode=rule`，策略组与当前节点保持不变。
- 代理页卡片网格：1546 宽窗口（内容区约 1232）下 4 列（每卡内容 296×98）；1012 宽窗口下 3 列（292×98）；约 342 宽窄屏单列（296×98），无横向溢出。点击“主力C”卡片后状态当前节点切换为“美国-美西极速-rl(主力C)gemini”。卡片容器可被 UI Automation 读出真实节点名、协议与延迟。
- 1.3.1.0 托盘/直角/内存实测（Windows 10 19045）：
  - 关闭 UWP 窗口（taskkill ClashUwpUI.exe）后，后台宿主与 mihomo 继续运行，`state.json` 时间戳持续刷新（18:05:01 → 18:05:03 → 18:05:21），托盘隐藏窗口 `ClashUwpUITrayWindow` 存在；
  - 通过 WM_COMMAND 模拟托盘菜单：打开主界面（拉起 UWP 进程 7728，复用同一后台 PID 5140）；系统代理开/关（HKCU `1 / 127.0.0.1:17890` ↔ `0 / 127.0.0.1:7897`）；退出（后台+mihomo 退出、托盘消失、写 `stop.flag`、最终 state `status=stopped`；UWP 保持打开 5 秒以上未自动拉起后台）；重新打开应用后 `stop.flag` 清除、后台/内核/托盘重建、订阅数据完整；
  - 托盘常驻空闲内存（关闭 UWP 窗口约 16 秒后）：后台 WS **17.8 MB** + mihomo WS **19.8 MB** = **37.6 MB**；性能计数器 “Working Set - Private” 分别 9.9 MB / 15.0 MB，合计 **24.9 MB**，低于 50 MB。独立空白测试实例空闲可达后台 8.7 MB + mihomo 4.1 MB；
  - 主界面打开时：UWP 68.0 MB + 后台 34.5 MB + mihomo 28.3 MB（工作集；后台/内核随后由周期回收继续下降）；UWP 的 .NET Native/XAML 进程是主界面打开时的大头，关闭窗口即释放；
  - 直角：全部页面/控件 XAML 的 Border `CornerRadius` 已改为 0；`SquareCornerService` 在 1809+ 运行时遍历视觉树把 `Control.CornerRadius` 置 0（1709 自动跳过）。CUA 窗口截图接口报 `WINDOW_CHANGED`，未做像素级截图验证，只做了源码与运行时路径检查。
- 1.4.0.0 首页信息卡实测（Windows 10 19045）：
  - 首页下方新增三卡：**IP 信息**（左列）与 **Clash 信息**、**系统信息**（右列堆叠），真实界面截图核验排版正常（1920×1040 最大化窗口，滚到下半区）。
  - IP 信息：后台经 mihomo 混合端口出站查询 `https://ipwho.is/` 成功（`via=mihomo`），得到国家/地区 `United States / US`、位置 `Newark, New Jersey`、服务商/组织 `OVH SAS`、自治域 `AS16276`、时区 `America/New_York`、经纬度与坐标文本；`ip_info.state=ok`，成功后半分钟采样 `auto_refresh_in` 由 300 递减（实测 291/286/263…）；界面点击“刷新 IP 信息”后 2 秒内 `ip_info.updated` 刷新且倒计时重置为 300s；眼睛按钮默认打码，点击后切换为显示、按钮标签变为“隐藏 IP”，再点恢复打码。
  - Clash 信息：显示内核版本 `v1.19.36 Mihomo`、系统代理地址 `127.0.0.1:17890`、混合代理端口 `17890`、运行时间 `H:MM:SS`（每秒更新，如 `0:00:58`）、规则数量 `522`，全部来自真实 `state.json`。
  - 系统信息：`Windows 10 Pro · 19045.7548`、运行模式 `标准模式`（管理员实例时显示 `管理员模式`）、应用版本 `v1.4.0`、开源许可 `GPL-3.0`；通过 UI Automation 切换“开机自启”开关：On → HKCU `Software\Microsoft\Windows\CurrentVersion\Run` 写入 `ClashUwpUI = explorer.exe shell:AppsFolder\ClashUwpUI_drxdpw8qqsy8r!App` 且 `system_info.autostart=true`；Off → 该值被删除、`autostart=false`。
  - 安装升级：从 1.3.1.0 原位升级到 1.4.0.0 后订阅数据、3 策略组、522 规则、系统代理设置全部保留；`Package.appxmanifest` 版本 1.4.0.0，`dist\Install.ps1` 已指向新包（脚本保持 UTF-8 BOM 以兼容 Windows PowerShell 5.1）。
- 1.6.1.0 IP 纯净度检测 + 配对布局实测（Windows 10 19045）：
  - 布局：顶部改为 2×2 配对 Grid（当前配置 | 代理模式；网络设置 | 运行状态），四张卡在行内保持 Stretch，左右卡片底边逐行对齐（最大化 1936×1056 实机截图核验，两行底边平齐），通栏 IP 纯净度检测卡位于其下，不再出现“这列空一截、那列空一截”。1.5 的网络体检卡及其后端健康检查、一键修复逻辑全部移除（源码扫描 Health/health_check/repair_health 无残留）。
  - 数据中心出口实测（15.204.94.199，OVH SAS）：ip-api hosting=true、proxy=true；本地评估 **50 分 C 级** = 机房/托管起评 56 − proxycheck 滥用风险 33/100 扣 6；5/5 来源有效（ipwho.is、ip-api、proxycheck、DNSBL×4、RIPEstat），4 个 DNSBL 未命中，RPKI 有效（路由 15.204.0.0/17），机房被数据源标代理不重复扣匿名分。
  - 住宅出口实测（恢复订阅后的默认节点，82.152.164.140，Hytron Network Services Limited）：ip-api hosting=false → 住宅/宽带起评 92 − proxycheck 33/100 扣 6 = **86 分 A 级**；5/5 来源有效，RPKI 有效（82.152.164.0/24），3 个 DNSBL 已查未命中；ipwho.is 与 ip-api 的州/省名称不一致（Hong Kong / Kowloon）只在“路由·定位”行提示、不扣分。
  - UI Automation 点击“重新检测 IP 纯净度”：12 秒内完成复检，`purity.checked_at` 由 19:51:55 更新为 19:52:20，分数与来源覆盖保持 86 / 5/5；界面只有“重新检测”一个按钮，不包含“CleanIP 官方报告”跳转。
  - 低覆盖保护：有效来源少于 3/5 或无法确认网络类型时，`grade` 置空、界面显示“证据不足，暂不评分”，不输出误导性分数；各来源均带重试（ip-api/proxycheck/RIPEstat 3 次、DNSBL 每区 2 次）。
  - 升级提示：从 1.6.0.0（未发布）原地升到 1.6.1.0 时数据保留；**同版本号重装会被 Install.ps1 卸载重装并清空 LocalState**（测试中触发过一次，已从本机 Clash Verge 的同一远程订阅源重新导入“真实订阅”恢复：3 策略组 / 522 规则）。发版请递增 Identity.Version 后原位升级。
- 1.7.0.0 “关于”页与首页删减实测（Windows 10 19045）：
  - 导航末尾新增“关于”，UI Automation 选中后显示：应用版本 v1.7.0、界面框架（UWP · XAML · C#，最低 1709 / 16299，x64）、代理内核（MetaCubeX mihomo v1.19.36，随包分发）、后台宿主（.NET 10 自包含单文件裁剪，约 16 MB）、系统要求、GPL-3.0；项目与反馈含 GitHub 仓库 / Releases / Issues 三个可点击链接；点击“复制仓库地址”后剪贴板内容为 `https://github.com/liqirui1145/clashuwpui`，按钮旁提示“已复制到剪贴板”；数据来源与声明列出 IP 信息与 IP 纯净度检测的数据源、口径说明、第三方组件许可与 AI 辅助开发声明。
  - 首页四处文字已删（UI Automation 扫描均不存在）：标题下的概览副标题“Mihomo 内核实时概览…”；IP 纯净度卡底部的评分口径长说明（“本地多源评估：按网络类型起评…”）；IP 信息卡底部的“经 Mihomo 混合端口出站查询 ipwho.is；IP 默认打码，5 分钟自动刷新。”；页面底部的版本行“ClashUwpUI 1.7.0 · Mihomo 内核模式”。1.7 实机截图确认首页只剩标题、卡片与卡片内信息；评分口径/数据来源说明集中在“关于”页。
  - 从 1.6.1.0 原位升级到 1.7.0.0（版本号递增）保留订阅（真实订阅）、3 策略组、522 规则、系统代理与 TUN 设置；`system_info.app_version=1.7.0`，运行状态为管理员模式、TUN 已启用（gvisor）。
- 1.7.4.0 TUN 修复 + 全功能回归实测（Windows 10 19045）：
  - **TUN DNS 修复**：开启 TUN 后合并配置 dns 段为 `respect-rules: false`、`use-hosts: false`、`ipv6: false`、`nameserver: [223.5.5.5, 119.29.29.29, 114.114.114.114]`、`default-nameserver` / `proxy-server-nameserver: [223.5.5.5, 119.29.29.29]`，不含 `fallback` / `fallback-filter` / `nameserver-policy`。修复前日志频繁出现 `[TCP] dial 一元机场.VIP (match IPCIDR/1.1.1.1/32) mihomo --> 1.1.1.1:853 error: ... operation was canceled` 等 DNS 回退报错（节点慢时更严重）；修复后此类报错 0 条。
  - **TUN 数据面**（真实订阅、可用节点 `美国-美西极速-rl(主力E)gemini`）：网卡 `ClashUwpUI` Up，默认路由 `0.0.0.0/0 → 198.18.0.2`，`www.google.com` 解析为 fake-ip `198.18.0.6`；不设代理的 curl 9 站点 × 2 轮 HTTPS 17/18 成功（gstatic/google/youtube/github/example/cloudflare/x/t.me 均通；api.github.com 返回 403 为 API 限流；google 1 次节点握手失败），首轮 9/9。
  - **TUN 稳定性/自愈**：此前“UAC 提权后 TUN 创建成功却很快失效”定位为 wintun 残留设备问题——错误态设备 `SWD\WINTUN\{...}`（PnP FriendlyName 为 `Meta Tunnel`）让新 mihomo 创建 TUN 失败，而旧清理逻辑 `FriendlyName -like 'ClashUwpUI*'` 匹配数为 0、实际删不掉任何设备。1.7.4 改为按 `Get-NetAdapter -IncludeHidden` 找到的 `ClashUwpUI*` 适配器的 `PnPDeviceID` 删除；并增加运行期守卫（内核启动 9 秒内未见 Up 网卡，或网卡出现后丢失超过 6 秒，自动重启内核，每次启用最多 3 次）。冷启动 UAC 提权后守卫自动重启 2 次（23:02:04 / 23:02:15），23:02:17 起网卡稳定 Up、TUN 流量正常，此后未再触发自动恢复。
  - **节点因素**：最初“TUN 打不开网页”时，所选节点 `香港hytron-手机畅享09` 连接超时；订阅中部分节点（如 `Premium-日本软银01`）也全超时，`美国-美西极速-rl(主力C)gemini` 间歇 TLS 失败（经系统代理 17890 同样失败，与 TUN 无关）。切换可用节点后 TUN 与系统代理均稳定。
  - **功能回归**（1.7.0→1.7.4 原位升级，数据保留：真实订阅 59933 B、3 策略组、522 规则、节点选择与设置）：
    - 首页：模式 Rule/Global/Direct 经 UIA 切换与内核 `/configs` 一致并恢复 Rule；系统代理开关写入 HKCU `ProxyEnable=1 / 127.0.0.1:17890` 并可关闭；TUN 首页开关可开/关（提权后关 TUN 网卡与路由消失、系统代理保留）；IP 信息刷新（经 mihomo 出站到美国 OVH 节点，失败回退直连）、眼睛按钮标签在“显示 IP/隐藏 IP”间切换；IP 纯净度“重新检测”5/5 来源有效、机房出口 50 分 C；流量统计有累计流量与活动连接；开机自启 HKCU Run 写入/删除正确。
    - 代理：节点卡片点击切换（E 节点生效）；延迟测试 2 秒内出现多节点正延迟；策略组下拉切换；自动 Fallback 组点击成员被拦截并提示“由规则自动选择，不能手动切换”。
    - 订阅：远程 URL 导入（本地 HTTP 测试源）→ 新档案设为当前、TUN/系统代理保留；更新所选订阅重新下载并重启内核；本地 YAML 导入（后端 `import_profile_local`）成功；启用所选配置切回真实订阅后节点与 Rule 保留；删除测试档案并清理文件。
    - 设置：`重启内核` 按钮重启 PID 并恢复 TUN；混合端口 17890→17891 应用后内核/状态/系统代理注册表同步为 17891 且经 17891 访问成功，改回 17890 恢复；统一延迟/允许局域网/日志级别 Debug/TUN 协议栈 mixed 同时应用生效，改回默认值后配置一致。
    - 连接/规则/日志/关于：活动连接列表 43 条并“关闭全部活动连接”后降为 14 条（部分应用自动重连）；规则页显示前 500 条；日志复制到剪贴板（约 52 KB）与清空归零；关于页“复制仓库地址”写剪贴板 `https://github.com/liqirui1145/clashuwpui` 并显示“已复制到剪贴板”。
    - 托盘/集成：关闭 UWP 窗口后 UI 进程退出、后台与 mihomo 继续运行、state 持续刷新；托盘溢出图标 tooltip `ClashUwpUI · 系统代理:开 · TUN:开`；左键点击托盘图标 0.8 秒内重新打开主界面；右键菜单经截图确认包含 打开主界面 / 系统代理(✓) / TUN 模式(✓) / 退出 ClashUwpUI。注：提权后台运行时 Windows UIPI 阻止非管理员脚本向托盘菜单注入鼠标/键盘，菜单项点击改由等价命令通路验证（系统代理 / TUN / `quit` / `restart_core` 均经文件桥接与 UI 实测）；`quit` 后后台与 mihomo 退出、`stop.flag` 写出、系统代理恢复、重新打开应用后后台/内核/托盘重建。
  - 已知小问题：订阅缺少非 GLOBAL 策略组时切回主订阅曾会把选中组留在 GLOBAL（首页显示“当前节点 DIRECT”）；1.7.4 改为规则/直连模式下该自动回落不再写回设置。
- 1.7.5.0 快捷工具（Steam++ / Watt Toolkit）实测（Windows 10 19045）：
  - 设置页新增“快捷工具”分区，UI Automation 识别到 SettingRow「Steam++（Watt Toolkit）」与按钮「启动 Steam++」。
  - 本机为 Microsoft Store 版 Watt Toolkit（App Paths 指向 `C:\Program Files\WindowsApps\4651ED44255E.47979655102CE_3.4.0.0_x64__k6txddmbb6c52\Steam++.exe`，`Get-StartApps` 显示 `Watt Toolkit`、AppID `4651ED44255E.47979655102CE_k6txddmbb6c52!App`）：点击“启动 Steam++”后后台日志记录 `正在启动 Steam++（Watt Toolkit）：开始应用 4651ED44255E.47979655102CE_k6txddmbb6c52!App`，`explorer.exe shell:AppsFolder\<AppID>` 激活已运行的 Watt Toolkit，前台窗口由“Clash 代理管理器”切换为“Watt Toolkit”。
  - 检测顺序：`Get-StartApps` 名称匹配 `Steam++` / `Watt Toolkit` / `WattToolkit` / `瓦特工具箱`（覆盖商店版与有开始菜单入口的桌面版）→ 常见安装目录（Program Files、Program Files (x86)、`%LOCALAPPDATA%\Programs`、`%LOCALAPPDATA%` 下的 `Steam++` / `Watt Toolkit` / `WattToolkit`）→ App Paths 注册表（跳过 `WindowsApps` 路径）→ 卸载注册表（DisplayName 匹配后取 DisplayIcon / InstallLocation）→ 开始菜单 `.lnk` 快捷方式；全部未命中时 `Process.Start("https://steampp.net/")` 打开官网下载页（实测官网 HTTP 200；未安装分支未做卸载实测）。
  - 从 1.7.4.0 原位升级到 1.7.5.0：真实订阅（59933 B）、3 策略组、522 规则、节点（美国-美西极速-rl(主力E)gemini）与设置保留；升级后以标准权限运行、TUN 关闭、系统代理开启。
- 1.7.6.0 快捷工具文案与“删除此框”+ 托盘退出关闭主窗口实测（Windows 10 19045）：
  - 设置页“快捷工具 → Steam++（Watt Toolkit）”描述下方新增作者说明（入口目的：给订阅速率太差、连人机验证平台和 GitHub 都打不开的用户，可加速 GitHub 等但不支持 X / 谷歌系 / Meta 系 / Telegram 等；以及 Ps 提示可自行删除此框），UI Automation 读到完整文案、设置页截图确认排版；行内“启动”右侧新增“删除此框”按钮。
  - 点击“删除此框”：整个“快捷工具”分区（标题、行、按钮）从设置页消失，状态 `quick_tools_hidden=true`，`settings.json` 的 `QuickToolsHidden=true`，后台日志“已从设置页隐藏“快捷工具”入口。”；发送 `set_quick_tools_hidden`（`hidden=false`）后 0.8 秒状态恢复 false、1.5 秒内分区与两个按钮重新出现，日志“已恢复设置页“快捷工具”入口。”。
  - 修改后再次点击“启动 Steam++”仍正常：日志 `正在启动 Steam++（Watt Toolkit）：开始应用 4651ED44255E.47979655102CE_k6txddmbb6c52!App`。
  - 托盘退出（与托盘菜单相同的 `quit` 命令）：后台 0.5 秒内写出 `state stopped` 与 `stop.flag`，1 秒内 UWP 主窗口、`ClashUwpUI.Backend` 与 `mihomo` 全部结束、窗口句柄消失，日志“收到托盘退出请求，正在关闭内核、恢复系统代理并退出。”“已关闭 UWP 主窗口/主程序进程。”；重新打开应用后主窗口 0.7 秒恢复，后台自动重建、`stop.flag` 清除、订阅/设置/节点保留。
  - 从 1.7.5.0 原位升级到 1.7.6.0：真实订阅（59933 B）、3 策略组、522 规则、节点 `美国-美西极速-rl(主力E)gemini` 与设置保留；升级后标准权限、TUN 关闭、系统代理开启。
- 1.7.7.0 无障碍（屏幕阅读器）优化实测（Windows 10 19045）：
  - 数值文本读屏名称：UI Automation 读取首页文本节点确认，固定标签覆盖已改为带上下文的动态名称——“纯净度评分：暂无（证据不足）”（有分数时为“纯净度评分：88 分”）、“纯净度等级：暂无”（有等级时为“纯净度等级：A”）、“国家或地区代码：CN”、“出口 IP 地址已隐藏，按“显示 IP”按钮可朗读具体地址”；点击“显示 IP”后变为“出口 IP 地址：2409:8a28:…:b82”，再点“隐藏 IP”恢复；遮罩圆点不再作为单独文本暴露；旧的固定名“IP 纯净度评分 / 纯净度等级 / 国家或地区代码 / 出口 IP 地址”不再单独存在。
  - HelpText：UIA 读到 Rule / Global / Direct 单选的用途说明、TUN 开关用途与 UAC 提示、系统代理开关说明、显示/隐藏 IP 眼睛按钮“切换出口 IP 是否明文显示”。
  - 实时区域：首页“内核状态”与 IP 纯净度结论 TextBlock 设置 `AutomationProperties.LiveSetting="Polite"`，`HomePage` 订阅 `ViewModel.PropertyChanged` 并在 `BackendStatusText` / `PuritySummaryText` 变化时显式调用 `RaiseAutomationEvent(AutomationEvents.LiveRegionChanged)`；关于页复制提示同样设置 LiveSetting 并在复制后触发事件。实测触发 IP 刷新 / 显示隐藏 / 纯度重检（26.4 秒完成，来源不足时显示“纯净度评分：暂无（证据不足）”）、关于页复制仓库地址后应用运行正常、剪贴板内容正确、提示文本“已复制到剪贴板”存在。受本机 UIA 客户端限制未直接读取 LiveSetting 属性值，也未用 Narrator 做听感测试；按 XAML 属性、显式事件代码路径与 UIA 名称 / HelpText 验证。
  - 其余回归：运行时逐页 UIA 扫描（首页 / 代理 / 订阅 / 连接 / 规则 / 日志 / 设置 / 关于）所有 Button / Edit / ComboBox / RadioButton / ListItem / ListView 均有非空 Name；装饰性 MDL2 字形仍全部 Raw；从 1.7.6.0 原位升级到 1.7.7.0 保留真实订阅（59933 B）、3 策略组、522 规则、节点与设置，标准权限、TUN 关闭、系统代理开启。
- 1.8.2.0 TUN 控制面重写与根因实测（Windows 10 19045）：
  - **隔离实验**（绕开 UWP/后台宿主，管理员直接用随包 `mihomo.exe` + 独立配置；实验文件 `tools\temp\tun-lab\`）：彻底清除幽灵设备后，`gvisor-9000`、`gvisor-1500`、`system-1500`、`mixed-1500` 四组网卡分别在 mihomo 启动后 **0.8 / 0.8 / 0.8 / 1.1 秒** Up，均为 `198.18.0.1/30`、默认路由 `198.18.0.2/ClashUwpUI`、接口 DNS `198.18.0.2`——证明 mihomo/sing-tun 的 stack/mtu/auto-route 数据面正常。
  - **幽灵设备复现**：每次强杀带 TUN 的 mihomo，NetAdapter 消失但 PnP 留下 `SWD\WINTUN\{71CBABFA-…}`（`Unknown / CM_PROB_PHANTOM / Meta Tunnel`）；`Remove-PnpDevice` 删不掉，`pnputil /remove-device <InstanceId>` 退出码 0，约 3–4 秒后设备彻底消失。归属识别按注册表 `…\\Network\{4D36E972-…}\<GUID>\Connection\Name = ClashUwpUI`（幽灵设备也保留此键）。有幽灵设备时 mihomo 第一次创建 TUN 要等约 **15.3 秒**才内部重试；旧 9 秒看门狗在重试前就杀掉内核，导致“越恢复越失败”并制造更多幽灵设备。
  - **1.8.2.0 冷启用实测**（机器预置 1 个 `CM_PROB_PHANTOM` 幽灵设备，系统代理关闭）：17:56:52 点击 TUN → 17:56:53 管理员后台启动 → 17:56:54 检测到幽灵设备并 `pnputil` 删除（退出码 0，“残留 Wintun 设备已全部清理（1 个）”）→ 17:56:56 第一个 mihomo 打印 `Tun adapter listening` 但网卡未出现 → 17:57:03 首次 6 秒探测超时，自动恢复第 1/3 次重启内核 → 17:57:04 第二个 mihomo 启动 → 17:57:05 `TUN 网卡 ClashUwpUI 已就绪（Up），启动耗时 0.6 秒`。最终 `app_version=1.8.2、elevated=True、tun_enabled=True、tun_phase=active、tun_error=""、system_proxy_enabled=False`。
  - **版本演进**：1.8.0 首次等待 45 秒（实测首次静默失败，等满 45 秒重启才成功）；1.8.1 改 20 秒（实测仍等满 20 秒后重启，第二次约 1.3 秒 Up）；1.8.2 改为首次 6 秒快速探测、之后每次 20 秒（兼容幽灵设备下 sing-tun 约 15 秒内部重试），实测约 9 秒到 active。
  - **反复开关**（已提权，无 UAC）：关闭 TUN 约 2.7 秒后 `tun_enabled=false、tun_phase=disabled`、`ClashUwpUI` 网卡消失；再开约 1.1 秒 `tun_phase=active`、网卡 Up。
  - **纯 TUN 数据面**（系统代理确认关闭：注册表 `ProxyEnable=0`、`state.system_proxy_enabled=false`；并清空 `HTTP_PROXY`/`HTTPS_PROXY`/`ALL_PROXY`/`NO_PROXY`）：fake-ip 解析 `www.google.com → 198.18.0.48`、`www.youtube.com → 198.18.0.22`、`www.wikipedia.org → 198.18.0.52`、`github.com → 198.18.0.53`；默认路由同时有物理网卡 `192.168.1.1` 与 TUN `198.18.0.2/ClashUwpUI`。不设代理 curl 实测：**YouTube 200（2.61s，remote 198.18.0.22，913,080 B）**、**Wikipedia 200（1.59s，198.18.0.52，122,176 B）**、gstatic 204（1.18s，198.18.0.32）、Google generate_204 204（1.18s，198.18.0.48）、**GitHub 200（1.93s，198.18.0.53，532,241 B）**、YouTube generate_204 204（1.14s，198.18.0.22）。mihomo 日志确认流量由 TUN 源地址 `198.18.0.1` 进入并按规则走节点：`[TCP] 198.18.0.1:8587 --> www.youtube.com:443 match DomainKeyword(youtube) using 一元机场.VIP[美国-美西极速-rl(主力E)gemini]`，Wikipedia/gstatic/Google/GitHub 同样有 `[TCP] 198.18.0.1:… --> …:443 … using 节点` 记录。测试结束时再次确认 `ProxyEnable=0`、`system_proxy_enabled=false`。
  - **升级保留数据**：从 1.8.1.0 原位升级到 1.8.2.0，真实订阅（59933 B）、3 策略组、522 规则、节点 `美国-美西极速-rl(主力E)gemini` 与设置全部保留。
  - 完整修复过程、隔离实验数据和限制说明见 [docs/tun-fix-journal-1.8.2.md](docs/tun-fix-journal-1.8.2.md)。
- 1.9.1.0 “测试”模块（解锁测试）实测（Windows 10 19045）：
  - 导航新增“测试”（位于“规则”与“日志”之间），页面标题“解锁测试”；UIA 读出 10 个卡片（含服务名、状态、地区、测试时间与“重新测试 X”按钮），两列布局（内容宽 ≥540 epx 两列，否则单列）。
  - 测试全部（当前节点 `美国-美西极速-rl(主力E)gemini`，经 mihomo 混合端口；系统代理关闭）：约 6 秒完成，结果——哔哩哔哩大陆 **支持**；哔哩哔哩港澳台 **不支持**；Bahamut Anime **测试失败（HTTP 403）**；ChatGPT iOS **支持（US）**；ChatGPT Web **支持（US）**；Disney+ **不支持（IP 被 Disney+ 禁止）**；Gemini **支持（FRA）**；Netflix **支持（US）**；Prime Video **支持（US）**；Youtube Premium **支持（FR）**。`state.json` 的 `unlock` 同步为 `state=done`，每项含 `status/region/detail/checked_at`。
  - 单项重测：点击“重新测试 Netflix”后仅该项进入 `testing`，约 1 秒更新为 `yes/US`，测试时间由 19:07:35 变为 19:07:45；UIA 容器名随之更新（“Netflix，支持，地区 US，测试时间 19:07:45”）。
  - 实现中修过的两个坑：① YouTube 在 .NET 下因 Cookie 导致被重定向到 `consent.youtube.com` 并停在同意页，改为该检测项单独禁用 Cookie（其他项仍用 CookieContainer）后拿到正常 `/premium` 页面并解析成功；② Bahamut `GetStringAsync` 对 403 直接抛异常，改为 `GetAsync` 读取状态码并显示失败原因；另为网络/超时失败增加一次自动重试（1.9.0 首次运行时曾因节点瞬时 TLS 抖动使 8 项误报网络错误，重试可恢复）。
  - 持久化：结果写入 `unlock-results.json`，升级到 1.9.1.0 后真实订阅（59933 B）、3 策略组、522 规则、节点与设置保留；TUN 仍为 active、系统代理保持关闭（`ProxyEnable=0`）。
- 1.9.2.0 Steam++ 入口说明改为设置页首访弹窗实测（Windows 10 19045）：
  - 设置页的 Steam++ 行不再内联显示那段作者说明；首次进入“设置”页时弹出 UWP `ContentDialog`（标题“提示”），正文原样包含“本入口存在的目的是为了……我这里真容不下你这尊大佛！！！ / Ps：你要是有一点代码能力的可以自行删除此框……”，底部只保留一个“不再提示”按钮。
  - UIA 验证：进入“设置”后能读到弹窗正文与“不再提示”按钮；设置页正文中已不存在该段文字。
  - 点击“不再提示”：`state.json` 的 `quick_tools_notice_dismissed=true`、`settings.json` 的 `QuickToolsNoticeDismissed=true`；离开再进入“设置”不再弹窗；退出后台并重新拉起应用后（`quick_tools_notice_dismissed=true` 从 settings 恢复）仍不弹窗。
  - 从 1.9.1.0 原位升级到 1.9.2.0：真实订阅（61670 B）、3 策略组、522 规则、节点与设置保留；`QuickToolsHidden` 保持 true、系统代理保持开启、TUN 保持关闭。
- UWP 启动后 `FullTrustProcessLauncher` 自动拉起 `ClashUwpUI.Backend.exe` 与 `mihomo.exe`，`state.json` 连续刷新，界面显示“内核运行中 / Mihomo v1.19.36 / 控制器 127.0.0.1:19090 · PID”。直接双击包内 exe 或传入错误参数组会失败（系统按包上下文启动），这是预期行为。
- 真实订阅通过“配置订阅”页导入成功：3 个策略组（84 / 83 / 87 级别成员数，随订阅变动）、522 条规则；`state.json` 与 `backend.log` 不含订阅 token。
- 节点点击切换（如切到“美国-美西极速-rl(主力B)gemini”）、策略组切换、Rule → Global → Direct → Rule 切换、`测试当前策略组延迟`（约 6 秒完成，34 个成员测出正延迟）均生效并反映到状态。
- 真实代理验证：经 `http://127.0.0.1:17890` 与 `socks5h://127.0.0.1:17890` 访问 gstatic（204）与 Google（302）；经代理访问 `ifconfig.me` 得到的出口 IP 与直连不同（为本机所选节点的上游出口）。节点质量由订阅方决定：部分节点/域名会超时或 TLS 握手失败。
- 系统代理总开关：开 → 真实 `HKCU` 变为 `ProxyEnable=1`、`ProxyServer=127.0.0.1:17890`，Windows PowerShell 的 `WebClient` 默认代理解析为 `http://127.0.0.1:17890/`；关 → 恢复原 `ProxyEnable=0`、`ProxyServer=127.0.0.1:7897` 与原 `ProxyOverride`，`sysproxy_backup.json` 删除。
- 订阅更新按钮：重新下载后大小/更新时间变化，内核重启，原先选中的节点与 Rule 模式保留。
- 关闭全部连接：有活动 `CONNECT` 隧道时连接页显示该连接（目标/协议/规则/链路）；点击关闭后连接数归零并显示空态。
- 日志页显示合并日志，复制到剪贴板内容一致，清空后文本框为空（随后新日志继续追加）。
- 应用设置：关闭“统一延迟”并应用 → 状态 `unified_delay=false` 且内核 PID 变化；改回 true 再应用 → 再次重启；`重启内核` 按钮单独生效。
- TUN 模式（1.1.0 / 1.1.1 构建实测）：设置页开启 TUN → 后台经 UAC 提权移交为管理员实例；状态 `backend.elevated=true`、`settings.tun_enabled=true`；`Meta` 网卡（旧构建默认名）198.18.0.1/30 出现，默认路由 `0.0.0.0/0 → 198.18.0.2`，系统 DNS 把 `www.google.com` 解析到 fake-ip `198.18.0.13`；不设置任何代理地直连 IPv4：Google 302、gstatic 204，连接数与流量增长。关闭 TUN → 网卡与路由消失、解析回到真实 IP、内核重启（管理员实例保留）。
- TUN 稳定性发现：首次启用时曾出现 `Start Tun interface timeout: create adapter: Cannot create a file when that file already exists`（上一次强杀 mihomo 遗留的 Wintun 适配器），重启内核后成功；运行时 `PATCH tun.enable=true` 创建的网卡无 IP/路由（APIPA），不可用于启用。1.1.2.0 据此加入：停核前优雅关闭 TUN、网卡名改为 `ClashUwpUI`、启动前清理同名残留适配器。1.1.2.0 的管理员路径在无人值守时无法自动批准 UAC，未做第二轮人工实测。
- 托盘常驻（1.3 起）替代了旧的“关窗口 30 秒后退出后台”行为：关闭 UWP 后后台常驻托盘，只有托盘菜单“退出”才优雅关闭（见上条 1.3.1.0 实测）。
- 窗口宽度约 342 / 754 / 1266 物理像素三档下：导航 Minimal / Compact / Expanded 正常，首页、代理、订阅、连接、规则、日志、设置七页可用，无横向溢出；窄屏设置行控件堆叠到说明下方，宽屏回到右侧。窄屏（342 物理像素）下首页五个卡片按 当前配置 → 网络设置 → 代理模式 → 运行状态 → 流量统计 垂直堆叠。

## 已知边界

- **TUN 需要管理员权限**：启用 TUN（以及应用启动时 TUN 已开启）会弹出 UAC，由管理员实例托管内核；取消授权则 TUN 回落为关闭、应用以标准权限继续运行。关闭 TUN 不会降权。未实现自定义服务或计划任务来免 UAC 启动。
- **系统代理与 TUN**：系统代理（WinINET）与 TUN 可同时开启；TUN 网卡名 `ClashUwpUI`，避免与其他客户端默认的 `Meta` 冲突；同时运行其他 TUN 客户端仍可能有路由冲突。TUN 开启期间由 mihomo 的 `auto-route` 接管默认路由（实测 IPv4 默认路由指向 198.18.0.2 并下发 fake-ip DNS）。
- **TUN 下的 DNS 接管（1.7.4）**：TUN 开启时，订阅里的 `dns.fallback` / `fallback-filter` / `nameserver-policy` / `direct-nameserver*` 会被移除，`respect-rules=false`，`nameserver` 与 `default-nameserver` 固定为直连的国内上游（223.5.5.5 / 119.29.29.29 / 114.114.114.114），`proxy-server-nameserver` 为 223.5.5.5 / 119.29.29.29，`use-hosts=false`、DNS `ipv6=false`。原因是订阅常见的 DoH/DoT fallback 在 `respect-rules: true` 时会被规则路由进代理节点，节点慢或失效时这些查询被取消/超时，既刷爆日志也可能打断经过 TUN 的连接。代价是 TUN 开启期间订阅自带的特殊 DNS 策略不生效；DNS 解析不采用 DoH 加密。TUN 目前只接管 IPv4 路由，IPv6 默认路由仍走物理网卡；DNS 关闭 IPv6 应答后应用一般只拿到 IPv4，但直接使用 IPv6 字面地址的流量会绕过 TUN。1.8.2 重做 TUN 控制面：启动前按注册表 `Connection\Name = ClashUwpUI*` 识别并用 `pnputil /remove-device` 清理幽灵 Wintun 设备（`Remove-PnpDevice` 对 `CM_PROB_PHANTOM` 无效；PnP FriendlyName 是 `Meta Tunnel` 而非 `ClashUwpUI`）；运行期状态机每 2 秒探测，首次 6 秒、之后每次 20 秒、网卡丢失观察 6 秒，最多自动恢复 3 次，连续稳定 60 秒重置计数。新提权后台的第一次 TUN 创建可能静默失败，需要一次约 6 秒的探测重启（通常随后约 1 秒就绪），这是有意保留的快速恢复。
- **内存目标范围**：窗口关闭后的托盘常驻（后台 + mihomo）实测合计工作集约 37.6 MB（私有工作集合计 24.9 MB），低于 50 MB；UWP 主界面打开时 XAML/.NET Native 自身约 68 MB，整体无法压到 50 MB 内，关闭窗口后即释放。空闲时后台每 15 秒把自身与 mihomo 的工作集回收一次（`SetProcessWorkingSetSize(-1,-1)`，按需重新换入，不改变私有提交内存）。
- **直角范围**：自定义卡片/徽标/设置块的 `CornerRadius=0` 在所有系统生效；系统原生控件的 `Control.CornerRadius` 归零依赖 Windows 10 1809+，1709 上原生控件保留系统自身轮廓（自定义界面块仍为直角）。
- **系统代理真实注册表写入需要 Windows 10 1903+**（`unvirtualizedResources` + `RegistryWriteVirtualization=disabled`）。在 1709–1809 上界面与内核仍工作，但系统代理写入会被包虚拟化，其他应用看不到；请使用 1903+ 或改用其他代理接管方式。
- **订阅回退**：直连下载失败会重试一次，再回退使用本机系统代理。本机系统代理若正指向本应用自己的 17890，可能形成经 mihomo 上游的绕行；控制器请求不走系统代理。
- 规则只展示前 500 条（总数仍在摘要中显示）；活动连接最多列出前 150 条；日志保留最近 300 条。
- **解锁测试（1.9）**：结果取决于当前规则、出口 IP 与节点质量，测试请求同样走混合端口的规则分流（例如 B 站可能走 DIRECT，其他服务走所选节点）；不同服务的地区码来自其自身响应（如 ChatGPT 的 Cloudflare `loc`、Gemini/YouTube 的地区标记，可能为两位或三位代码），不等同于出口 IP 地理位置。判定逻辑依赖各服务当前接口/页面文本，服务改版后可能返回“测试失败”或“不支持”，需要更新判定规则。结果仅供参考，不代表登录账号后的实际可用性（如会员订阅状态、账号风控）。
- 不支持规则编辑、配置文件合并 UI、节点延迟排序/测速并发控制、订阅自动定时更新、无 UI 本地订阅备注编辑；改端口/网络设置需手动“应用并重启内核”。（1.4 起支持当前用户的开机自启：登录时经 `explorer.exe shell:AppsFolder\<PFN>!App` 打开 UWP；不写服务/计划任务，不覆盖其他用户。）
- **IP 信息依赖第三方免费接口 ipwho.is**（无密钥、有速率限制、无 SLA，位置/运营商为基于出口 IP 的估算）；查询由后台统一调度（与当前打开哪个页面无关），优先经 mihomo 混合端口，内核未就绪或代理不可用时回退直连（界面会标注“本机直连获取”）；内核未运行时显示 `自动刷新: —` 且不发起查询。
- **IP 纯净度检测的边界**：本应用展示的是**本地多源评估分**（沿用 cleanip.io 的 0–100 与 A+≥91 / A≥81 / B≥66 / C≥46 / D≥21 / F 等级线，评分思路参考 cleanip.io/scoring），**不是 cleanip.io 官方分数**，也不使用其私有数据库、/24 邻居实测、30 天观察与付费情报源；官方报告需自行到 cleanip.io 查询。/scoring 明确说明其主分不是固定权重六维相加，因此本地公式只求“有证据才扣、缺失不当干净”：base 为住宅/宽带 92、移动 88、企业 80、机房/托管 56、未知 64；非机房匿名标记 -16/-20/-35；proxycheck risk ≥75/-18、≥50/-12、≥25/-6；DNSBL 命中按类别 -5 或 -10（上限 -25）；RPKI 有效验证为 invalid 时 -8；来源国家不一致 -6；本地没有可信证据时不给奖励分，也不展示“干净”结论；有效来源不足 3/5 或无法确认网络类型时只显示“证据不足，暂不评分”。第三方接口（ipwho.is、ip-api.com、proxycheck.io、dns.google、stat.ripe.net）均为免费公开服务，存在限流、可用性波动与数据时效差异；查询与评分由后台定时执行（内核运行时每 5 分钟），全部经本机 mihomo 混合端口出站。
- 第三方许可：mihomo 遵循其上游 GPL-3.0 许可；Wintun 预编译二进制按 WireGuard LLC 的 Prebuilt Binaries License 随包分发（包内 `Backend\wintun.LICENSE.txt`）。详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
- 仅 x64；产物为开发签名，未上架 Microsoft Store；受限能力 `unvirtualizedResources` 仅在侧载/自签场景直接可用，上架商店需要额外说明理由。
- 本地 YAML 导入通过系统文件选择器完成；后端 `import_profile_local` 与暂存文件流程已实现并独立测试，选择器交互未做自动化 UI 测试。

## 许可证与合规（GPL-3.0）

结论：**ClashUwpUI 整体以 GNU GPL v3（GPL-3.0）授权**；根目录 [LICENSE](LICENSE) 为 GPL-3.0 全文（35,149 字节，SHA-256 `3972DC9744F6499F0F9B2DBF76696F2AE7AD8AF9B23DDE66D6AF86C9DFB36986`）。

核查依据：

1. **mihomo 随包版本 v1.19.36 是 GPL-3.0**：`MetaCubeX/mihomo` 仓库 tag `v1.19.36` 的 `LICENSE` 是 GNU GPL v3 全文，README 写明 “This software is released under the GPL-3.0 license.”，并附名称要求：非 MetaCubeX 关联的下游项目名称不得包含 “mihomo”（本项目名为 ClashUwpUI，符合）。
   - 注意：该仓库默认分支 `main` 根目录的 `LICENSE` 当前是一份无关的 MIT 文本（“Copyright 2023 KT”），GitHub license API 也因此误报 MIT；不要以此判断随包发布的 v1.19.36。核查与审计记录见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
   - 本项目分发未修改的官方 v1.19.36 二进制，并采用相同许可；mihomo 对应源码为 <https://github.com/MetaCubeX/mihomo/tree/v1.19.36>。
2. **DeepSeek 用户协议不阻碍 GPL-3.0 授权**：核查 <https://cdn.deepseek.com/policies/zh-CN/deepseek-terms-of-use.html>（2025-09-05 版）——
   - 第 4.2 条：用户保留输入权利，服务输出内容的权利、所有权和利益归属于用户，可用于个人使用、学术研究、衍生产品开发等；维护者因此有权将本项目（含 AI 辅助生成代码）按 GPL-3.0 发布。
   - 第 3.1 条：对外发布 AI 生成输出应核查并显著标注“由人工智能生成”——本项目在 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) 中放置了 **AI 辅助生成声明**。
   - 第 6.2 条：未经许可不得使用 DeepSeek 商标、Logo 等品牌标识——本项目与 DeepSeek 无关、未使用其商标或标识。
3. **Wintun 0.14.1** 使用 WireGuard LLC 的 Prebuilt Binaries License，随包附带原文（`Backend\wintun.LICENSE.txt`）。

## 官方文档对照

1. UWP 主设计文档 — <https://learn.microsoft.com/en-us/windows/uwp/>
2. Early Fluent Design 五大支柱 — <https://learn.microsoft.com/en-us/windows/uwp/design/fluent-design-system/>
3. UWP AcrylicBrush — <https://learn.microsoft.com/en-us/windows/apps/design/style/acrylic>
4. Reveal — <https://learn.microsoft.com/en-us/windows/uwp/design/style/reveal>
5. Segoe MDL2 Assets — <https://learn.microsoft.com/en-us/windows/apps/design/style/segoe-ui-symbol-font>
6. UWP Typography — <https://learn.microsoft.com/en-us/windows/apps/design/typography/>
7. 响应式布局 — <https://learn.microsoft.com/en-us/windows/apps/design/layout/>
8. NavigationView — <https://learn.microsoft.com/en-us/windows/uwp/design/controls-and-patterns/navigationview>
9. CommandBar — <https://learn.microsoft.com/en-us/windows/uwp/design/controls-and-patterns/command-bar>
10. FullTrustProcessLauncher 与 `desktop:ParameterGroup` — <https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.fulltrustprocesslauncher>
11. MSIX 灵活虚拟化（`unvirtualizedResources`、`RegistryWriteVirtualization`） — <https://learn.microsoft.com/en-us/windows/msix/desktop/flexible-virtualization>
12. Mihomo 文档与发布 — <https://github.com/MetaCubeX/mihomo>、<https://wiki.metacubex.one/>
13. Clash Verge Rev（功能参考） — <https://github.com/Clash-Verge-rev/clash-verge-rev>
14. Wintun（虚拟网卡驱动） — <https://www.wintun.net/>
15. DeepSeek 用户协议（2025-09-05） — <https://cdn.deepseek.com/policies/zh-CN/deepseek-terms-of-use.html>
16. GNU GPL v3 — <https://www.gnu.org/licenses/gpl-3.0.html>
17. mihomo v1.19.36 的 LICENSE 与 README — <https://github.com/MetaCubeX/mihomo/tree/v1.19.36>
