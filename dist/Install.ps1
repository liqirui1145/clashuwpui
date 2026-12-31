param(
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$bundle = Join-Path $here 'ClashUwpUI_1.10.1.0_x64.appxbundle'
$cer = Join-Path $here 'ClashUwpUI-Dev.cer'

if (-not (Test-Path $bundle)) {
    throw "找不到安装包：$bundle"
}
if (-not (Test-Path $cer)) {
    throw "找不到开发证书：$cer"
}

$devCert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($cer)
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)

# UWP 包签名校验要求开发证书进入本机“受信任人”存储，仅当前用户存储不够。
$trusted = Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' -ErrorAction SilentlyContinue |
    Where-Object { $_.Thumbprint -eq $devCert.Thumbprint }

if (-not $trusted) {
    if ($isAdmin) {
        Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
    }
    else {
        $importCommand = "Import-Certificate -FilePath '$cer' -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null"
        $elevated = Start-Process powershell.exe -Verb RunAs -PassThru -Wait -ArgumentList @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden', '-Command', $importCommand)
        if ($elevated.ExitCode -ne 0) {
            throw '需要允许一次管理员权限提升，以把开发证书导入本机受信任人存储。'
        }
    }
}

# 先装 .NET Native 框架依赖（更高版本已存在时跳过）；缺少依赖时 Add-AppxPackage 会拒绝安装主包。
$depDir = Join-Path $here 'Dependencies\x64'
if (Test-Path $depDir) {
    Get-ChildItem $depDir -Filter '*.appx' | ForEach-Object {
        try {
            Add-AppxPackage -Path $_.FullName -ErrorAction Stop
        }
        catch {
            Write-Warning "依赖包未安装（可能系统已带更高版本）：$($_.Exception.Message)"
        }
    }
}

$existing = Get-AppxPackage -Name 'ClashUwpUI' -ErrorAction SilentlyContinue
if ($existing) {
    try {
        Write-Host '检测到已安装版本，尝试原位更新以保留应用数据…'
        # 仅当新包 Identity.Version 高于已安装版本时原位更新才能真正替换内容并保留 LocalState。
        Add-AppxPackage -Path $bundle -ForceUpdateFromAnyVersion -ForceApplicationShutdown -ErrorAction Stop
    }
    catch {
        Write-Warning "原位更新失败，改为卸载后重装（同版本号重装会清空应用数据）：$($_.Exception.Message)"
        $existing | Remove-AppxPackage
        Add-AppxPackage -Path $bundle
    }
}
else {
    Add-AppxPackage -Path $bundle
}

$app = Get-AppxPackage -Name 'ClashUwpUI' | Select-Object -First 1
if (-not $app) {
    throw '应用包注册失败：未找到 ClashUwpUI 包。'
}

Write-Host "已安装：$($app.PackageFullName)"
Write-Host "安装位置：$($app.InstallLocation)"

if (-not $NoLaunch) {
    Start-Process explorer.exe "shell:AppsFolder\$($app.PackageFamilyName)!App"
}
