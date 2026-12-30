# ClashUwpUI 1.8.2 TUN 修复手记

> 日期：2026-12-30
> 版本：1.8.0.0 → 1.8.1.0 → 1.8.2.0（本轮最终版本）
> 验证环境：Windows 10 Pro 19045 x64，系统代理全程关闭（`ProxyEnable=0`），真实订阅，节点 `美国-美西极速-rl(主力E)gemini`，mihomo v1.19.36，sing-tun + wintun 0.14.1。

---

## 0. 一句话结论

TUN 没修好，问题不在 mihomo 的数据面，也不在 DNS——而在我们的 **TUN 控制面**：

1. 强杀/闪退会在 PnP 留下一个处于 `CM_PROB_PHANTOM` 的幽灵 Wintun 设备，它导致下一次 TUN 创建卡住；
2. 旧的清理逻辑按 `FriendlyName = ClashUwpUI*` 找设备，但 wintun 的 FriendlyName 实际是 `Meta Tunnel`，永远删不掉；
3. 旧看门狗 9 秒就杀内核，而 sing-tun 遇到残留时大约 15 秒后才会自己重试，于是“越恢复越失败”，还不断制造新的幽灵设备；
4. 新提权后台的**第一次** TUN 创建还可能静默失败（日志有 `Tun adapter listening`，系统里却没有网卡），重启一次内核约 1 秒就能好。

修复 = 清理幽灵设备（用正确的识别方式 + `pnputil /remove-device`）+ 重写启动/丢失/恢复状态机（首次 6 秒快速探测、之后 20 秒、丢失 6 秒、最多 3 次）+ 把真实阶段和失败原因暴露到 `state.json` 和 UI。**数据面继续用 mihomo/sing-tun 的 gVisor 用户态网络栈，没有自己重写 TCP/IP。**

---

## 1. 问题现象与之前的反复

用户的反馈是“TUN 模式始终没修好”。前几轮（1.7.4）已经修过 DNS 接管、按网卡 PnPDeviceID 清理残留、加运行期守卫，但问题还是反复出现。典型现场（12-30 17:20–17:21）：

- 17:20:59 开启 TUN，UAC 提权成功，管理员后台启动；
- 17:21:01 mihomo 启动；
- 17:21:03 mihomo 打印 `[TUN] Tun adapter listening at: ClashUwpUI([198.18.0.1/30],…ip stack: gVisor…)`，但 Windows 里没有可用的 `ClashUwpUI` 网卡；
- 17:21:11 守卫等满 9 秒，判定“TUN 网卡未在预期时间内出现”，重启内核（第 1/3 次）；
- 第二个 mihomo 又打印 `Tun adapter listening`，网卡依然不稳定；
- 17:21:19 设置被改回 TUN 关闭，问题被掩盖，用户看到的就是“TUN 还是不行”。

关键疑点：**日志说监听成功了，系统却拿不到网卡**——说明失败发生在 Wintun 设备创建/系统接管这一层，或者我们的控制时序破坏了它，而不是 DNS 或节点。

---

## 2. 先读懂 TUN：数据面与控制面的分工

参考 zu1k 的《使用 TUN 的模式》：<https://zu1k.com/posts/coding/tun-mode/>

### 2.1 TUN 是什么

TUN 是内核提供的三层虚拟网络设备：操作系统把匹配路由的 IP 包交给用户态程序，用户态程序也可以把 IP 包写回去。它只搬运三层包，不处理 TCP/UDP。

### 2.2 代理程序用 TUN 的两种做法

- **用户态网络栈**：用 gVisor / lwIP / smoltcp 等把 IP 包还原成 TCP/UDP 流，再走代理协议。mihomo/sing-tun 现在用的就是 gVisor。
- **复用操作系统网络栈**：改 IP/端口/NAT，把包重新注入系统栈，由监听 socket 接管载荷；要自己处理 NAT 表、路由环路、策略路由。

### 2.3 防环

- Fake-IP：只把域名解析到 TUN 网段内的假地址，代理自身流量不入 TUN；
- 或者策略路由：让代理进程自身流量绕过 TUN；
- 代理客户端连上游节点、查 DNS 的流量必须走物理网卡，否则自环。

### 2.4 对这次修复的意义

mihomo 已经完整实现了“用户态网络栈 + Fake-IP + auto-route + auto-detect-interface 防环”的数据面，这部分在隔离实验里也证明是好的。**我们该重写的是 TUN 控制面**：

- 谁来创建内核、何时提权、如何交接；
- 启动前设备是否干净；
- 网卡/路由/DNS 是否真的就绪，怎么探测；
- 失败之后怎么回滚、怎么重试、怎么把原因告诉用户。

所以本轮没有自己写 TCP/IP，也没有改数据面，而是围绕 Wintun 设备和状态机动手。

---

## 3. 方法：先隔离，再改代码

为了不再围着症状打补丁，先在 `tools\temp\tun-lab\` 做了隔离实验：**绕开 UWP 和后台宿主**，以管理员身份直接用随包 `mihomo.exe` + 独立配置启动 TUN，实时观察 PnP、NetAdapter、路由、DNS 和 mihomo 日志。

实验文件（都在 `tools\temp\tun-lab\`）：

- `cfg-gvisor-9000.yaml`、`cfg-gvisor-1500.yaml`、`cfg-system-1500.yaml`、`cfg-mixed-1500.yaml`
- `lab-report.txt`、`cleanup-report.txt`、`phantom-report.txt`
- 脚本：`tun_lab_run.ps1`、`tun_cleanup_test.ps1`、`lab_make_phantom.ps1`、`../tun_lab_setup.py`

### 3.1 对比实验：干净设备下 4 种数据面组合全部秒起

清除幽灵设备后，四组变体实测（`lab-report.txt`）：

| 变体 | mihomo 启动 | 网卡 Up | 耗时 |
| --- | --- | --- | --- |
| gvisor + mtu 9000 | 17:37:19.573 | 17:37:20.375 | **0.8 秒** |
| gvisor + mtu 1500 | 17:38:13.589 | 17:38:14.394 | **0.8 秒** |
| system + mtu 1500 | 17:39:07.581 | 17:39:08.368 | **0.8 秒** |
| mixed + mtu 1500 | 17:40:01.675 | 17:40:02.754 | **1.1 秒** |

四组全部拿到：

- 网卡 `ClashUwpUI` Up，`198.18.0.1/30`；
- 默认路由 `198.18.0.2` 走 `ClashUwpUI`；
- 接口 DNS `198.18.0.2`。

**结论：mihomo/sing-tun 的 stack、mtu、auto-route 都没问题，问题在 Wintun 设备状态和我们的控制时序。**

### 3.2 复现幽灵设备：强杀就留下，而且删不掉

每次实验结束时 `Stop-Process -Force` 强杀 mihomo，都会复现：

- NetAdapter 消失；
- PnP 设备 `SWD\WINTUN\{71CBABFA-5C55-034C-A5BE-2B28E787C39B}` 残留，状态 `Unknown`，Problem `CM_PROB_PHANTOM`，`FriendlyName = Meta Tunnel`；
- `Remove-PnpDevice` 对这个幽灵设备无效；
- 用 `pnputil.exe /remove-device <InstanceId>` 删除，退出码 0，约 3–4 秒后设备彻底消失（`lab-report.txt` 每次 after-cleanup 都变空）。

### 3.3 正确的识别方式：注册表里的连接名

幽灵设备的 PnP FriendlyName 是 `Meta Tunnel`，不是 `ClashUwpUI`。但它在注册表里仍保留网卡连接名：

```
HKLM\SYSTEM\CurrentControlSet\Control\Network\{4D36E972-E325-11CE-BFC1-08002BE10318}\<GUID>\Connection\Name
```

`<GUID>` 取自 InstanceId 最后一段 `{...}`，值 = `ClashUwpUI`。清理脚本就按这个值匹配，只删属于本应用的设备（`cleanup-report.txt`，17:41:29 移除，17:41:32 设备数 0）。

### 3.4 旧看门狗为什么会“越恢复越失败”

有幽灵设备时，mihomo 第一次创建 TUN 会等待约 **15.3 秒**，自己打印 `Start Tun interface timeout … retrying 1/3` 后重试成功。旧版守卫 **9 秒**就杀内核，正好落在重试之前，于是：

```
幽灵设备 → mihomo 等待 15 秒 → 第 9 秒被我们杀掉 → 留下/新增幽灵设备 → 再启动 → 再被杀 ……
```

这不是恢复，是制造更多残留。

### 3.5 新提权后台的首次静默失败

即使设备已经干净，**新提权后台启动后的第一次 TUN 创建仍可能静默失败**：mihomo 日志有 `Tun adapter listening`，系统里却没有 Up 网卡。此时重启一次内核，通常 1 秒左右就能就绪。机制目前只能定性为 Wintun/NDIS 初始化与提权宿主首次创建的时序问题，不能 100% 归因；但现象可稳定复现、重启可稳定修复。

---

## 4. 根因总结

| 编号 | 根因 | 证据 |
| --- | --- | --- |
| ① | 幽灵 Wintun 设备残留（强杀/闪退）导致下一次创建卡住 | 每次强杀后 `CM_PROB_PHANTOM`；干净设备下 0.8–1.1 秒 Up |
| ② | 旧清理按 `FriendlyName` 匹配 `ClashUwpUI*`，实际 FriendlyName 是 `Meta Tunnel`，清理无效 | PnP 查询结果；注册表 Connection\Name 才是 `ClashUwpUI` |
| ③ | 9 秒看门狗 < sing-tun 约 15 秒内部重试周期，提前杀内核形成失败循环 | 隔离实验的 `Start Tun interface timeout … retrying` 约 15.3 秒 |
| ④ | 新提权后台首次 TUN 创建可能静默失败，需要重启一次内核 | 1.8.0/1.8.1/1.8.2 三次冷启用都出现首次未就绪，重启后约 1 秒 Up |

---

## 5. 代码改动清单（1.8.2）

### 5.1 后端 `backend/ClashUwpUI.Backend/Program.cs`

- 新增 `_tunPhase`（默认 `disabled`）与 `_tunError`，状态快照新增 `tun_phase`、`tun_error`。
- **`RemoveStaleTunAdapterIfAny()` 重写**：
  - 仅在管理员实例（`_isElevated`）执行；
  - 运行 `stateDir\tun-cleanup.ps1`：枚举 `Get-PnpDevice -Class Net | Where InstanceId -like 'SWD\WINTUN\*'`，按注册表 `Connection\Name` 匹配 `ClashUwpUI*`，输出 `found|...`，用 `pnputil.exe /remove-device` 删除，轮询最多 6 秒确认消失；
  - 解析脚本 stdout 写日志，便于诊断。
- **`CheckTunAdapterHealth()` 重写为状态机**：
  - 每 2 秒检查；网卡 Up 首次出现即 `active`，记录启动耗时；
  - 首次尝试 6 秒内未见网卡 → 判定失败并重启内核（`recovering`，第 1/3 次）；
  - 之后每次尝试给 20 秒（大于 sing-tun 约 15 秒重试周期）；连续 3 次失败进入 `error`，写入 `tun_error`；
  - 网卡出现后丢失：观察 6 秒，超时同样重启/失败；
  - 连续稳定 60 秒重置恢复计数；关闭 TUN 重置。
- **`GracefulStopTunAsync()`**：PATCH `{"tun":{"enable":false}}` 后轮询确认适配器从 `NetworkInterface` 消失（先 300ms，再最多 12×200ms），再清 `_runningTun`；关闭时置 `disabled`。
- **`ShutdownCoreAsync()`**：管理员实例退出时清理残留；TUN 关闭时重置阶段与错误。
- **`StartCoreAsync()`**：启动时重置状态；管理员实例无论 TUN 开关都先清理残留；清理后再启动计时（6 秒窗口从内核真正启动算）；`_runningTun` 设置后置 `starting/elevating/disabled`。
- 版本常量 `AppVersion = "1.8.2"`。

### 5.2 UWP

- `Services/BackendState.cs`：新增 `TunPhase`、`TunError`，解析 `tun_phase` / `tun_error`。
- `ViewModels/MainViewModel.cs`：新增 `_tunPhase` / `_tunError`；`TunSummaryText` 显示“正在启动（stack）… / 已启用（stack） / 启动失败：原因 / 已关闭”；`ApplyTunStatus(state)` 每次状态刷新更新，不依赖 `_settingsDirty`。
- `Package.appxmanifest` 版本 1.8.2.0；`dist/Install.ps1` 指向 `ClashUwpUI_1.8.2.0_x64.appxbundle`（保持 UTF-8 BOM）。

### 5.3 没有改的部分

- 数据面：mihomo v1.19.36 + sing-tun gVisor + Fake-IP + auto-route + auto-detect-interface，全部沿用；
- TUN DNS 接管（1.7.4）：fake-ip、`respect-rules: false`、直连国内上游、移除易回环的 fallback/nameserver-policy、关闭 DNS IPv6 应答，保持不变；
- 配置生成里的 TUN 段（`enable/device/stack/auto-route/auto-detect-interface/strict-route/dns-hijack`）保持不变。

---

## 6. 验证矩阵与结果

### 6.1 冷启用 + 幽灵设备（1.8.2.0 实测）

前置：机器上有 1 个 `CM_PROB_PHANTOM` 幽灵设备；系统代理关闭。点击 TUN 开关：

- 17:56:52 请求管理员权限并移交后台（UAC 确认）；
- 17:56:53 管理员后台 1.8.2 启动；
- 17:56:54 检测到幽灵设备并 `pnputil` 删除（退出码 0），日志“残留 Wintun 设备已全部清理（1 个）”；
- 17:56:56 第一个 mihomo 启动并打印 `Tun adapter listening`，但网卡未出现；
- 17:57:03 首次 6 秒探测超时 → 自动恢复第 1/3 次，重启内核；
- 17:57:04 第二个 mihomo 启动；
- 17:57:05 日志 `TUN 网卡 ClashUwpUI 已就绪（Up），启动耗时 0.6 秒`；
- 最终状态：`app_version=1.8.2`、`elevated=True`、`tun_enabled=True`、`tun_phase=active`、`tun_error=""`、`system_proxy_enabled=False`。

### 6.2 版本演进中的实验（为什么是 6 秒 + 20 秒）

- 1.8.0：首次等待 45 秒，实测首次创建同样静默失败，等满 45 秒后重启才成功（约 51 秒 active）；
- 1.8.1：改为 20 秒，实测仍在 20 秒超时后重启，第二次约 1.3 秒 Up（总约 23 秒）；
- 1.8.2：首次尝试改为 **6 秒快速探测**，失败立即重启；之后每次 20 秒，兼顾幽灵设备场景下 sing-tun 约 15 秒的内部重试。实测总耗时约 9–13 秒到 active（取决于清理/UAC 耗时）。

### 6.3 反复开关（已提权，无 UAC）

- 关闭 TUN：约 2.7 秒后 `tun_enabled=false`、`phase=disabled`，`ClashUwpUI` 网卡消失；
- 再开 TUN：约 1.1 秒 `phase=active`、网卡 Up。

### 6.4 纯 TUN 数据面（系统代理关闭）

系统代理确认：注册表 `ProxyEnable=0`，`state.system_proxy_enabled=false`；并清空 `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY` / `NO_PROXY` 环境变量后再测。

**DNS（fake-ip 生效）**

| 域名 | 解析结果 |
| --- | --- |
| www.google.com | 198.18.0.48 |
| www.youtube.com | 198.18.0.22 |
| www.wikipedia.org | 198.18.0.52 |
| github.com | 198.18.0.53 |

**路由**

- `0.0.0.0/0 → 192.168.1.1`（以太网，物理网卡）
- `0.0.0.0/0 → 198.18.0.2`（ClashUwpUI，TUN）

**HTTPS / HTTP 直连测试（curl，无代理）**

| 站点 | 结果 | 耗时 | remote_ip | 大小 |
| --- | --- | --- | --- | --- |
| https://www.youtube.com/ | 200 | 2.61s | 198.18.0.22 | 913,080 B |
| https://www.wikipedia.org/ | 200 | 1.59s | 198.18.0.52 | 122,176 B |
| https://www.gstatic.com/generate_204 | 204 | 1.18s | 198.18.0.32 | 0 |
| https://www.google.com/generate_204 | 204 | 1.18s | 198.18.0.48 | 0 |
| https://github.com/ | 200 | 1.93s | 198.18.0.53 | 532,241 B |
| https://www.youtube.com/generate_204 | 204 | 1.14s | 198.18.0.22 | 0 |

**mihomo 日志证明流量确实进了 TUN（源地址 198.18.0.1）**

```
[TCP] 198.18.0.1:8587 --> www.youtube.com:443 match DomainKeyword(youtube) using 一元机场.VIP[美国-美西极速-rl(主力E)gemini]
[TCP] 198.18.0.1:8591 --> www.wikipedia.org:443 match DomainSuffix(wikipedia.org) using 一元机场.VIP[美国-美西极速-rl(主力E)gemini]
[TCP] 198.18.0.1:8597 --> www.gstatic.com:443 match DomainSuffix(gstatic.com) using 一元机场.VIP[美国-美西极速-rl(主力E)gemini]
[TCP] 198.18.0.1:8601 --> www.google.com:443 match DomainKeyword(google) using 一元机场.VIP[美国-美西极速-rl(主力E)gemini]
[TCP] 198.18.0.1:8606 --> github.com:443 match DomainKeyword(github) using 一元机场.VIP[美国-美西极速-rl(主力E)gemini]
[TCP] 198.18.0.1:8610 --> www.youtube.com:443 match DomainKeyword(youtube) using 一元机场.VIP[美国-美西极速-rl(主力E)gemini]
```

测试结束时再次确认 `ProxyEnable=0`、`system_proxy_enabled=false`，系统代理全程没有被打开。

### 6.5 升级与数据

- 从 1.8.1.0 原位升级到 1.8.2.0（版本号递增）；
- 真实订阅（59933 B）、3 策略组、522 规则、节点 `美国-美西极速-rl(主力E)gemini` 与设置全部保留。

---

## 7. 已知边界与备注

- **首次启用最多多等约 6 秒**：新提权后台第一次创建 TUN 可能静默失败，守卫会在约 6 秒后自动重启一次内核，绝大多数情况下随后 1 秒左右就绪；这是有意保留的快速恢复，不是卡死。
- **清理只删自己的设备**：只删除注册表连接名为 `ClashUwpUI*` 的 `SWD\WINTUN\*` 设备，不会动其他客户端（如 Clash Verge）的 Wintun 设备。
- **幽灵设备的根治**：正常停止会优雅关闭 TUN 并等网卡消失后再结束内核，减少幽灵设备产生；但应用被任务管理器强杀、系统崩溃仍然可能留下残留，下次以管理员启动时会自动清理。
- **数据面未改**：TUN 只接管 IPv4 路由，IPv6 字面地址流量仍可能绕过（1.7.4 以来的既有边界）；DNS 使用直连国内上游、不做 DoH 加密（TUN 开启期间订阅自带特殊 DNS 策略不生效）。
- **仍可能受节点质量影响**：部分订阅节点超时/TLS 失败与 TUN 无关；本次测试节点可用。
- 说明：网络实验期间曾用过 1.8.0/1.8.1 临时构建验证时序，最终发布以 1.8.2.0 为准。

---

## 8. 附：隔离实验原始记录

- `tools\temp\tun-lab\lab-report.txt`（四变体创建/强杀/清理）
- `tools\temp\tun-lab\cleanup-report.txt`（注册表连接名识别 + pnputil 清理）
- `tools\temp\tun-lab\phantom-report.txt`（复现幽灵设备）
- `tools\temp\tun-lab\out-cfg-*.log`、`err-cfg-*.log`（mihomo 日志）
