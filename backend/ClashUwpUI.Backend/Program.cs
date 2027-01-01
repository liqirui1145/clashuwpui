using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ClashUwpUI.Backend;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            var host = new BackendHost(args);
            host.RunAsync().GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                var fallback = Path.Combine(Path.GetTempPath(), "ClashUwpUI.Backend.fatal.log");
                File.AppendAllText(fallback, DateTime.Now.ToString("O") + " " + ex + Environment.NewLine);
            }
            catch
            {
            }

            return 1;
        }
    }
}

internal sealed class GroupState
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public string Now { get; set; } = "";
    public bool Selectable { get; set; }
    public List<MemberState> Members { get; set; } = new();
}

internal sealed class MemberState
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public int Latency { get; set; } = -1;
    public bool Alive { get; set; } = true;
}

internal sealed class RuleState
{
    public string Type { get; set; } = "";
    public string Payload { get; set; } = "";
    public string Proxy { get; set; } = "";
}

internal sealed class ConnectionState
{
    public string Name { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Detail { get; set; } = "";
    public string Chain { get; set; } = "";
}

internal sealed class PurityFactor
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Detail { get; set; } = "";
    public string Status { get; set; } = "info";
    public int Delta { get; set; }
}

internal sealed class PuritySnapshot
{
    public string Ip { get; set; } = "";
    public int Score { get; set; }
    public string Grade { get; set; } = "";
    public string Summary { get; set; } = "";
    public string CheckedAt { get; set; } = "";
    public string Location { get; set; } = "";
    public string TypeName { get; set; } = "";
    public string Coverage { get; set; } = "";
    public bool LowConfidence { get; set; }
    public List<PurityFactor> Factors { get; set; } = new();
}

internal sealed class UnlockItemState
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Status { get; set; } = "pending";
    public string Region { get; set; } = "";
    public string Detail { get; set; } = "";
    public string CheckedAt { get; set; } = "";
}

internal sealed class UnlockTestResult
{
    public string Status { get; set; } = "failed";
    public string Region { get; set; } = "";
    public string Detail { get; set; } = "";

    public UnlockTestResult(string status, string region = "", string detail = "")
    {
        Status = status ?? "failed";
        Region = region ?? "";
        Detail = detail ?? "";
    }

    public static UnlockTestResult Yes(string region = "") => new("yes", region);

    public static UnlockTestResult No(string detail = "") => new("no", "", detail);

    public static UnlockTestResult Failed(string detail = "") => new("failed", "", detail);

    public static UnlockTestResult Soon(string detail = "", string region = "") => new("soon", region, detail);

    public static UnlockTestResult Originals() => new("originals");

    public UnlockTestResult WithRegion(string region)
    {
        if (!string.IsNullOrEmpty(region)) Region = region;
        return this;
    }
}

internal sealed class IpApiResult
{
    public bool ok;
    public string country = "";
    public string countryCode = "";
    public string region = "";
    public string city = "";
    public string isp = "";
    public string org = "";
    public string asn = "";
    public string reverse = "";
    public bool mobile;
    public bool proxy;
    public bool hosting;
}

internal sealed class ProxyCheckResult
{
    public bool ok;
    public string type = "";
    public string proxy = "";
    public string vpn = "";
    public int risk = -1;
}

internal sealed class DnsblResult
{
    public int checkedZones;
    public List<string> listed = new();
}

internal sealed class RpkiResult
{
    public bool ok;
    public string prefix = "";
    public string asn = "";
    public string status = "";
}

internal sealed class BackendHost
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly string[] ValidLogLevels = { "debug", "info", "warning", "error", "silent" };
    private static readonly string[] ValidModes = { "rule", "global", "direct" };
    private const string AppVersion = "1.12.5";
    private const int IpRefreshSeconds = 300;
    private const string IpInfoEndpoint = "https://ipwho.is/";
    private const int PurityRefreshSeconds = 300;
    private const string PurityDoHEndpoint = "https://dns.google/resolve";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AutostartValueName = "ClashUwpUI";

    private readonly string _stateDir;
    private readonly string _workDir;
    private readonly string _profilesDir;
    private readonly string _incomingDir;
    private readonly string _statePath;
    private readonly string _settingsPath;
    private readonly string _profilesDocPath;
    private readonly string _sysBackupPath;
    private readonly string _backendLogPath;
    private readonly string _heartbeatPath;
    private readonly string _exeDir;
    private readonly string _mihomoPath;
    private readonly string _geoDir;

    private readonly HttpClient _http;
    private readonly HttpClient _downloadHttp;
    private readonly SystemProxyManager _sysProxy;
    private readonly object _logsLock = new();
    private readonly List<LogLine> _logs = new();
    private readonly object _latencyLock = new();
    private readonly Dictionary<string, int> _latencies = new(StringComparer.Ordinal);

    private Mutex? _mutex;
    private AppSettings _settings = new();
    private ProfilesDocument _profiles = new();
    private Process? _core;
    private bool _stopping;
    private bool _restartRequested = true;
    private DateTime _nextRestartUtc = DateTime.MinValue;
    private DateTime _startedUtc = DateTime.UtcNow;
    private string _status = "starting";
    private string _error = "";
    private string _coreVersion = "";
    private long _revision;
    private bool _watchdogEnabled;
    private bool _suspensionNoticeLogged;
    private bool _runningTun;
    private string _tunPhase = "disabled";
    private string _tunError = "";
    private bool _tunAdapterSeen;
    private DateTime _tunAdapterMissingSinceUtc = DateTime.MinValue;
    private DateTime _lastTunHealthCheckUtc = DateTime.MinValue;
    private DateTime _tunExpectedSinceUtc = DateTime.MinValue;
    private DateTime _tunAdapterPresentSinceUtc = DateTime.MinValue;
    private int _tunAutoRecoverAttempts;
    private TrayIcon? _tray;
    private bool _quitRequested;
    private readonly string _stopFlagPath;
    private DateTime _lastWorkingSetTrimUtc = DateTime.MinValue;
    private bool _exitRequested;
    private readonly bool _isElevated;
    private readonly string _elevateAttemptPath;

    private List<GroupState> _groups = new();
    private string _selectedGroup = "";
    private List<RuleState> _rules = new();
    private int _ruleCount;
    private List<ConnectionState> _connections = new();
    private int _connectionCount;
    private long _uploadTotal;
    private long _downloadTotal;
    private long _uploadSpeed;
    private long _downloadSpeed;
    private long _memoryUsage;
    private DateTime _lastTrafficSampleUtc = DateTime.MinValue;
    private long _lastUploadSample;
    private long _lastDownloadSample;
    private DateTime _lastRulesUtc = DateTime.MinValue;
    private DateTime _lastConnectionsUtc = DateTime.MinValue;

    // 首页信息卡：IP 信息（经 Mihomo 混合端口出站查询）、系统信息与开机自启。
    private readonly object _ipLock = new();
    private bool _ipFetching;
    private DateTime _ipNextFetchUtc = DateTime.MinValue;
    private string _ipState = "idle";
    private string _ipError = "";
    private IpInfoSnapshot _ipInfo = new();
    private bool _autostart;
    private string _osName = "Windows";
    private string _osBuild = "";
    private string _osArch = "x64";

    // 首页“IP 纯净度检测”：多源证据本地评估（评分口径参考 cleanip.io/scoring，非官方分数）。
    private readonly object _purityLock = new();
    private bool _purityChecking;
    private DateTime _purityNextFetchUtc = DateTime.MinValue;
    private string _purityState = "idle";
    private string _purityError = "";
    private PuritySnapshot _purity = new();

    // 解锁测试（流媒体 / AI 服务可用性）：经 mihomo 混合端口出站，结果持久化到 unlock-results.json。
    private readonly object _unlockLock = new();
    private readonly object _unlockSaveLock = new();
    private bool _unlockTesting;
    private string _unlockState = "idle";
    private string _unlockError = "";
    private List<UnlockItemState> _unlockItems = CreateUnlockItems();
    private readonly string _unlockResultsPath;

    // 定时节点巡检：定时测试当前策略组全部节点；当前节点不可用时发系统通知并推荐最低延迟节点。
    private readonly object _nodeCheckLock = new();
    private bool _nodeCheckRunning;
    private DateTime _nodeCheckNextUtc = DateTime.MinValue;
    private DateTime _nodeCheckLastAt = DateTime.MinValue;
    private string _nodeCheckState = "idle";
    private string _nodeCheckMessage = "未启用定时巡检";
    private string _nodeCheckLastAlertKey = "";
    private string _nodeCheckGroup = "";
    private string _nodeCheckCurrentNode = "";
    private int _nodeCheckCurrentDelay = -1;
    private bool _nodeCheckCurrentOk = true;
    private string _nodeCheckBestNode = "";
    private int _nodeCheckBestDelay = -1;
    private readonly object _settingsSaveLock = new();

    public BackendHost(string[] args)
    {
        _stateDir = ParseStateDir(args);
        _workDir = Path.Combine(_stateDir, "mihomo");
        _profilesDir = Path.Combine(_stateDir, "profiles");
        _incomingDir = Path.Combine(_stateDir, "incoming");
        _statePath = Path.Combine(_stateDir, "state.json");
        _settingsPath = Path.Combine(_stateDir, "settings.json");
        _profilesDocPath = Path.Combine(_stateDir, "profiles.json");
        _sysBackupPath = Path.Combine(_stateDir, "sysproxy_backup.json");
        _backendLogPath = Path.Combine(_stateDir, "backend.log");
        _heartbeatPath = Path.Combine(_stateDir, "ui.heartbeat");
        _exeDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        _mihomoPath = Path.Combine(_exeDir, "mihomo.exe");
        _geoDir = Path.Combine(_exeDir, "geodata");
        _unlockResultsPath = Path.Combine(_stateDir, "unlock-results.json");

        Directory.CreateDirectory(_stateDir);
        Directory.CreateDirectory(_workDir);
        Directory.CreateDirectory(_profilesDir);
        Directory.CreateDirectory(_incomingDir);

        _watchdogEnabled = args.Any(a => string.Equals(a, "--watchdog", StringComparison.OrdinalIgnoreCase));
        _isElevated = IsProcessElevated();
        _elevateAttemptPath = Path.Combine(_stateDir, "elevate.attempt");
        _stopFlagPath = Path.Combine(_stateDir, "stop.flag");

        // 控制器与订阅下载都不走系统代理，避免开启系统代理后形成回环。
        _http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        _downloadHttp = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = true })
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
        _downloadHttp.DefaultRequestHeaders.UserAgent.ParseAdd("clash.meta/mihomo ClashUwpUI/1.0");

        _sysProxy = new SystemProxyManager(_sysBackupPath, Log);
        InitializeInfoCard();
        LoadUnlockResults();
        _nodeCheckNextUtc = DateTime.UtcNow.AddSeconds(15);
    }

    private static string ParseStateDir(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--state-dir", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(args[i + 1]))
            {
                return Path.GetFullPath(args[i + 1]);
            }
        }

        // 经 FullTrustProcessLauncher 启动时没有可用的动态参数；从自身安装位置
        // （...\Packages\WindowsApps\<PackageFullName>\Backend\）推导包 FamilyName，
        // 进而找到 %LOCALAPPDATA%\Packages\<FamilyName>\LocalState\Backend。
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        try
        {
            var baseDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var packageDir = baseDir?.Parent;
            if (packageDir != null && packageDir.Name.StartsWith("ClashUwpUI_", StringComparison.OrdinalIgnoreCase))
            {
                var parts = packageDir.Name.Split('_');
                if (parts.Length >= 5)
                {
                    var familyName = parts[0] + "_" + parts[parts.Length - 1];
                    var candidate = Path.Combine(localAppData, "Packages", familyName, "LocalState", "Backend");
                    if (Directory.Exists(Path.GetDirectoryName(candidate)))
                    {
                        return candidate;
                    }
                }
            }
        }
        catch
        {
        }

        // 兜底：在 %LOCALAPPDATA%\Packages 下查找本应用的 LocalState（开发包/重签名场景）。
        try
        {
            var packagesRoot = Path.Combine(localAppData, "Packages");
            var candidates = Directory.GetDirectories(packagesRoot, "ClashUwpUI_*")
                .Select(d => Path.Combine(d, "LocalState", "Backend"))
                .Where(Directory.Exists)
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .ToList();
            if (candidates.Count > 0)
            {
                return candidates[0];
            }
        }
        catch
        {
        }

        return Path.Combine(localAppData, "ClashUwpUI", "Backend");
    }

    public async Task RunAsync()
    {
        _mutex = new Mutex(initiallyOwned: true, @"Local\ClashUwpUIBackend", out bool createdNew);
        if (!createdNew && _isElevated)
        {
            // 管理员实例可能在移交过程中比旧实例晚一点拿到互斥量，短暂重试等待。
            try { _mutex.Dispose(); } catch { }
            for (int i = 0; i < 50 && !createdNew; i++)
            {
                Thread.Sleep(200);
                _mutex = new Mutex(initiallyOwned: true, @"Local\ClashUwpUIBackend", out createdNew);
                if (!createdNew)
                {
                    try { _mutex.Dispose(); } catch { }
                }
            }
        }
        if (!createdNew)
        {
            return;
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) => _sysProxy.RestoreQuietly();

        LoadSettings();
        LoadProfiles();
        try
        {
            if (File.Exists(_stopFlagPath))
            {
                File.Delete(_stopFlagPath);
            }
        }
        catch
        {
        }
        if (string.IsNullOrWhiteSpace(_settings.Secret))
        {
            _settings.Secret = GenerateSecret();
            SaveSettings();
        }

        // TUN 需要管理员权限：非管理员实例在启动内核前把控制权移交给提升后的自身。
        if (_settings.TunEnabled && !_isElevated)
        {
            if (ElevationAttemptedRecently(TimeSpan.FromSeconds(20)))
            {
                Log("info", "管理员实例正在接管，当前非管理员后台宿主退出。");
                ReleaseMutexQuietly();
                return;
            }

            if (TryElevateForTun())
            {
                Log("info", "已请求管理员实例接管 TUN 模式，当前后台宿主退出。");
                ReleaseMutexQuietly();
                return;
            }

            // 提权失败时 TryElevateForTun 已把 TunEnabled 回退为 false，这里继续以标准权限运行。
        }

        Log("info", $"后台宿主已启动（{(_isElevated ? "管理员权限，支持 TUN" : "标准权限，TUN 关闭")}）；Mihomo 路径：{_mihomoPath}");
        if (!File.Exists(_mihomoPath))
        {
            Log("error", "找不到随包内嵌的 mihomo.exe：" + _mihomoPath);
        }

        if (_settings.SystemProxyEnabled)
        {
            try
            {
                _sysProxy.Enable(_settings.MixedPort, _settings.SystemProxyBypass);
            }
            catch (Exception ex)
            {
                Log("error", "恢复系统代理失败：" + ex.Message);
                _settings.SystemProxyEnabled = false;
                SaveSettings();
            }
        }

        StartTray();

        while (true)
        {
            try
            {
                await ProcessCommandsAsync();
                if (_exitRequested)
                {
                    Log("info", "已移交管理员实例，后台宿主退出。");
                    await ShutdownCoreAsync();
                    _tray?.Dispose();
                    _tray = null;
                    return;
                }
                if (_quitRequested)
                {
                    Log("info", "收到托盘退出请求，正在关闭内核、恢复系统代理并退出。");
                    await ShutdownCoreAsync();
                    _status = "stopped";
                    _error = "";
                    WriteState();
                    try
                    {
                        File.WriteAllText(_stopFlagPath, DateTime.UtcNow.ToString("O"));
                    }
                    catch
                    {
                    }

                    _tray?.Dispose();
                    _tray = null;
                    // 托盘“退出”同时结束 UWP 主窗口，避免留下停在“已停止”的界面。
                    CloseUiProcesses();
                    return;
                }
                await TickCoreAsync();
                await RefreshControllerAsync();
                CheckTunAdapterHealth();
                WriteState();
                MaybeStartIpRefresh();
                MaybeStartPurityCheck();
                MaybeStartNodeCheck();

                // 空闲时低位回收工作集：让托盘后台与 mihomo 的常驻内存尽量低。
                if (DateTime.UtcNow - _lastWorkingSetTrimUtc > TimeSpan.FromSeconds(15))
                {
                    _lastWorkingSetTrimUtc = DateTime.UtcNow;
                    NativeMemoryTrim.TrimSelf();
                    if (_core != null && !_core.HasExited)
                    {
                        NativeMemoryTrim.TrimProcess(_core.Id);
                    }
                }
            }
            catch (Exception ex)
            {
                _error = ex.Message;
                Log("error", "后台循环异常：" + ex.Message);
            }

            await Task.Delay(450);
        }
    }

    private async Task ShutdownCoreAsync()
    {
        _stopping = true;
        try
        {
            await GracefulStopTunAsync();
            if (_core != null && !_core.HasExited)
            {
                _core.Kill(entireProcessTree: true);
                _core.WaitForExit(3000);
            }
        }
        catch
        {
        }

        _core = null;
        _runningTun = false;
        if (!_settings.TunEnabled)
        {
            _tunPhase = "disabled";
            _tunError = "";
        }
        if (_isElevated)
        {
            RemoveStaleTunAdapterIfAny();
        }
        _sysProxy.RestoreQuietly();
    }

    private const string TunDeviceName = "ClashUwpUI";

    /// <summary>
    /// TUN 运行期自检（控制面状态机）：
    /// 1) 内核启动后等待 TUN 网卡真正 Up：实测新提权后台的首次 Wintun 创建可能静默失败（mihomo 日志有
    ///    "Tun adapter listening" 但系统里没有 Up 的网卡），重启一次内核即可在约 1 秒内就绪；因此首次尝试
    ///    6 秒内未就绪就立即重启一次。之后每次尝试给 20 秒窗口（大于 sing-tun 自身约 15 秒的残留重试周期，
    ///    避免在创建/重试过程中杀掉内核反而留下幽灵设备）；
    /// 2) 网卡成功出现后若丢失超过 6 秒则重启内核恢复；
    /// 3) 每次启用最多自动恢复 3 次，超过后进入 error 并给出明确原因；关闭 TUN 会重置计数。
    /// 同时把阶段与错误写入状态快照，供界面/诊断使用。
    /// </summary>
    private void CheckTunAdapterHealth()
    {
        if (!_settings.TunEnabled)
        {
            _tunAutoRecoverAttempts = 0;
        }

        if (!_runningTun || _stopping || _core == null || _core.HasExited || _status != "running" || !_settings.TunEnabled)
        {
            _tunAdapterSeen = false;
            _tunAdapterPresentSinceUtc = DateTime.MinValue;
            _tunAdapterMissingSinceUtc = DateTime.MinValue;
            if (!_settings.TunEnabled)
            {
                _tunPhase = "disabled";
                _tunError = "";
            }
            else if (!_isElevated)
            {
                _tunPhase = "elevating";
            }
            return;
        }

        var now = DateTime.UtcNow;
        if (now - _lastTunHealthCheckUtc < TimeSpan.FromSeconds(2))
        {
            return;
        }
        _lastTunHealthCheckUtc = now;

        bool present;
        try
        {
            present = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Any(n => n.Name != null
                    && n.Name.StartsWith(TunDeviceName, StringComparison.OrdinalIgnoreCase)
                    && n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up);
        }
        catch
        {
            return;
        }

        if (present)
        {
            if (!_tunAdapterSeen)
            {
                _tunAdapterSeen = true;
                _tunAdapterPresentSinceUtc = now;
                _tunAdapterMissingSinceUtc = DateTime.MinValue;
                _tunPhase = "active";
                _tunError = "";
                var waited = Math.Max(0, (now - _tunExpectedSinceUtc).TotalSeconds);
                Log("info", $"TUN 网卡 {TunDeviceName} 已就绪（Up），启动耗时 {waited:0.0} 秒。");
            }
            else if (now - _tunAdapterPresentSinceUtc > TimeSpan.FromSeconds(60))
            {
                _tunAutoRecoverAttempts = 0;
                _tunAdapterPresentSinceUtc = now;
            }
            _tunAdapterMissingSinceUtc = DateTime.MinValue;
            return;
        }

        string reason;
        if (_tunAdapterSeen)
        {
            if (_tunAdapterMissingSinceUtc == DateTime.MinValue)
            {
                _tunAdapterMissingSinceUtc = now;
                _tunPhase = "recovering";
                _tunError = $"TUN 网卡 {TunDeviceName} 丢失";
                Log("warning", $"TUN 网卡 {TunDeviceName} 已消失（内核仍在运行），观察中…");
                return;
            }
            if (now - _tunAdapterMissingSinceUtc <= TimeSpan.FromSeconds(6))
            {
                return;
            }
            reason = $"TUN 网卡 {TunDeviceName} 丢失（内核仍在运行）";
        }
        else
        {
            var waitSeconds = _tunAutoRecoverAttempts == 0 ? 6 : 20;
            if (now - _tunExpectedSinceUtc <= TimeSpan.FromSeconds(waitSeconds))
            {
                if (_tunPhase == "starting")
                {
                    _tunPhase = "waiting";
                }
                return;
            }
            reason = $"TUN 网卡 {TunDeviceName} 在 {waitSeconds} 秒内未就绪";
        }

        if (_tunAutoRecoverAttempts >= 3)
        {
            if (_tunPhase != "error")
            {
                _tunPhase = "error";
                _tunError = reason + "，已自动恢复 3 次仍未成功";
                Log("error", $"TUN 启动失败：{_tunError}。");
            }
            return;
        }

        _tunAutoRecoverAttempts++;
        _tunAdapterSeen = false;
        _tunAdapterPresentSinceUtc = DateTime.MinValue;
        _tunAdapterMissingSinceUtc = DateTime.MinValue;
        _tunPhase = "recovering";
        _tunError = reason;
        Log("warning", $"检测到{reason}，正在清理残留设备并重启内核（自动恢复第 {_tunAutoRecoverAttempts}/3 次）。");
        RequestRestart("TUN 网卡异常自动恢复。");
    }

    /// <summary>在杀掉 mihomo 前先让它优雅关闭 TUN，确保 Wintun 适配器被正常移除，避免残留导致下次创建失败。</summary>
    private async Task GracefulStopTunAsync()
    {
        if (!_runningTun || _core == null || _core.HasExited)
        {
            return;
        }

        try
        {
            bool ok = await SendControllerAsync(HttpMethod.Patch, "/configs", "{\"tun\":{\"enable\":false}}", TimeSpan.FromMilliseconds(1800));
            Log(ok ? "info" : "warning", ok ? "已请求 Mihomo 优雅关闭 TUN 适配器。" : "请求关闭 TUN 适配器未成功，继续停止内核。");
        }
        catch
        {
        }

        // 等 sing-tun 完成适配器移除与路由回收后再返回；避免在设备仍存在时强杀内核留下幽灵设备。
        await Task.Delay(300);
        for (var i = 0; i < 12; i++)
        {
            bool stillThere;
            try
            {
                stillThere = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    .Any(n => n.Name != null && n.Name.StartsWith(TunDeviceName, StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                stillThere = false;
            }
            if (!stillThere)
            {
                break;
            }
            await Task.Delay(200);
        }
        _runningTun = false;
        if (!_settings.TunEnabled)
        {
            _tunPhase = "disabled";
            _tunError = "";
        }
    }

    /// <summary>
    /// 清理残留/幽灵（CM_PROB_PHANTOM）的 ClashUwpUI Wintun 设备。
    /// 实测：强制结束带 TUN 的 mihomo 后，PnP 设备会残留为 CM_PROB_PHANTOM（NetAdapter 已消失），
    /// Remove-PnpDevice 删不掉它，必须按 PnP instanceId 调用 pnputil /remove-device；否则下一次
    /// mihomo 创建 TUN 会先失败并等约 15 秒才自动重试成功（旧版 9 秒看门狗会在重试前杀掉内核，
    /// 于是永远失败并继续制造幽灵设备）。
    /// Wintun 设备的 FriendlyName 固定是 "Meta Tunnel"，不能按 FriendlyName 匹配；这里通过
    /// 网络连接注册表 Connection\Name（= ClashUwpUI）识别属于本应用的设备（幽灵设备同样保留该键）。
    /// </summary>
    private void RemoveStaleTunAdapterIfAny()
    {
        if (!_isElevated)
        {
            return;
        }

        try
        {
            var scriptPath = Path.Combine(_stateDir, "tun-cleanup.ps1");
            var script = string.Join("\n", new[]
            {
                "$ErrorActionPreference = 'SilentlyContinue'",
                "$key = 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Network\\{4D36E972-E325-11CE-BFC1-08002BE10318}'",
                "$devs = @(Get-PnpDevice -Class Net | Where-Object { $_.InstanceId -like 'SWD\\WINTUN\\*' })",
                "$ours = @()",
                "foreach ($d in $devs) {",
                "    $g = $d.InstanceId.Substring($d.InstanceId.LastIndexOf('{'))",
                "    $n = (Get-ItemProperty (Join-Path $key ($g + '\\Connection')) -Name Name).Name",
                "    if ($n -like '" + TunDeviceName + "*') { $ours += $d; Write-Output ('found|' + $d.InstanceId + '|' + $d.Status + '|' + $d.Problem + '|' + $n) }",
                "}",
                "if ($ours.Count -eq 0) { Write-Output 'none'; exit 0 }",
                "foreach ($d in $ours) {",
                "    & pnputil.exe /remove-device $d.InstanceId *> $null",
                "    Write-Output ('removed|' + $d.InstanceId + '|' + $LASTEXITCODE)",
                "}",
                "$left = @()",
                "for ($i = 0; $i -lt 20; $i++) {",
                "    Start-Sleep -Milliseconds 300",
                "    $left = @(Get-PnpDevice -Class Net | Where-Object { $_.InstanceId -like 'SWD\\WINTUN\\*' } | Where-Object {",
                "        $g = $_.InstanceId.Substring($_.InstanceId.LastIndexOf('{'))",
                "        $n = (Get-ItemProperty (Join-Path $key ($g + '\\Connection')) -Name Name).Name",
                "        $n -like '" + TunDeviceName + "*'",
                "    })",
                "    if ($left.Count -eq 0) { break }",
                "}",
                "Write-Output ('remaining|' + $left.Count)"
            });
            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var p = Process.Start(psi);
            if (p == null)
            {
                return;
            }
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(25000))
            {
                try { p.Kill(); } catch { }
                Log("warning", "清理残留 Wintun 设备超时。");
                return;
            }

            int found = 0, removed = 0, remaining = 0;
            foreach (var raw in stdout.Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith("found|", StringComparison.Ordinal))
                {
                    found++;
                    Log("warning", "检测到残留 Wintun 设备：" + line.Substring(6));
                }
                else if (line.StartsWith("removed|", StringComparison.Ordinal))
                {
                    removed++;
                    var parts = line.Split('|');
                    Log("info", $"已清理残留 Wintun 设备：{parts[1]}（pnputil 退出码 {(parts.Length > 2 ? parts[2] : "?")}）。");
                }
                else if (line.StartsWith("remaining|", StringComparison.Ordinal))
                {
                    int.TryParse(line.Substring(10), out remaining);
                }
            }

            if (found > 0)
            {
                if (remaining > 0)
                {
                    Log("warning", $"仍有 {remaining} 个残留 Wintun 设备未能清理（已清理 {removed} 个）。");
                }
                else
                {
                    Log("info", $"残留 Wintun 设备已全部清理（{removed} 个）。");
                }
            }
            else if (stdout.Trim().Length == 0 && stderr.Trim().Length > 0)
            {
                var err = stderr.Trim();
                Log("warning", "清理残留 Wintun 设备脚本无输出：" + err.Substring(0, Math.Min(200, err.Length)));
            }
        }
        catch (Exception ex)
        {
            Log("warning", "清理残留 Wintun 设备失败：" + ex.Message);
        }
    }

    private void ReleaseMutexQuietly()
    {
        try { _mutex?.ReleaseMutex(); } catch { }
        try { _mutex?.Dispose(); } catch { }
        _mutex = null;
    }

    /// <summary>退出时结束 UWP 主窗口/主程序进程（ClashUwpUI.exe），不触及后端自身。</summary>
    private void CloseUiProcesses()
    {
        Process[] procs;
        try
        {
            procs = Process.GetProcessesByName("ClashUwpUI");
        }
        catch
        {
            return;
        }
        if (procs.Length == 0)
        {
            return;
        }

        foreach (var p in procs)
        {
            try
            {
                if (!p.HasExited)
                {
                    p.CloseMainWindow();
                }
            }
            catch
            {
            }
        }

        // 给 UWP 窗口一次优雅关闭的机会；超时后直接结束主程序进程。
        var deadline = DateTime.UtcNow.AddMilliseconds(1500);
        while (DateTime.UtcNow < deadline)
        {
            bool anyAlive = false;
            foreach (var p in procs)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        anyAlive = true;
                        break;
                    }
                }
                catch
                {
                }
            }
            if (!anyAlive)
            {
                break;
            }
            Thread.Sleep(150);
        }

        foreach (var p in procs)
        {
            try
            {
                if (!p.HasExited)
                {
                    p.Kill();
                }
            }
            catch
            {
            }
        }
        foreach (var p in procs)
        {
            try { p.Dispose(); } catch { }
        }
        Log("info", "已关闭 UWP 主窗口/主程序进程。");
    }

    private void StartTray()
    {
        try
        {
            string family = GetPackageFamilyName();
            string exe = Environment.ProcessPath ?? "";
            _tray = new TrayIcon(_stateDir, family, exe, (level, message) => Log(level, message));
            _tray.Start();
            if (_tray.IsActive)
            {
                Log("info", "系统托盘图标已就绪；关闭主窗口后后台将在托盘继续运行。");
            }
            else
            {
                Log("warning", "系统托盘图标不可用（Shell_NotifyIcon 失败）；后台仍会继续运行，但只能通过任务管理器结束。");
            }
        }
        catch (Exception ex)
        {
            _tray = null;
            Log("warning", "创建系统托盘图标失败：" + ex.Message);
        }
    }

    /// <summary>从状态目录 ...\Packages\&lt;FamilyName&gt;\LocalState\Backend 推导包 FamilyName，用于托盘“打开主界面”。</summary>
    private string GetPackageFamilyName()
    {
        try
        {
            DirectoryInfo? localState = new DirectoryInfo(_stateDir).Parent;
            string? family = localState?.Parent?.Name;
            if (!string.IsNullOrEmpty(family) && family.StartsWith("ClashUwpUI_", StringComparison.OrdinalIgnoreCase))
            {
                return family;
            }
        }
        catch
        {
        }

        return "";
    }

    private static bool IsProcessElevated()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsUiProcessAlive()
    {
        try
        {
            var processes = Process.GetProcessesByName("ClashUwpUI");
            bool alive = processes.Length > 0;
            foreach (var p in processes)
            {
                p.Dispose();
            }
            return alive;
        }
        catch
        {
            return false;
        }
    }

    private bool ElevationAttemptedRecently(TimeSpan window)
    {
        try
        {
            return File.Exists(_elevateAttemptPath) &&
                   (DateTime.UtcNow - File.GetLastWriteTimeUtc(_elevateAttemptPath)) < window;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 以管理员权限重新启动自身（UAC 由系统处理）。成功返回 true，调用方随后应退出当前实例。
    /// </summary>
    private bool TryElevateForTun()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
            {
                exe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            }
            if (string.IsNullOrWhiteSpace(exe))
            {
                throw new InvalidOperationException("无法确定后台宿主可执行文件路径。");
            }

            File.WriteAllText(_elevateAttemptPath, DateTime.UtcNow.ToString("O"));
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"--state-dir \"{_stateDir}\" --watchdog --elevated",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(psi);
            Log("info", "正在请求管理员权限并移交后台宿主以启用 TUN…");
            return true;
        }
        catch (Exception ex)
        {
            Log("error", "启用 TUN 需要管理员权限，提权失败（或用户取消了 UAC）：" + ex.Message);
            _settings.TunEnabled = false;
            SaveSettings();
            return false;
        }
    }

    // ---------------------------------------------------------------------
    // 配置与配置档案
    // ---------------------------------------------------------------------

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                _settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath), JsonOptions) ?? new AppSettings();
            }
        }
        catch (Exception ex)
        {
            Log("error", "读取设置失败，使用默认值：" + ex.Message);
            _settings = new AppSettings();
        }

        NormalizeSettings();
    }

    private void NormalizeSettings()
    {
        if (_settings.MixedPort < 1024 || _settings.MixedPort > 65535) _settings.MixedPort = 17890;
        if (_settings.ControllerPort < 1024 || _settings.ControllerPort > 65535) _settings.ControllerPort = 19090;
        _settings.LogLevel = ValidLogLevels.Contains(_settings.LogLevel) ? _settings.LogLevel : "info";
        _settings.Mode = NormalizeMode(_settings.Mode);
        if (string.IsNullOrWhiteSpace(_settings.TestUrl) || !Uri.TryCreate(_settings.TestUrl, UriKind.Absolute, out _))
            _settings.TestUrl = "http://www.gstatic.com/generate_204";
        _settings.NodeCheckUrl = (_settings.NodeCheckUrl ?? "").Trim();
        if (_settings.NodeCheckIntervalMinutes < 1 || _settings.NodeCheckIntervalMinutes > 1440)
            _settings.NodeCheckIntervalMinutes = 10;
        if (_settings.NodeCheckSnoozeMinutes < 1 || _settings.NodeCheckSnoozeMinutes > 1440)
            _settings.NodeCheckSnoozeMinutes = 30;
        if (_settings.NodeCheckUrl.Length == 0 ||
            !Uri.TryCreate(_settings.NodeCheckUrl, UriKind.Absolute, out var nodeCheckUri) ||
            (nodeCheckUri.Scheme != Uri.UriSchemeHttp && nodeCheckUri.Scheme != Uri.UriSchemeHttps))
            _settings.NodeCheckUrl = "http://www.gstatic.com/generate_204";
        if (string.IsNullOrWhiteSpace(_settings.SystemProxyBypass))
            _settings.SystemProxyBypass = "<local>;localhost;127.*;10.*;172.16.*;192.168.*";
        _settings.SelectedGroup ??= "";
        if (_settings.TunStack != "gvisor" && _settings.TunStack != "system" && _settings.TunStack != "mixed")
            _settings.TunStack = "gvisor";
    }

    private void SaveSettings()
    {
        try
        {
            lock (_settingsSaveLock)
            {
                AtomicWrite(_settingsPath, JsonSerializer.Serialize(_settings, JsonOptions));
            }
        }
        catch (Exception ex)
        {
            Log("error", "保存设置失败：" + ex.Message);
        }
    }

    private void LoadProfiles()
    {
        try
        {
            if (File.Exists(_profilesDocPath))
            {
                _profiles = JsonSerializer.Deserialize<ProfilesDocument>(File.ReadAllText(_profilesDocPath), JsonOptions)
                    ?? new ProfilesDocument();
            }
        }
        catch (Exception ex)
        {
            Log("error", "读取配置档案索引失败：" + ex.Message);
            _profiles = new ProfilesDocument();
        }

        _profiles.Items ??= new List<ProfileInfo>();
        _profiles.Items.RemoveAll(p => string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.File));
        if (!_profiles.Items.Any(p => p.Id == _profiles.ActiveId))
        {
            _profiles.ActiveId = "";
        }
    }

    private void SaveProfiles()
    {
        try
        {
            AtomicWrite(_profilesDocPath, JsonSerializer.Serialize(_profiles, JsonOptions));
        }
        catch (Exception ex)
        {
            Log("error", "保存配置档案索引失败：" + ex.Message);
        }
    }

    private ProfileInfo? ActiveProfile =>
        _profiles.Items.FirstOrDefault(p => string.Equals(p.Id, _profiles.ActiveId, StringComparison.Ordinal));

    private string? ReadActiveProfileYaml()
    {
        var active = ActiveProfile;
        if (active == null)
        {
            return null;
        }

        var path = Path.Combine(_profilesDir, Path.GetFileName(active.File));
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private async Task<string> DownloadProfileAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("订阅链接必须是 http 或 https 绝对地址。");
        }

        try
        {
            return await DownloadOnceAsync(_downloadHttp, uri);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Log("warning", "直连下载订阅失败，1 秒后重试：" + ex.Message);
            await Task.Delay(1000);
            try
            {
                return await DownloadOnceAsync(_downloadHttp, uri);
            }
            catch (Exception ex2) when (ex2 is HttpRequestException or TaskCanceledException)
            {
                // 本机已配置代理（例如 Clash Verge）且订阅站点直连不稳定时，回退使用系统代理。
                Log("warning", "直连重试仍失败，尝试通过系统代理下载：" + ex2.Message);
                using var proxied = new HttpClient(new HttpClientHandler { UseProxy = true, AllowAutoRedirect = true })
                {
                    Timeout = TimeSpan.FromSeconds(30)
                };
                proxied.DefaultRequestHeaders.UserAgent.ParseAdd("clash.meta/mihomo ClashUwpUI/1.0");
                return await DownloadOnceAsync(proxied, uri);
            }
        }
    }

    private static async Task<string> DownloadOnceAsync(HttpClient client, Uri uri)
    {
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"订阅服务器返回 HTTP {(int)response.StatusCode}。");
        }

        if (response.Content.Headers.ContentLength is > 12 * 1024 * 1024)
        {
            throw new InvalidOperationException("订阅内容超过 12 MB 限制。");
        }

        var bytes = await response.Content.ReadAsByteArrayAsync();
        if (bytes.Length > 12 * 1024 * 1024)
        {
            throw new InvalidOperationException("订阅内容超过 12 MB 限制。");
        }

        return Encoding.UTF8.GetString(bytes);
    }

    private void EnsurePortsAvailable()
    {
        if (!IsPortFree(_settings.MixedPort))
        {
            int newPort = PickFreePort();
            Log("warning", $"混合端口 {_settings.MixedPort} 已被占用，改用 {newPort}。");
            _settings.MixedPort = newPort;
            SaveSettings();
        }

        if (!IsPortFree(_settings.ControllerPort))
        {
            int newPort = PickFreePort();
            Log("warning", $"控制器端口 {_settings.ControllerPort} 已被占用，改用 {newPort}。");
            _settings.ControllerPort = newPort;
            SaveSettings();
        }
    }

    private static bool IsPortFree(int port)
    {
        TcpListener? listener = null;
        try
        {
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            try { listener?.Stop(); } catch { }
        }
    }

    private static int PickFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    // ---------------------------------------------------------------------
    // Mihomo 进程管理
    // ---------------------------------------------------------------------

    private async Task TickCoreAsync()
    {
        bool needsRestart = _restartRequested || _core == null || _core.HasExited;
        if (!needsRestart)
        {
            return;
        }

        if (DateTime.UtcNow < _nextRestartUtc)
        {
            return;
        }

        if (_core != null)
        {
            if (!_core.HasExited)
            {
                Log("info", "正在停止 Mihomo 内核以应用新配置…");
            }
            else if (!_stopping && _error.Length == 0)
            {
                Log("warning", $"Mihomo 内核进程已退出（退出码 {_core.ExitCode}），准备重启。");
            }

            _stopping = true;
            try
            {
                await GracefulStopTunAsync();
                if (!_core.HasExited)
                {
                    _core.Kill(entireProcessTree: true);
                    _core.WaitForExit(3000);
                }
            }
            catch
            {
            }

            _core = null;
        }

        _restartRequested = false;
        _stopping = false;
        EnsurePortsAvailable();
        bool ok = await StartCoreAsync();
        if (!ok)
        {
            _nextRestartUtc = DateTime.UtcNow.AddSeconds(5);
            _status = "error";
        }
    }

    private async Task<bool> StartCoreAsync()
    {
        _status = "starting";
        _error = "";
        _coreVersion = "";
        lock (_latencyLock)
        {
            _latencies.Clear();
        }
        _uploadSpeed = 0;
        _downloadSpeed = 0;
        _memoryUsage = 0;
        _lastTrafficSampleUtc = DateTime.MinValue;
        _lastRulesUtc = DateTime.MinValue;
        _lastConnectionsUtc = DateTime.MinValue;
        _tunAdapterSeen = false;
        _tunAdapterMissingSinceUtc = DateTime.MinValue;
        _tunAdapterPresentSinceUtc = DateTime.MinValue;
        _tunExpectedSinceUtc = DateTime.UtcNow;
        _tunPhase = _settings.TunEnabled ? "starting" : "disabled";
        _tunError = "";

        if (!File.Exists(_mihomoPath))
        {
            _error = "找不到 mihomo.exe：" + _mihomoPath;
            Log("error", _error);
            return false;
        }

        try
        {
            var profileYaml = ReadActiveProfileYaml();
            var configYaml = MihomoConfigBuilder.BuildConfig(_settings, profileYaml);
            Directory.CreateDirectory(_workDir);
            AtomicWrite(Path.Combine(_workDir, "config.yaml"), configYaml);
            CopyGeoData();

            if (_isElevated)
            {
                // 不论 TUN 当前是否开启都清一次：开启时避免残留导致创建失败，关闭时把上次残留/幽灵设备清掉。
                RemoveStaleTunAdapterIfAny();
            }
            // 等待窗口从真正启动内核时开始计算（清理残留设备可能耗时数秒）。
            _tunExpectedSinceUtc = DateTime.UtcNow;

            var psi = new ProcessStartInfo
            {
                FileName = _mihomoPath,
                Arguments = $"-d \"{_workDir}\" -f \"{Path.Combine(_workDir, "config.yaml")}\"",
                WorkingDirectory = _workDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    HandleCoreOutput(e.Data, isError: false);
                }
            };
            proc.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    HandleCoreOutput(e.Data, isError: true);
                }
            };

            if (!proc.Start())
            {
                _error = "无法启动 mihomo.exe。";
                Log("error", _error);
                return false;
            }

            _core = proc;
            _startedUtc = DateTime.UtcNow;
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            // 等待外部控制器就绪。
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline)
            {
                if (proc.HasExited)
                {
                    _error = $"Mihomo 启动后立即退出（退出码 {proc.ExitCode}）。请查看日志中的配置错误。";
                    Log("error", _error);
                    _core = null;
                    return false;
                }

                try
                {
                    using var version = await GetControllerJsonAsync("/version", TimeSpan.FromMilliseconds(900));
                    _coreVersion = version.RootElement.TryGetProperty("version", out var v) ? "Mihomo " + v.GetString() : "Mihomo";
                    break;
                }
                catch
                {
                    await Task.Delay(220);
                }
            }

            if (string.IsNullOrEmpty(_coreVersion))
            {
                _error = "Mihomo 外部控制器在 8 秒内没有就绪。";
                Log("error", _error);
                try { proc.Kill(entireProcessTree: true); } catch { }
                _core = null;
                return false;
            }

            _status = "running";
            _error = "";
            _runningTun = _settings.TunEnabled;
            if (_runningTun)
            {
                _tunPhase = "starting";
                _tunError = "";
            }
            else
            {
                _tunPhase = _settings.TunEnabled ? "elevating" : "disabled";
                _tunError = "";
            }
            Log("info", $"Mihomo 内核已启动：{_coreVersion}（PID {proc.Id}，混合端口 {_settings.MixedPort}，控制器 127.0.0.1:{_settings.ControllerPort}）");

            if (!await PatchModeAsync(_settings.Mode))
            {
                Log("warning", "内核已启动，但恢复已保存的代理模式失败。");
            }

            if (_settings.SystemProxyEnabled)
            {
                try
                {
                    // 如果端口因冲突发生变化，同步刷新系统代理地址。
                    _sysProxy.Enable(_settings.MixedPort, _settings.SystemProxyBypass);
                }
                catch (Exception ex)
                {
                    Log("error", "刷新系统代理地址失败：" + ex.Message);
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _status = "error";
            Log("error", "启动 Mihomo 失败：" + ex.Message);
            return false;
        }
    }

    private void CopyGeoData()
    {
        if (!Directory.Exists(_geoDir))
        {
            return;
        }

        foreach (var source in Directory.EnumerateFiles(_geoDir))
        {
            var dest = Path.Combine(_workDir, Path.GetFileName(source));
            if (!File.Exists(dest))
            {
                try { File.Copy(source, dest); } catch { }
            }
        }
    }

    private void HandleCoreOutput(string line, bool isError)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("payload", out var payload))
            {
                var level = root.TryGetProperty("level", out var lv) ? lv.GetString() ?? "info" : "info";
                Log(level, payload.GetString() ?? "");
                return;
            }
        }
        catch
        {
        }

        Log(isError ? "error" : "info", line);
    }

    // ---------------------------------------------------------------------
    // 外部控制器 REST API
    // ---------------------------------------------------------------------

    private string ControllerUrl(string path) => $"http://127.0.0.1:{_settings.ControllerPort}{path}";

    private HttpRequestMessage ControllerRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, ControllerUrl(path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.Secret);
        return request;
    }

    private async Task<JsonDocument> GetControllerJsonAsync(string path, TimeSpan? timeout = null)
    {
        using var request = ControllerRequest(HttpMethod.Get, path);
        using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(3));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(cts.Token);
        return JsonDocument.Parse(bytes);
    }

    private async Task<bool> SendControllerAsync(HttpMethod method, string path, string? jsonBody = null, TimeSpan? timeout = null)
    {
        using var request = ControllerRequest(method, path);
        if (jsonBody != null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }

        using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(4));
        using var response = await _http.SendAsync(request, cts.Token);
        return response.IsSuccessStatusCode;
    }

    private async Task<bool> PatchModeAsync(string mode)
    {
        try
        {
            var body = JsonSerializer.Serialize(new { mode });
            return await SendControllerAsync(HttpMethod.Patch, "/configs", body);
        }
        catch
        {
            return false;
        }
    }

    private async Task RefreshControllerAsync()
    {
        if (_core == null || _core.HasExited || _status != "running")
        {
            return;
        }

        try
        {
            using (var proxies = await GetControllerJsonAsync("/proxies"))
            {
                BuildGroups(proxies.RootElement);
            }

            try
            {
                using (var configs = await GetControllerJsonAsync("/configs"))
                {
                    if (configs.RootElement.TryGetProperty("mode", out var modeEl) && modeEl.ValueKind == JsonValueKind.String)
                    {
                        var newMode = NormalizeMode(modeEl.GetString());
                        if (!string.Equals(newMode, _settings.Mode, StringComparison.OrdinalIgnoreCase))
                        {
                            _settings.Mode = newMode;
                            SaveSettings();
                        }
                    }
                }
            }
            catch
            {
            }

            if (DateTime.UtcNow - _lastRulesUtc > TimeSpan.FromSeconds(4))
            {
                _lastRulesUtc = DateTime.UtcNow;
                try
                {
                    using var rules = await GetControllerJsonAsync("/rules");
                    BuildRules(rules.RootElement);
                }
                catch
                {
                }
            }

            if (DateTime.UtcNow - _lastConnectionsUtc > TimeSpan.FromMilliseconds(900))
            {
                _lastConnectionsUtc = DateTime.UtcNow;
                try
                {
                    using var connections = await GetControllerJsonAsync("/connections");
                    BuildConnections(connections.RootElement);
                }
                catch
                {
                }
            }

            _error = "";
        }
        catch (Exception ex)
        {
            _status = "error";
            _error = "控制器通信失败：" + ex.Message;
        }
    }

    private void BuildGroups(JsonElement payload)
    {
        // Mihomo 1.19.36 起 /proxies 返回 {"proxies": {...}}；旧版本直接返回代理映射。两者都兼容。
        var root = payload;
        if (payload.ValueKind == JsonValueKind.Object &&
            payload.TryGetProperty("proxies", out var wrapped) &&
            wrapped.ValueKind == JsonValueKind.Object)
        {
            root = wrapped;
        }

        var groups = new List<GroupState>();
        GroupState? global = null;

        foreach (var property in root.EnumerateObject())
        {
            var value = property.Value;
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("all", out var all) || all.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var group = new GroupState
            {
                Name = property.Name,
                Type = GetString(value, "type", "Group"),
                Now = GetString(value, "now", ""),
                Selectable = string.Equals(GetString(value, "type", "Group"), "Selector", StringComparison.OrdinalIgnoreCase)
            };

            foreach (var memberEl in all.EnumerateArray())
            {
                var memberName = memberEl.GetString() ?? "";
                if (memberName.Length == 0)
                {
                    continue;
                }

                var member = new MemberState { Name = memberName, Type = "Proxy", Alive = true };
                if (root.TryGetProperty(memberName, out var info) && info.ValueKind == JsonValueKind.Object)
                {
                    member.Type = GetString(info, "type", "Proxy");
                    if (info.TryGetProperty("alive", out var aliveEl) && (aliveEl.ValueKind == JsonValueKind.True || aliveEl.ValueKind == JsonValueKind.False))
                    {
                        member.Alive = aliveEl.GetBoolean();
                    }

                    member.Latency = GetLatency(info);
                }

                lock (_latencyLock)
                {
                    if (_latencies.TryGetValue(memberName, out var measured))
                    {
                        member.Latency = measured;
                    }
                }

                group.Members.Add(member);
            }

            if (string.Equals(group.Name, "GLOBAL", StringComparison.OrdinalIgnoreCase))
            {
                global = group;
            }
            else
            {
                groups.Add(group);
            }
        }

        if (global != null)
        {
            groups.Add(global);
        }

        _groups = groups;

        var chosen = _settings.SelectedGroup;
        if (!_groups.Any(g => g.Name == chosen))
        {
            if (string.Equals(_settings.Mode, "global", StringComparison.OrdinalIgnoreCase) &&
                _groups.Any(g => g.Name == "GLOBAL"))
            {
                chosen = "GLOBAL";
            }
            else
            {
                chosen = _groups.FirstOrDefault(g => !string.Equals(g.Name, "GLOBAL", StringComparison.OrdinalIgnoreCase))?.Name
                    ?? _groups.FirstOrDefault()?.Name
                    ?? "";
            }

            if (_settings.SelectedGroup != chosen)
            {
                // 订阅缺少策略组时（只有 GLOBAL）会把显示组临时落到 GLOBAL；
                // 规则/直连模式下不要把这个自动回落写回设置，否则切回带策略组的
                // 订阅后会一直停在 GLOBAL（首页显示“当前节点 DIRECT”）。
                var autoGlobalFallback =
                    string.Equals(chosen, "GLOBAL", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(_settings.Mode, "global", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(_settings.SelectedGroup, "GLOBAL", StringComparison.OrdinalIgnoreCase);
                if (!autoGlobalFallback)
                {
                    _settings.SelectedGroup = chosen;
                    SaveSettings();
                }
            }
        }

        _selectedGroup = chosen;
    }

    private static int GetLatency(JsonElement proxy)
    {
        if (proxy.TryGetProperty("history", out var history) && history.ValueKind == JsonValueKind.Array)
        {
            JsonElement last = default;
            bool any = false;
            foreach (var h in history.EnumerateArray())
            {
                last = h;
                any = true;
            }

            if (any && last.ValueKind == JsonValueKind.Object && last.TryGetProperty("delay", out var delay) && delay.TryGetInt32(out var d))
            {
                return d;
            }
        }

        return -1;
    }

    private void BuildRules(JsonElement root)
    {
        if (!root.TryGetProperty("rules", out var rules) || rules.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var list = new List<RuleState>();
        int total = 0;
        foreach (var item in rules.EnumerateArray())
        {
            total++;
            if (list.Count >= 500)
            {
                continue;
            }

            var type = GetString(item, "type", "");
            var payload = GetString(item, "payload", "");
            var proxy = GetString(item, "proxy", "");
            list.Add(new RuleState { Type = type, Payload = payload, Proxy = proxy });
        }

        _rules = list;
        _ruleCount = total;
    }

    private void BuildConnections(JsonElement root)
    {
        _uploadTotal = root.TryGetProperty("uploadTotal", out var up) && up.TryGetInt64(out var u) ? u : 0;
        _downloadTotal = root.TryGetProperty("downloadTotal", out var down) && down.TryGetInt64(out var d) ? d : 0;
        _memoryUsage = root.TryGetProperty("memory", out var mem) && mem.TryGetInt64(out var m) ? m : 0;

        // 由 /connections 的累计字节数差分出实时速率（约每 0.9 秒采样一次）。
        var sampleNow = DateTime.UtcNow;
        if (_lastTrafficSampleUtc == DateTime.MinValue)
        {
            _lastTrafficSampleUtc = sampleNow;
            _lastUploadSample = _uploadTotal;
            _lastDownloadSample = _downloadTotal;
        }
        else
        {
            double elapsed = (sampleNow - _lastTrafficSampleUtc).TotalSeconds;
            if (elapsed >= 0.25)
            {
                long deltaUp = _uploadTotal >= _lastUploadSample ? _uploadTotal - _lastUploadSample : 0;
                long deltaDown = _downloadTotal >= _lastDownloadSample ? _downloadTotal - _lastDownloadSample : 0;
                _uploadSpeed = (long)(deltaUp / elapsed);
                _downloadSpeed = (long)(deltaDown / elapsed);
                _lastUploadSample = _uploadTotal;
                _lastDownloadSample = _downloadTotal;
                _lastTrafficSampleUtc = sampleNow;
            }
        }

        if (!root.TryGetProperty("connections", out var conns) || conns.ValueKind != JsonValueKind.Array)
        {
            _connections = new List<ConnectionState>();
            _connectionCount = 0;
            return;
        }

        var list = new List<ConnectionState>();
        int total = 0;
        foreach (var c in conns.EnumerateArray())
        {
            total++;
            if (list.Count >= 150)
            {
                continue;
            }

            var metadata = c.TryGetProperty("metadata", out var md) && md.ValueKind == JsonValueKind.Object ? md : default;
            var host = metadata.ValueKind == JsonValueKind.Object ? GetString(metadata, "host", "") : "";
            if (string.IsNullOrEmpty(host) && metadata.ValueKind == JsonValueKind.Object)
            {
                var ip = GetString(metadata, "destinationIP", "");
                var port = GetString(metadata, "destinationPort", "");
                host = ip.Length > 0 ? ip + (port.Length > 0 ? ":" + port : "") : "";
            }

            if (string.IsNullOrEmpty(host))
            {
                host = "未知目标";
            }

            var network = metadata.ValueKind == JsonValueKind.Object ? GetString(metadata, "network", "") : "";
            var type = metadata.ValueKind == JsonValueKind.Object ? GetString(metadata, "type", "") : "";
            var rule = GetString(c, "rule", "");
            var rulePayload = GetString(c, "rulePayload", "");
            var chains = new List<string>();
            if (c.TryGetProperty("chains", out var chainEl) && chainEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in chainEl.EnumerateArray())
                {
                    var s = item.GetString();
                    if (!string.IsNullOrEmpty(s)) chains.Add(s);
                }
            }

            var chainText = string.Join(" ← ", chains);
            var subtitle = $"{network.ToUpperInvariant()} · {type}";
            if (rule.Length > 0) subtitle += $" · {rule}" + (rulePayload.Length > 0 ? " " + rulePayload : "");
            if (chainText.Length > 0) subtitle += $" · {chainText}";

            long cu = c.TryGetProperty("upload", out var ce) && ce.TryGetInt64(out var cuv) ? cuv : 0;
            long cd = c.TryGetProperty("download", out var de) && de.TryGetInt64(out var cdv) ? cdv : 0;

            list.Add(new ConnectionState
            {
                Name = host,
                Subtitle = subtitle,
                Detail = $"↑ {FormatBytes(cu)}  ↓ {FormatBytes(cd)}",
                Chain = chainText
            });
        }

        _connections = list;
        _connectionCount = total;
    }

    // ---------------------------------------------------------------------
    // 命令处理
    // ---------------------------------------------------------------------

    private async Task ProcessCommandsAsync()
    {
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(_stateDir, "cmd-*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch
        {
            return;
        }

        foreach (var file in files)
        {
            if (!File.Exists(file)) continue;
            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch
            {
                continue;
            }

            try { File.Delete(file); } catch { }

            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement.Clone();
                var type = GetString(root, "type", "");
                if (type.Length == 0)
                {
                    continue;
                }

                await HandleCommandAsync(type, root);
            }
            catch (Exception ex)
            {
                Log("error", $"处理界面命令失败：{ex.Message}");
            }
        }
    }

    private async Task HandleCommandAsync(string type, JsonElement root)
    {
        switch (type)
        {
            case "refresh":
                break;

            case "refresh_ip":
                lock (_ipLock)
                {
                    if (!_ipFetching) _ipNextFetchUtc = DateTime.MinValue;
                }
                break;

            case "purity_check":
                lock (_purityLock)
                {
                    if (!_purityChecking) _purityNextFetchUtc = DateTime.MinValue;
                }
                break;

            case "unlock_test_all":
                StartUnlockTests("");
                break;

            case "unlock_test_item":
                StartUnlockTests(GetString(root, "key", ""));
                break;

            case "set_node_check":
                ApplyNodeCheckSettings(GetBool(root, "enabled", _settings.NodeCheckEnabled),
                    GetInt(root, "interval_minutes", _settings.NodeCheckIntervalMinutes),
                    GetString(root, "url", _settings.NodeCheckUrl),
                    GetInt(root, "snooze_minutes", _settings.NodeCheckSnoozeMinutes));
                break;

            case "node_check_now":
                StartNodeCheck(true);
                break;

            case "node_alert_action":
            {
                var action = GetString(root, "action", "");
                if (string.Equals(action, "snooze", StringComparison.OrdinalIgnoreCase))
                {
                    OnNodeAlertSnooze();
                }
                else if (string.Equals(action, "switch", StringComparison.OrdinalIgnoreCase))
                {
                    OnNodeAlertSwitch();
                }
                break;
            }

            case "set_autostart":
                HandleSetAutostart(GetBool(root, "enabled", false));
                break;

            case "clear_logs":
                lock (_logsLock)
                {
                    _logs.Clear();
                }
                break;

            case "set_mode":
                await HandleSetModeAsync(GetString(root, "mode", "rule"));
                break;

            case "set_system_proxy":
                HandleSetSystemProxy(GetBool(root, "enabled", false));
                break;

            case "set_tun":
                HandleSetTun(GetBool(root, "enabled", _settings.TunEnabled));
                break;

            case "quit":
                _quitRequested = true;
                break;

            case "select_group":
                HandleSelectGroup(GetString(root, "group", ""));
                break;

            case "select_proxy":
                await HandleSelectProxyAsync(GetString(root, "group", ""), GetString(root, "proxy", ""));
                break;

            case "test_group":
                await HandleTestGroupAsync(GetString(root, "group", ""));
                break;

            case "close_all_connections":
                await HandleCloseAllConnectionsAsync();
                break;

            case "apply_settings":
                HandleApplySettings(root);
                break;

            case "restart_core":
                RequestRestart("界面请求重启 Mihomo 内核。");
                break;

            case "launch_steampp":
                HandleLaunchSteamPp();
                break;

            case "set_quick_tools_hidden":
                _settings.QuickToolsHidden = GetBool(root, "hidden", true);
                SaveSettings();
                Log("info", _settings.QuickToolsHidden ? "已从设置页隐藏“快捷工具”入口。" : "已恢复设置页“快捷工具”入口。");
                break;

            case "dismiss_quick_tools_notice":
                if (!_settings.QuickToolsNoticeDismissed)
                {
                    _settings.QuickToolsNoticeDismissed = true;
                    SaveSettings();
                    Log("info", "已记住“不再提示”Steam++ 入口说明。");
                }
                break;

            case "import_profile_url":
                await HandleImportProfileUrlAsync(GetString(root, "name", ""), GetString(root, "url", ""));
                break;

            case "import_profile_local":
                HandleImportProfileLocal(GetString(root, "name", ""), GetString(root, "file", ""));
                break;

            case "update_profile":
                await HandleUpdateProfileAsync(GetString(root, "id", ""));
                break;

            case "select_profile":
                HandleSelectProfile(GetString(root, "id", ""));
                break;

            case "delete_profile":
                HandleDeleteProfile(GetString(root, "id", ""));
                break;

            default:
                Log("warning", "未知界面命令：" + type);
                break;
        }
    }

    private async Task HandleSetModeAsync(string rawMode)
    {
        var mode = NormalizeMode(rawMode);
        if (!ValidModes.Contains(mode))
        {
            Log("warning", "无效的代理模式：" + rawMode);
            return;
        }

        _settings.Mode = mode;
        if (mode == "global" && _groups.Any(g => g.Name == "GLOBAL"))
        {
            _settings.SelectedGroup = "GLOBAL";
            _selectedGroup = "GLOBAL";
        }
        else if (mode != "global" && string.Equals(_settings.SelectedGroup, "GLOBAL", StringComparison.OrdinalIgnoreCase))
        {
            var next = _groups.FirstOrDefault(g => !string.Equals(g.Name, "GLOBAL", StringComparison.OrdinalIgnoreCase))?.Name ?? "";
            _settings.SelectedGroup = next;
            _selectedGroup = next;
        }
        SaveSettings();

        bool ok = _core != null && !_core.HasExited && await PatchModeAsync(mode);
        Log(ok ? "info" : "warning", ok
            ? $"代理模式已切换为 {DisplayMode(mode)}。"
            : $"代理模式已记录为 {DisplayMode(mode)}，但内核当前未响应。");
    }

    private void HandleSetSystemProxy(bool enabled)
    {
        try
        {
            if (enabled)
            {
                if (_core == null || _core.HasExited || _status != "running")
                {
                    _settings.SystemProxyEnabled = false;
                    SaveSettings();
                    Log("error", "内核尚未就绪，系统代理保持关闭。");
                    return;
                }

                _sysProxy.Enable(_settings.MixedPort, _settings.SystemProxyBypass);
                _settings.SystemProxyEnabled = true;
                SaveSettings();
            }
            else
            {
                _sysProxy.Disable();
                _settings.SystemProxyEnabled = false;
                SaveSettings();
            }
        }
        catch (Exception ex)
        {
            _settings.SystemProxyEnabled = false;
            SaveSettings();
            Log("error", "切换系统代理失败：" + ex.Message);
        }
    }

    /// <summary>托盘菜单切换 TUN：只改 TUN 开关；首次启用由管理员实例接管。</summary>
    private void HandleSetTun(bool enabled)
    {
        if (_settings.TunEnabled == enabled)
        {
            return;
        }

        _settings.TunEnabled = enabled;
        SaveSettings();

        if (enabled && !_isElevated)
        {
            if (TryElevateForTun())
            {
                _exitRequested = true;
                return;
            }
            // 提权失败时 TryElevateForTun 已把 TunEnabled 回退为 false。
        }

        Log("info", enabled
            ? $"TUN 模式已开启（栈：{_settings.TunStack}），正在重启内核以生效。"
            : "TUN 模式已关闭，正在重启内核以生效。");
        RequestRestart("托盘切换 TUN 模式。");
    }

    private void HandleSelectGroup(string group)
    {
        if (_groups.Any(g => string.Equals(g.Name, group, StringComparison.Ordinal)))
        {
            _settings.SelectedGroup = group;
            _selectedGroup = group;
            SaveSettings();
        }
    }

    private async Task HandleSelectProxyAsync(string group, string proxy)
    {
        var groupState = _groups.FirstOrDefault(g => string.Equals(g.Name, group, StringComparison.Ordinal));
        if (groupState == null)
        {
            Log("warning", "找不到代理组：" + group);
            return;
        }

        if (!groupState.Selectable)
        {
            Log("warning", $"代理组“{group}”（{groupState.Type}）由策略自动决定，不能手动切换。");
            return;
        }

        if (_core == null || _core.HasExited)
        {
            Log("warning", "内核未运行，无法切换节点。");
            return;
        }

        try
        {
            var body = JsonSerializer.Serialize(new { name = proxy });
            bool ok = await SendControllerAsync(HttpMethod.Put, "/proxies/" + Uri.EscapeDataString(group), body);
            if (ok)
            {
                _settings.SelectedGroup = group;
                SaveSettings();
                Log("info", $"“{group}”已切换到节点：{proxy}");
            }
            else
            {
                Log("warning", $"切换节点失败：{proxy}");
            }
        }
        catch (Exception ex)
        {
            Log("error", "切换节点失败：" + ex.Message);
        }
    }

    private async Task HandleTestGroupAsync(string group)
    {
        var groupState = _groups.FirstOrDefault(g => string.Equals(g.Name, group, StringComparison.Ordinal));
        if (groupState == null)
        {
            Log("warning", "找不到要测试的代理组：" + group);
            return;
        }

        if (_core == null || _core.HasExited)
        {
            Log("warning", "内核未运行，无法测试延迟。");
            return;
        }

        lock (_latencyLock)
        {
            foreach (var member in groupState.Members)
            {
                _latencies[member.Name] = -1;
            }
        }

        try
        {
            Log("info", $"开始测试“{group}”延迟…");
            var path = $"/group/{Uri.EscapeDataString(group)}/delay?url={Uri.EscapeDataString(_settings.TestUrl)}&timeout=5000";
            using var doc = await GetControllerJsonAsync(path, TimeSpan.FromSeconds(18));
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.TryGetInt32(out var delay))
                    {
                        lock (_latencyLock)
                        {
                            _latencies[prop.Name] = delay;
                        }
                    }
                }
            }

            Log("info", $"“{group}”延迟测试完成。");
        }
        catch (Exception ex)
        {
            Log("warning", $"“{group}”延迟测试未完成：{ex.Message}");
        }
    }

    private async Task HandleCloseAllConnectionsAsync()
    {
        try
        {
            bool ok = await SendControllerAsync(HttpMethod.Delete, "/connections");
            Log(ok ? "info" : "warning", ok ? "已请求关闭全部活动连接。" : "关闭连接失败。");
        }
        catch (Exception ex)
        {
            Log("error", "关闭连接失败：" + ex.Message);
        }
    }

    private void HandleApplySettings(JsonElement root)
    {
        try
        {
            int mixed = GetInt(root, "mixed_port", _settings.MixedPort);
            if (mixed < 1024 || mixed > 65535)
            {
                Log("error", "混合端口必须在 1024–65535 之间。");
                return;
            }

            string logLevel = GetString(root, "log_level", _settings.LogLevel);
            if (!ValidLogLevels.Contains(logLevel))
            {
                Log("error", "无效的日志级别：" + logLevel);
                return;
            }

            string testUrl = GetString(root, "test_url", _settings.TestUrl).Trim();
            if (!Uri.TryCreate(testUrl, UriKind.Absolute, out var testUri) ||
                (testUri.Scheme != Uri.UriSchemeHttp && testUri.Scheme != Uri.UriSchemeHttps))
            {
                Log("error", "延迟测试地址必须是 http/https 绝对地址。");
                return;
            }

            bool nodeCheckEnabled = GetBool(root, "node_check_enabled", _settings.NodeCheckEnabled);
            int nodeCheckInterval = GetInt(root, "node_check_interval_minutes", _settings.NodeCheckIntervalMinutes);
            if (nodeCheckInterval < 1 || nodeCheckInterval > 1440)
            {
                Log("error", "节点巡检间隔必须在 1–1440 分钟之间。");
                return;
            }

            int nodeCheckSnooze = GetInt(root, "node_check_snooze_minutes", _settings.NodeCheckSnoozeMinutes);
            if (nodeCheckSnooze < 1 || nodeCheckSnooze > 1440)
            {
                Log("error", "稍后提醒时长必须在 1–1440 分钟之间。");
                return;
            }

            string nodeCheckUrl = GetString(root, "node_check_url", _settings.NodeCheckUrl).Trim();
            if (!Uri.TryCreate(nodeCheckUrl, UriKind.Absolute, out var applyNodeCheckUri) ||
                (applyNodeCheckUri.Scheme != Uri.UriSchemeHttp && applyNodeCheckUri.Scheme != Uri.UriSchemeHttps))
            {
                Log("error", "节点巡检地址必须是 http/https 绝对地址。");
                return;
            }

            string bypass = GetString(root, "system_proxy_bypass", _settings.SystemProxyBypass).Trim();
            if (bypass.Length > 2000)
            {
                Log("error", "系统代理绕过列表过长（上限 2000 字符）。");
                return;
            }

            bool tunEnabled = GetBool(root, "tun_enabled", _settings.TunEnabled);
            string tunStack = GetString(root, "tun_stack", _settings.TunStack);
            if (tunStack != "gvisor" && tunStack != "system" && tunStack != "mixed")
            {
                Log("error", "无效的 TUN 协议栈：" + tunStack + "（可选 gvisor / system / mixed）。");
                return;
            }

            _settings.MixedPort = mixed;
            _settings.LogLevel = logLevel;
            _settings.TestUrl = testUrl;
            _settings.AllowLan = GetBool(root, "allow_lan", _settings.AllowLan);
            _settings.Ipv6 = GetBool(root, "ipv6", _settings.Ipv6);
            _settings.UnifiedDelay = GetBool(root, "unified_delay", _settings.UnifiedDelay);
            _settings.SystemProxyBypass = bypass.Length > 0 ? bypass : _settings.SystemProxyBypass;
            _settings.TunEnabled = tunEnabled;
            _settings.TunStack = tunStack;
            var nodeCheckChanged = _settings.NodeCheckEnabled != nodeCheckEnabled ||
                _settings.NodeCheckIntervalMinutes != nodeCheckInterval ||
                _settings.NodeCheckSnoozeMinutes != nodeCheckSnooze ||
                !string.Equals(_settings.NodeCheckUrl, nodeCheckUrl, StringComparison.Ordinal);
            _settings.NodeCheckEnabled = nodeCheckEnabled;
            _settings.NodeCheckIntervalMinutes = nodeCheckInterval;
            _settings.NodeCheckSnoozeMinutes = nodeCheckSnooze;
            _settings.NodeCheckUrl = nodeCheckUrl;
            if (nodeCheckChanged)
            {
                _settings.NodeCheckSnoozeUntilUtc = DateTime.MinValue;
                lock (_nodeCheckLock)
                {
                    _nodeCheckNextUtc = nodeCheckEnabled ? DateTime.UtcNow : DateTime.MaxValue;
                    _nodeCheckLastAlertKey = "";
                }
            }
            SaveSettings();

            if (_settings.SystemProxyEnabled)
            {
                try { _sysProxy.Enable(_settings.MixedPort, _settings.SystemProxyBypass); }
                catch (Exception ex) { Log("error", "同步系统代理设置失败：" + ex.Message); }
            }

            // 启用 TUN 需要管理员权限：保存设置后移交（并退出）给提升后的自身。
            if (_settings.TunEnabled && !_isElevated)
            {
                if (TryElevateForTun())
                {
                    _exitRequested = true;
                    return;
                }
                // 提权失败：TryElevateForTun 已把 TunEnabled 回退为 false，继续以标准模式重启内核。
            }

            Log("info", _settings.TunEnabled
                ? $"设置已保存，TUN 已启用（栈：{_settings.TunStack}），正在重启内核以生效。"
                : "设置已保存，正在重启内核以生效。");
            RequestRestart("应用新设置。");
        }
        catch (Exception ex)
        {
            Log("error", "应用设置失败：" + ex.Message);
        }
    }

    /// <summary>快捷启动 Steam++ / Watt Toolkit：优先“开始”应用（覆盖商店版），其次常见桌面安装位置，未安装则打开官网。</summary>
    private void HandleLaunchSteamPp()
    {
        try
        {
            var appId = FindStartAppIdForSteamPp();
            if (!string.IsNullOrEmpty(appId))
            {
                Log("info", "正在启动 Steam++（Watt Toolkit）：开始应用 " + appId);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "shell:AppsFolder\\" + appId,
                    UseShellExecute = true
                });
                return;
            }

            var target = FindSteamPpDesktopTarget();
            if (!string.IsNullOrEmpty(target))
            {
                Log("info", "正在启动 Steam++（Watt Toolkit）：" + target);
                Process.Start(new ProcessStartInfo
                {
                    FileName = target,
                    WorkingDirectory = Directory.Exists(target) ? target : (Path.GetDirectoryName(target) ?? ""),
                    UseShellExecute = true
                });
                return;
            }

            Log("info", "未检测到 Steam++（Watt Toolkit），正在打开官网 https://steampp.net/");
            Process.Start(new ProcessStartInfo { FileName = "https://steampp.net/", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log("warning", "启动 Steam++ 失败：" + ex.Message);
        }
    }

    private static string FindStartAppIdForSteamPp()
    {
        try
        {
            const string psCommand =
                "$ErrorActionPreference='SilentlyContinue'; [Console]::OutputEncoding=[System.Text.Encoding]::UTF8; " +
                "Get-StartApps | Where-Object { $_.Name -match 'Steam\\+\\+|Watt\\s*Toolkit|WattToolkit|瓦特工具箱' } | Select-Object -First 1 -ExpandProperty AppID";
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -WindowStyle Hidden -Command \"" + psCommand + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var p = Process.Start(psi);
            if (p == null) return "";
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            foreach (var line in output.Split('\n'))
            {
                var id = line.Trim();
                if (id.Length > 0) return id;
            }
        }
        catch
        {
        }
        return "";
    }

    private static string FindSteamPpDesktopTarget()
    {
        try
        {
            var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var commonStart = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu);
            var startMenu = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);

            foreach (var root in new[] { pf, pf86, Path.Combine(local, "Programs"), local })
            {
                if (string.IsNullOrEmpty(root)) continue;
                foreach (var folder in new[] { "Steam++", "Watt Toolkit", "WattToolkit" })
                {
                    foreach (var name in new[] { "Steam++.exe", "Watt Toolkit.exe", "WattToolkit.exe" })
                    {
                        var f = Path.Combine(root, folder, name);
                        if (File.Exists(f)) return f;
                    }
                }
            }

            // App Paths 注册表（商店版路径位于 WindowsApps 下，不能直接启动，交给开始应用分支处理）。
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                {
                    try
                    {
                        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                        using var appPaths = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths");
                        if (appPaths == null) continue;
                        foreach (var exeName in new[] { "Steam++.exe", "Watt Toolkit.exe", "WattToolkit.exe" })
                        {
                            using var k = appPaths.OpenSubKey(exeName);
                            var v = k?.GetValue(null) as string;
                            if (string.IsNullOrWhiteSpace(v)) continue;
                            v = v!.Trim().Trim('"');
                            if (File.Exists(v) && v.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                return v;
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }

            // 卸载信息：显示名匹配时按 DisplayIcon / InstallLocation 找可执行文件。
            foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    {
                        try
                        {
                            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                            using var uninstall = baseKey.OpenSubKey(root);
                            if (uninstall == null) continue;
                            foreach (var subName in uninstall.GetSubKeyNames())
                            {
                                try
                                {
                                    using var sub = uninstall.OpenSubKey(subName);
                                    var display = sub?.GetValue("DisplayName") as string;
                                    if (string.IsNullOrEmpty(display) || !IsSteamPpName(display!)) continue;
                                    var icon = (sub?.GetValue("DisplayIcon") as string ?? "").Trim();
                                    if (icon.Length > 0)
                                    {
                                        if (icon.StartsWith("\"", StringComparison.Ordinal))
                                        {
                                            var end = icon.IndexOf('"', 1);
                                            if (end > 1) icon = icon.Substring(1, end - 1);
                                        }
                                        else
                                        {
                                            var comma = icon.LastIndexOf(',');
                                            if (comma > 0 && int.TryParse(icon.Substring(comma + 1).Trim(), out _))
                                            {
                                                icon = icon.Substring(0, comma).Trim();
                                            }
                                        }
                                        if (!string.IsNullOrEmpty(icon) && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                            && File.Exists(icon) && icon.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) < 0)
                                        {
                                            return icon;
                                        }
                                    }
                                    var loc = (sub?.GetValue("InstallLocation") as string ?? "").Trim().Trim('"');
                                    if (loc.Length > 0 && Directory.Exists(loc))
                                    {
                                        foreach (var name in new[] { "Steam++.exe", "Watt Toolkit.exe", "WattToolkit.exe" })
                                        {
                                            var f = Path.Combine(loc, name);
                                            if (File.Exists(f)) return f;
                                        }
                                    }
                                }
                                catch
                                {
                                }
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }

            // 开始菜单快捷方式（兜底桌面版）。
            foreach (var root in new[] { commonStart, startMenu })
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                try
                {
                    foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                    {
                        var stem = Path.GetFileNameWithoutExtension(lnk);
                        if (IsSteamPpName(stem)) return lnk;
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
        return "";
    }

    private static bool IsSteamPpName(string name)
    {
        return name.IndexOf("Steam++", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Watt Toolkit", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("WattToolkit", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("瓦特工具箱", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private async Task HandleImportProfileUrlAsync(string name, string url)
    {
        try
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                Log("error", "订阅链接必须是 http/https 绝对地址。");
                return;
            }

            Log("info", $"开始从 {uri.Host} 下载订阅…");
            string yaml = await DownloadProfileAsync(url);
            if (!MihomoConfigBuilder.TryValidateProfile(yaml, out var error))
            {
                Log("error", "订阅导入失败：" + error);
                return;
            }

            var id = NewId();
            var profile = new ProfileInfo
            {
                Id = id,
                Name = BuildProfileName(name, uri.Host),
                Type = "remote",
                Url = url,
                File = id + ".yaml",
                UpdatedUtc = DateTime.UtcNow.ToString("O"),
                Size = Encoding.UTF8.GetByteCount(yaml)
            };
            AtomicWrite(Path.Combine(_profilesDir, profile.File), yaml);
            _profiles.Items.Add(profile);
            _profiles.ActiveId = id;
            SaveProfiles();
            Log("info", $"订阅“{profile.Name}”已导入并设为当前配置。");
            RequestRestart("切换到新导入的订阅。");
        }
        catch (Exception ex)
        {
            Log("error", "导入订阅失败：" + ex.Message);
        }
    }

    private void HandleImportProfileLocal(string name, string file)
    {
        try
        {
            var fileName = Path.GetFileName(file);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                Log("error", "本地配置文件名无效。");
                return;
            }

            var path = Path.Combine(_incomingDir, fileName);
            if (!File.Exists(path))
            {
                Log("error", "找不到待导入的本地配置文件。");
                return;
            }

            string yaml = File.ReadAllText(path);
            if (!MihomoConfigBuilder.TryValidateProfile(yaml, out var error))
            {
                Log("error", "本地配置导入失败：" + error);
                return;
            }

            var id = NewId();
            var profile = new ProfileInfo
            {
                Id = id,
                Name = BuildProfileName(name, Path.GetFileNameWithoutExtension(fileName)),
                Type = "local",
                Url = "",
                File = id + ".yaml",
                UpdatedUtc = DateTime.UtcNow.ToString("O"),
                Size = Encoding.UTF8.GetByteCount(yaml)
            };
            AtomicWrite(Path.Combine(_profilesDir, profile.File), yaml);
            _profiles.Items.Add(profile);
            _profiles.ActiveId = id;
            SaveProfiles();
            try { File.Delete(path); } catch { }
            Log("info", $"本地配置“{profile.Name}”已导入并设为当前配置。");
            RequestRestart("切换到新导入的本地配置。");
        }
        catch (Exception ex)
        {
            Log("error", "导入本地配置失败：" + ex.Message);
        }
    }

    private async Task HandleUpdateProfileAsync(string id)
    {
        var profile = _profiles.Items.FirstOrDefault(p => p.Id == id);
        if (profile == null)
        {
            Log("warning", "找不到要更新的配置档案。");
            return;
        }

        if (profile.Type != "remote")
        {
            Log("info", "本地配置没有远程订阅地址，无需更新。");
            return;
        }

        try
        {
            var uri = new Uri(profile.Url);
            Log("info", $"开始更新订阅“{profile.Name}”（{uri.Host}）…");
            string yaml = await DownloadProfileAsync(profile.Url);
            if (!MihomoConfigBuilder.TryValidateProfile(yaml, out var error))
            {
                Log("error", "订阅更新失败：" + error);
                return;
            }

            AtomicWrite(Path.Combine(_profilesDir, profile.File), yaml);
            profile.UpdatedUtc = DateTime.UtcNow.ToString("O");
            profile.Size = Encoding.UTF8.GetByteCount(yaml);
            SaveProfiles();
            Log("info", $"订阅“{profile.Name}”已更新。");
            if (_profiles.ActiveId == profile.Id)
            {
                RequestRestart("重新加载更新后的订阅。");
            }
        }
        catch (Exception ex)
        {
            Log("error", "更新订阅失败：" + ex.Message);
        }
    }

    private void HandleSelectProfile(string id)
    {
        var profile = _profiles.Items.FirstOrDefault(p => p.Id == id);
        if (profile == null)
        {
            Log("warning", "找不到要切换的配置档案。");
            return;
        }

        _profiles.ActiveId = id;
        SaveProfiles();
        Log("info", $"当前配置已切换为“{profile.Name}”。");
        RequestRestart("切换配置档案。");
    }

    private void HandleDeleteProfile(string id)
    {
        var profile = _profiles.Items.FirstOrDefault(p => p.Id == id);
        if (profile == null)
        {
            return;
        }

        _profiles.Items.Remove(profile);
        try { File.Delete(Path.Combine(_profilesDir, Path.GetFileName(profile.File))); } catch { }
        if (_profiles.ActiveId == id)
        {
            _profiles.ActiveId = _profiles.Items.FirstOrDefault()?.Id ?? "";
            RequestRestart("删除当前配置后切换配置。");
        }
        SaveProfiles();
        Log("info", $"配置档案“{profile.Name}”已删除。");
    }

    private void RequestRestart(string reason)
    {
        Log("info", "重启内核：" + reason);
        _restartRequested = true;
        _nextRestartUtc = DateTime.MinValue;
    }

    // ---------------------------------------------------------------------
    // 状态快照
    // ---------------------------------------------------------------------

    private void InitializeInfoCard()
    {
        try
        {
            using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var product = cv?.GetValue("ProductName") as string;
            if (!string.IsNullOrWhiteSpace(product))
            {
                _osName = product!;
            }

            var build = cv?.GetValue("CurrentBuild") as string ?? "";
            var ubr = cv?.GetValue("UBR") is int u ? u : 0;
            _osBuild = build.Length > 0 && ubr > 0 ? build + "." + ubr : build;
            _osArch = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
        }
        catch
        {
        }

        _autostart = ReadAutostart();
    }

    private string AutostartCommand()
    {
        var family = GetPackageFamilyName();
        return string.IsNullOrEmpty(family) ? "" : "explorer.exe shell:AppsFolder\\" + family + "!App";
    }

    private bool ReadAutostart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            var value = key?.GetValue(AutostartValueName) as string;
            return !string.IsNullOrWhiteSpace(value)
                && value.IndexOf("AppsFolder\\ClashUwpUI", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        catch
        {
            return false;
        }
    }

    private void HandleSetAutostart(bool enabled)
    {
        try
        {
            var command = AutostartCommand();
            if (enabled && string.IsNullOrEmpty(command))
            {
                Log("warning", "无法推导包 FamilyName，开机自启未启用。");
                return;
            }

            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (key == null)
            {
                Log("error", "设置开机自启失败：无法打开当前用户 Run 注册表项。");
                return;
            }

            if (enabled)
            {
                key.SetValue(AutostartValueName, command, RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(AutostartValueName, throwOnMissingValue: false);
            }

            _autostart = ReadAutostart();
            Log("info", _autostart ? "开机自启已启用（登录后自动打开 ClashUwpUI）。" : "开机自启已关闭。");
        }
        catch (Exception ex)
        {
            _autostart = ReadAutostart();
            Log("error", "设置开机自启失败：" + ex.Message);
        }
    }

    private void MaybeStartIpRefresh()
    {
        if (_core == null || _core.HasExited || _status != "running")
        {
            return;
        }

        lock (_ipLock)
        {
            if (_ipFetching || DateTime.UtcNow < _ipNextFetchUtc)
            {
                return;
            }

            _ipFetching = true;
            if (_ipState != "ok")
            {
                _ipState = "loading";
            }
        }

        _ = Task.Run(FetchIpInfoAsync);
    }

    private async Task FetchIpInfoAsync()
    {
        try
        {
            var text = await TryFetchIpInfoTextAsync(useProxy: true);
            if (text != null && TryParseIpInfo(text, out var info))
            {
                info.Via = "mihomo";
                CommitIpInfo(info);
                return;
            }

            text = await TryFetchIpInfoTextAsync(useProxy: false);
            if (text != null && TryParseIpInfo(text, out info))
            {
                info.Via = "direct";
                CommitIpInfo(info);
                return;
            }

            CommitIpFailure("IP 信息获取失败，稍后自动重试");
        }
        finally
        {
            lock (_ipLock)
            {
                _ipFetching = false;
            }
        }
    }

    private async Task<string?> TryFetchIpInfoTextAsync(bool useProxy)
    {
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = true, UseProxy = useProxy };
            if (useProxy)
            {
                handler.Proxy = new WebProxy("http://127.0.0.1:" + _settings.MixedPort, false);
            }

            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ClashUwpUI/" + AppVersion);
            using var request = new HttpRequestMessage(HttpMethod.Get, IpInfoEndpoint);
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return await response.Content.ReadAsStringAsync();
        }
        catch
        {
            return null;
        }
    }

    private static bool TryParseIpInfo(string text, out IpInfoSnapshot info)
    {
        info = new IpInfoSnapshot();
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (root.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False)
            {
                return false;
            }

            var ip = GetString(root, "ip", "");
            if (ip.Length == 0)
            {
                return false;
            }

            info.Ip = ip;
            info.Country = GetString(root, "country", "");
            info.CountryCode = GetString(root, "country_code", "");
            info.Region = GetString(root, "region", "");
            info.City = GetString(root, "city", "");
            info.Timezone = root.TryGetProperty("timezone", out var tz) ? GetString(tz, "id", "") : "";
            info.Latitude = GetDouble(root, "latitude", 0);
            info.Longitude = GetDouble(root, "longitude", 0);
            if (root.TryGetProperty("connection", out var conn) && conn.ValueKind == JsonValueKind.Object)
            {
                info.Isp = GetString(conn, "isp", "");
                info.Org = GetString(conn, "org", "");
                var asn = GetString(conn, "asn", "");
                if (asn.Length > 0)
                {
                    info.Asn = asn.StartsWith("AS", StringComparison.OrdinalIgnoreCase)
                        ? asn.ToUpperInvariant()
                        : "AS" + asn;
                }

                if (info.Isp.Length == 0)
                {
                    info.Isp = info.Org;
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private void CommitIpInfo(IpInfoSnapshot info)
    {
        info.Updated = DateTime.Now.ToString("HH:mm:ss");
        lock (_ipLock)
        {
            _ipInfo = info;
            _ipState = "ok";
            _ipError = "";
            _ipNextFetchUtc = DateTime.UtcNow.AddSeconds(IpRefreshSeconds);
        }

        // 只记录获取状态与出站方式，不把真实 IP 写入日志。
        Log("info", info.Via == "mihomo"
            ? "IP 信息已刷新（经 Mihomo 混合端口出站查询 ipwho.is）。"
            : "IP 信息已刷新（混合端口不可用，改由本机直连查询 ipwho.is）。");
    }

    private void CommitIpFailure(string message)
    {
        lock (_ipLock)
        {
            _ipState = "error";
            _ipError = message;
            _ipNextFetchUtc = DateTime.UtcNow.AddSeconds(60);
        }
    }

    private object BuildIpInfoSnapshot()
    {
        lock (_ipLock)
        {
            var info = _ipInfo;
            var remaining = (int)Math.Max(0, Math.Ceiling((_ipNextFetchUtc - DateTime.UtcNow).TotalSeconds));
            return new
            {
                state = _ipState,
                ip = info.Ip,
                country = info.Country,
                country_code = info.CountryCode,
                region = info.Region,
                city = info.City,
                isp = info.Isp,
                org = info.Org,
                asn = info.Asn,
                timezone = info.Timezone,
                latitude = info.Latitude,
                longitude = info.Longitude,
                via = info.Via,
                updated = info.Updated,
                auto_refresh_in = remaining,
                error = _ipError
            };
        }
    }

    private object BuildSystemInfoSnapshot()
    {
        return new
        {
            os_name = _osName,
            os_build = _osBuild,
            os_arch = _osArch,
            autostart = _autostart,
            elevated = _isElevated,
            app_version = AppVersion
        };
    }

    private void MaybeStartPurityCheck()
    {
        if (_core == null || _core.HasExited || _status != "running")
        {
            return;
        }

        lock (_purityLock)
        {
            if (_purityChecking || DateTime.UtcNow < _purityNextFetchUtc)
            {
                return;
            }

            _purityChecking = true;
            if (_purityState == "idle" || _purityState == "error")
            {
                _purityState = "checking";
            }
        }

        _ = Task.Run(CheckPurityAsync);
    }

    private async Task CheckPurityAsync()
    {
        try
        {
            string ip = "";
            IpInfoSnapshot? who = null;
            lock (_ipLock)
            {
                ip = _ipInfo.Ip;
                if (!string.IsNullOrEmpty(ip)) who = _ipInfo;
            }

            if (string.IsNullOrEmpty(ip))
            {
                var selfText = await TryFetchIpInfoTextAsync(useProxy: true);
                if (selfText != null && TryParseIpInfo(selfText, out var selfInfo))
                {
                    ip = selfInfo.Ip;
                    who = selfInfo;
                }
            }

            if (string.IsNullOrEmpty(ip))
            {
                CommitPurityFailure("未获取到出口 IP，稍后自动重试");
                return;
            }

            // 各来源并发请求，互不阻塞；失败来源只算“未检测”，不当作干净也不乱扣分。
            var ipApiTask = TryFetchIpApiAsync(ip);
            var proxyCheckTask = TryFetchProxyCheckAsync(ip);
            var dnsblTask = QueryDnsblAsync(ip);
            var rpkiTask = TryFetchRpkiAsync(ip);
            await Task.WhenAll(ipApiTask, proxyCheckTask, dnsblTask, rpkiTask).ConfigureAwait(false);
            var ipApi = ipApiTask.Result;
            var pc = proxyCheckTask.Result;
            var dnsbl = dnsblTask.Result;
            var rpki = rpkiTask.Result;

            int okSources = 1; // ipwho.is（出口 IP 已取得）
            var factors = new List<PurityFactor>();

            // 1. 网络类型（优先 ip-api 的 hosting/mobile 明确结论）
            string typeName;
            if (ipApi.ok && ipApi.hosting) typeName = "机房 / 托管";
            else if (ipApi.ok && ipApi.mobile) typeName = "移动网络";
            else if (ipApi.ok) typeName = "住宅 / 宽带";
            else if (pc.ok && pc.type.Length > 0) typeName = MapPurityType(pc.type);
            else typeName = "未知";

            int baseScore = typeName switch
            {
                "住宅 / 宽带" => 92,
                "移动网络" => 88,
                "机房 / 托管" => 56,
                _ => 64
            };
            okSources += ipApi.ok ? 1 : 0;
            bool isDatacenter = typeName == "机房 / 托管";

            factors.Add(new PurityFactor
            {
                Id = "type",
                Label = "网络类型",
                Detail = typeName + (who != null && !string.IsNullOrEmpty(who.Isp) ? " · " + who.Isp : ""),
                Status = isDatacenter ? "warn" : (typeName == "未知" ? "info" : "ok")
            });

            // 2. 代理 / VPN / Tor 标记（机房地址被统一标成代理不计额外匿名扣分）
            int anonDelta = 0;
            string anonDetail = "未命中多源匿名标记";
            string anonStatus = "ok";
            bool anonDeducted = false;

            if (ipApi.ok && ipApi.proxy)
            {
                if (isDatacenter)
                {
                    anonDetail = "ip-api 标记代理（机房地址不计额外匿名扣分）";
                    anonStatus = "info";
                }
                else
                {
                    anonDelta = 16;
                    anonDetail = "ip-api 标记代理";
                    anonStatus = "bad";
                    anonDeducted = true;
                }
            }

            if (pc.ok)
            {
                string pType = (pc.type ?? "").ToLowerInvariant();
                bool pcVpn = string.Equals(pc.vpn, "yes", StringComparison.OrdinalIgnoreCase) || pType == "vpn";
                bool pcTor = pType == "tor";
                bool pcProxy = string.Equals(pc.proxy, "yes", StringComparison.OrdinalIgnoreCase);
                if (pcTor)
                {
                    if (35 > anonDelta) { anonDelta = 35; anonDetail = "proxycheck 标记 Tor 出口"; anonStatus = "bad"; anonDeducted = true; }
                }
                else if (pcVpn)
                {
                    int d = isDatacenter ? 10 : 20;
                    if (d > anonDelta) { anonDelta = d; anonDetail = "proxycheck 标记 VPN 出口"; anonStatus = "bad"; anonDeducted = true; }
                }
                else if (pcProxy && !isDatacenter)
                {
                    if (16 > anonDelta) { anonDelta = 16; anonDetail = "proxycheck 标记代理"; anonStatus = "bad"; anonDeducted = true; }
                }
            }

            factors.Add(new PurityFactor
            {
                Id = "anon",
                Label = "代理 · VPN",
                Detail = anonDetail,
                Status = anonStatus,
                Delta = -anonDelta
            });

            okSources += pc.ok ? 1 : 0;

            // 3. 滥用风险（proxycheck risk 0-100）
            int risk = pc.ok ? pc.risk : -1;
            int riskDelta = 0;
            string riskDetail;
            string riskStatus;
            if (risk < 0)
            {
                riskDetail = "未获取（不计入扣分）";
                riskStatus = "info";
            }
            else
            {
                riskDelta = risk >= 75 ? 18 : risk >= 50 ? 12 : risk >= 25 ? 6 : 0;
                riskDetail = "proxycheck " + risk + " / 100";
                riskStatus = risk >= 50 ? "bad" : risk >= 25 ? "warn" : "ok";
            }

            factors.Add(new PurityFactor
            {
                Id = "risk",
                Label = "滥用风险",
                Detail = riskDetail,
                Status = riskStatus,
                Delta = -riskDelta
            });

            // 4. 黑名单（DoH 查询 DNSBL）
            int blDelta = 0;
            string blDetail;
            string blStatus;
            if (dnsbl.checkedZones >= 2)
            {
                okSources += 1;
                if (dnsbl.listed.Count > 0)
                {
                    foreach (var zone in dnsbl.listed)
                    {
                        blDelta += zone == "bl.spamcop.net" ? 5 : 10;
                    }
                    if (blDelta > 25) blDelta = 25;
                    blDetail = "命中 " + string.Join("、", dnsbl.listed);
                    blStatus = "bad";
                }
                else
                {
                    blDetail = dnsbl.checkedZones + " 个 DNSBL 已查询，未命中";
                    blStatus = "ok";
                }
            }
            else
            {
                blDetail = "DNSBL 未检测";
                blStatus = "info";
            }

            factors.Add(new PurityFactor
            {
                Id = "blacklist",
                Label = "黑名单",
                Detail = blDetail,
                Status = blStatus,
                Delta = -blDelta
            });

            // 5. 路由（RPKI）与定位一致性
            int routeDelta = 0;
            var routeParts = new List<string>();
            string routeStatus = "info";

            if (rpki.ok)
            {
                okSources += 1;
                if (rpki.status.StartsWith("invalid", StringComparison.OrdinalIgnoreCase))
                {
                    routeDelta = 8;
                    routeParts.Add("RPKI 无效（" + rpki.prefix + " · AS" + rpki.asn + "）");
                    routeStatus = "bad";
                }
                else if (string.Equals(rpki.status, "valid", StringComparison.OrdinalIgnoreCase))
                {
                    routeParts.Add("RPKI 有效 · 路由 " + rpki.prefix);
                    routeStatus = "ok";
                }
                else
                {
                    routeParts.Add("RPKI " + rpki.status + " · 路由 " + rpki.prefix);
                }
            }
            else
            {
                routeParts.Add("RPKI 未验证");
            }

            bool geoConflict = false;
            if (who != null && ipApi.ok
                && !string.IsNullOrEmpty(who.CountryCode) && !string.IsNullOrEmpty(ipApi.countryCode)
                && !string.Equals(who.CountryCode, ipApi.countryCode, StringComparison.OrdinalIgnoreCase))
            {
                geoConflict = true;
            }
            if (geoConflict)
            {
                routeDelta += 6;
                routeParts.Add("来源国家不一致");
                if (routeStatus == "ok") routeStatus = "warn";
            }
            // 只在州/省一级不一致时提示（城市级地理库粒度不同造成的差异不算异常）。
            bool locMismatch = who != null && ipApi.ok
                && !string.IsNullOrEmpty(who.Region) && !string.IsNullOrEmpty(ipApi.region)
                && !string.Equals(who.Region, ipApi.region, StringComparison.OrdinalIgnoreCase);
            if (locMismatch)
            {
                routeParts.Add("定位来源分歧（" + who!.Region + " / " + ipApi.region + "）");
            }

            factors.Add(new PurityFactor
            {
                Id = "route",
                Label = "路由 · 定位",
                Detail = string.Join(" · ", routeParts),
                Status = routeStatus,
                Delta = -routeDelta
            });

            int score = baseScore - anonDelta - riskDelta - blDelta - routeDelta;
            score = Math.Max(0, Math.Min(100, score));
            string grade = score >= 91 ? "A+" : score >= 81 ? "A" : score >= 66 ? "B" : score >= 46 ? "C" : score >= 21 ? "D" : "F";

            // 6. 证据覆盖
            var sourceNames = new List<string> { "ipwho.is" };
            if (ipApi.ok) sourceNames.Add("ip-api");
            if (pc.ok) sourceNames.Add("proxycheck");
            if (dnsbl.checkedZones >= 2) sourceNames.Add("DNSBL×" + dnsbl.checkedZones);
            if (rpki.ok) sourceNames.Add("RIPEstat");
            factors.Add(new PurityFactor
            {
                Id = "coverage",
                Label = "证据覆盖",
                Detail = okSources + " / 5 来源有效 · " + string.Join(" · ", sourceNames),
                Status = okSources >= 4 ? "ok" : okSources >= 3 ? "warn" : "info"
            });

            string summary = typeName;
            if (anonDeducted) summary += " · 匿名出口标记";
            if (riskDelta >= 12) summary += " · 滥用风险偏高";
            else if (riskDelta > 0) summary += " · 轻度滥用风险";
            if (blDelta > 0) summary += " · 命中黑名单";
            if (routeDelta > 0) summary += " · 路由/归属异常";
            if (!anonDeducted && riskDelta == 0 && blDelta == 0 && routeDelta == 0)
            {
                summary += isDatacenter ? " · 未发现额外风险标记" : " · 未发现明显风险";
            }

            // 证据不足时不硬给分：至少 3/5 来源有效且能确认网络类型。
            if (okSources < 3 || typeName == "未知")
            {
                score = 0;
                grade = "";
                summary = "证据不足，暂不评分（有效来源 " + okSources + "/5）";
            }

            string location = "";
            if (ipApi.ok)
            {
                location = string.Join(", ", new[] { ipApi.city, ipApi.region, ipApi.country }.Where(s => !string.IsNullOrEmpty(s)));
                if (!string.IsNullOrEmpty(ipApi.isp)) location += " · " + ipApi.isp;
            }
            else if (who != null)
            {
                location = string.Join(", ", new[] { who.City, who.Region, who.Country }.Where(s => !string.IsNullOrEmpty(s)));
                if (!string.IsNullOrEmpty(who.Isp)) location += " · " + who.Isp;
            }

            var snap = new PuritySnapshot
            {
                Ip = ip,
                Score = score,
                Grade = grade,
                Summary = summary,
                CheckedAt = DateTime.Now.ToString("HH:mm:ss"),
                Location = location,
                TypeName = typeName,
                Coverage = okSources + " / 5",
                LowConfidence = okSources < 3,
                Factors = factors
            };

            lock (_purityLock)
            {
                _purity = snap;
                _purityState = "ok";
                _purityError = "";
                _purityNextFetchUtc = DateTime.UtcNow.AddSeconds(PurityRefreshSeconds);
            }
        }
        catch
        {
            CommitPurityFailure("纯净度检测失败，稍后自动重试");
        }
        finally
        {
            lock (_purityLock)
            {
                _purityChecking = false;
            }
        }
    }

    private void CommitPurityFailure(string message)
    {
        lock (_purityLock)
        {
            _purityState = "error";
            _purityError = message;
            _purityNextFetchUtc = DateTime.UtcNow.AddSeconds(60);
        }
    }

    private static string MapPurityType(string raw)
    {
        var t = (raw ?? "").Trim().ToLowerInvariant();
        if (t == "hosting" || t == "datacenter" || t == "business") return "机房 / 托管";
        if (t == "mobile") return "移动网络";
        if (t == "residential" || t == "isp") return "住宅 / 宽带";
        return "未知";
    }

    private async Task<string?> FetchViaProxyAsync(string url, int attempts, string accept = "")
    {
        for (int i = 0; i < attempts; i++)
        {
            try
            {
                using var handler = new HttpClientHandler { AllowAutoRedirect = true, UseProxy = true };
                handler.Proxy = new WebProxy("http://127.0.0.1:" + _settings.MixedPort, false);
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(7) };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("ClashUwpUI/" + AppVersion);
                if (accept.Length > 0) client.DefaultRequestHeaders.Accept.ParseAdd(accept);
                using var response = await client.GetAsync(url);
                if (!response.IsSuccessStatusCode) { await Task.Delay(500); continue; }
                var text = await response.Content.ReadAsStringAsync();
                if (!string.IsNullOrEmpty(text)) return text;
            }
            catch
            {
            }
            if (i + 1 < attempts) await Task.Delay(600);
        }

        return null;
    }

    private async Task<IpApiResult> TryFetchIpApiAsync(string ip)
    {
        var result = new IpApiResult();
        var url = "http://ip-api.com/json/" + ip
            + "?fields=status,country,countryCode,regionName,city,isp,org,as,asname,reverse,mobile,proxy,hosting,query";
        var text = await FetchViaProxyAsync(url, 3);
        if (text == null) return result;
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (!string.Equals(GetString(root, "status", ""), "success", StringComparison.OrdinalIgnoreCase)) return result;
            result.ok = true;
            result.country = GetString(root, "country", "");
            result.countryCode = GetString(root, "countryCode", "");
            result.region = GetString(root, "regionName", "");
            result.city = GetString(root, "city", "");
            result.isp = GetString(root, "isp", "");
            result.org = GetString(root, "org", "");
            result.asn = GetString(root, "as", "");
            result.reverse = GetString(root, "reverse", "");
            result.mobile = GetBool(root, "mobile", false);
            result.proxy = GetBool(root, "proxy", false);
            result.hosting = GetBool(root, "hosting", false);
        }
        catch
        {
        }

        return result;
    }

    private async Task<ProxyCheckResult> TryFetchProxyCheckAsync(string ip)
    {
        var result = new ProxyCheckResult();
        var url = "https://proxycheck.io/v2/" + ip + "?vpn=1&asn=1&risk=1";
        var text = await FetchViaProxyAsync(url, 3);
        if (text == null) return result;
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (!string.Equals(GetString(root, "status", ""), "ok", StringComparison.OrdinalIgnoreCase)) return result;
            if (!root.TryGetProperty(ip, out var node) || node.ValueKind != JsonValueKind.Object) return result;
            result.ok = true;
            result.type = GetString(node, "type", "");
            result.proxy = GetString(node, "proxy", "");
            result.vpn = GetString(node, "vpn", "");
            result.risk = GetInt(node, "risk", -1);
        }
        catch
        {
        }

        return result;
    }

    private async Task<DnsblResult> QueryDnsblAsync(string ip)
    {
        var result = new DnsblResult();
        var parts = ip.Split('.');
        if (parts.Length != 4) return result;
        var reversed = parts[3] + "." + parts[2] + "." + parts[1] + "." + parts[0];
        var zones = new[] { "zen.spamhaus.org", "bl.spamcop.net", "dnsbl.dronebl.org", "all.s5h.net" };
        var tasks = zones.Select(async zone =>
        {
            var url = PurityDoHEndpoint + "?name=" + reversed + "." + zone + "&type=A";
            var text = await FetchViaProxyAsync(url, 2, "application/dns-json");
            if (text == null) return (zone, conclusive: false, listed: false);
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                int status = GetInt(root, "Status", -1);
                bool conclusive = false;
                bool listed = false;
                if (status == 3)
                {
                    conclusive = true; // NXDOMAIN：未收录
                }
                else if (status == 0 && root.TryGetProperty("Answer", out var ans) && ans.ValueKind == JsonValueKind.Array)
                {
                    foreach (var a in ans.EnumerateArray())
                    {
                        var data = GetString(a, "data", "");
                        if (data.StartsWith("127.") && !data.StartsWith("127.255.255."))
                        {
                            listed = true;
                            conclusive = true;
                        }
                    }
                }

                return (zone, conclusive, listed);
            }
            catch
            {
                return (zone, conclusive: false, listed: false);
            }
        }).ToArray();
        await Task.WhenAll(tasks);
        foreach (var t in tasks)
        {
            if (t.Result.conclusive)
            {
                result.checkedZones++;
                if (t.Result.listed && !result.listed.Contains(t.Result.zone)) result.listed.Add(t.Result.zone);
            }
        }

        return result;
    }

    private async Task<RpkiResult> TryFetchRpkiAsync(string ip)
    {
        var result = new RpkiResult();
        try
        {
            var niText = await FetchViaProxyAsync("https://stat.ripe.net/data/network-info/data.json?resource=" + ip, 3);
            if (niText == null) return result;
            using var d1 = JsonDocument.Parse(niText);
            if (!d1.RootElement.TryGetProperty("data", out var data1)) return result;
            var prefix = GetString(data1, "prefix", "");
            var asn = "";
            if (data1.TryGetProperty("asns", out var asns) && asns.ValueKind == JsonValueKind.Array && asns.GetArrayLength() > 0)
            {
                asn = asns[0].ValueKind == JsonValueKind.Number ? asns[0].GetRawText() : asns[0].GetString() ?? "";
            }
            if (prefix.Length == 0 || asn.Length == 0) return result;

            var rvText = await FetchViaProxyAsync("https://stat.ripe.net/data/rpki-validation/data.json?resource=AS" + asn + "&prefix=" + Uri.EscapeDataString(prefix), 3);
            if (rvText == null) return result;
            using var d2 = JsonDocument.Parse(rvText);
            if (!d2.RootElement.TryGetProperty("data", out var data2)) return result;
            result.ok = true;
            result.prefix = prefix;
            result.asn = asn;
            result.status = GetString(data2, "status", "unknown");
        }
        catch
        {
        }

        return result;
    }

    private object BuildPuritySnapshot()
    {
        lock (_purityLock)
        {
            var p = _purity;
            var remaining = (int)Math.Max(0, Math.Ceiling((_purityNextFetchUtc - DateTime.UtcNow).TotalSeconds));
            return new
            {
                state = _purityState,
                checking = _purityChecking,
                ip = p.Ip,
                score = p.Score,
                grade = p.Grade,
                summary = p.Summary,
                checked_at = p.CheckedAt,
                location = p.Location,
                type = p.TypeName,
                coverage = p.Coverage,
                low_confidence = p.LowConfidence,
                auto_refresh_in = remaining,
                error = _purityError,
                factors = p.Factors.Select(f => new
                {
                    id = f.Id,
                    label = f.Label,
                    detail = f.Detail,
                    status = f.Status,
                    delta = f.Delta
                }).ToArray()
            };
        }
    }

    // ===================== 解锁测试（流媒体 / AI 服务可用性） =====================

    private static readonly (string Key, string Name)[] UnlockTestDefs =
    {
        ("bilibili_cn", "哔哩哔哩大陆"),
        ("bilibili_hk", "哔哩哔哩港澳台"),
        ("bahamut", "Bahamut Anime"),
        ("chatgpt_ios", "ChatGPT iOS"),
        ("chatgpt_web", "ChatGPT Web"),
        ("disney_plus", "Disney+"),
        ("gemini", "Gemini"),
        ("netflix", "Netflix"),
        ("prime_video", "Prime Video"),
        ("youtube_premium", "Youtube Premium")
    };

    private const string UnlockBrowserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36";
    private const string DisneyAuthHeader = "Bearer ZGlzbmV5JmJyb3dzZXImMS4wLjA.Cu56AgSfBTDag5NiRA81oLHkDZfu5L3CKadnefEAY84";

    private static List<UnlockItemState> CreateUnlockItems()
    {
        var list = new List<UnlockItemState>();
        foreach (var def in UnlockTestDefs)
        {
            list.Add(new UnlockItemState { Key = def.Key, Name = def.Name, Status = "pending" });
        }
        return list;
    }

    private void LoadUnlockResults()
    {
        try
        {
            if (!File.Exists(_unlockResultsPath)) return;
            var saved = JsonSerializer.Deserialize<List<UnlockItemState>>(File.ReadAllText(_unlockResultsPath), JsonOptions);
            if (saved == null) return;
            lock (_unlockLock)
            {
                foreach (var s in saved)
                {
                    var item = _unlockItems.FirstOrDefault(i => i.Key == s.Key);
                    if (item == null) continue;
                    item.Region = s.Region ?? "";
                    item.Detail = s.Detail ?? "";
                    item.CheckedAt = s.CheckedAt ?? "";
                    item.Status = string.IsNullOrEmpty(s.Status) || s.Status == "testing" ? "pending" : s.Status;
                }
                _unlockState = _unlockItems.Any(i => i.Status != "pending") ? "done" : "idle";
            }
        }
        catch (Exception ex)
        {
            Log("warning", "读取解锁测试结果失败：" + ex.Message);
        }
    }

    private void SaveUnlockResults()
    {
        try
        {
            List<UnlockItemState> copy;
            lock (_unlockLock)
            {
                copy = _unlockItems.Select(i => new UnlockItemState
                {
                    Key = i.Key,
                    Name = i.Name,
                    Status = i.Status == "testing" ? "pending" : i.Status,
                    Region = i.Region,
                    Detail = i.Detail,
                    CheckedAt = i.CheckedAt
                }).ToList();
            }
            lock (_unlockSaveLock)
            {
                AtomicWrite(_unlockResultsPath, JsonSerializer.Serialize(copy, JsonOptions));
            }
        }
        catch (Exception ex)
        {
            Log("warning", "保存解锁测试结果失败：" + ex.Message);
        }
    }

    private void StartUnlockTests(string key)
    {
        key = key ?? "";
        List<(string Key, string Name)> targets;
        lock (_unlockLock)
        {
            if (_unlockTesting) return;
            targets = key.Length == 0
                ? UnlockTestDefs.ToList()
                : UnlockTestDefs.Where(t => t.Key == key).ToList();
            if (targets.Count == 0) return;
            _unlockTesting = true;
            _unlockState = "checking";
            _unlockError = "";
            foreach (var t in targets)
            {
                var item = _unlockItems.FirstOrDefault(i => i.Key == t.Key);
                if (item != null)
                {
                    item.Status = "testing";
                    item.Detail = "";
                    item.CheckedAt = "";
                }
            }
        }
        Log("info", key.Length == 0 ? "开始解锁测试：全部项目。" : "开始解锁测试：单项 " + key);
        _ = Task.Run(() => RunUnlockTestsAsync(targets));
    }

    private async Task RunUnlockTestsAsync(List<(string Key, string Name)> targets)
    {
        try
        {
            using var gate = new SemaphoreSlim(4);
            var tasks = targets.Select(async t =>
            {
                await gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    await RunUnlockTestAsync(t.Key, t.Name).ConfigureAwait(false);
                }
                finally
                {
                    gate.Release();
                }
            }).ToList();
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log("warning", "解锁测试任务异常：" + ex.Message);
        }
        finally
        {
            lock (_unlockLock)
            {
                _unlockTesting = false;
                _unlockState = "done";
            }
            SaveUnlockResults();
        }
    }

    private async Task RunUnlockTestAsync(string key, string name)
    {
        var result = UnlockTestResult.Failed("未执行");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                using var client = CreateUnlockHttpClient(allowAutoRedirect: key != "netflix", useCookies: key != "youtube_premium");
                result = await RunUnlockCheckAsync(key, client, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                result = UnlockTestResult.Failed("超时");
            }
            catch (HttpRequestException ex)
            {
                result = UnlockTestResult.Failed("网络错误");
                var detail = ex.Message;
                if (ex.InnerException != null && !string.IsNullOrEmpty(ex.InnerException.Message))
                {
                    detail += " / " + ex.InnerException.Message;
                }
                Log("warning", "解锁测试 " + name + " 网络错误：" + detail);
            }
            catch (Exception ex)
            {
                result = UnlockTestResult.Failed("异常");
                Log("warning", "解锁测试 " + name + " 异常：" + ex.Message);
            }

            // 节点偶发握手失败时重试一次，避免一次瞬时抖动误报“测试失败”。
            if (attempt == 0 && result.Status == "failed"
                && (result.Detail == "网络错误" || result.Detail == "超时" || result.Detail == "异常"))
            {
                await Task.Delay(600).ConfigureAwait(false);
                continue;
            }
            break;
        }

        lock (_unlockLock)
        {
            var item = _unlockItems.FirstOrDefault(i => i.Key == key);
            if (item != null)
            {
                item.Status = string.IsNullOrEmpty(result.Status) ? "failed" : result.Status;
                item.Region = result.Region ?? "";
                item.Detail = result.Detail ?? "";
                item.CheckedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            }
        }
        Log("info", "解锁测试完成：" + name + " => " + result.Status + " " + result.Region + " " + result.Detail);
        SaveUnlockResults();
    }

    private HttpClient CreateUnlockHttpClient(bool allowAutoRedirect, bool useCookies)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = allowAutoRedirect,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = useCookies,
            CookieContainer = new CookieContainer(),
            UseProxy = true,
            Proxy = new WebProxy("http://127.0.0.1:" + _settings.MixedPort, false)
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UnlockBrowserUserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        return client;
    }

    private async Task<UnlockTestResult> RunUnlockCheckAsync(string key, HttpClient client, CancellationToken ct)
    {
        switch (key)
        {
            case "bilibili_cn":
                return await CheckBilibiliAsync(client, "https://api.bilibili.com/pgc/player/web/playurl?avid=82846771&qn=0&type=&otype=json&ep_id=307247&fourk=1&fnver=0&fnval=16&module=bangumi", ct).ConfigureAwait(false);
            case "bilibili_hk":
                return await CheckBilibiliAsync(client, "https://api.bilibili.com/pgc/player/web/playurl?avid=18281381&cid=29892777&qn=0&type=&otype=json&ep_id=183799&fourk=1&fnver=0&fnval=16&module=bangumi", ct).ConfigureAwait(false);
            case "bahamut":
                return await CheckBahamutAsync(client, ct).ConfigureAwait(false);
            case "chatgpt_ios":
                return await CheckChatGptIosAsync(client, ct).ConfigureAwait(false);
            case "chatgpt_web":
                return await CheckChatGptWebAsync(client, ct).ConfigureAwait(false);
            case "disney_plus":
                return await CheckDisneyPlusAsync(client, ct).ConfigureAwait(false);
            case "gemini":
                return await CheckGeminiAsync(client, ct).ConfigureAwait(false);
            case "netflix":
                return await CheckNetflixAsync(client, ct).ConfigureAwait(false);
            case "prime_video":
                return await CheckPrimeVideoAsync(client, ct).ConfigureAwait(false);
            case "youtube_premium":
                return await CheckYoutubePremiumAsync(client, ct).ConfigureAwait(false);
            default:
                return UnlockTestResult.Failed("未知检测项");
        }
    }

    private async Task<UnlockTestResult> CheckBilibiliAsync(HttpClient client, string url, CancellationToken ct)
    {
        using var res = await client.GetAsync(url, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(body)) return UnlockTestResult.Failed($"HTTP {(int)res.StatusCode}");
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("code", out var codeEl) && codeEl.ValueKind == JsonValueKind.Number)
            {
                var code = codeEl.GetInt64();
                if (code == 0) return UnlockTestResult.Yes();
                if (code == -10403) return UnlockTestResult.No();
                return UnlockTestResult.Failed("code " + code);
            }
        }
        catch (JsonException)
        {
        }
        return UnlockTestResult.Failed("响应解析失败");
    }

    private async Task<UnlockTestResult> CheckBahamutAsync(HttpClient client, CancellationToken ct)
    {
        using var deviceRes = await client.GetAsync("https://ani.gamer.com.tw/ajax/getdeviceid.php", ct).ConfigureAwait(false);
        var deviceText = await deviceRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!deviceRes.IsSuccessStatusCode) return UnlockTestResult.Failed($"HTTP {(int)deviceRes.StatusCode}");
        var device = "";
        try
        {
            using var doc = JsonDocument.Parse(deviceText);
            if (doc.RootElement.TryGetProperty("deviceid", out var d) && d.ValueKind == JsonValueKind.String)
                device = d.GetString() ?? "";
        }
        catch (JsonException)
        {
        }
        if (device.Length == 0) return UnlockTestResult.Failed("无法获取 deviceid");
        using var tokenRes = await client.GetAsync("https://ani.gamer.com.tw/ajax/token.php?adID=89422&sn=37783&device=" + Uri.EscapeDataString(device), ct).ConfigureAwait(false);
        var tokenText = await tokenRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (tokenText.IndexOf("animeSn", StringComparison.Ordinal) < 0)
            return UnlockTestResult.No();
        var region = "";
        try
        {
            using var homeRes = await client.GetAsync("https://ani.gamer.com.tw/", ct).ConfigureAwait(false);
            if (homeRes.IsSuccessStatusCode)
            {
                var home = await homeRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                region = ExtractBetween(home, "data-geo=\"", "\"").ToUpperInvariant();
            }
        }
        catch (HttpRequestException)
        {
        }
        return UnlockTestResult.Yes(region);
    }

    private async Task<UnlockTestResult> CheckChatGptIosAsync(HttpClient client, CancellationToken ct)
    {
        var region = await GetTraceLocationAsync(client, "https://chat.openai.com/cdn-cgi/trace", ct).ConfigureAwait(false);
        using var res = await client.GetAsync("https://ios.chat.openai.com/", ct).ConfigureAwait(false);
        var body = (await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false)).ToLowerInvariant();
        if (body.Contains("you may be connected to a disallowed isp")) return UnlockTestResult.No("Disallowed ISP").WithRegion(region);
        if (body.Contains("request is not allowed. please try again later.")) return UnlockTestResult.Yes(region);
        if (body.Contains("sorry, you have been blocked")) return UnlockTestResult.No("Blocked").WithRegion(region);
        return UnlockTestResult.Failed($"HTTP {(int)res.StatusCode}").WithRegion(region);
    }

    private async Task<UnlockTestResult> CheckChatGptWebAsync(HttpClient client, CancellationToken ct)
    {
        var region = await GetTraceLocationAsync(client, "https://chat.openai.com/cdn-cgi/trace", ct).ConfigureAwait(false);
        using var res = await client.GetAsync("https://api.openai.com/compliance/cookie_requirements", ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (body.IndexOf("unsupported_country", StringComparison.OrdinalIgnoreCase) >= 0)
            return UnlockTestResult.No("Unsupported Country/Region").WithRegion(region);
        if (res.IsSuccessStatusCode) return UnlockTestResult.Yes(region);
        return UnlockTestResult.Failed($"HTTP {(int)res.StatusCode}").WithRegion(region);
    }

    private async Task<UnlockTestResult> CheckDisneyPlusAsync(HttpClient client, CancellationToken ct)
    {
        using var deviceReq = new HttpRequestMessage(HttpMethod.Post, "https://disney.api.edge.bamgrid.com/devices");
        deviceReq.Headers.TryAddWithoutValidation("Authorization", DisneyAuthHeader);
        deviceReq.Content = new StringContent("{\"deviceFamily\":\"browser\",\"applicationRuntime\":\"chrome\",\"deviceProfile\":\"windows\",\"attributes\":{}}", Encoding.UTF8, "application/json");
        using var deviceRes = await client.SendAsync(deviceReq, ct).ConfigureAwait(false);
        if (deviceRes.StatusCode == HttpStatusCode.Forbidden) return UnlockTestResult.No("IP 被 Disney+ 禁止");
        var deviceBody = await deviceRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!deviceRes.IsSuccessStatusCode) return UnlockTestResult.Failed($"设备注册 HTTP {(int)deviceRes.StatusCode}");
        var assertion = "";
        try
        {
            using var doc = JsonDocument.Parse(deviceBody);
            if (doc.RootElement.TryGetProperty("assertion", out var a) && a.ValueKind == JsonValueKind.String)
                assertion = a.GetString() ?? "";
        }
        catch (JsonException)
        {
        }
        if (assertion.Length == 0) return UnlockTestResult.Failed("无法提取 assertion");

        using var tokenReq = new HttpRequestMessage(HttpMethod.Post, "https://disney.api.edge.bamgrid.com/token");
        tokenReq.Headers.TryAddWithoutValidation("Authorization", DisneyAuthHeader);
        tokenReq.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:token-exchange",
            ["latitude"] = "0",
            ["longitude"] = "0",
            ["platform"] = "browser",
            ["subject_token"] = assertion,
            ["subject_token_type"] = "urn:bamtech:params:oauth:token-type:device"
        });
        using var tokenRes = await client.SendAsync(tokenReq, ct).ConfigureAwait(false);
        var tokenBody = await tokenRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (tokenRes.StatusCode == HttpStatusCode.Forbidden
            || tokenBody.IndexOf("forbidden-location", StringComparison.OrdinalIgnoreCase) >= 0
            || tokenBody.IndexOf("403 ERROR", StringComparison.Ordinal) >= 0)
        {
            return UnlockTestResult.No("IP 被 Disney+ 禁止");
        }
        var refreshToken = "";
        try
        {
            using var doc = JsonDocument.Parse(tokenBody);
            if (doc.RootElement.TryGetProperty("refresh_token", out var rt) && rt.ValueKind == JsonValueKind.String)
                refreshToken = rt.GetString() ?? "";
        }
        catch (JsonException)
        {
        }
        if (refreshToken.Length == 0) return UnlockTestResult.Failed($"令牌 HTTP {(int)tokenRes.StatusCode}");

        var unavailable = true;
        try
        {
            using var homeRes = await client.GetAsync("https://disneyplus.com", ct).ConfigureAwait(false);
            var finalUrl = homeRes.RequestMessage?.RequestUri?.ToString() ?? "";
            unavailable = finalUrl.IndexOf("preview", StringComparison.OrdinalIgnoreCase) >= 0
                || finalUrl.IndexOf("unavailable", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        catch (HttpRequestException)
        {
            unavailable = true;
        }

        var gqlPayload = JsonSerializer.Serialize(new
        {
            query = "mutation refreshToken($input: RefreshTokenInput!) { refreshToken(refreshToken: $input) { activeSession { sessionId } } }",
            variables = new { input = new { refreshToken } }
        });
        using var gqlReq = new HttpRequestMessage(HttpMethod.Post, "https://disney.api.edge.bamgrid.com/graph/v1/device/graphql");
        gqlReq.Headers.TryAddWithoutValidation("Authorization", DisneyAuthHeader);
        gqlReq.Content = new StringContent(gqlPayload, Encoding.UTF8, "application/json");
        using var gqlRes = await client.SendAsync(gqlReq, ct).ConfigureAwait(false);
        var gqlBody = await gqlRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!gqlRes.IsSuccessStatusCode || string.IsNullOrWhiteSpace(gqlBody))
        {
            var fallback = await DisneyFallbackAsync(client, ct).ConfigureAwait(false);
            return fallback ?? UnlockTestResult.Failed($"GraphQL HTTP {(int)gqlRes.StatusCode}");
        }

        var countryCode = "";
        bool? inSupported = null;
        try
        {
            using var doc = JsonDocument.Parse(gqlBody);
            countryCode = FindJsonPropertyString(doc.RootElement, "countryCode");
            inSupported = FindJsonPropertyBool(doc.RootElement, "inSupportedLocation");
        }
        catch (JsonException)
        {
            var fallback = await DisneyFallbackAsync(client, ct).ConfigureAwait(false);
            return fallback ?? UnlockTestResult.Failed("GraphQL 响应解析失败");
        }
        if (countryCode.Length == 0)
        {
            var fallback = await DisneyFallbackAsync(client, ct).ConfigureAwait(false);
            return fallback ?? UnlockTestResult.No();
        }
        if (countryCode == "JP") return UnlockTestResult.Yes(countryCode);
        if (unavailable) return UnlockTestResult.No();
        if (inSupported == true) return UnlockTestResult.Yes(countryCode);
        if (inSupported == false) return UnlockTestResult.Soon("即将上线", countryCode);
        return UnlockTestResult.Failed("地区状态未知：" + countryCode);
    }

    private static async Task<UnlockTestResult?> DisneyFallbackAsync(HttpClient client, CancellationToken ct)
    {
        try
        {
            var body = await client.GetStringAsync("https://www.disneyplus.com/", ct).ConfigureAwait(false);
            var region = ExtractQuotedField(body, "region");
            if (region.Length > 0) return UnlockTestResult.Yes(region.ToUpperInvariant());
        }
        catch (HttpRequestException)
        {
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
        }
        return null;
    }

    private async Task<UnlockTestResult> CheckGeminiAsync(HttpClient client, CancellationToken ct)
    {
        var body = await client.GetStringAsync("https://gemini.google.com", ct).ConfigureAwait(false);
        const string marker = ",2,1,200,\"";
        var idx = body.IndexOf(marker, StringComparison.Ordinal);
        if (idx < 0) return UnlockTestResult.Failed("未找到地区标记");
        var start = idx + marker.Length;
        if (body.Length < start + 3) return UnlockTestResult.Failed("地区标记不完整");
        var code = body.Substring(start, 3);
        foreach (var c in code)
        {
            if (c < 'A' || c > 'Z') return UnlockTestResult.Failed("地区代码异常");
        }
        var blocked = code == "CHN" || code == "RUS" || code == "BLR" || code == "CUB" || code == "IRN" || code == "PRK" || code == "SYR";
        return blocked ? UnlockTestResult.No().WithRegion(code) : UnlockTestResult.Yes(code);
    }

    private async Task<UnlockTestResult> CheckNetflixAsync(HttpClient client, CancellationToken ct)
    {
        try
        {
            using var cdnRes = await client.GetAsync("https://api.fast.com/netflix/speedtest/v2?https=true&token=YXNkZmFzZGxmbnNkYWZoYXNkZmhrYWxm&urlCount=5", ct).ConfigureAwait(false);
            if (cdnRes.StatusCode == HttpStatusCode.Forbidden) return UnlockTestResult.No("IP 被 Netflix 禁止");
            if (cdnRes.IsSuccessStatusCode)
            {
                var cdnBody = await cdnRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                try
                {
                    using var doc = JsonDocument.Parse(cdnBody);
                    if (doc.RootElement.TryGetProperty("targets", out var targets) && targets.ValueKind == JsonValueKind.Array && targets.GetArrayLength() > 0
                        && targets[0].TryGetProperty("location", out var loc) && loc.TryGetProperty("country", out var country)
                        && country.ValueKind == JsonValueKind.String)
                    {
                        var region = country.GetString() ?? "";
                        if (region.Length > 0) return UnlockTestResult.Yes(region.ToUpperInvariant());
                    }
                }
                catch (JsonException)
                {
                }
            }
        }
        catch (HttpRequestException)
        {
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
        }

        // CDN 接口没有给出结论时，用 title 页面状态与重定向区域兜底。
        using var r1 = await client.GetAsync("https://www.netflix.com/title/81280792", ct).ConfigureAwait(false);
        using var r2 = await client.GetAsync("https://www.netflix.com/title/70143836", ct).ConfigureAwait(false);
        var s1 = r1.StatusCode;
        var s2 = r2.StatusCode;
        if (s1 == HttpStatusCode.NotFound && s2 == HttpStatusCode.NotFound) return UnlockTestResult.Originals();
        if (s1 == HttpStatusCode.Forbidden || s2 == HttpStatusCode.Forbidden) return UnlockTestResult.No();
        if (IsNetflixTitleOk(s1) || IsNetflixTitleOk(s2))
        {
            var region = "";
            try
            {
                using var r3 = await client.GetAsync("https://www.netflix.com/title/80018499", ct).ConfigureAwait(false);
                region = ExtractNetflixRegion(r3.Headers.Location?.ToString() ?? "", "https://www.netflix.com/title/80018499");
            }
            catch (HttpRequestException)
            {
            }
            if (region.Length == 0) region = GetCachedExitCountry();
            return UnlockTestResult.Yes(region.ToUpperInvariant());
        }
        return UnlockTestResult.Failed($"HTTP {(int)s1}/{(int)s2}");
    }

    private static bool IsNetflixTitleOk(HttpStatusCode code)
    {
        var n = (int)code;
        return n == 200 || (n >= 300 && n < 400);
    }

    private static string ExtractNetflixRegion(string location, string baseUrl)
    {
        if (string.IsNullOrEmpty(location)) return "";
        try
        {
            Uri uri = null;
            if (!Uri.TryCreate(location, UriKind.Absolute, out uri)) uri = new Uri(new Uri(baseUrl), location);
            var path = uri.AbsolutePath.Trim('/');
            if (path.Length == 0) return "";
            var first = path.Split('/')[0];
            if (first.Length == 0 || first == "title" || first == "api") return "";
            var code = first.Split('-')[0];
            return code.Length == 2 ? code.ToUpperInvariant() : "";
        }
        catch
        {
            return "";
        }
    }

    private string GetCachedExitCountry()
    {
        lock (_ipLock)
        {
            return _ipInfo.CountryCode ?? "";
        }
    }

    private async Task<UnlockTestResult> CheckPrimeVideoAsync(HttpClient client, CancellationToken ct)
    {
        var body = await client.GetStringAsync("https://www.primevideo.com", ct).ConfigureAwait(false);
        if (body.IndexOf("isServiceRestricted", StringComparison.Ordinal) >= 0) return UnlockTestResult.No("服务不可用");
        var region = ExtractQuotedField(body, "currentTerritory");
        if (region.Length > 0) return UnlockTestResult.Yes(region.ToUpperInvariant());
        return UnlockTestResult.Failed("页面解析失败");
    }

    private async Task<UnlockTestResult> CheckYoutubePremiumAsync(HttpClient client, CancellationToken ct)
    {
        using var res = await client.GetAsync("https://www.youtube.com/premium?hl=en", ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var lower = body.ToLowerInvariant();
        if (lower.Contains("youtube premium is not available in your country")
            || lower.Contains("premium is not available in your country")
            || lower.Contains("premium is not available in your region"))
        {
            return UnlockTestResult.No();
        }
        var region = "";
        foreach (var key in new[] { "GL", "countryCode", "country_code" })
        {
            var v = ExtractQuotedField(body, key);
            if (v.Length > 0)
            {
                region = v;
                break;
            }
        }
        if (region.Length == 0) region = ExtractYoutubeCountryCode(body);
        region = region.ToUpperInvariant();
        if (res.IsSuccessStatusCode
            && (lower.Contains("youtube premium") || lower.Contains("ad-free") || lower.Contains("\"browseid\":\"spunlimited\"")))
        {
            return UnlockTestResult.Yes(region);
        }
        return UnlockTestResult.Failed($"HTTP {(int)res.StatusCode}");
    }

    private static async Task<string> GetTraceLocationAsync(HttpClient client, string url, CancellationToken ct)
    {
        try
        {
            var text = await client.GetStringAsync(url, ct).ConfigureAwait(false);
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith("loc=", StringComparison.Ordinal))
                {
                    return line.Substring(4).Trim().ToUpperInvariant();
                }
            }
        }
        catch (HttpRequestException)
        {
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
        }
        return "";
    }

    private static string ExtractBetween(string text, string start, string end)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var i = text.IndexOf(start, StringComparison.Ordinal);
        if (i < 0) return "";
        i += start.Length;
        var j = text.IndexOf(end, i, StringComparison.Ordinal);
        if (j < 0) return "";
        return text.Substring(i, j - i).Trim();
    }

    private static string ExtractQuotedField(string text, string key)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var marker = "\"" + key + "\"";
        var idx = text.IndexOf(marker, StringComparison.Ordinal);
        while (idx >= 0)
        {
            var colon = text.IndexOf(':', idx + marker.Length);
            if (colon < 0) return "";
            var i = colon + 1;
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            if (i < text.Length && text[i] == '"')
            {
                i++;
                var end = text.IndexOf('"', i);
                if (end > i) return text.Substring(i, end - i);
            }
            idx = text.IndexOf(marker, idx + marker.Length, StringComparison.Ordinal);
        }
        return "";
    }

    private static string ExtractYoutubeCountryCode(string body)
    {
        var idx = body.IndexOf("id=\"country-code\"", StringComparison.Ordinal);
        if (idx < 0) idx = body.IndexOf("id='country-code'", StringComparison.Ordinal);
        if (idx < 0) return "";
        var gt = body.IndexOf('>', idx);
        if (gt < 0) return "";
        var lt = body.IndexOf('<', gt + 1);
        if (lt < 0) return "";
        return body.Substring(gt + 1, lt - gt - 1).Trim();
    }

    private static string FindJsonPropertyString(JsonElement element, string propertyName)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                if (prop.NameEquals(propertyName) && prop.Value.ValueKind == JsonValueKind.String)
                    return prop.Value.GetString() ?? "";
                var found = FindJsonPropertyString(prop.Value, propertyName);
                if (found.Length > 0) return found;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var found = FindJsonPropertyString(item, propertyName);
                if (found.Length > 0) return found;
            }
        }
        return "";
    }

    private static bool? FindJsonPropertyBool(JsonElement element, string propertyName)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                if (prop.NameEquals(propertyName) && (prop.Value.ValueKind == JsonValueKind.True || prop.Value.ValueKind == JsonValueKind.False))
                    return prop.Value.GetBoolean();
                var found = FindJsonPropertyBool(prop.Value, propertyName);
                if (found.HasValue) return found;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var found = FindJsonPropertyBool(item, propertyName);
                if (found.HasValue) return found;
            }
        }
        return null;
    }

    // ===================== 定时节点巡检 =====================

    private void ApplyNodeCheckSettings(bool enabled, int intervalMinutes, string url, int snoozeMinutes)
    {
        url = (url ?? "").Trim();
        if (intervalMinutes < 1 || intervalMinutes > 1440)
        {
            Log("error", "节点巡检间隔必须在 1–1440 分钟之间。");
            return;
        }
        if (snoozeMinutes < 1 || snoozeMinutes > 1440)
        {
            Log("error", "稍后提醒时长必须在 1–1440 分钟之间。");
            return;
        }
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            Log("error", "节点巡检地址必须是 http/https 绝对地址。");
            return;
        }

        _settings.NodeCheckEnabled = enabled;
        _settings.NodeCheckIntervalMinutes = intervalMinutes;
        _settings.NodeCheckSnoozeMinutes = snoozeMinutes;
        _settings.NodeCheckUrl = url;
        _settings.NodeCheckSnoozeUntilUtc = DateTime.MinValue;
        lock (_nodeCheckLock)
        {
            _nodeCheckNextUtc = enabled ? DateTime.UtcNow.AddSeconds(1) : DateTime.MaxValue;
            _nodeCheckLastAlertKey = "";
            if (!enabled && !_nodeCheckRunning)
            {
                _nodeCheckState = "idle";
                _nodeCheckMessage = "未启用定时巡检";
            }
            else if (enabled && _nodeCheckState == "idle")
            {
                _nodeCheckMessage = "等待首次巡检…";
            }
        }
        SaveSettings();
        Log("info", enabled
            ? $"节点巡检设置已保存：已启用，每 {intervalMinutes} 分钟，稍后提醒默认 {snoozeMinutes} 分钟，测试网址 {url}。"
            : "节点巡检设置已保存：已关闭。");
    }

    private void MaybeStartNodeCheck()
    {
        if (!_settings.NodeCheckEnabled || _nodeCheckRunning) return;
        if (_core == null || _core.HasExited || _status != "running") return;
        if (DateTime.UtcNow < _nodeCheckNextUtc) return;
        StartNodeCheck(false);
    }

    private void StartNodeCheck(bool manual)
    {
        lock (_nodeCheckLock)
        {
            if (_nodeCheckRunning) return;
            if (_core == null || _core.HasExited || _status != "running")
            {
                _nodeCheckState = "error";
                _nodeCheckMessage = "内核未运行，无法巡检节点。";
                return;
            }
            _nodeCheckRunning = true;
            _nodeCheckState = "checking";
            _nodeCheckMessage = "正在巡检全部节点…";
            _nodeCheckNextUtc = DateTime.UtcNow.AddMinutes(Math.Max(1, _settings.NodeCheckIntervalMinutes));
        }
        Log("info", (manual ? "手动节点巡检" : "定时节点巡检") + $"开始：测试网址 {_settings.NodeCheckUrl}，策略组 {(_selectedGroup.Length > 0 ? _selectedGroup : "(未选择)")}。");
        _ = Task.Run(() => RunNodeCheckAsync(manual));
    }

    private static string ResolveExitNodeName(string name, List<GroupState> groups)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = name ?? "";
        while (current.Length > 0 && seen.Add(current))
        {
            var g = groups.FirstOrDefault(x => string.Equals(x.Name, current, StringComparison.Ordinal));
            if (g == null) break;
            var next = g.Now ?? "";
            if (next.Length == 0) break;
            current = next;
        }
        return current;
    }

    private async Task<Dictionary<string, int>> RunGroupDelayCheckAsync(string groupName, string url)
    {
        var results = new Dictionary<string, int>(StringComparer.Ordinal);
        var path = $"/group/{Uri.EscapeDataString(groupName)}/delay?url={Uri.EscapeDataString(url)}&timeout=5000";
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
        using var request = ControllerRequest(HttpMethod.Get, path);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(55));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(bytes);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt32(out var delay) && delay > 0)
                {
                    results[prop.Name] = delay;
                }
            }
        }
        return results;
    }

    private async Task RunNodeCheckAsync(bool manual)
    {
        try
        {
            var snap = _groups;
            var selectedName = _selectedGroup;
            var group = snap.FirstOrDefault(g => string.Equals(g.Name, selectedName, StringComparison.Ordinal))
                ?? snap.FirstOrDefault(g => !string.Equals(g.Name, "GLOBAL", StringComparison.OrdinalIgnoreCase));
            HashSet<string> leafNames = null;
            if (group != null)
            {
                var groupNames = new HashSet<string>(snap.Select(g => g.Name), StringComparer.Ordinal);
                leafNames = new HashSet<string>(group.Members.Select(m => m.Name).Where(n => !string.IsNullOrEmpty(n) && !groupNames.Contains(n)), StringComparer.Ordinal);
            }
            if (group == null || leafNames == null || leafNames.Count == 0)
            {
                const string msg = "找不到可巡检的策略组或节点。";
                lock (_nodeCheckLock)
                {
                    _nodeCheckState = "error";
                    _nodeCheckMessage = msg;
                    _nodeCheckLastAt = DateTime.Now;
                }
                Log("warning", "节点巡检失败：" + msg);
                return;
            }

            var results = await RunGroupDelayCheckAsync(group.Name, _settings.NodeCheckUrl).ConfigureAwait(false);

            lock (_latencyLock)
            {
                foreach (var n in leafNames)
                {
                    _latencies[n] = results.TryGetValue(n, out var d) && d > 0 ? d : -1;
                }
            }

            var groupsNow = _groups;
            var groupNow = groupsNow.FirstOrDefault(g => string.Equals(g.Name, group.Name, StringComparison.Ordinal)) ?? group;
            var currentNode = ResolveExitNodeName(groupNow.Now, groupsNow);
            var currentDelay = results.TryGetValue(currentNode, out var cd) ? cd : -1;
            var directLike = string.Equals(currentNode, "DIRECT", StringComparison.OrdinalIgnoreCase)
                || string.Equals(currentNode, "REJECT", StringComparison.OrdinalIgnoreCase)
                || string.Equals(currentNode, "PASS", StringComparison.OrdinalIgnoreCase);
            var currentOk = directLike || currentDelay > 0;

            string bestNode = "";
            var bestDelay = -1;
            foreach (var kv in results)
            {
                if (!leafNames.Contains(kv.Key) || kv.Key == currentNode) continue;
                if (bestDelay < 0 || kv.Value < bestDelay)
                {
                    bestNode = kv.Key;
                    bestDelay = kv.Value;
                }
            }

            string state;
            string message;
            if (currentOk)
            {
                state = "ok";
                message = string.IsNullOrEmpty(currentNode)
                    ? "巡检完成，当前节点正常。"
                    : directLike
                        ? $"当前节点「{currentNode}」为直连/拒绝策略，无需切换。"
                        : $"当前节点「{currentNode}」正常（{currentDelay} ms）。";
                bool hadSnooze = false;
                lock (_nodeCheckLock)
                {
                    _nodeCheckLastAlertKey = "";
                    if (_settings.NodeCheckSnoozeUntilUtc != DateTime.MinValue)
                    {
                        _settings.NodeCheckSnoozeUntilUtc = DateTime.MinValue;
                        hadSnooze = true;
                    }
                }
                if (hadSnooze) SaveSettings();
            }
            else
            {
                state = "alert";
                var baseMessage = bestDelay > 0
                    ? $"当前节点「{currentNode}」不可用（超时或无法访问），建议切换到延迟最低的可用节点「{bestNode}」（{bestDelay} ms）。"
                    : $"当前节点「{currentNode}」不可用（超时或无法访问），且本次没有找到可用的替代节点。";
                message = baseMessage;
                bool snoozed;
                DateTime snoozeUntil;
                lock (_nodeCheckLock)
                {
                    snoozeUntil = _settings.NodeCheckSnoozeUntilUtc;
                    snoozed = snoozeUntil > DateTime.UtcNow;
                }
                if (snoozed)
                {
                    message = baseMessage + $"（提醒已推迟至 {snoozeUntil.ToLocalTime():HH:mm}）";
                    Log("info", $"当前节点不可用，但处于“稍后提醒”期间（至 {snoozeUntil.ToLocalTime():HH:mm}），本次不弹窗。");
                }
                else
                {
                    // 同一故障节点只提醒一次；恢复健康或用户换了节点后才重新允许提醒。
                    var alertKey = currentNode ?? "";
                    bool shouldNotify;
                    lock (_nodeCheckLock)
                    {
                        shouldNotify = _nodeCheckLastAlertKey != alertKey;
                        if (shouldNotify) _nodeCheckLastAlertKey = alertKey;
                    }
                    if (shouldNotify)
                    {
                        var shown = ShowNodeAlertToast("ClashUwpUI 节点提醒", message);
                        Log(shown ? "warning" : "info", (shown ? "已发送 Windows 系统通知（稍后提醒 / 立即切换）：" : "节点异常（系统通知未能发送）：") + message);
                    }
                }
            }

            lock (_nodeCheckLock)
            {
                _nodeCheckState = state;
                _nodeCheckMessage = message;
                _nodeCheckLastAt = DateTime.Now;
                _nodeCheckGroup = group.Name;
                _nodeCheckCurrentNode = currentNode;
                _nodeCheckCurrentDelay = currentDelay;
                _nodeCheckCurrentOk = currentOk;
                _nodeCheckBestNode = bestNode;
                _nodeCheckBestDelay = bestDelay;
            }
            Log("info", $"节点巡检完成：{message}（策略组“{group.Name}”，共测试 {leafNames.Count} 个节点，可用 {results.Count} 个）{(manual ? " [手动]" : "")}。");
        }
        catch (Exception ex)
        {
            lock (_nodeCheckLock)
            {
                _nodeCheckState = "error";
                _nodeCheckMessage = "节点巡检失败：" + ex.Message;
                _nodeCheckLastAt = DateTime.Now;
            }
            Log("warning", "节点巡检失败：" + ex.Message);
        }
        finally
        {
            lock (_nodeCheckLock)
            {
                _nodeCheckRunning = false;
            }
        }
    }

    private bool ShowNodeAlertToast(string title, string message)
    {
        try
        {
            var family = GetPackageFamilyName();
            if (string.IsNullOrEmpty(family))
            {
                Log("warning", "无法确定包 FamilyName，不能发送 Windows 系统通知。");
                return false;
            }
            var aumid = family + "!App";
            var xmlPath = Path.Combine(_stateDir, "node-alert-toast.xml");
            var scriptPath = Path.Combine(_stateDir, "node-alert-toast.ps1");
            var xml =
                "<toast launch=\"action=open\" activationType=\"foreground\">" +
                "<visual><binding template=\"ToastGeneric\"><text>" + System.Security.SecurityElement.Escape(title) + "</text><text>" + System.Security.SecurityElement.Escape(message) + "</text></binding></visual>" +
                "<actions><action content=\"稍后提醒\" arguments=\"action=snooze\" activationType=\"foreground\"/>" +
                "<action content=\"立即切换\" arguments=\"action=switch\" activationType=\"foreground\"/></actions></toast>";
            File.WriteAllText(xmlPath, xml, new UTF8Encoding(false));
            var script = string.Join("\n", new[]
            {
                "param([string]$XmlPath,[string]$Aumid)",
                "$ErrorActionPreference='Stop'",
                "[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null",
                "[Windows.UI.Notifications.ToastNotification, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null",
                "[Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] | Out-Null",
                "$xml = Get-Content -Raw -Encoding UTF8 $XmlPath",
                "$doc = New-Object Windows.Data.Xml.Dom.XmlDocument",
                "$doc.LoadXml($xml)",
                "$toast = New-Object Windows.UI.Notifications.ToastNotification $doc",
                "$notifier = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($Aumid)",
                "$notifier.Show($toast)"
            });
            File.WriteAllText(scriptPath, script, new UTF8Encoding(true));
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\" -XmlPath \"{xmlPath}\" -Aumid \"{aumid}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            if (!p.WaitForExit(15000))
            {
                try { p.Kill(); } catch { }
                Log("warning", "发送 Windows 系统通知超时。");
                return false;
            }
            var stderr = p.StandardError.ReadToEnd();
            if (p.ExitCode != 0)
            {
                Log("warning", "发送 Windows 系统通知失败：" + (string.IsNullOrWhiteSpace(stderr) ? "exit " + p.ExitCode : stderr.Trim()));
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            Log("warning", "发送 Windows 系统通知失败：" + ex.Message);
            return false;
        }
    }

    private void OnNodeAlertSnooze()
    {
        var minutes = Math.Max(1, Math.Min(1440, _settings.NodeCheckSnoozeMinutes));
        var until = DateTime.UtcNow.AddMinutes(minutes);
        lock (_nodeCheckLock)
        {
            _settings.NodeCheckSnoozeUntilUtc = until;
            _nodeCheckLastAlertKey = "";
        }
        SaveSettings();
        Log("info", $"节点提醒已推迟 {minutes} 分钟，至 {until.ToLocalTime():HH:mm:ss}。");
    }

    private void OnNodeAlertSwitch()
    {
        string groupName;
        string bestNode;
        lock (_nodeCheckLock)
        {
            groupName = _selectedGroup;
            bestNode = _nodeCheckBestNode;
        }
        if (string.IsNullOrEmpty(groupName) || string.IsNullOrEmpty(bestNode))
        {
            Log("warning", "没有可切换的推荐节点。");
            return;
        }
        var group = _groups.FirstOrDefault(g => string.Equals(g.Name, groupName, StringComparison.Ordinal));
        if (group == null || !group.Members.Any(m => string.Equals(m.Name, bestNode, StringComparison.Ordinal)))
        {
            Log("warning", $"推荐节点「{bestNode}」已不在当前策略组“{groupName}”中，取消切换。");
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                var body = JsonSerializer.Serialize(new { name = bestNode });
                var ok = await SendControllerAsync(HttpMethod.Put, "/proxies/" + Uri.EscapeDataString(groupName), body).ConfigureAwait(false);
                if (!ok)
                {
                    Log("warning", $"切换到推荐节点「{bestNode}」失败：控制器返回错误。");
                    return;
                }
                lock (_nodeCheckLock)
                {
                    _nodeCheckLastAlertKey = "";
                    _nodeCheckState = "ok";
                    _nodeCheckMessage = $"已切换到推荐节点「{bestNode}」。";
                    _nodeCheckLastAt = DateTime.Now;
                    _nodeCheckCurrentNode = bestNode;
                    _nodeCheckCurrentOk = true;
                    _nodeCheckCurrentDelay = _nodeCheckBestDelay;
                    _nodeCheckBestNode = "";
                    _nodeCheckBestDelay = -1;
                    if (_settings.NodeCheckEnabled) _nodeCheckNextUtc = DateTime.UtcNow.AddSeconds(1);
                }
                Log("info", $"已根据节点巡检提醒切换到「{bestNode}」（策略组“{groupName}”）。");
            }
            catch (Exception ex)
            {
                Log("warning", "切换推荐节点失败：" + ex.Message);
            }
        });
    }

    private object BuildNodeCheckSnapshot()
    {
        lock (_nodeCheckLock)
        {
            return new
            {
                enabled = _settings.NodeCheckEnabled,
                interval_minutes = _settings.NodeCheckIntervalMinutes,
                url = _settings.NodeCheckUrl,
                state = _nodeCheckState,
                message = _nodeCheckMessage,
                last_check_at = _nodeCheckLastAt == DateTime.MinValue ? "" : _nodeCheckLastAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                group = _nodeCheckGroup,
                current_node = _nodeCheckCurrentNode,
                current_delay = _nodeCheckCurrentDelay,
                current_ok = _nodeCheckCurrentOk,
                best_node = _nodeCheckBestNode,
                best_delay = _nodeCheckBestDelay,
                snooze_minutes = _settings.NodeCheckSnoozeMinutes,
                snooze_until = _settings.NodeCheckSnoozeUntilUtc == DateTime.MinValue
                    ? ""
                    : _settings.NodeCheckSnoozeUntilUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            };
        }
    }

    private object BuildUnlockSnapshot()
    {
        lock (_unlockLock)
        {
            return new
            {
                state = _unlockState,
                checking = _unlockTesting,
                error = _unlockError,
                items = _unlockItems.Select(i => new
                {
                    key = i.Key,
                    name = i.Name,
                    status = i.Status,
                    region = i.Region,
                    detail = i.Detail,
                    checked_at = i.CheckedAt
                }).ToArray()
            };
        }
    }

    private void WriteState()
    {
        try
        {
            var logSnapshot = SnapshotLogs()
                .Select(l => new { time = l.Time, level = l.Level, message = l.Message })
                .ToList();
            var profiles = _profiles.Items.Select(p => new
            {
                id = p.Id,
                name = p.Name,
                type = p.Type,
                host = TryGetHost(p.Url),
                updated = p.UpdatedUtc,
                size = p.Size,
                selected = p.Id == _profiles.ActiveId
            }).ToList();

            var groups = _groups.Select(g => new
            {
                name = g.Name,
                type = g.Type,
                now = g.Now,
                selectable = g.Selectable,
                members = g.Members.Select(m => new
                {
                    name = m.Name,
                    type = m.Type,
                    latency = m.Latency,
                    alive = m.Alive,
                    current = string.Equals(m.Name, g.Now, StringComparison.Ordinal)
                }).ToList()
            }).ToList();

            var rules = _rules.Select(r => new { type = r.Type, payload = r.Payload, proxy = r.Proxy }).ToList();
            var connections = _connections.Select(c => new { name = c.Name, subtitle = c.Subtitle, detail = c.Detail, chain = c.Chain }).ToList();

            var state = new
            {
                revision = ++_revision,
                timestamp = DateTime.Now.ToString("HH:mm:ss"),
                server_time = DateTime.UtcNow.ToString("O"),
                backend = new
                {
                    status = _status,
                    error = _error,
                    core_version = _coreVersion,
                    pid = _core != null && !_core.HasExited ? _core.Id : 0,
                    controller = $"127.0.0.1:{_settings.ControllerPort}",
                    mixed_port = _settings.MixedPort,
                    uptime_seconds = (int)Math.Max(0, (DateTime.UtcNow - _startedUtc).TotalSeconds),
                    elevated = _isElevated
                },
                mode = _settings.Mode,
                system_proxy_enabled = _settings.SystemProxyEnabled,
                quick_tools_hidden = _settings.QuickToolsHidden,
                quick_tools_notice_dismissed = _settings.QuickToolsNoticeDismissed,
                tun_phase = _tunPhase,
                tun_error = _tunError,
                settings = new
                {
                    mixed_port = _settings.MixedPort,
                    controller_port = _settings.ControllerPort,
                    allow_lan = _settings.AllowLan,
                    log_level = _settings.LogLevel,
                    ipv6 = _settings.Ipv6,
                    unified_delay = _settings.UnifiedDelay,
                    test_url = _settings.TestUrl,
                    system_proxy_bypass = _settings.SystemProxyBypass,
                    tun_enabled = _settings.TunEnabled,
                    tun_stack = _settings.TunStack
                },
                active_profile_id = _profiles.ActiveId,
                profiles,
                groups,
                selected_group = _selectedGroup,
                rules,
                rule_count = _ruleCount,
                connections,
                connection_count = _connectionCount,
                upload_total = _uploadTotal,
                download_total = _downloadTotal,
                upload_speed = _uploadSpeed,
                download_speed = _downloadSpeed,
                // 优先使用 mihomo 进程实际工作集；控制器偶尔不返回 memory 字段时也能显示。
                memory_usage = _core != null && !_core.HasExited ? _core.WorkingSet64 : _memoryUsage,
                ip_info = BuildIpInfoSnapshot(),
                system_info = BuildSystemInfoSnapshot(),
                purity = BuildPuritySnapshot(),
                unlock = BuildUnlockSnapshot(),
                node_check = BuildNodeCheckSnapshot(),
                logs = logSnapshot
            };

            AtomicWrite(_statePath, JsonSerializer.Serialize(state, CompactJsonOptions));
        }
        catch (Exception ex)
        {
            Log("error", "写入状态快照失败：" + ex.Message);
        }
    }

    private List<LogLine> SnapshotLogs()
    {
        lock (_logsLock)
        {
            return _logs.Select(l => new LogLine { Time = l.Time, Level = l.Level, Message = l.Message }).ToList();
        }
    }

    private void Log(string level, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        var normalized = (level ?? "info").ToLowerInvariant();
        if (normalized == "fatal") normalized = "error";
        if (normalized == "warn") normalized = "warning";
        if (normalized == "trace") normalized = "debug";
        if (!ValidLogLevels.Contains(normalized)) normalized = "info";
        if (normalized == "silent") return;

        var now = DateTime.Now;
        var line = new LogLine
        {
            Time = now.ToString("HH:mm:ss"),
            Level = normalized,
            Message = message.Replace("\r", " ").Replace("\n", " ")
        };

        lock (_logsLock)
        {
            _logs.Add(line);
            if (_logs.Count > 300)
            {
                _logs.RemoveRange(0, _logs.Count - 300);
            }
        }

        try
        {
            File.AppendAllText(_backendLogPath, $"[{now:yyyy-MM-dd HH:mm:ss}] [{normalized}] {line.Message}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    // ---------------------------------------------------------------------
    // 工具函数
    // ---------------------------------------------------------------------

    private static string NormalizeMode(string? raw)
    {
        var mode = (raw ?? "rule").Trim().ToLowerInvariant();
        return ValidModes.Contains(mode) ? mode : "rule";
    }

    private static string DisplayMode(string mode)
    {
        return mode switch
        {
            "global" => "Global",
            "direct" => "Direct",
            _ => "Rule"
        };
    }

    private static string GetString(JsonElement obj, string name, string fallback)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var el))
        {
            if (el.ValueKind == JsonValueKind.String) return el.GetString() ?? fallback;
            if (el.ValueKind == JsonValueKind.Number) return el.GetRawText();
            if (el.ValueKind == JsonValueKind.True) return "true";
            if (el.ValueKind == JsonValueKind.False) return "false";
        }

        return fallback;
    }

    private static bool GetBool(JsonElement obj, string name, bool fallback)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var el))
        {
            if (el.ValueKind == JsonValueKind.True) return true;
            if (el.ValueKind == JsonValueKind.False) return false;
            if (el.ValueKind == JsonValueKind.String && bool.TryParse(el.GetString(), out var parsed)) return parsed;
        }

        return fallback;
    }

    private static int GetInt(JsonElement obj, string name, int fallback)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var el))
        {
            if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var value)) return value;
            if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        }

        return fallback;
    }

    private static double GetDouble(JsonElement obj, string name, double fallback)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var el))
        {
            if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out var value)) return value;
            if (el.ValueKind == JsonValueKind.String && double.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        }

        return fallback;
    }

    private static string TryGetHost(string url)
    {
        try
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "";
        }
        catch
        {
            return "";
        }
    }

    private static string BuildProfileName(string requested, string fallback)
    {
        var name = string.IsNullOrWhiteSpace(requested) ? fallback : requested.Trim();
        if (string.IsNullOrWhiteSpace(name)) name = "未命名配置";
        return name.Length > 60 ? name[..60] : name;
    }

    private static string NewId() => Guid.NewGuid().ToString("N")[..12];

    private static string GenerateSecret()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return kb.ToString("0.0", CultureInfo.InvariantCulture) + " KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return mb.ToString("0.00", CultureInfo.InvariantCulture) + " MB";
        return (mb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
    }

    private static void AtomicWrite(string path, string content)
    {
        var tmp = path + ".tmp." + Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        File.WriteAllText(tmp, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        for (int attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                File.Move(tmp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 7)
                {
                    // 目标文件短暂被读者占用时，退化为直接覆盖写入。
                    try { File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)); } catch { }
                    try { File.Delete(tmp); } catch { }
                    return;
                }

                Thread.Sleep(30);
            }
        }
    }
}
