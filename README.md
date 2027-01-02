# ClashUwpUI —— 给 Windows 10 用的代理管理器

这是一个用 Windows 系统原生界面做出来的 Clash 客户端。界面不是网页套壳（没有 WebView），而是 Windows 10 原生 UWP 程序；真正干活的“内核”是官方 [MetaCubeX/mihomo](https://github.com/MetaCubeX/mihomo) v1.19.36，直接随包一起给你。我们不自己造代理协议，也不做假节点，订阅、分流、测延迟、系统代理这些事，都交给 mihomo 真实完成。功能上参考了 Clash Verge Rev 的用法，只是换成了 UWP 的实现。

- 仓库：<https://github.com/liqirui1145/clashuwpui>
- 许可证：**GNU General Public License v3.0（GPL-3.0）**，详见 [LICENSE](LICENSE) 和 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)

---

## 一、它到底能干什么

用大白话讲，就是下面这些：

- **导入订阅**：可以填一个订阅链接，也可以直接选一个本地的 Clash / Mihomo YAML 文件。导入后会做校验，之后可以更新、切换、删除。
- **首页概览**：一眼看到当前用的配置、当前节点、系统代理 / TUN 开关、代理模式、内核状态，还有实时流量图（上传 / 下载速度、累计流量、连接数、内核内存）。
- **节点管理**：按“策略组”把节点排成卡片，点一下就能切换，也能对整组做一次延迟测试。
- **三种模式**：规则（Rule）、全局（Global）、直连（Direct），点一下就生效。
- **系统代理**：点一下开关，就把 Windows 自己的系统代理指到本程序的本地端口；关掉开关或退出程序时，会自动把原来的代理设置恢复回来。
- **连接与规则**：能看到现在有哪些活动连接、分别走了哪条规则，也能一键断开；规则列表和运行日志都在页面上。
- **设置**：混合端口、日志级别、测速地址、是否允许局域网、IPv6、统一延迟、系统代理绕过列表都能改，改完“应用并重启内核”生效。
- **定时节点巡检（1.10 起）**：设置页里能打开“定时巡检全部节点”，自己定间隔（1–1440 分钟）、测试网址、以及“稍后提醒”默认时长（默认 30 分钟）；默认每 10 分钟测一次 gstatic。到点后台会把当前策略组里的全部节点测一遍；如果当前节点超时或打不开，会发一条 **Windows 系统 Toast 通知**（进操作中心），写着当前节点不可用和延迟最低的可用节点，下面两个按钮：左边“稍后提醒”（点了直接按设置里的默认时长静默，不再弹窗，到期后仍不可用会再次提醒）、右边“立即切换”（点了真的把节点切到推荐的那个）。点通知正文会打开主界面。同一个故障节点在恢复/换节点前只提醒一次。
- **外观美化（1.11 起）**：设置页新增“外观”分区：主题（跟随系统 / 浅色 / 深色）、强调色（跟随系统或 7 种预设色）、背景图（本地 jpg/jpeg/png/bmp，自动生成降采样缩略图；仅首页 / 全应用、铺满 / 适应、图片不透明度、遮罩强度、清除背景图）、节点卡片密度（标准 / 紧凑）、显示节点协议标签、显示当前节点标记。全部立即生效并保存到 `LocalState\appearance.json`，不重启内核；硬规矩是统一 UWP 视觉风格，除单选圆点、开关拉杆按用户要求保留系统原生圆形/胶囊外，其余元素和框体一律 90° 直角。
- **独立外观导航（1.12.4 起）**：设置页回退为 v1.11.7 的单页滚动布局（不再做二级导航切换）；“外观”保留为一级导航的独立页面（主题、强调色、背景图、导航栏跟随壁纸、节点卡片密度、节点标记开关）。
- **离线安装器（1.12.5 起）**：发行一个单文件 `ClashUwpUI_1.12.7.0_x64_Setup.exe`。界面全部用 Win32 原生控件（STATIC / BUTTON / EDIT / 进度条），内嵌开发证书、appxbundle 与 x64 依赖，不联网。证书未受信任时只对“导入证书”这一步弹一次 UAC，装包仍以当前登录用户执行（装出来还是原来的 UWP Appx）；证书已信任时直接静默跳过 UAC。支持全新安装与保留数据的原位更新，完成后可自动启动，日志写 `%TEMP%\ClashUwpUI-Setup.log`。
- **卡片半透明 + 米色遮罩（1.12.6 起，1.12.7 对齐规则页）**：显示背景图时，首页和各页的卡片 / 信息框使用与“规则”页卡片同款的浅色半透明叠层 + 1px 亮边框（取 Reveal 同色：深色 `#17FFFFFF` / `#5CFFFFFF`，浅色 `#12000000` / `#52000000`），壁纸会透出来。外观页可用「卡片不透明度」（0–100%，默认 100%）与「卡片米色遮罩」（0–100%，默认 0%，可加暖色）微调；仅当壁纸在当前页面显示且非高对比度时生效，否则恢复主题纯色。90° 直角、图标块、分隔线等卡片元素不变。“导航栏跟随壁纸”失效已修复。
- **TUN 模式**：由 mihomo 建一张虚拟网卡，接管整台机器的 TCP / UDP 流量，不依赖系统代理。支持 gVisor / system / mixed 三种协议栈。1.8.2 版本把这部分控制逻辑重写了一遍，会自动清理残留的“幽灵网卡”、自动自愈，界面上也会清楚显示“正在启动 / 已启用 / 启动失败原因 / 已关闭”。数据转发仍然用 mihomo 自己的用户态网络栈，我们没有自己重写 TCP/IP。细节写在 [docs/tun-fix-journal-1.8.2.md](docs/tun-fix-journal-1.8.2.md)。
- **托盘常驻**：关掉主窗口不是退出，后台和内核还在跑，系统托盘保留一个图标。点图标打开主界面，右键可以切系统代理、切 TUN、退出。
- **低内存 + 直角外观**：界面是 90° 直角风格；关掉主窗口后，后台 + mihomo 实测加起来大约只占 **37.6 MB** 内存。
- **IP 信息卡**：显示当前出口 IP 的归属地、运营商、ASN、时区等（IP 默认打码，点“眼睛”可看）。每 5 分钟自动刷新。
- **IP 纯净度**：用多个公开数据源，给当前出口 IP 打一个 0–100 的“本地评估分”和 A+ 到 F 的等级。评分思路参考 cleanip.io，但**不是 cleanip.io 官方分数**。
- **关于页**：版本、技术栈、系统要求、开源许可，还有仓库 / Releases / Issues 链接。
- **快捷工具**：设置页有个 Steam++（Watt Toolkit）入口，方便一键启动。如果不想要，能点“删除此框”把它隐藏。从 1.9.2 起，那大段“入口目的说明”不再塞在设置页里，而是第一次进设置页时弹窗提示，点“不再提示”以后就再也不弹。
- **解锁测试**：左侧导航有个“测试”页，能测当前节点对一批流媒体和 AI 服务的解锁情况（Netflix、Disney+、ChatGPT、Gemini、YouTube Premium 等，共 10 项）。

---

## 二、交付物和目录

| 路径 | 是啥 |
| --- | --- |
| `dist/ClashUwpUI_1.12.7.0_x64_Setup.exe` | **单文件离线安装器**（1.12.5 起）：Win32 原生控件界面，内嵌证书、appxbundle、x64 依赖；双击即装/升级，需要时只对证书导入弹一次 UAC |
| `dist/ClashUwpUI_1.12.7.0_x64.appxbundle` | 已经签好名的 UWP 安装包（里面带 UWP 界面、裁剪后的后台 exe、mihomo、wintun、geodata） |
| `dist/Dependencies/x64/` | 运行时依赖（.NET Native、VCLibs 等） |
| `dist/ClashUwpUI-Dev.cer` | 本地开发用的签名证书（公钥） |
| `installer/` | 离线安装器源码（`Program.cs` 直接 P/Invoke Win32 API 建控件、`app.manifest`、`build.ps1`） |
| `dist/Install.ps1` | 备用一键安装脚本（与安装器同一套逻辑） |
| `src/ClashUwpUI/` | UWP 界面的源码 |
| `backend/ClashUwpUI.Backend/` | 后台程序的源码（负责配置、托管 mihomo、订阅下载、系统代理等） |
| `backend/payload/` | 官方 `mihomo.exe`、`wintun.dll` 和 `geodata\` |
| `tools/build.ps1` | UWP Release 构建脚本 |
| `LICENSE` | GPL-3.0 全文 |
| `THIRD-PARTY-NOTICES.md` | 第三方组件许可、GPL-3.0 依据、AI 辅助生成声明 |

---

## 三、怎么安装

### 方式一：双击安装器（推荐，1.12.5 起）

下载发行页的 `ClashUwpUI_1.12.7.0_x64_Setup.exe`，双击 → 点“开始安装”。

- 首次在某台电脑安装且证书未受信任：只对“导入开发证书”这一步弹一次 UAC（管理员授权）；装包仍以当前登录用户执行，装出来还是原来的 UWP Appx。
- 证书已受信任时：不再弹 UAC，直接安装/原位更新（保留订阅、外观等数据）并启动。
- 全程离线：证书、appxbundle、x64 依赖（.NET Native 2.2 / VCLibs）都内嵌在这一个 EXE 里。
- 失败会显示原因并写入 `%TEMP%\ClashUwpUI-Setup.log`。
- 界面全部是 Win32 原生控件（STATIC / BUTTON / EDIT / msctls_progress32），没有 WinForms / WPF。

> 安装器 EXE 和 Appx 都用同一张开发证书签名。目标电脑还没信任这张证书时，SmartScreen/UAC 可能先提示“未知发布者”，点“更多信息 → 仍要运行”即可；这是自签证书免费方案的固有提示。要完全去掉这类首次提示，只能走 Microsoft Store 或购买受信任代码签名证书。

![安装器界面](installer/screenshot.png)

### 方式二：PowerShell 脚本

把 `ClashUwpUI_1.12.7.0_x64_install.zip` 解压后，用管理员 PowerShell 运行：

```powershell
powershell -ExecutionPolicy Bypass -File D:\ClashUwpUI\dist\Install.ps1
```

脚本与安装器做同一套事：把开发证书导入本机“受信任人”存储 → 装依赖（系统里已有更高版本就跳过）→ 注册安装包并启动。

几个容易踩坑的点：

- **升级 vs 重装**：脚本发现已经装了同名字的应用，会先尝试“原地升级”。但**同版本号重装**会被系统拒绝，脚本会退化成“卸载重装”，卸载会清空你的订阅、设置和节点选择。所以发新版本时一定要把版本号往上提，再走原地升级。
- 可以安装的是 `.appxbundle` + `Dependencies`，不是那个裸的 exe。
- 开发证书是自签名的，别的机器上装的时候脚本会把它导入那台机器的“受信任人”。
- 开 TUN（或启动时 TUN 就是开的）会弹一次 UAC，确认后由管理员模式的后台接管 mihomo；取消授权就退回“标准权限 + TUN 关闭”。

### 自己构建安装器

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File D:\ClashUwpUI\installer\build.ps1 -Version 1.12.7
```

需要先在 `dist\` 里有同版本的 `.appxbundle`、`ClashUwpUI-Dev.cer` 和 `Dependencies\x64\` 三个依赖包。脚本用系统自带 `csc.exe` 编译，产出 `dist\ClashUwpUI_<版本>_x64_Setup.exe`，并用开发证书给 EXE 签名。

---

## 四、数据都放在哪

所有运行数据都在包自己的数据目录里：

```
%LOCALAPPDATA%\Packages\ClashUwpUI_drxdpw8qqsy8r\LocalState\Backend\
  profiles\             导入 / 下载的 Clash YAML
  mihomo\               后台合并出的 config.yaml
  state.json            给界面看的状态快照（不含订阅链接里的 token）
  settings.json         设置和开关
  profiles.json         订阅档案列表（这里存完整订阅地址，用来“更新”）
  sysproxy_backup.json  开系统代理时备份的原始设置，关闭时恢复
  backend.log           后台和 mihomo 的日志
  stop.flag             从托盘“退出”后写入，避免界面又把后台拉起来
  unlock-results.json   解锁测试的上次结果
```

注意：订阅链接是敏感信息。`state.json`、`backend.log`、界面日志里都不带 token；但 `profiles.json` 为了能“更新订阅”，必须存完整地址。卸载或“同版本重装”会删掉这些数据，记得先备份。

---

## 五、它是怎么工作的（大白话版）

整体分三层：

1. **UWP 界面**：你看到的窗口。它不直接碰 mihomo，只读写自己数据目录下的文件。
2. **后台程序**（`ClashUwpUI.Backend.exe`）：一个普通的 Win32 程序，负责下载订阅、合并配置、启动 / 守护 mihomo、写系统代理、显示托盘图标。
3. **mihomo 内核**：真正处理代理、规则、延迟测试的东西。

为什么用“文件”当桥梁？因为 UWP 应用默认不能直接访问 `localhost` 回环，而后台程序没有这个限制。于是界面和后台都读写同一个数据目录里的文件来通信，就不用去折腾回环豁免，也绕开了 UWP 的网络隔离。

几个关键点：

- **端口**：默认混合端口 `17890`、控制器 `19090`，和常见 Clash Verge 的端口不冲突；被占用就自动换一个空端口。控制器只监听 `127.0.0.1`，密码随机生成。
- **配置合并**：后台会把你订阅里的端口、控制器地址等字段接管掉，统一改成自己的混合端口、模式、日志级别、DNS、TUN 等，同时保留订阅里的代理节点和规则。
- **系统代理**：往 Windows 的 `Internet Settings` 注册表里写，并用系统 API 通知刷新。第一次开启前会把原值备份，关闭或退出时恢复。
- **TUN**：简单说就是让 mihomo 建一张虚拟网卡，把整机流量都收进去再按规则分流。需要管理员权限；Windows 10 1903 及以上才能让“系统代理”真正写进真实注册表（更早版本会写到包自己的虚拟注册表里，别的程序看不到）。

---

## 六、界面长什么样

- **首页**：顶部是两张一行的卡片（当前配置 / 代理模式，网络设置 / 运行状态），下面是 IP 纯净度、流量统计、IP 信息、Clash 信息、系统信息。
- **代理**：策略组下拉 + 节点卡片网格（宽屏四列、中屏三列、窄屏单列），点卡片切节点，点“测试延迟”测整组。
- **订阅**：粘贴订阅链接或导入本地 YAML，管理多个订阅档案。
- **连接**：活动连接列表和“关闭全部连接”。
- **规则**：当前配置的规则列表，最多显示前 500 条。
- **测试**（1.9 起）：解锁测试，两列卡片展示 10 个流媒体 / AI 服务的可用性和地区。
- **日志**：可滚动、可复制、可清空的日志。
- **设置**：各种开关和输入框；1.10 起新增“定时节点巡检”分区（开关、间隔分钟、稍后提醒时长、测试网址、保存巡检设置、立即巡检、上次巡检结果）；“稍后提醒时长”默认 30 分钟，可改 1–1440。1.11 起设置页最上方新增“外观”分区（主题、强调色、背景图、显示范围、填充方式、图片不透明度、遮罩强度、节点卡片密度、节点协议标签/当前节点标记开关）；外观设置立即生效并保存到 `LocalState\appearance.json`。1.9.2 起，第一次进设置页会弹一次 Steam++ 入口说明。
- **关于**：版本、技术栈、许可、仓库链接。

---

## 七、实测记录

下面这些都是在 Windows 10 19045 x64 上真机跑过的，不是“理论上应该可以”。

### 界面、布局、升级

- `tools\build.ps1` 能正常构建 Release；`Install.ps1` 能安装、注册并启动。
- 从旧版本“原地升级”到新版本，订阅数据、策略组、规则、节点和设置都能保留。
- 代理页卡片会随窗口宽度自适应：宽窗四列、中窗三列、窄窗单列，没有横向溢出。
- 首页模式切换、节点切换、策略组切换、延迟测试都实测生效。

### 系统代理

- 开：真实注册表变成 `ProxyEnable=1`、`ProxyServer=127.0.0.1:17890`；关：恢复原来的值（实测恢复成 `ProxyEnable=0`、`ProxyServer=127.0.0.1:7897`），并删除备份文件。

### 托盘、退出、内存

- 关掉 UWP 主窗口后，后台和 mihomo 继续跑，托盘图标还在，状态也在持续刷新。
- 托盘左键单击能重新打开主界面；右键有“打开主界面 / 系统代理 / TUN 模式 / 退出”。
- “退出”会优雅关闭内核、恢复系统代理、写 `stop.flag`，并且关掉 UWP 主窗口，不再留下一个停在“已停止”的窗口。
- 关掉主窗口约 16 秒后：后台约 **17.8 MB** + mihomo 约 **19.8 MB**，合计 **37.6 MB**；用“私有工作集”口径看约 **24.9 MB**，都低于 50 MB。主界面打开时 UWP 进程本身约 68 MB（XAML / .NET Native 的固定开销），关窗即释放。

### TUN

- **DNS 部分（1.7.4）**：开 TUN 时后台把 DNS 统一成 fake-ip + 国内直连上游，并去掉订阅里容易“经代理回环”的 fallback / nameserver-policy 等。修复前日志里会刷 `... 1.1.1.1:853 ... operation was canceled` 这类报错，修复后这类报错归零。
- **控制面重写（1.8.2）**：以前 TUN 会间歇性打不开，根因有三：强杀后残留一张“幽灵网卡”、旧清理逻辑找错了名字、旧看门狗 9 秒就杀内核（而 mihomo 自己遇到残留要等约 15 秒才重试）。1.8.2 改成：启动前按正确的方式清理幽灵网卡，首次 6 秒快速探测、之后每次 20 秒、丢失观察 6 秒、最多自动恢复 3 次。
- **纯 TUN 实测**（系统代理关闭、代理环境变量清空）：`www.google.com`、`www.youtube.com`、`www.wikipedia.org`、`github.com` 都解析到 fake-ip；不设任何代理直接 curl，YouTube 返回 200（2.61 秒）、Wikipedia 200（1.59 秒）、GitHub 200（1.93 秒）、Google / gstatic 返回 204；mihomo 日志确认这些流量确实从 TUN 进来并走了所选节点。
- 冷启用时如果碰到残留，会自动清理并在约 6 秒后重启一次内核，实测总耗时约 9 秒到“已启用”。

### IP 信息和 IP 纯净度

- IP 信息卡经 mihomo 出站查 `ipwho.is`，能拿到国家 / 地区、运营商、ASN、时区、经纬度等；眼睛按钮能在“打码 / 显示”之间切换。
- IP 纯净度实测过两种出口：机房出口（OVH）给 **50 分 C 级**，住宅出口给 **86 分 A 级**；证据不足时会显示“证据不足，暂不评分”，不给误导性分数。

### 无障碍（1.7.7）

- 屏幕阅读器能读到带上下文的数值，例如“纯净度评分：88 分”“出口 IP 地址已隐藏，按‘显示 IP’按钮可朗读具体地址”。
- 模式、TUN、系统代理、显示 / 隐藏 IP 等控件都补了用途说明。
- 首页的内核状态变化和纯净度结论会触发“实时区域”播报。
- 逐页扫描过，所有按钮、输入框、下拉、单选、列表项都有非空名称。

### 定时节点巡检（1.10）

- 设置页新增“定时节点巡检”分区：开关、巡检间隔（分钟）、稍后提醒时长（分钟）、巡检测试网址、“保存巡检设置”“立即巡检”按钮，以及上次巡检结果摘要。稍后提醒时长默认 30，可改 1–1440。
- 实测（1.10.1，TUN 开着、系统代理关着）：开启后启动约 15 秒自动巡检一次，默认每 10 分钟；把间隔改成 1 分钟保存后，19:26:43 自动触发了巡检；改回 10 分钟后，19:27:14 又按新设置巡检了一次。当前策略组“一元机场.VIP”每轮测试 90 个节点，当时 55–64 个可用，一轮约 5 秒。
- 实测（1.10.4，TUN 开着、系统代理关着）：当前节点 `主力D` 在 gstatic 测试中正常（219 ms）；把当前节点切到 gstatic 不通的 `Premium-日本软银01` 后，状态变为“不可用（超时或无法访问）”，推荐延迟最低的可用节点（实测为 `Premium-香港HKT家宽-打机神线` 39–51 ms），后台日志出现“已发送 Windows 系统通知（稍后提醒 / 立即切换）”，屏幕右下角出现真正的 Windows 系统 Toast（应用名“Clash 代理管理器”，标题“ClashUwpUI 节点提醒”），正文下面两个按钮：“稍后提醒”“立即切换”。
- 实测（1.10.4）：真实点击 Toast 的“立即切换”，UWP 被激活并把动作转成后台命令，后台日志 11:09:20 出现“已根据节点巡检提醒切换到「Premium-香港HKT家宽-打机神线」（策略组“一元机场.VIP”）”，策略组当前节点立刻切到该节点，随后巡检为正常 49 ms。
- 实测（1.10.4）：后台收到与“稍后提醒”按钮相同的动作命令后，记录“节点提醒已推迟 30 分钟，至 11:42:26”，`settings.json` 写入 `NodeCheckSnoozeUntilUtc`，状态快照显示 `snooze_until=2027-01-01 11:42:26`；推迟期间再次巡检，状态仍为不可用，但消息末尾带“（提醒已推迟至 11:42）”，后台日志“当前节点不可用，但处于‘稍后提醒’期间（至 11:42），本次不弹窗。”，不再发新通知。
- 同一故障节点连续巡检两次：推荐节点因延迟波动从 HKT 家宽变成 HKT 商宽，但系统通知只发了一次（去重）；节点恢复正常或换节点后去重状态重置。旧版（1.10.1–1.10.3）曾用托盘气泡或自绘窗口，1.10.4 起改为 Windows 系统 Toast。
- 保存巡检设置不会重启内核（mihomo PID 不变）。开关关闭→保存→再开启→保存，状态和 `settings.json` 都能正确持久化。

### 规则页同款卡片叠层与“导航栏跟随壁纸”修复（1.12.7）

- 卡片：新增主题资源 `ClashCardBorderBrush`（默认等于原 `ClashDividerBrush`），把页面上使用卡片画刷的 Border 边框从 `ClashDividerBrush` 切到此键；壁纸显示时 `AppearanceService` 把所有卡片画刷（`ClashCardBackgroundBrush` / `ClashCardBackgroundSecondaryBrush`）设为与 `ClashRevealListBackgroundBrush` 完全相同的颜色，`ClashCardBorderBrush` 设为 `ClashRevealListBorderBrush` 的颜色 —— 即规则页卡片在 Win10 Reveal 下的浅色半透明填充 + 1px 亮边框。深色：背景 `#17FFFFFF`、边框 `#5CFFFFFF`；浅色：背景 `#12000000`、边框 `#52000000`。默认 `CardSurfaceOpacity=100`、`CardSurfaceBeige=0`，与规则页一致（米色滑块只是可选的暖色叠加）。
- 导航栏修复：根因是 NavigationView 模板里的面板背景来自 ThemeDictionaries 的 AcrylicBrush，旧代码只把同名键写到 `Application.Current.Resources`，已绑定的 ThemeResource 不会重算（AcrylicBrush 也没有 Color 可以直接改）。1.12.7 在 `AcrylicMaterialService` 里遍历 `RootLayout` 视觉树，找到 `SplitView.PaneBackground` 或 `Background` 为面板 AcrylicBrush 的控件并临时替换成透明 `SolidColorBrush`；关闭“导航栏跟随壁纸”、没有壁纸或高对比度时，按当前主题 / 高对比度画刷还原。每次外观变化 / 页面导航都会重扫，避免模板重建后失效。
- 实测（1.12.7，Windows 10 19045，壁纸：全应用 / 不透明度 40% / 遮罩 45%）：开关 On → 导航栏整块透出壁纸；UIA 切换 Off → 导航栏恢复深色 Acrylic / 主题底色，内容区卡片仍是规则页同款浅色半透明；再切 On → 导航栏再次透出壁纸。`appearance.json` 正确写入 `"NavBarFollowsBackground":false/true`。
- 实测 `appearance.json` 新键：`"CardSurfaceOpacity":100,"CardSurfaceBeige":0`；旧 `CardOpacity` / `CardBeige` 不再读取（持久化后自动移除）；原有 Theme / Accent / BackgroundImage / BackgroundScope / BackgroundFit / BackgroundOpacity / MaskOpacity / CardDensity / ShowProtocolTag / ShowCurrentTag 全部保留。
- 升级：用 1.12.7 单文件安装器从 1.12.6 原位升级（`UPDATE_OK`），应用自动启动；`state.json` 版本 1.12.7，backend running，TUN 保持关闭。

### 卡片半透明与米色遮罩（1.12.6）

- 实现：`AppearanceService` 扫描 `Materials.xaml` 的 Default / Light 主题字典，拿到 `ClashCardBackgroundBrush` 与 `ClashCardBackgroundSecondaryBrush` 的 `SolidColorBrush` 实例并记录基础色；仅当“壁纸在当前页面显示且非高对比度”时，把画刷颜色改为：RGB = 主题底色与米色 `#EADABE` 按「卡片米色遮罩」比例混合，A = 255 ×「卡片不透明度」。不显示壁纸 / 高对比度时恢复基础色。只改画刷颜色，不动 XAML 布局、不改圆角；所有使用卡片画刷的页面（首页 9 张卡片、设置、代理、订阅、连接、规则、测试、日志、关于等）一起生效。
- 外观页新增“卡片不透明度”（Slider 0–100，默认 80%）与“卡片米色遮罩”（Slider 0–100，默认 35%），写入 `appearance.json` 的 `CardOpacity` / `CardBeige`；旧配置没有这两个键时走默认值，原有 Theme / Accent / Background / NavBarFollowsBackground / CardDensity 等设置保持不变。
- 实测（1.12.6，Windows 10 19045，用户壁纸 + 全应用范围 + 遮罩 45%）：安装后首页卡片变为米色半透明，壁纸云层与沙滩能透过卡片；UIA 把「卡片不透明度」调到 50%、「卡片米色遮罩」调到 75%，`appearance.json` 写入 `"CardOpacity":50,"CardBeige":75`，卡片透出壁纸更明显、文字仍可读；恢复 80% / 35% 后写入 `"CardOpacity":80,"CardBeige":35`，观感更沉稳。
- 高对比度 / 未显示壁纸的页面（例如仅首页范围内的其它页）自动回退到原主题底色，保持不透明；“导航栏跟随壁纸”仍单独控制左侧导航栏。

### 离线安装器（1.12.5）

- 单文件 `ClashUwpUI_1.12.5.0_x64_Setup.exe` 实测 47.76 MiB，已用开发证书 `CN=ClashUwpUI Dev` 签名；内嵌 `ClashUwpUI_1.12.5.0_x64.appxbundle`（43,751,235 字节）、`ClashUwpUI-Dev.cer` 和三个 x64 依赖（.NET Native Framework 2.2、Runtime 2.2、VCLibs 14.00），不联网。
- 界面用 C# 直接 P/Invoke `user32/gdi32/comctl32`：窗口、STATIC、BUTTON、EDIT、`msctls_progress32` 都是 Win32 原生控件；带 Common Controls v6 视觉样式和 DPI 感知清单。没有 WinForms、WPF 或第三方 UI 库。
- 实测（Windows 10 19045 x64，以普通用户权限启动）：在证书已受信任的情况下点击“开始安装”，自动跳过 UAC → 装依赖（已装更高版本则跳过）→ 1.12.4 → 1.12.5 **原位更新成功**（`UPDATE_OK`，AppX 部署约 41 秒）→ 自动启动 ClashUwpUI。
- 数据保留实测：升级前后 `LocalState\appearance.json` 与 `Backend\settings.json` 的 SHA256 完全一致；升级后 `state.json` 为 `app_version=1.12.5`、`backend=running`、`tun_enabled=false`、`tun_phase=disabled`。
- 权限拆分：EXE 以 `asInvoker` 启动；仅当开发证书不在 `LocalMachine\TrustedPeople` 且当前也不是管理员时，才以 `runas` 拉起自身 `--cert-only` 子进程，子进程只做证书导入后退出；装包仍由原进程以当前登录用户执行（遇到“标准用户 + 另填管理员凭据”的情况，包也注册给当前登录用户）。取消 UAC 会提示“已取消管理员授权，证书未导入”。
- 更新策略沿用手动脚本：优先 `Add-AppxPackage -ForceUpdateFromAnyVersion -ForceApplicationShutdown` 保留数据；失败才回退卸载重装。安装器写日志到 `%TEMP%\ClashUwpUI-Setup.log`，并在 UI 日志框实时显示 PowerShell 输出（stdout UTF-8 / stderr 按系统 OEM 代码页解码，避免中文乱码）。
- 实测注意：AppX 更新会先要求关闭正在运行的旧版应用；依赖包的安装如果在这之前执行、而旧应用正占用资源，会报 `0x80073D02` 并被跳过。系统里通常已带这些依赖（1.12.5 实测时依赖被跳过，主包更新正常）。全新机器上应用未运行，依赖会正常安装。

### 设置布局变更记录（1.12.4 回退到 v1.11.7 风格）

- 1.12.0–1.12.3 曾把“设置”做成原位替换一级导航的二级导航（含返回箭头、搜索框、分类列表与空白返回面板）。用户试用后决定回退。
- 1.12.4 起：设置页恢复为 v1.11.7 的单页滚动布局（内核与端口、网络行为/TUN、系统代理、定时节点巡检、快捷工具、内核控制），左侧一级导航保持原样；**“外观”仍保留为一级导航的独立页面**，后续新增的外观功能（背景图、导航栏跟随壁纸开关等）全部保留在独立外观页中。
- 旧 1.12.x 二级导航相关代码（PaneCustomContent 头部、可见性切换的二级菜单、返回清空面板逻辑）已移除；导航项恢复为 XAML 静态一级菜单，不再动态增删/切换，故不会出现旧选中蓝色竖条残留。
- 仍保留的外观相关设置：`NavBarFollowsBackground`（外观页“导航栏跟随壁纸”开关，默认开启）。开启且壁纸显示时一级导航栏面板透明并沿用壁纸/遮罩设置；关闭或不在范围/高对比度时保持原有 Acrylic/主题背景。

### 外观美化与直角保障（1.11）

- 设置页“外观”分区包含：主题（跟随系统 / 浅色 / 深色）、强调色（跟随系统 / 蓝 / 青 / 绿 / 紫 / 橙 / 红 / 灰）、背景图（选择 / 清除）、背景图显示范围（仅首页 / 全应用）、背景图填充方式（铺满 / 适应）、背景图不透明度（0–100）、遮罩强度（0–100）、节点卡片密度（标准 / 紧凑）、显示节点协议标签、显示当前节点标记。
- 背景图只从本地选图（系统标准 `FileOpenPicker`，支持 jpg / jpeg / png / bmp）：原图复制为 `LocalState\appearance\background.<ext>`，同时用 `BitmapDecoder` / `BitmapEncoder` 生成最大边 1920px 的降采样缩略图 `background-thumb.png`，启动只加载缩略图；不联网、不引入在线图库、Win2D 或第三方 UI 库。
- 背景层只放在主题底色之上、全部内容之下；遮罩是 90° 直角纯色矩形（跟随主题底色），保证浅色 / 深色下文字可读；高对比度模式下整层折叠，自动回退纯色主题背景。只调首页时切到其他页面背景立即隐藏。
- 全局直角保障由 `Services/SquareCornerService.cs` 完成：递归把 `Control.CornerRadius`、`Border.CornerRadius` 清零，把 `Rectangle.RadiusX/RadiusY` 清零，并用 300ms 定时器扫描 `VisualTreeHelper.GetOpenPopups(Window.Current)` 覆盖 ComboBox 下拉、Flyout、ToolTip、ContentDialog 等弹出层；`RadioButton`（单选圆点）与 `ToggleSwitch`（开关拉杆）按用户要求跳过清零，保留 Windows 原生圆形/胶囊外观。首页流量图例已由 Ellipse 改为 8×8 直角矩形。
- 实测（1.11.5–1.11.7，Windows 10 19045、1920×1080）：外观分区全部控件出现且可操作；UIA 选主题“浅色”、强调色“绿色”立即生效并写入 `appearance.json`（`"Theme":1,"Accent":3`）；滑块 50 / 60、协议标签开关、卡片密度“紧凑”、显示范围“全应用”、填充“适应”均正确写入；点“选择背景图”打开系统文件选择器，选中 1200×800 测试图后生成 `background.png` 与 `background-thumb.png`，状态文字变为“已设置背景图：全应用 · 适应 · 图片不透明度 50%”，设置页与首页均正确显示背景与遮罩；切换“仅首页”后设置页立即隐藏背景、首页显示；清除背景图删除 `appearance` 目录下文件并恢复“未设置背景图”。测试完已恢复默认（跟随系统主题/强调色、无背景、35% / 45%、标准密度、显示两个节点标记）。
- 1.11.7 首页截图确认：代理模式三个 RadioButton 恢复系统圆形单选圆点；网络设置里系统代理 / TUN 的 ToggleSwitch 恢复原生胶囊轨道 + 圆形滑块；卡片、按钮、输入框、下拉框、滑块仍为 90° 直角。
- 开发踩坑记录：`AccessibilitySettings.HighContrastChanged` 在 App 构造阶段（窗口未创建）订阅会抛 COMException 0x80070490 并导致启动崩溃；已移到 `AppearanceService.Attach(root)`（MainPage.Loaded）后才订阅并包 try/catch。`Styles.xaml` 自定义模板里不要使用应用资源字典里没有的 `{StaticResource UseSystemFocusVisuals}` / `{StaticResource ToggleSwitchThemeMinWidth}`。

### 快捷工具（Steam++）

- 能唤起本机已安装的 Microsoft Store 版 Watt Toolkit；没装时会打开官网下载页。
- “删除此框”会隐藏整个“快捷工具”分区并持久化，之后也可通过命令恢复。
- 1.9.2 起，那段说明改为首次进设置页弹窗；点“不再提示”后，`settings.json` 和状态里都会记住，重启也不再弹。

### 解锁测试（1.9）

- 当前节点实测：哔哩哔哩大陆支持、哔哩哔哩港澳台不支持、Bahamut 测试失败（HTTP 403）、ChatGPT iOS / Web 支持（US）、Disney+ 不支持（IP 被 Disney+ 禁止）、Gemini 支持（FRA）、Netflix 支持（US）、Prime Video 支持（US）、Youtube Premium 支持（FR）。
- “测试全部”约 6 秒跑完；单项重测只刷新那一项。结果会存到 `unlock-results.json`，下次打开还在。
- 过程中修过两个坑：YouTube 在 .NET 下带 Cookie 会被重定向到同意页（改成这一项禁用 Cookie），Bahamut 遇到 403 会直接抛异常（改成读取状态码）。

---

## 八、已知限制（说在前面，免得误会）

- **TUN 要管理员权限**：没有做免 UAC 的服务 / 计划任务，每次启用或开机启用都会弹一次授权。
- **TUN 只接管 IPv4 路由**：IPv6 默认路由仍走物理网卡；直接访问 IPv6 字面地址的流量会绕过 TUN。
- **系统代理真实写入需要 Windows 10 1903+**：1709–1809 上界面和内核都能用，但系统代理可能只写在包的私有注册表里，别的程序看不到。
- **内存**：托盘常驻（后台 + mihomo）约 37.6 MB，但主界面打开时 UWP 本身会多占约 68 MB。
- **IP 信息和纯净度都依赖第三方免费接口**（ipwho.is、ip-api.com、proxycheck.io、dns.google、stat.ripe.net 等），有速率限制、可能波动；纯净度是“本地多源评估分”，不是 cleanip.io 官方分数。
- **解锁测试结果只代表当时、当前节点、当前规则**，服务改版后判定可能失效；地区码来自各服务自己的响应，不一定等于出口 IP 所在地。结果仅供参考，不代表登录账号后的实际可用性。
- **定时节点巡检**：只测试当前选中的策略组里的节点，不会去测其它组；判定“失败”就是“这个测试网址”在 5 秒内没有成功返回——换个测试网址结果可能完全不同（比如某个节点打不开 Bing，但访问 gstatic 正常）。通知是 Windows 系统 Toast（进操作中心），如果系统关闭了通知或开着专注助手，可能看不到；点“立即切换”会把当前策略组的节点切到推荐节点；点“稍后提醒”后按设置里的默认分钟数（默认 30）静默，到期后若节点仍不可用会再次提醒。同一个故障节点在恢复/换节点前只提醒一次。
- 规则只显示前 500 条、连接最多列 150 条、日志保留最近 300 条。
- 不支持规则编辑、配置文件合并界面、订阅定时更新、节点延迟排序等；改端口 / 网络设置要手动点“应用并重启内核”。
- 只支持 x64；是开发签名包，没上 Microsoft Store。
- **离线安装器**：首次运行可能因开发证书尚未被信任而出现 SmartScreen“未知发布者”提示；证书导入按需弹一次 UAC（取消即不继续）。学校 / 公司电脑若禁止侧载 Appx，仍需管理员放开策略。同版本号重装仍会退化为卸载后重装并清空应用数据，升级请递增版本号。
- **卡片半透明 / 米色遮罩（1.12.7 起）**：只在背景图于当前页面显示时生效，高对比度模式下回退主题纯色；默认与规则页的浅色半透明一致（不透明度 100%、米色 0%）。想更透可调低“卡片不透明度”，想加暖色可调高“卡片米色遮罩”。“导航栏跟随壁纸”只影响左侧导航栏。
- mihomo 走其上游 GPL-3.0；Wintun 按 WireGuard LLC 的预编译二进制许可随包分发（`Backend\wintun.LICENSE.txt`）。详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

---

## 九、许可证（GPL-3.0）

结论：**ClashUwpUI 整体以 GNU GPL v3 授权**，根目录 [LICENSE](LICENSE) 就是 GPL-3.0 全文。

简单说明几个点：

1. 随包的 **mihomo v1.19.36** 是 GPL-3.0。注意：GitHub 上 mihomo 仓库的默认分支根目录现在挂着一份无关的 MIT 文本，导致 GitHub 误报成 MIT，别拿那个判断；随包发布的 v1.19.36 实际是 GPL-3.0，核查记录在 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
2. 本项目分发未修改的官方 mihomo v1.19.36 二进制，并采用相同许可；mihomo 对应源码见 <https://github.com/MetaCubeX/mihomo/tree/v1.19.36>。
3. **DeepSeek 用户协议不影响 GPL-3.0 授权**：输出内容权利归用户，可用于衍生产品开发；本项目也按要求在 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) 放了“AI 辅助生成”声明，且未使用 DeepSeek 商标。
4. **Wintun 0.14.1** 按 WireGuard LLC 的预编译二进制许可随包分发（`Backend\wintun.LICENSE.txt`）。

---

## 十、参考链接

- UWP 官方文档：<https://learn.microsoft.com/en-us/windows/uwp/>
- Acrylic 材质：<https://learn.microsoft.com/en-us/windows/apps/design/style/acrylic>
- Reveal 效果：<https://learn.microsoft.com/en-us/windows/uwp/design/style/reveal>
- Segoe MDL2 图标字体：<https://learn.microsoft.com/en-us/windows/apps/design/style/segoe-ui-symbol-font>
- NavigationView：<https://learn.microsoft.com/en-us/windows/uwp/design/controls-and-patterns/navigationview>
- FullTrustProcessLauncher：<https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.fulltrustprocesslauncher>
- MSIX 灵活虚拟化：<https://learn.microsoft.com/en-us/windows/msix/desktop/flexible-virtualization>
- Mihomo：<https://github.com/MetaCubeX/mihomo>、<https://wiki.metacubex.one/>
- Clash Verge Rev（功能参考）：<https://github.com/Clash-Verge-rev/clash-verge-rev>
- Wintun：<https://www.wintun.net/>
- GNU GPL v3：<https://www.gnu.org/licenses/gpl-3.0.html>

## 十一、UI 美化硬性规矩（用户设定，永久有效）

对 ClashUwpUI 做任何自定义美化（背景图、主题、强调色、节点卡片、每节点标注、透明/材质等）时，以下两条是硬性前提，违反任意一条就整个不做：

1. **必须统一成 UWP 视觉风格**：只用标准 UWP 控件（NavigationView / Button / ToggleSwitch / TextBox / ComboBox / ContentDialog / Flyout / ScrollViewer 等）、系统主题资源、Segoe UI 字体与字号层级、UWP 间距与动效；适配跟随系统、浅色、深色、高对比度和减弱动画；不做成杂烩皮肤。
2. **任何元素、任何框一律 90° 直角**：`CornerRadius = 0`，没有圆角、没有胶囊形、没有半圆——按钮、输入框、下拉框、卡片、弹窗、菜单/Flyout、滑块、滚动条、标签、徽章、遮罩层等全部一样。做不到就不做，不用折中版交付。

**例外（用户 2027-01-01 后续指定）**：**单选圆点（RadioButton）** 使用 Windows 原生圆形指示器；**开关拉杆（ToggleSwitch）** 使用 Windows 原生胶囊轨道 + 圆形滑块。其余元素/框体仍必须 90° 直角。

具体执行细节见仓库根目录的 `AGENTS.md`。
