# ClashUwpUI 离线安装器（Setup EXE）

1.12.5 起随版本发行：`dist\ClashUwpUI_<版本>_x64_Setup.exe`。

![安装器界面](screenshot.png)

## 它做什么

按顺序完成下面几步，装出来的仍然是原来的原生 UWP Appx（`ClashUwpUI`），订阅 / 外观等数据都在原来的 `LocalState`：

1. 把内嵌的证书、`appxbundle`、x64 依赖（.NET Native Framework 2.2、Runtime 2.2、VCLibs 14.00）释放到 `%TEMP%\ClashUwpUI-Setup-<pid>`；
2. 检查 `LocalMachine\TrustedPeople` 里有没有随包开发证书：
   - 已信任 → 跳过，全程不弹 UAC；
   - 没有且当前是管理员 → 直接导入；
   - 没有且当前不是管理员 → 以 `runas` 拉起自身 `--cert-only` 子进程，**只把证书导入这一步提权**，子进程导完立即退出；
3. 回到原进程（仍是当前登录用户，通常非提权）用 Windows PowerShell 执行：
   - `Add-AppxPackage` 安装 `Dependencies\x64\*.appx`（已有更高版本则跳过）；
   - `Add-AppxPackage -ForceUpdateFromAnyVersion -ForceApplicationShutdown` 安装或原位更新主包；失败才回退卸载重装；
4. 校验 `Get-AppxPackage -Name ClashUwpUI`，按勾选启动 `shell:AppsFolder\<PFN>!App`；
5. 日志写到 `%TEMP%\ClashUwpUI-Setup.log`，界面日志框实时显示。

`--cert-only <证书路径>` 是内部子进程模式，不显示窗口。

## 为什么这样拆权限

- 「受信任人」是机器级存储，需要管理员；
- `Add-AppxPackage` 默认装给**调用者本人**，不需要管理员。如果整个安装器强制以管理员运行并在提权进程里装包，遇到「标准用户 + 另填管理员凭据」的 UAC 情况会把包装到管理员账号名下，当前登录用户看不到。拆开后这个问题不存在。

## 界面

全部是 Win32 原生控件，由 `Program.cs` 直接 P/Invoke `user32.dll` / `gdi32.dll` / `comctl32.dll` 创建：

- 主窗口：`CreateWindowExW` + 自定义 `WndProc`；
- STATIC（标题、说明、状态、分隔线）、BUTTON（开始安装 / 关闭 / 复选框）、EDIT（只读日志框）、`msctls_progress32`（进度条）；
- 清单里启用 Common Controls v6 视觉样式、DPI 感知，`requestedExecutionLevel=asInvoker`；
- 没有 WinForms、WPF 或第三方 UI 库；整个 EXE 用系统自带 .NET Framework 4.8 的 `csc.exe` 编译，单文件、内嵌载荷，约 47.8 MiB。

## 构建

前置：`dist\` 下已有对应版本的 `.appxbundle`、`ClashUwpUI-Dev.cer`、`Dependencies\x64\` 三个依赖包。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1 -Version 1.12.5
```

产出 `dist\ClashUwpUI_1.12.5.0_x64_Setup.exe`。脚本会：

- 生成临时的 `BuildInfo.cs`（版本号、bundle 文件名）；
- 用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 编译 `Program.cs`，把证书与 Appx 载荷作为嵌入资源打进 EXE；
- 用 `signtool.exe` 和 `src\ClashUwpUI\ClashUwpUI_TemporaryKey.pfx` 给 EXE 签名（`-NoSign` 可跳过）。

## 注意

- 证书必须与 Appx 签名证书一致，且后续版本**一直沿用同一张证书**；首次信任后，同证书签名的后续版本升级不再弹 UAC。
- 安装器 EXE 本身也带同一张自签名证书。目标机尚未信任它时，SmartScreen / UAC 仍可能显示“未知发布者”，需要点一次“更多信息 → 仍要运行”；希望完全没有这类提示只能走 Microsoft Store 或购买受信任代码签名证书。
- 同版本号重装会被系统拒绝并回退到卸载重装（清空应用数据），升级请递增版本号。
- 依赖安装发生在主包更新之前；如果旧版应用正在运行并占用依赖资源，依赖可能报 `0x80073D02` 被跳过。系统一般已带这些依赖；全新机器上应用未运行，依赖会正常安装。
- Windows 10 1709（Build 16299）及以上、x64。
