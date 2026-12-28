param(
    [switch]$SkipRestore
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\ClashUwpUI\ClashUwpUI.csproj'
$pfx = Join-Path $root 'src\ClashUwpUI\ClashUwpUI_TemporaryKey.pfx'
$dist = Join-Path $root 'dist'

# 所有临时文件、NuGet 缓存和工具都在 D 盘工作目录内。
$env:TEMP = Join-Path $PSScriptRoot 'temp'
$env:TMP = $env:TEMP
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot 'nuget-packages'
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot 'dotnet-home'
$env:MSBUILDDISABLENODEREUSE = '1'
$env:TargetFrameworkRootPath = Join-Path $PSScriptRoot 'dotnetcoreuwp\Reference Assemblies\Microsoft\Framework\'
# 扩展 SDK 根目录：自备的 Microsoft.VCLibs 14.0 + 系统已有扩展 SDK + Windows 10 SDK 19041。
$env:SDKExtensionDirectoryRoot = (Join-Path $PSScriptRoot 'sdk-sdks') + ';C:\Program Files (x86)\Microsoft SDKs\Windows Kits\10;' + (Join-Path $PSScriptRoot 'WindowsKits\10')
New-Item -ItemType Directory -Force -Path $env:TEMP, $env:NUGET_PACKAGES, $env:DOTNET_CLI_HOME, $dist | Out-Null

$msbuild = Join-Path $PSScriptRoot 'msbuild\MSBuild\Current\Bin\amd64\MSBuild.exe'

if (-not (Test-Path $msbuild)) {
    throw '找不到工具链 MSBuild.exe，请先确认 D:\ClashUwpUI\tools\msbuild 已展开。'
}

if (-not (Test-Path $project)) {
    throw "找不到项目：$project"
}

if (-not (Test-Path $pfx)) {
    throw "找不到签名证书：$pfx"
}

if (-not (Test-Path (Join-Path $PSScriptRoot 'WindowsKits\10\bin\10.0.19041.0\XamlCompiler\Microsoft.Windows.UI.Xaml.Common.targets'))) {
    throw '找不到 Windows 10 SDK 19041 的 XAML 编译器。'
}

if (-not $SkipRestore) {
    & $msbuild $project /t:Restore /p:Configuration=Release /p:Platform=x64 /p:RuntimeIdentifier=win10-x64 /p:UseDotNetNativeToolchain=true /p:ProjectNProfileEnabled=true /nologo /v:minimal
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$common = @(
    $project,
    '/t:Build',
    '/p:Configuration=Release',
    '/p:Platform=x64',
    '/p:RuntimeIdentifier=win10-x64',
    '/p:AppxBundle=Always',
    '/p:AppxBundlePlatforms=x64',
    '/p:GenerateAppxPackageOnBuild=true',
    '/p:AppxPackageSigningEnabled=true',
    "/p:PackageCertificateKeyFile=$pfx",
    '/p:PackageCertificatePassword=ClashUwpUI-Dev',
    '/p:UseDotNetNativeToolchain=true',
    '/p:ProjectNProfileEnabled=true',
    '/p:AppxGeneratePrisForPortableLibrariesEnabled=false',
    '/p:VisualStudioVersion=17.0',
    '/m:4',
    '/nologo',
    '/v:minimal'
)

& $msbuild @common
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$appPackages = Join-Path $root 'src\ClashUwpUI\AppPackages'
$bundle = Get-ChildItem $appPackages -Recurse -Filter '*.appxbundle' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $bundle) {
    throw "构建完成但未找到 .appxbundle：$appPackages"
}

Copy-Item $bundle.FullName (Join-Path $dist $bundle.Name) -Force

# .NET Native 应用依赖 Framework/Runtime 2.2 与 VCLibs 框架包；脚本按 x64 一起安装。
$deps = Get-ChildItem $appPackages -Recurse -Directory -Filter 'Dependencies' | Select-Object -First 1
if ($deps) {
    $distDeps = Join-Path $dist 'Dependencies'
    if (Test-Path $distDeps) { Remove-Item $distDeps -Recurse -Force }
    Copy-Item $deps.FullName $distDeps -Recurse -Force
}

$exe = Get-ChildItem $appPackages -Recurse -Filter 'ClashUwpUI.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($exe) {
    Copy-Item $exe.FullName (Join-Path $dist 'ClashUwpUI.exe') -Force
}

Write-Host "已生成：$bundle"
Write-Host "已复制到：$dist"
