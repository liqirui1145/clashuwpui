param(
    [Parameter(Mandatory = $true)][string]$Version,
    [switch]$NoSign
)

# 构建 ClashUwpUI 离线安装程序（Win32 原生控件，单文件 EXE，内嵌证书 + appxbundle + x64 依赖）
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1 -Version 1.12.5

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version 需要形如 1.12.5，实际：$Version"
}
$full = "$Version.0"
$bundleName = "ClashUwpUI_${full}_x64.appxbundle"
$setupName = "ClashUwpUI_${full}_x64_Setup.exe"

$bundlePath = Join-Path $dist $bundleName
$cer = Join-Path $dist 'ClashUwpUI-Dev.cer'
$deps = @(
    @{ Path = Join-Path $dist 'Dependencies\x64\Microsoft.NET.Native.Framework.2.2.appx'; Res = 'payload_dep_framework' },
    @{ Path = Join-Path $dist 'Dependencies\x64\Microsoft.NET.Native.Runtime.2.2.appx'; Res = 'payload_dep_runtime' },
    @{ Path = Join-Path $dist 'Dependencies\x64\Microsoft.VCLibs.x64.14.00.appx'; Res = 'payload_dep_vclibs' }
)

foreach ($p in @($bundlePath, $cer) + @($deps | ForEach-Object { $_.Path })) {
    if (-not (Test-Path $p)) {
        throw "找不到构建输入：$p"
    }
}

$source = Join-Path $PSScriptRoot 'Program.cs'
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$icon = Join-Path $PSScriptRoot 'installer.ico'
$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    throw "找不到 csc.exe：$csc"
}

$tmp = Join-Path $root 'tools\temp\installer-build'
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
$buildInfo = Join-Path $tmp 'BuildInfo.cs'
$content = @"
using System.Reflection;
[assembly: AssemblyTitle("ClashUwpUI 安装程序")]
[assembly: AssemblyDescription("ClashUwpUI 离线安装程序（Win32 原生控件）")]
[assembly: AssemblyProduct("ClashUwpUI")]
[assembly: AssemblyCompany("liqirui1145")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: AssemblyVersion("$full")]
[assembly: AssemblyFileVersion("$full")]
namespace ClashUwpUISetup {
    internal static class BuildInfo {
        public const string AppVersion = "$full";
        public const string BundleFileName = "$bundleName";
    }
}
"@
[IO.File]::WriteAllText($buildInfo, $content, (New-Object System.Text.UTF8Encoding($true)))

$out = Join-Path $dist $setupName
$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
    "/out:$out",
    "/win32manifest:$manifest",
    "/win32icon:$icon",
    '/r:System.dll',
    "/resource:$cer,payload_cer",
    "/resource:$bundlePath,payload_bundle"
)
foreach ($d in $deps) {
    $cscArgs += "/resource:$($d.Path),$($d.Res)"
}
$cscArgs += $source
$cscArgs += $buildInfo

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc 编译失败，退出码：$LASTEXITCODE"
}

if (-not $NoSign) {
    $signtoolCandidates = @(
        (Join-Path $root 'tools\sdkbuildtools\bin\10.0.26100.0\x64\signtool.exe'),
        (Join-Path $root 'tools\WindowsKits\10\bin\10.0.19041.0\x64\signtool.exe')
    )
    $signtool = $signtoolCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    $pfx = Join-Path $root 'src\ClashUwpUI\ClashUwpUI_TemporaryKey.pfx'
    if ($signtool -and (Test-Path $pfx)) {
        & $signtool sign /fd SHA256 /f $pfx /p 'ClashUwpUI-Dev' $out | Out-Null
        if ($LASTEXITCODE -ne 0) {
            Write-Warning 'signtool 签名失败，继续保留未签名的安装器 EXE。'
        }
        else {
            Write-Host '已用开发证书签名安装器 EXE（首次运行仍需先信任该证书）。'
        }
    }
    else {
        Write-Warning '未找到 signtool 或 pfx，跳过安装器 EXE 签名。'
    }
}

$file = Get-Item $out
Write-Host "已生成：$($file.FullName)（$([math]::Round($file.Length / 1MB, 2)) MiB）"
Write-Host "SHA256：$((Get-FileHash $out -Algorithm SHA256).Hash)"
