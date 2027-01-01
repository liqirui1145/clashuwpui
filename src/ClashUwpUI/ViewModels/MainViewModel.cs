using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ClashUwpUI.Services;
using Windows.Data.Json;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.ViewModels
{
    /// <summary>
    /// 真实内核 UI 状态模型：通过 IClashBackend 与 Win32 后台宿主交换命令和状态快照；
    /// 不包含任何代理协议、规则匹配或网络转发逻辑，那些全部由 Mihomo 内核负责。
    /// </summary>
    public sealed class MainViewModel : INotifyPropertyChanged
    {
        private readonly IClashBackend _backend;
        private readonly List<string> _uiLogLines = new List<string>();
        private List<string> _backendLogLines = new List<string>();
        private string _backendLogsSignature = "";
        private bool _applyingState;
        private bool _settingsDirty;
        private bool _started;

        private DateTime _nextLaunchUtc = DateTime.MinValue;
        private DateTime _pendingModeUntil;
        private DateTime _pendingGroupUntil;
        private DateTime _pendingProxyUntil;
        private DateTime _pendingSystemProxyUntil;
        private DateTime _ignoreLogsUntilUtc = DateTime.MinValue;

        private string _pendingMode;
        private string _pendingGroup;
        private string _pendingProxy;
        private string _pendingProxyGroup;
        private bool _pendingSystemProxyValue;

        private string _groupsSignature = "";
        private string _profilesSignature = "";
        private string _rulesSignature = "";
        private string _connectionsSignature = "";
        private string _nodesSignature = "";
        private string _selectedGroupName = "";
        private bool _selectedGroupSelectable;

        private int _selectedModeIndex;
        private bool _systemProxyEnabled;
        private bool _quickToolsHidden;
        private bool _quickToolsNoticeDismissed;
        private bool _quickToolsNoticeDismissRequested;
        private bool _nodeCheckEnabled;
        private string _nodeCheckIntervalText = "10";
        private string _nodeCheckSnoozeText = "30";
        private string _nodeCheckUrl = "";
        private bool _nodeCheckDirty;
        private string _nodeCheckSummaryText = "未启用定时巡检";
        private string _tunPhase = "";
        private string _tunError = "";
        private bool _unlockChecking;
        private string _unlockError = "";
        private string _unlockSignature = "";
        private int _selectedGroupIndex = -1;
        private ProfileViewModel _selectedProfile;

        private string _logText = "";
        private string _backendStatusText = "正在启动后台宿主…";
        private string _backendStatusDetailText = "等待 Win32 宿主与 Mihomo 内核就绪";
        private string _coreVersionText = "Mihomo";
        private string _controllerAddress = "127.0.0.1:19090";
        private string _activeProfileName = "未导入配置";
        private string _uploadTotalText = "0 B";
        private string _downloadTotalText = "0 B";
        private string _connectionCountText = "0";
        private string _ruleCountText = "0";
        private string _rulesSummaryText = "暂无规则";
        private string _selectedGroupNowText = "—";
        private string _selectedGroupTypeText = "—";
        private string _nodeCountText = "0";
        private bool _isBackendRunning;

        private string _mixedPortText = "17890";
        private int _logLevelIndex = 1;
        private string _testUrl = "http://www.gstatic.com/generate_204";
        private string _systemProxyBypass =
            "<local>;localhost;127.*;10.*;172.16.*;172.17.*;172.18.*;172.19.*;172.20.*;172.21.*;172.22.*;172.23.*;172.24.*;172.25.*;172.26.*;172.27.*;172.28.*;172.29.*;172.30.*;172.31.*;192.168.*";
        private bool _allowLan;
        private bool _ipv6;
        private bool _unifiedDelay = true;
        private bool _tunEnabled;
        private int _tunStackIndex;
        private DateTime _settingsAppliedUntilUtc = DateTime.MinValue;
        private string _uploadSpeedText = "0 B/s";
        private string _downloadSpeedText = "0 B/s";
        private string _memoryUsageText = "—";
        private readonly List<double> _uploadHistory = new List<double>();
        private readonly List<double> _downloadHistory = new List<double>();
        private DateTime _lastTrafficSampleAt = DateTime.MinValue;

        // 首页信息卡（IP 信息 / Clash 信息 / 系统信息）
        private string _ipAddress = "";
        private bool _ipRevealed;
        private string _ipCountry = "—";
        private string _ipCountryCode = "··";
        private string _ipService = "—";
        private string _ipOrg = "—";
        private string _ipLocation = "—";
        private string _ipAsn = "—";
        private string _ipTimezone = "—";
        private string _ipCoords = "";
        private string _ipFooter = "等待获取 IP 信息…";
        private string _ipRefresh = "自动刷新: —";
        private string _coreDisplayVersion = "Mihomo";
        private string _systemProxyAddress = "127.0.0.1:17890";
        private string _clashMixedPort = "17890";
        private string _uptimeText = "0:00:00";
        private string _osInfoText = "—";
        private string _runModeText = "—";
        private bool _autostartEnabled;
        private string _appVersionShort = "v1.10.4";

        // 首页“IP 纯净度检测”（本地多源评估，口径参考 cleanip.io/scoring）
        private readonly ObservableCollection<PurityFactorViewModel> _purityFactors = new ObservableCollection<PurityFactorViewModel>();
        private string _purityFactorsSignature = "";
        private int _purityScore;
        private string _purityScoreText = "—";
        private string _purityGradeText = "—";
        private string _puritySummaryText = "等待检测";
        private string _purityEndpointText = "";
        private string _purityLocationText = "";
        private string _purityCoverageText = "";
        private string _purityCheckedText = "";
        private static readonly SolidColorBrush PurityGoodBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x4C, 0xD0, 0x8A));
        private static readonly SolidColorBrush PurityWarnBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xE8, 0xA3, 0x3D));
        private static readonly SolidColorBrush PurityBadBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xFF, 0x5D, 0x5D));
        private static readonly SolidColorBrush PurityInfoBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x8F, 0x9B, 0xB0));

        public MainViewModel(IClashBackend backend = null)
        {
            _backend = backend ?? new ClashBackendBridge();
            Nodes = new ObservableCollection<ProxyNodeViewModel>();
            Groups = new ObservableCollection<string>();
            Profiles = new ObservableCollection<ProfileViewModel>();
            Connections = new ObservableCollection<ConnectionViewModel>();
            Rules = new ObservableCollection<RuleViewModel>();
            UnlockItems = new ObservableCollection<UnlockItemViewModel>();
            foreach (var def in UnlockItemViewModel.Defaults)
            {
                UnlockItems.Add(new UnlockItemViewModel(def.Key, def.Name));
            }
            AppendUiLog("UWP 前端已启动，正在连接 Win32 后台宿主与 Mihomo 内核…");
        }

        // ------------------------- 集合 -------------------------
        public ObservableCollection<ProxyNodeViewModel> Nodes { get; }
        public ObservableCollection<string> Groups { get; }
        public ObservableCollection<ProfileViewModel> Profiles { get; }
        public ObservableCollection<ConnectionViewModel> Connections { get; }
        public ObservableCollection<RuleViewModel> Rules { get; }
        public ObservableCollection<UnlockItemViewModel> UnlockItems { get; }

        // ------------------------- 运行状态 -------------------------
        public string BackendStatusText { get => _backendStatusText; private set => SetField(ref _backendStatusText, value); }
        public string BackendStatusDetailText { get => _backendStatusDetailText; private set => SetField(ref _backendStatusDetailText, value); }
        public string CoreVersionText { get => _coreVersionText; private set => SetField(ref _coreVersionText, value); }
        public string ControllerAddress { get => _controllerAddress; private set => SetField(ref _controllerAddress, value); }
        public string ActiveProfileName { get => _activeProfileName; private set => SetField(ref _activeProfileName, value); }
        public string UploadTotalText { get => _uploadTotalText; private set => SetField(ref _uploadTotalText, value); }
        public string DownloadTotalText { get => _downloadTotalText; private set => SetField(ref _downloadTotalText, value); }
        public string UploadSpeedText { get => _uploadSpeedText; private set => SetField(ref _uploadSpeedText, value); }
        public string DownloadSpeedText { get => _downloadSpeedText; private set => SetField(ref _downloadSpeedText, value); }
        public string MemoryUsageText { get => _memoryUsageText; private set => SetField(ref _memoryUsageText, value); }
        public string ConnectionCountText { get => _connectionCountText; private set => SetField(ref _connectionCountText, value); }
        public string RuleCountText { get => _ruleCountText; private set => SetField(ref _ruleCountText, value); }
        public string RulesSummaryText { get => _rulesSummaryText; private set => SetField(ref _rulesSummaryText, value); }
        public string SelectedGroupNowText { get => _selectedGroupNowText; private set => SetField(ref _selectedGroupNowText, value); }
        public string SelectedGroupTypeText { get => _selectedGroupTypeText; private set => SetField(ref _selectedGroupTypeText, value); }
        public string SelectedGroupNameText => (_selectedGroupIndex >= 0 && _selectedGroupIndex < Groups.Count)
            ? Groups[_selectedGroupIndex]
            : "—";
        public string NodeCountText { get => _nodeCountText; private set => SetField(ref _nodeCountText, value); }
        public bool IsBackendRunning { get => _isBackendRunning; private set => SetField(ref _isBackendRunning, value); }

        // ------------------------- 首页信息卡 -------------------------
        public string IpAddressText => string.IsNullOrEmpty(_ipAddress) ? "—" : (_ipRevealed ? _ipAddress : "••••••••••••");
        public string IpEyeGlyph => _ipRevealed ? "\uED1A" : "\uE890";
        public string IpEyeLabel => _ipRevealed ? "隐藏 IP" : "显示 IP";
        // 屏幕阅读器可读名称：界面上的“••••••”或单独数字对读屏器不友好，这里给出带上下文的完整描述。
        public string IpAddressAccessibleText
        {
            get
            {
                if (string.IsNullOrEmpty(_ipAddress)) return "出口 IP 地址：尚未获取";
                return _ipRevealed
                    ? "出口 IP 地址：" + _ipAddress
                    : "出口 IP 地址已隐藏，按“显示 IP”按钮可朗读具体地址";
            }
        }
        public string IpCountryCodeAccessibleText
        {
            get
            {
                var code = _ipCountryCode ?? "";
                return (code.Length == 0 || code == "··") ? "国家或地区代码：未知" : "国家或地区代码：" + code;
            }
        }
        public string IpCountryText { get => _ipCountry; private set => SetField(ref _ipCountry, value); }
        public string IpCountryCodeText
        {
            get => _ipCountryCode;
            private set
            {
                if (_ipCountryCode == value) return;
                _ipCountryCode = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IpCountryCodeAccessibleText));
            }
        }
        public string IpServiceText { get => _ipService; private set => SetField(ref _ipService, value); }
        public string IpOrgText { get => _ipOrg; private set => SetField(ref _ipOrg, value); }
        public string IpLocationText { get => _ipLocation; private set => SetField(ref _ipLocation, value); }
        public string IpAsnText { get => _ipAsn; private set => SetField(ref _ipAsn, value); }
        public string IpTimezoneText { get => _ipTimezone; private set => SetField(ref _ipTimezone, value); }
        public string IpCoordsText { get => _ipCoords; private set => SetField(ref _ipCoords, value); }
        public string IpFooterText { get => _ipFooter; private set => SetField(ref _ipFooter, value); }
        public string IpRefreshText { get => _ipRefresh; private set => SetField(ref _ipRefresh, value); }
        public string CoreDisplayVersionText { get => _coreDisplayVersion; private set => SetField(ref _coreDisplayVersion, value); }
        public string SystemProxyAddressText { get => _systemProxyAddress; private set => SetField(ref _systemProxyAddress, value); }
        public string ClashMixedPortText { get => _clashMixedPort; private set => SetField(ref _clashMixedPort, value); }
        public string UptimeText { get => _uptimeText; private set => SetField(ref _uptimeText, value); }
        public string OsInfoText { get => _osInfoText; private set => SetField(ref _osInfoText, value); }
        public string RunModeText { get => _runModeText; private set => SetField(ref _runModeText, value); }
        public string AppVersionShortText { get => _appVersionShort; private set => SetField(ref _appVersionShort, value); }
        public bool AutostartEnabled
        {
            get => _autostartEnabled;
            private set
            {
                if (_autostartEnabled == value) return;
                _autostartEnabled = value;
                OnPropertyChanged();
            }
        }

        // ------------------------- 首页 IP 纯净度检测 -------------------------
        public ObservableCollection<PurityFactorViewModel> PurityFactors => _purityFactors;
        public string PurityScoreText
        {
            get => _purityScoreText;
            private set
            {
                if (_purityScoreText == value) return;
                _purityScoreText = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PurityScoreAccessibleText));
            }
        }
        public string PurityGradeText
        {
            get => _purityGradeText;
            private set
            {
                if (_purityGradeText == value) return;
                _purityGradeText = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PurityGradeAccessibleText));
            }
        }
        public string PurityScoreAccessibleText => (string.IsNullOrEmpty(_purityScoreText) || _purityScoreText == "—")
            ? "纯净度评分：暂无（证据不足）"
            : "纯净度评分：" + _purityScoreText + " 分";
        public string PurityGradeAccessibleText => (string.IsNullOrEmpty(_purityGradeText) || _purityGradeText == "—")
            ? "纯净度等级：暂无"
            : "纯净度等级：" + _purityGradeText;
        public string PuritySummaryText { get => _puritySummaryText; private set => SetField(ref _puritySummaryText, value); }
        public string PurityEndpointText { get => _purityEndpointText; private set => SetField(ref _purityEndpointText, value); }
        public string PurityLocationText { get => _purityLocationText; private set => SetField(ref _purityLocationText, value); }
        public string PurityCoverageText { get => _purityCoverageText; private set => SetField(ref _purityCoverageText, value); }
        public string PurityCheckedText { get => _purityCheckedText; private set => SetField(ref _purityCheckedText, value); }
        public SolidColorBrush PurityScoreBrush => _purityScore >= 81 ? PurityGoodBrush : (_purityScore >= 46 ? PurityWarnBrush : PurityBadBrush);

        public Visibility NodesEmptyVisibility => Nodes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ProfilesEmptyVisibility => Profiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ConnectionsEmptyVisibility => Connections.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility RulesEmptyVisibility => Rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        public string ActiveModeName
        {
            get
            {
                switch (_selectedModeIndex)
                {
                    case 1: return "Global";
                    case 2: return "Direct";
                    default: return "Rule";
                }
            }
        }
        public bool IsRuleMode => _selectedModeIndex == 0;
        public bool IsGlobalMode => _selectedModeIndex == 1;
        public bool IsDirectMode => _selectedModeIndex == 2;
        public string ModeSummaryText => "当前模式：" + ActiveModeName;

        public string SystemProxyStateText => SystemProxyEnabled ? "已开启" : "已关闭";
        public string SystemProxySummaryText => "系统代理：" + SystemProxyStateText;

        public int SelectedModeIndex => _selectedModeIndex;
        public int SelectedGroupIndex => _selectedGroupIndex;

        public bool SystemProxyEnabled
        {
            get => _systemProxyEnabled;
            private set
            {
                if (_systemProxyEnabled == value) return;
                _systemProxyEnabled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SystemProxyStateText));
                OnPropertyChanged(nameof(SystemProxySummaryText));
            }
        }

        public ProfileViewModel SelectedProfile
        {
            get => _selectedProfile;
            private set
            {
                if (ReferenceEquals(_selectedProfile, value)) return;
                _selectedProfile = value;
                OnPropertyChanged();
            }
        }

        // ------------------------- 日志 / 设置 -------------------------
        public string LogText
        {
            get => _logText;
            private set
            {
                if (_logText == value) return;
                _logText = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasLogs));
            }
        }
        public bool HasLogs => !string.IsNullOrEmpty(_logText);

        public string MixedPortText
        {
            get => _mixedPortText;
            set
            {
                if (_mixedPortText == value) return;
                _mixedPortText = value ?? "";
                OnPropertyChanged();
                MarkSettingsDirty();
            }
        }

        public int LogLevelIndex
        {
            get => _logLevelIndex;
            set
            {
                if (value < 0 || value > 4 || _logLevelIndex == value) return;
                _logLevelIndex = value;
                OnPropertyChanged();
                MarkSettingsDirty();
            }
        }

        public string TestUrl
        {
            get => _testUrl;
            set
            {
                if (_testUrl == value) return;
                _testUrl = value ?? "";
                OnPropertyChanged();
                MarkSettingsDirty();
            }
        }

        public string SystemProxyBypass
        {
            get => _systemProxyBypass;
            set
            {
                if (_systemProxyBypass == value) return;
                _systemProxyBypass = value ?? "";
                OnPropertyChanged();
                MarkSettingsDirty();
            }
        }

        public bool AllowLan
        {
            get => _allowLan;
            set
            {
                if (_allowLan == value) return;
                _allowLan = value;
                OnPropertyChanged();
                MarkSettingsDirty();
            }
        }

        public bool Ipv6
        {
            get => _ipv6;
            set
            {
                if (_ipv6 == value) return;
                _ipv6 = value;
                OnPropertyChanged();
                MarkSettingsDirty();
            }
        }

        public bool UnifiedDelay
        {
            get => _unifiedDelay;
            set
            {
                if (_unifiedDelay == value) return;
                _unifiedDelay = value;
                OnPropertyChanged();
                MarkSettingsDirty();
            }
        }

        /// <summary>TUN 模式开关：由 mihomo 创建虚拟网卡接管整机流量，需要管理员权限。</summary>
        public bool TunEnabled
        {
            get => _tunEnabled;
            set
            {
                if (_tunEnabled == value) return;
                _tunEnabled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(TunSummaryText));
                MarkSettingsDirty();
            }
        }

        /// <summary>0 = gVisor，1 = System，2 = Mixed。</summary>
        public int TunStackIndex
        {
            get => _tunStackIndex;
            set
            {
                if (value < 0 || value > 2 || _tunStackIndex == value) return;
                _tunStackIndex = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(TunSummaryText));
                MarkSettingsDirty();
            }
        }

        public string TunSummaryText
        {
            get
            {
                if (!_tunEnabled) return "已关闭";
                var stack = TunStackName(_tunStackIndex);
                if (_tunPhase == "error" && !string.IsNullOrEmpty(_tunError))
                {
                    return "启动失败：" + _tunError;
                }
                if (_tunPhase == "waiting" || _tunPhase == "starting" || _tunPhase == "recovering" || _tunPhase == "elevating")
                {
                    return "正在启动（" + stack + "）…";
                }
                return "已启用（" + stack + "）";
            }
        }

        private static string TunStackName(int index) => index == 1 ? "system" : index == 2 ? "mixed" : "gvisor";
        private static string TunStackFromIndex(int index) => TunStackName(index);
        private static int TunStackToIndex(string stack) => stack == "system" ? 1 : stack == "mixed" ? 2 : 0;

        // ------------------------- 启动与轮询 -------------------------

        public async Task StartAsync()
        {
            if (_started) return;
            _started = true;
            await LaunchBackendAsync();
            _ = PollLoopAsync();
        }

        private async Task LaunchBackendAsync()
        {
            try
            {
                // 用户从小托盘“退出”后重新打开主界面时，先清掉 stop.flag 再拉起后台。
                try
                {
                    var stopFlag = Path.Combine(_backend.StateDirectory, "stop.flag");
                    if (File.Exists(stopFlag))
                    {
                        File.Delete(stopFlag);
                    }
                }
                catch
                {
                }

                await _backend.StartAsync();
            }
            catch (Exception ex)
            {
                AppendUiLog("启动 Win32 后台宿主失败：" + ex.Message);
            }
        }

        private async Task PollLoopAsync()
        {
            while (true)
            {
                try
                {
                    await _backend.WriteHeartbeatAsync();

                    // 后台退出、被结束后，由 UWP 自动重新拉起（同一时刻最多每 3 秒一次）。
                    // 但若用户是从托盘菜单明确“退出”，后台会写 stop.flag，此时不再自动拉起。
                    bool userStopped = false;
                    try
                    {
                        userStopped = File.Exists(Path.Combine(_backend.StateDirectory, "stop.flag"));
                    }
                    catch
                    {
                    }

                    var lastWrite = _backend.GetStateLastWriteTimeUtc();
                    bool stale = !lastWrite.HasValue || (DateTime.UtcNow - lastWrite.Value) > TimeSpan.FromSeconds(3);
                    if (stale && !userStopped && DateTime.UtcNow > _nextLaunchUtc)
                    {
                        _nextLaunchUtc = DateTime.UtcNow.AddSeconds(3);
                        await LaunchBackendAsync();
                    }

                    var json = await _backend.ReadStateJsonAsync();
                    if (json != null && BackendState.TryParse(json, out var state))
                    {
                        ApplyState(state);
                    }
                }
                catch (Exception ex)
                {
                    AppendUiLog("后台轮询异常：" + ex.Message);
                }

                await Task.Delay(550);
            }
        }

        private void ApplyState(BackendState state)
        {
            _applyingState = true;
            try
            {
                IsBackendRunning = state.Status == "running";
                BackendStatusText = state.Status == "running" ? "内核运行中"
                    : state.Status == "starting" ? "内核启动中…"
                    : state.Status == "error" ? "内核异常"
                    : "内核已停止";
                BackendStatusDetailText = !string.IsNullOrEmpty(state.Error)
                    ? state.Error
                    : state.Status == "running"
                        ? "控制器 " + state.Controller + (state.CorePid > 0 ? " · PID " + state.CorePid : "") + (state.BackendElevated ? " · 管理员" : "")
                        : "等待 Mihomo 内核就绪";
                CoreVersionText = string.IsNullOrEmpty(state.CoreVersion) ? "—" : state.CoreVersion;
                ControllerAddress = string.IsNullOrEmpty(state.Controller) ? "—" : state.Controller;
                ActiveProfileName = state.Profiles.FirstOrDefault(p => p.Selected)?.Name
                    ?? "未导入配置（直连基线）";

                UploadTotalText = FormatBytes(state.UploadTotal);
                DownloadTotalText = FormatBytes(state.DownloadTotal);
                UpdateTrafficMetrics(state);
                ConnectionCountText = state.ConnectionCount.ToString(CultureInfo.InvariantCulture);
                RuleCountText = state.RuleCount.ToString(CultureInfo.InvariantCulture);
                RulesSummaryText = state.Rules.Count < state.RuleCount
                    ? "显示前 " + state.Rules.Count + " 条，共 " + state.RuleCount + " 条"
                    : "共 " + state.RuleCount + " 条规则";

                ApplyMode(state);
                ApplySystemProxy(state);
                ApplyGroupsAndNodes(state);
                ApplyProfiles(state);
                ApplyRules(state);
                ApplyConnections(state);
                ApplySettingsFields(state);
                ApplyQuickTools(state);
                ApplyTunStatus(state);
                ApplyLogs(state);
                ApplyInfoCards(state);
                ApplyPurity(state);
                ApplyUnlock(state);
                ApplyNodeCheck(state);
            }
            finally
            {
                _applyingState = false;
            }
        }

        private void ApplyMode(BackendState state)
        {
            int stateIndex = IndexFromMode(state.Mode);
            if (_pendingMode != null)
            {
                bool stateMatches = stateIndex == IndexFromMode(_pendingMode);
                if (stateMatches || DateTime.UtcNow > _pendingModeUntil)
                {
                    _pendingMode = null;
                    SetModeIndex(stateIndex);
                }
            }
            else
            {
                SetModeIndex(stateIndex);
            }
        }

        private void ApplySystemProxy(BackendState state)
        {
            if (DateTime.UtcNow <= _pendingSystemProxyUntil && state.SystemProxyEnabled != _pendingSystemProxyValue)
            {
                return;
            }

            _pendingSystemProxyUntil = DateTime.MinValue;
            SetSystemProxyValue(state.SystemProxyEnabled);
        }

        private void ApplyGroupsAndNodes(BackendState state)
        {
            var newGroupsSig = string.Join("\u001f", state.Groups.Select(g => g.Name));
            if (newGroupsSig != _groupsSignature)
            {
                _groupsSignature = newGroupsSig;
                Groups.Clear();
                foreach (var g in state.Groups)
                {
                    Groups.Add(string.IsNullOrEmpty(g.Name) ? "未命名策略组" : g.Name);
                }
                OnPropertyChanged(nameof(SelectedGroupNameText));
            }

            // 决定当前展示的代理组：优先使用 UI 刚选择、尚未在后端状态中落定的组。
            string targetGroup = state.SelectedGroup;
            if (_pendingGroup != null)
            {
                bool exists = state.Groups.Any(g => g.Name == _pendingGroup);
                if (!exists || DateTime.UtcNow > _pendingGroupUntil)
                {
                    _pendingGroup = null;
                }
                else if (state.SelectedGroup != _pendingGroup)
                {
                    targetGroup = _pendingGroup;
                }
                else
                {
                    _pendingGroup = null;
                }
            }

            var group = state.Groups.FirstOrDefault(g => g.Name == targetGroup)
                ?? state.Groups.FirstOrDefault(g => g.Name != "GLOBAL")
                ?? state.Groups.FirstOrDefault();
            if (group == null)
            {
                _selectedGroupName = "";
                _selectedGroupSelectable = false;
                SetSelectedGroupIndex(-1);
                SelectedGroupNowText = "—";
                SelectedGroupTypeText = "—";
                NodeCountText = "0";
                if (Nodes.Count > 0 || _nodesSignature != "")
                {
                    _nodesSignature = "";
                    Nodes.Clear();
                    OnPropertyChanged(nameof(NodesEmptyVisibility));
                }
                return;
            }

            _selectedGroupName = group.Name;
            _selectedGroupSelectable = group.Selectable;
            int groupIndex = state.Groups.FindIndex(g => g.Name == group.Name);
            SetSelectedGroupIndex(groupIndex);

            // 节点切换的乐观覆盖：命令尚未落定时先按用户点击显示当前节点。
            string currentName = group.Now;
            if (_pendingProxy != null)
            {
                if (_pendingProxyGroup != group.Name || DateTime.UtcNow > _pendingProxyUntil)
                {
                    _pendingProxy = null;
                }
                else if (group.Now == _pendingProxy)
                {
                    _pendingProxy = null;
                }
                else if (group.Members.Any(m => m.Name == _pendingProxy))
                {
                    currentName = _pendingProxy;
                }
                else
                {
                    _pendingProxy = null;
                }
            }

            SelectedGroupNowText = string.IsNullOrEmpty(currentName) ? "—" : currentName;
            SelectedGroupTypeText = group.Type + (group.Selectable ? " · 可手动选择" : " · 自动策略");
            NodeCountText = group.Members.Count.ToString(CultureInfo.InvariantCulture);

            var signatureBuilder = new System.Text.StringBuilder();
            signatureBuilder.Append(group.Name).Append('\u001f').Append(currentName).Append('\u001f').Append(group.Selectable);
            foreach (var m in group.Members)
            {
                signatureBuilder.Append('\u001e').Append(m.Name).Append('\u001f').Append(m.Type)
                    .Append('\u001f').Append(m.Latency).Append('\u001f').Append(m.Alive ? '1' : '0');
            }
            var newSignature = signatureBuilder.ToString();

            if (newSignature == _nodesSignature)
            {
                return;
            }

            _nodesSignature = newSignature;
            var newNodes = new List<ProxyNodeViewModel>();
            foreach (var m in group.Members)
            {
                newNodes.Add(new ProxyNodeViewModel(
                    m.Name,
                    m.Type,
                    m.Latency,
                    string.Equals(m.Name, currentName, StringComparison.Ordinal),
                    group.Selectable,
                    m.Alive));
            }

            Nodes.Clear();
            foreach (var n in newNodes)
            {
                Nodes.Add(n);
            }
            OnPropertyChanged(nameof(NodesEmptyVisibility));
        }

        private void ApplyProfiles(BackendState state)
        {
            var signature = string.Join("\u001e", state.Profiles.Select(p =>
                p.Id + "\u001f" + p.Name + "\u001f" + p.Type + "\u001f" + p.Host + "\u001f" + p.Updated + "\u001f" + p.Size + "\u001f" + p.Selected));
            if (signature != _profilesSignature)
            {
                _profilesSignature = signature;
                string keepId = _selectedProfile?.Id;
                var items = new List<ProfileViewModel>();
                foreach (var p in state.Profiles)
                {
                    bool isRemote = string.Equals(p.Type, "remote", StringComparison.OrdinalIgnoreCase);
                    string updatedText = FormatUpdated(p.Updated);
                    string typeText = isRemote ? "远程订阅" : "本地配置";
                    string hostText = isRemote ? (string.IsNullOrEmpty(p.Host) ? "远程" : p.Host) : "本地文件";
                    items.Add(new ProfileViewModel
                    {
                        Id = p.Id,
                        Name = p.Name,
                        Host = p.Host,
                        Type = p.Type,
                        TypeText = typeText,
                        UpdatedText = updatedText,
                        SizeText = FormatBytes(p.Size),
                        IsSelected = p.Selected,
                        Subtitle = typeText + " · " + hostText + " · " + updatedText + " · " + FormatBytes(p.Size)
                    });
                }

                Profiles.Clear();
                foreach (var item in items)
                {
                    Profiles.Add(item);
                }
                OnPropertyChanged(nameof(ProfilesEmptyVisibility));

                ProfileViewModel chosen = null;
                if (!string.IsNullOrEmpty(keepId))
                {
                    chosen = items.FirstOrDefault(p => p.Id == keepId);
                }
                if (chosen == null)
                {
                    chosen = items.FirstOrDefault(p => p.IsSelected) ?? items.FirstOrDefault();
                }
                SelectedProfile = chosen;
            }
            else if (SelectedProfile != null && !Profiles.Contains(SelectedProfile))
            {
                SelectedProfile = Profiles.FirstOrDefault(p => p.Id == SelectedProfile.Id) ?? Profiles.FirstOrDefault();
            }
        }

        private void ApplyRules(BackendState state)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var r in state.Rules)
            {
                sb.Append(r.Type).Append('\u001f').Append(r.Payload).Append('\u001f').Append(r.Proxy).Append('\u001e');
            }
            var signature = sb.ToString();
            if (signature == _rulesSignature) return;
            _rulesSignature = signature;
            Rules.Clear();
            foreach (var r in state.Rules)
            {
                var payload = string.IsNullOrEmpty(r.Payload) ? "(无匹配内容)" : r.Payload;
                Rules.Add(new RuleViewModel
                {
                    Name = payload,
                    Type = r.Type,
                    Payload = r.Payload,
                    Proxy = r.Proxy,
                    Subtitle = r.Type + " → " + r.Proxy
                });
            }
            OnPropertyChanged(nameof(RulesEmptyVisibility));
        }

        private void ApplyConnections(BackendState state)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in state.Connections)
            {
                sb.Append(c.Name).Append('\u001f').Append(c.Subtitle).Append('\u001f').Append(c.Detail).Append('\u001e');
            }
            var signature = sb.ToString();
            if (signature == _connectionsSignature) return;
            _connectionsSignature = signature;
            Connections.Clear();
            foreach (var c in state.Connections)
            {
                Connections.Add(new ConnectionViewModel { Name = c.Name, Subtitle = c.Subtitle, Detail = c.Detail });
            }
            OnPropertyChanged(nameof(ConnectionsEmptyVisibility));
        }

        private void ApplySettingsFields(BackendState state)
        {
            if (_settingsDirty || DateTime.UtcNow < _settingsAppliedUntilUtc) return;
            MixedPortText = state.MixedPort.ToString(CultureInfo.InvariantCulture);
            LogLevelIndex = LogLevelToIndex(state.LogLevel);
            TestUrl = state.TestUrl;
            AllowLan = state.AllowLan;
            Ipv6 = state.Ipv6;
            UnifiedDelay = state.UnifiedDelay;
            SystemProxyBypass = state.SystemProxyBypass;
            TunEnabled = state.TunEnabled;
            TunStackIndex = TunStackToIndex(state.TunStack);
        }

        private void ApplyQuickTools(BackendState state)
        {
            var noticeDismissed = state.QuickToolsNoticeDismissed || _quickToolsNoticeDismissRequested;
            if (_quickToolsNoticeDismissed != noticeDismissed)
            {
                _quickToolsNoticeDismissed = noticeDismissed;
                OnPropertyChanged(nameof(QuickToolsNoticeDismissed));
            }
            if (_quickToolsHidden != state.QuickToolsHidden)
            {
                _quickToolsHidden = state.QuickToolsHidden;
                OnPropertyChanged(nameof(QuickToolsVisibility));
            }
        }

        private void ApplyTunStatus(BackendState state)
        {
            var phase = state.TunPhase ?? "";
            var error = state.TunError ?? "";
            if (_tunPhase == phase && _tunError == error) return;
            _tunPhase = phase;
            _tunError = error;
            OnPropertyChanged(nameof(TunSummaryText));
        }

        private void ApplyUnlock(BackendState state)
        {
            var unlock = state.Unlock;
            var sb = new System.Text.StringBuilder();
            sb.Append(unlock.Checking ? '1' : '0').Append('|').Append(state.Status).Append('|').Append(unlock.Error ?? "").Append('\u001f');
            foreach (var it in unlock.Items)
            {
                sb.Append(it.Key).Append('\u001e').Append(it.Status ?? "").Append('\u001e').Append(it.Region ?? "").Append('\u001e').Append(it.Detail ?? "").Append('\u001e').Append(it.CheckedAt ?? "").Append('\u001d');
            }
            var signature = sb.ToString();
            if (signature == _unlockSignature) return;
            _unlockSignature = signature;

            _unlockChecking = unlock.Checking;
            _unlockError = unlock.Error ?? "";
            OnPropertyChanged(nameof(UnlockTestAllText));
            OnPropertyChanged(nameof(UnlockCanTestAll));
            OnPropertyChanged(nameof(UnlockErrorText));
            OnPropertyChanged(nameof(UnlockErrorVisibility));

            var canTest = state.Status == "running" && !unlock.Checking;
            foreach (var source in unlock.Items)
            {
                UnlockItemViewModel item = null;
                foreach (var existing in UnlockItems)
                {
                    if (existing.Key == source.Key)
                    {
                        item = existing;
                        break;
                    }
                }
                if (item == null)
                {
                    item = new UnlockItemViewModel(source.Key, source.Name);
                    UnlockItems.Add(item);
                }
                item.UpdateFrom(source, canTest);
            }
            foreach (var item in UnlockItems)
            {
                item.SetTestEnabled(canTest);
            }
        }

        private void ApplyNodeCheck(BackendState state)
        {
            var nc = state.NodeCheck;
            if (!_nodeCheckDirty)
            {
                if (_nodeCheckEnabled != nc.Enabled)
                {
                    _nodeCheckEnabled = nc.Enabled;
                    OnPropertyChanged(nameof(NodeCheckEnabled));
                }
                var interval = nc.IntervalMinutes > 0 ? nc.IntervalMinutes : 10;
                var intervalText = interval.ToString(CultureInfo.InvariantCulture);
                if (_nodeCheckIntervalText != intervalText)
                {
                    _nodeCheckIntervalText = intervalText;
                    OnPropertyChanged(nameof(NodeCheckIntervalText));
                }
                var snooze = nc.SnoozeMinutes > 0 ? nc.SnoozeMinutes : 30;
                var snoozeText = snooze.ToString(CultureInfo.InvariantCulture);
                if (_nodeCheckSnoozeText != snoozeText)
                {
                    _nodeCheckSnoozeText = snoozeText;
                    OnPropertyChanged(nameof(NodeCheckSnoozeText));
                }
                var url = nc.Url ?? "";
                if (_nodeCheckUrl != url)
                {
                    _nodeCheckUrl = url;
                    OnPropertyChanged(nameof(NodeCheckUrl));
                }
            }

            string summary;
            if (nc.State == "checking")
            {
                summary = string.IsNullOrEmpty(nc.Message) ? "正在巡检全部节点…" : nc.Message;
            }
            else if (nc.State == "idle")
            {
                summary = nc.Enabled ? "等待首次巡检…" : "未启用定时巡检";
            }
            else if (string.IsNullOrEmpty(nc.Message))
            {
                summary = "等待首次巡检…";
            }
            else
            {
                summary = (string.IsNullOrEmpty(nc.LastCheckAt) ? "" : "上次巡检 " + nc.LastCheckAt + "：") + nc.Message;
            }
            NodeCheckSummaryText = summary;
        }

        private void ApplyLogs(BackendState state)
        {
            if (DateTime.UtcNow < _ignoreLogsUntilUtc) return;
            var lines = new List<string>();
            foreach (var l in state.Logs)
            {
                lines.Add("[" + l.Time + "] [" + (l.Level ?? "info").ToUpperInvariant() + "] " + l.Message);
            }
            var signature = string.Join("\n", lines);
            if (signature == _backendLogsSignature) return;
            _backendLogsSignature = signature;
            _backendLogLines = lines;
            RebuildLogText();
        }

        private void ApplyInfoCards(BackendState state)
        {
            // ---- IP 信息（默认打码，点眼睛才显示；只展示经内核出站的查询结果）----
            var ip = state.Ip;
            var ipState = ip.State ?? "idle";
            bool hasData = !string.IsNullOrEmpty(ip.Ip);
            if (hasData)
            {
                if (_ipAddress != ip.Ip)
                {
                    _ipAddress = ip.Ip;
                    OnPropertyChanged(nameof(IpAddressText));
                    OnPropertyChanged(nameof(IpAddressAccessibleText));
                }
                IpCountryText = string.IsNullOrEmpty(ip.Country) ? "—" : ip.Country;
                IpCountryCodeText = string.IsNullOrEmpty(ip.CountryCode) ? "··" : ip.CountryCode.ToUpperInvariant();
                IpServiceText = string.IsNullOrEmpty(ip.Isp) ? "—" : ip.Isp;
                IpOrgText = string.IsNullOrEmpty(ip.Org) ? "—" : ip.Org;
                var location = string.Join(", ", new[] { ip.City, ip.Region }.Where(s => !string.IsNullOrEmpty(s)));
                IpLocationText = location.Length == 0 ? (string.IsNullOrEmpty(ip.Country) ? "—" : ip.Country) : location;
                IpAsnText = string.IsNullOrEmpty(ip.Asn) ? "—" : ip.Asn;
                IpTimezoneText = string.IsNullOrEmpty(ip.Timezone) ? "—" : ip.Timezone;
                IpCoordsText = string.IsNullOrEmpty(ip.CountryCode)
                    ? ""
                    : ip.CountryCode.ToUpperInvariant() + ", "
                        + ip.Longitude.ToString("0.00", CultureInfo.InvariantCulture) + ", "
                        + ip.Latitude.ToString("0.00", CultureInfo.InvariantCulture);
                var via = ip.Via == "mihomo" ? "经 Mihomo 出站" : ip.Via == "direct" ? "本机直连获取" : "";
                IpFooterText = (string.IsNullOrEmpty(ip.Updated) ? "" : ip.Updated + " 更新") + (via.Length > 0 ? " · " + via : "");
            }
            else
            {
                if (_ipAddress.Length > 0)
                {
                    _ipAddress = "";
                    OnPropertyChanged(nameof(IpAddressText));
                    OnPropertyChanged(nameof(IpAddressAccessibleText));
                }
                IpFooterText = ipState == "loading"
                    ? "正在获取 IP 信息…"
                    : (ipState == "error" && !string.IsNullOrEmpty(ip.Error) ? ip.Error : "等待获取 IP 信息…");
            }

            if (ipState == "error" && !string.IsNullOrEmpty(ip.Error))
            {
                IpFooterText = ip.Error;
            }

            IpRefreshText = state.Status == "running"
                ? "自动刷新: " + Math.Max(0, ip.AutoRefreshIn) + "s"
                : "自动刷新: —";

            // ---- Clash 信息 ----
            CoreDisplayVersionText = FormatCoreDisplayVersion(state.CoreVersion);
            SystemProxyAddressText = "127.0.0.1:" + state.MixedPort.ToString(CultureInfo.InvariantCulture);
            ClashMixedPortText = state.MixedPort.ToString(CultureInfo.InvariantCulture);
            var up = Math.Max(0, state.UptimeSeconds);
            UptimeText = (up / 3600).ToString(CultureInfo.InvariantCulture) + ":"
                + ((up % 3600) / 60).ToString("00", CultureInfo.InvariantCulture) + ":"
                + (up % 60).ToString("00", CultureInfo.InvariantCulture);

            // ---- 系统信息 ----
            var sys = state.System;
            var osName = string.IsNullOrEmpty(sys.OsName) ? "Windows" : sys.OsName;
            OsInfoText = string.IsNullOrEmpty(sys.OsBuild) ? osName : osName + " · " + sys.OsBuild;
            RunModeText = sys.Elevated ? "管理员模式" : "标准模式";
            AutostartEnabled = sys.Autostart;
                AppVersionShortText = string.IsNullOrEmpty(sys.AppVersion) ? "v1.10.4" : "v" + sys.AppVersion;
        }

        private static string FormatCoreDisplayVersion(string raw)
        {
            var version = (raw ?? "").Trim();
            if (version.Length == 0) return "—";
            if (version.StartsWith("Mihomo ", StringComparison.OrdinalIgnoreCase))
            {
                var rest = version.Substring("Mihomo ".Length).Trim();
                return rest.Length == 0 ? "Mihomo" : rest + " Mihomo";
            }
            return version;
        }

        private void ApplyPurity(BackendState state)
        {
            var p = state.Purity;
            var sig = string.Join("\u001f", p.Factors.Select(i => i.Id + ":" + i.Status + ":" + i.Label + ":" + i.Detail + ":" + i.Delta));
            if (sig != _purityFactorsSignature)
            {
                _purityFactorsSignature = sig;
                _purityFactors.Clear();
                foreach (var f in p.Factors)
                {
                    _purityFactors.Add(new PurityFactorViewModel
                    {
                        Label = f.Label,
                        Detail = f.Detail,
                        DeltaText = f.Delta < 0 ? "−" + Math.Abs(f.Delta).ToString(CultureInfo.InvariantCulture) : "",
                        StatusGlyph = PurityGlyph(f.Status),
                        StatusBrush = PurityBrush(f.Status)
                    });
                }
            }

            bool hasData = p.Factors.Count > 0 && !string.IsNullOrEmpty(p.Grade);
            if (_purityScore != p.Score)
            {
                _purityScore = p.Score;
                OnPropertyChanged(nameof(PurityScoreBrush));
            }
            PurityScoreText = hasData ? p.Score.ToString(CultureInfo.InvariantCulture) : "—";
            PurityGradeText = hasData ? (string.IsNullOrEmpty(p.Grade) ? "—" : p.Grade) : "—";

            if (p.State == "error" && !string.IsNullOrEmpty(p.Error))
            {
                PuritySummaryText = p.Error + (hasData ? "（上次结果）" : "");
            }
            else if (!hasData)
            {
                PuritySummaryText = p.State == "checking"
                    ? "正在多源检测…"
                    : (!string.IsNullOrEmpty(p.Summary) ? p.Summary : "等待检测");
            }
            else
            {
                PuritySummaryText = p.Checking ? "复检中… " + p.Summary : p.Summary;
            }

            PurityEndpointText = string.IsNullOrEmpty(p.Ip) ? "" : "出口 " + p.Ip + (p.LowConfidence && hasData ? " · 证据覆盖偏低" : "");
            PurityLocationText = p.Location ?? "";
            PurityCoverageText = hasData
                ? "证据覆盖 " + (string.IsNullOrEmpty(p.Coverage) ? "—" : p.Coverage) + " · " + (p.TypeName ?? "")
                : "";
            PurityCheckedText = string.IsNullOrEmpty(p.CheckedAt)
                ? ""
                : (p.Checking ? "正在重新检测…" : "上次检测 " + p.CheckedAt + " · 5 分钟自动复检 · 倒计时 " + Math.Max(0, p.AutoRefreshIn).ToString(CultureInfo.InvariantCulture) + "s");
        }

        private static string PurityGlyph(string status)
        {
            if (status == "ok") return "\uE73E";
            if (status == "bad") return "\uE711";
            if (status == "warn") return "\uE7BA";
            return "\uE946";
        }

        private static SolidColorBrush PurityBrush(string status)
        {
            if (status == "ok") return PurityGoodBrush;
            if (status == "bad") return PurityBadBrush;
            if (status == "warn") return PurityWarnBrush;
            return PurityInfoBrush;
        }

        // ------------------------- 用户命令 -------------------------

        public async void RequestRefresh()
        {
            await SendCommandAsync(CreateCommand("refresh"));
        }

        public async void RequestIpRefresh()
        {
            await SendCommandAsync(CreateCommand("refresh_ip"));
        }

        public async void RequestPurityCheck()
        {
            await SendCommandAsync(CreateCommand("purity_check"));
        }

        public async void RequestUnlockTestAll()
        {
            AppendUiLog("已提交解锁测试：全部项目（经 mihomo 混合端口出站，结果取决于当前规则与节点）。");
            await SendCommandAsync(CreateCommand("unlock_test_all"));
        }

        public async void RequestUnlockTestItem(UnlockItemViewModel item)
        {
            if (item == null || string.IsNullOrEmpty(item.Key)) return;
            AppendUiLog("已提交解锁测试：" + item.Name);
            var cmd = CreateCommand("unlock_test_item");
            cmd.Add("key", JsonValue.CreateStringValue(item.Key));
            await SendCommandAsync(cmd);
        }

        public async void RequestSaveNodeCheck()
        {
            if (!int.TryParse((_nodeCheckIntervalText ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes) || minutes < 1 || minutes > 1440)
            {
                AppendUiLog("节点巡检间隔必须是 1–1440 之间的整数（分钟）。");
                return;
            }
            if (!int.TryParse((_nodeCheckSnoozeText ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var snoozeMinutes) || snoozeMinutes < 1 || snoozeMinutes > 1440)
            {
                AppendUiLog("稍后提醒时长必须是 1–1440 之间的整数（分钟）。");
                return;
            }
            var url = (_nodeCheckUrl ?? "").Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                AppendUiLog("巡检测试网址必须是 http/https 绝对地址。");
                return;
            }
            _nodeCheckDirty = false;
            AppendUiLog(_nodeCheckEnabled ? $"已提交节点巡检设置：已启用，每 {minutes} 分钟。" : "已提交节点巡检设置：已关闭。");
            var cmd = CreateCommand("set_node_check");
            cmd.Add("enabled", JsonValue.CreateBooleanValue(_nodeCheckEnabled));
            cmd.Add("interval_minutes", JsonValue.CreateNumberValue(minutes));
            cmd.Add("snooze_minutes", JsonValue.CreateNumberValue(snoozeMinutes));
            cmd.Add("url", JsonValue.CreateStringValue(url));
            await SendCommandAsync(cmd);
        }

        public async void RequestNodeCheckNow()
        {
            AppendUiLog("已请求立即巡检全部节点。");
            await SendCommandAsync(CreateCommand("node_check_now"));
        }

        /// <summary>处理 Windows Toast 按钮带来的动作参数（action=snooze / action=switch）。</summary>
        public async Task SendNodeAlertActionAsync(string argument)
        {
            if (string.IsNullOrEmpty(argument)) return;

            string action;
            if (argument.IndexOf("switch", StringComparison.OrdinalIgnoreCase) >= 0) action = "switch";
            else if (argument.IndexOf("snooze", StringComparison.OrdinalIgnoreCase) >= 0) action = "snooze";
            else return;

            var cmd = CreateCommand("node_alert_action");
            cmd.Add("action", JsonValue.CreateStringValue(action));
            AppendUiLog(action == "switch" ? "已收到系统通知动作：立即切换推荐节点。" : "已收到系统通知动作：稍后提醒。");
            await SendCommandAsync(cmd);
        }

        public void ToggleIpVisibility()
        {
            _ipRevealed = !_ipRevealed;
            OnPropertyChanged(nameof(IpAddressText));
            OnPropertyChanged(nameof(IpAddressAccessibleText));
            OnPropertyChanged(nameof(IpEyeGlyph));
            OnPropertyChanged(nameof(IpEyeLabel));
        }

        public async void RequestAutostart(bool enabled)
        {
            if (_applyingState || enabled == _autostartEnabled) return;
            AutostartEnabled = enabled;
            var cmd = CreateCommand("set_autostart");
            cmd.Add("enabled", JsonValue.CreateBooleanValue(enabled));
            await SendCommandAsync(cmd);
        }

        public async void RequestSystemProxy(bool enabled)
        {
            if (_applyingState || enabled == SystemProxyEnabled) return;
            _pendingSystemProxyValue = enabled;
            _pendingSystemProxyUntil = DateTime.UtcNow.AddSeconds(3);
            SetSystemProxyValue(enabled);

            var cmd = CreateCommand("set_system_proxy");
            cmd.Add("enabled", JsonValue.CreateBooleanValue(enabled));
            await SendCommandAsync(cmd);
        }

        public async void RequestMode(int index)
        {
            if (_applyingState || index < 0 || index > 2 || index == _selectedModeIndex) return;
            _pendingMode = ModeFromIndex(index);
            _pendingModeUntil = DateTime.UtcNow.AddSeconds(3);
            SetModeIndex(index);

            var cmd = CreateCommand("set_mode");
            cmd.Add("mode", JsonValue.CreateStringValue(_pendingMode));
            await SendCommandAsync(cmd);
        }

        public async void RequestGroup(int index)
        {
            if (_applyingState || index < 0 || index >= Groups.Count) return;
            var name = Groups[index];
            if (index == _selectedGroupIndex && _pendingGroup == null) return;
            _pendingGroup = name;
            _pendingGroupUntil = DateTime.UtcNow.AddSeconds(3);
            SetSelectedGroupIndex(index);

            var cmd = CreateCommand("select_group");
            cmd.Add("group", JsonValue.CreateStringValue(name));
            await SendCommandAsync(cmd);
        }

        public async void RequestNode(ProxyNodeViewModel node)
        {
            if (node == null || string.IsNullOrEmpty(_selectedGroupName)) return;
            if (!_selectedGroupSelectable)
            {
                AppendUiLog("当前策略组“" + _selectedGroupName + "”由规则自动选择，不能手动切换。");
                return;
            }

            if (node.IsCurrent && _pendingProxy == null) return;
            _pendingProxy = node.Name;
            _pendingProxyGroup = _selectedGroupName;
            _pendingProxyUntil = DateTime.UtcNow.AddSeconds(3);

            var cmd = CreateCommand("select_proxy");
            cmd.Add("group", JsonValue.CreateStringValue(_selectedGroupName));
            cmd.Add("proxy", JsonValue.CreateStringValue(node.Name));
            await SendCommandAsync(cmd);
        }

        public async void RequestDelayTest()
        {
            if (string.IsNullOrEmpty(_selectedGroupName))
            {
                AppendUiLog("当前没有可测试的代理组。");
                return;
            }
            AppendUiLog("正在测试“" + _selectedGroupName + "”延迟…");
            var cmd = CreateCommand("test_group");
            cmd.Add("group", JsonValue.CreateStringValue(_selectedGroupName));
            await SendCommandAsync(cmd);
        }

        public async void RequestCloseAllConnections()
        {
            await SendCommandAsync(CreateCommand("close_all_connections"));
        }

        public void ReportUiMessage(string message)
        {
            AppendUiLog(message);
        }

        public async void ClearLogs()
        {
            _uiLogLines.Clear();
            _backendLogLines.Clear();
            _backendLogsSignature = "";
            _ignoreLogsUntilUtc = DateTime.UtcNow.AddSeconds(2);
            RebuildLogText();
            await SendCommandAsync(CreateCommand("clear_logs"));
        }

        public async Task ImportProfileUrlAsync(string name, string url)
        {
            var trimmedUrl = (url ?? "").Trim();
            if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                AppendUiLog("订阅链接必须是 http 或 https 绝对地址。");
                return;
            }

            var cmd = CreateCommand("import_profile_url");
            cmd.Add("name", JsonValue.CreateStringValue((name ?? "").Trim()));
            cmd.Add("url", JsonValue.CreateStringValue(trimmedUrl));
            AppendUiLog("已提交订阅导入请求（后台将下载并校验 Clash YAML）。");
            await SendCommandAsync(cmd);
        }

        public async Task ImportProfileFileAsync(string fileName, string content)
        {
            try
            {
                var stagedName = await _backend.StageImportFileAsync(fileName, content);
                var displayName = System.IO.Path.GetFileNameWithoutExtension(fileName);
                var cmd = CreateCommand("import_profile_local");
                cmd.Add("name", JsonValue.CreateStringValue(displayName ?? "本地配置"));
                cmd.Add("file", JsonValue.CreateStringValue(stagedName));
                AppendUiLog("已提交本地配置导入请求。");
                await SendCommandAsync(cmd);
            }
            catch (Exception ex)
            {
                AppendUiLog("暂存本地配置文件失败：" + ex.Message);
            }
        }

        public void SetSelectedProfile(ProfileViewModel profile)
        {
            if (profile != null)
            {
                SelectedProfile = profile;
            }
        }

        public async void UpdateSelectedProfile()
        {
            if (SelectedProfile == null)
            {
                AppendUiLog("请先在列表中选择一个配置档案。");
                return;
            }
            if (!string.Equals(SelectedProfile.Type, "remote", StringComparison.OrdinalIgnoreCase))
            {
                AppendUiLog("本地配置没有远程订阅地址，无需更新。");
                return;
            }
            AppendUiLog("已提交更新订阅请求：" + SelectedProfile.Name);
            var cmd = CreateCommand("update_profile");
            cmd.Add("id", JsonValue.CreateStringValue(SelectedProfile.Id));
            await SendCommandAsync(cmd);
        }

        public async void ActivateSelectedProfile()
        {
            if (SelectedProfile == null)
            {
                AppendUiLog("请先在列表中选择一个配置档案。");
                return;
            }
            AppendUiLog("正在切换到配置：" + SelectedProfile.Name);
            var cmd = CreateCommand("select_profile");
            cmd.Add("id", JsonValue.CreateStringValue(SelectedProfile.Id));
            await SendCommandAsync(cmd);
        }

        public async void DeleteSelectedProfile()
        {
            if (SelectedProfile == null)
            {
                AppendUiLog("请先在列表中选择一个配置档案。");
                return;
            }
            AppendUiLog("正在删除配置：" + SelectedProfile.Name);
            var cmd = CreateCommand("delete_profile");
            cmd.Add("id", JsonValue.CreateStringValue(SelectedProfile.Id));
            await SendCommandAsync(cmd);
        }

        public async void ApplySettings()
        {
            if (!int.TryParse((MixedPortText ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mixed) ||
                mixed < 1024 || mixed > 65535)
            {
                AppendUiLog("混合端口必须是 1024–65535 之间的整数。");
                return;
            }

            var testUrl = (TestUrl ?? "").Trim();
            if (!Uri.TryCreate(testUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                AppendUiLog("延迟测试地址必须是 http/https 绝对地址。");
                return;
            }

            var logLevels = new[] { "debug", "info", "warning", "error", "silent" };
            var bypass = (SystemProxyBypass ?? "").Trim();
            if (bypass.Length > 2000)
            {
                AppendUiLog("系统代理绕过列表过长（上限 2000 字符）。");
                return;
            }

            if (!int.TryParse((_nodeCheckIntervalText ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var nodeCheckMinutes) || nodeCheckMinutes < 1 || nodeCheckMinutes > 1440)
            {
                AppendUiLog("节点巡检间隔必须是 1–1440 之间的整数（分钟）。");
                return;
            }
            if (!int.TryParse((_nodeCheckSnoozeText ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var nodeCheckSnoozeMinutes) || nodeCheckSnoozeMinutes < 1 || nodeCheckSnoozeMinutes > 1440)
            {
                AppendUiLog("稍后提醒时长必须是 1–1440 之间的整数（分钟）。");
                return;
            }
            var nodeCheckUrl = (_nodeCheckUrl ?? "").Trim();
            if (!Uri.TryCreate(nodeCheckUrl, UriKind.Absolute, out var nodeCheckUri) ||
                (nodeCheckUri.Scheme != Uri.UriSchemeHttp && nodeCheckUri.Scheme != Uri.UriSchemeHttps))
            {
                AppendUiLog("巡检测试网址必须是 http/https 绝对地址。");
                return;
            }

            var cmd = CreateCommand("apply_settings");
            cmd.Add("mixed_port", JsonValue.CreateNumberValue(mixed));
            cmd.Add("allow_lan", JsonValue.CreateBooleanValue(AllowLan));
            cmd.Add("log_level", JsonValue.CreateStringValue(logLevels[_logLevelIndex]));
            cmd.Add("ipv6", JsonValue.CreateBooleanValue(Ipv6));
            cmd.Add("unified_delay", JsonValue.CreateBooleanValue(UnifiedDelay));
            cmd.Add("test_url", JsonValue.CreateStringValue(testUrl));
            cmd.Add("system_proxy_bypass", JsonValue.CreateStringValue(bypass));
            cmd.Add("tun_enabled", JsonValue.CreateBooleanValue(TunEnabled));
            cmd.Add("tun_stack", JsonValue.CreateStringValue(TunStackFromIndex(_tunStackIndex)));
            cmd.Add("node_check_enabled", JsonValue.CreateBooleanValue(_nodeCheckEnabled));
            cmd.Add("node_check_interval_minutes", JsonValue.CreateNumberValue(nodeCheckMinutes));
            cmd.Add("node_check_snooze_minutes", JsonValue.CreateNumberValue(nodeCheckSnoozeMinutes));
            cmd.Add("node_check_url", JsonValue.CreateStringValue(nodeCheckUrl));
            _settingsDirty = false;
            _nodeCheckDirty = false;
            _settingsAppliedUntilUtc = DateTime.UtcNow.AddSeconds(12);
            AppendUiLog(TunEnabled
                ? "已应用设置：TUN 模式将由管理员后台实例接管并重启内核（会触发 UAC 授权确认）。"
                : "已应用设置，后台将重启内核使其生效。");
            await SendCommandAsync(cmd);
        }

        public async void RequestRestartCore()
        {
            AppendUiLog("已请求重启 Mihomo 内核。");
            await SendCommandAsync(CreateCommand("restart_core"));
        }

        public async void LaunchSteamPp()
        {
            AppendUiLog("正在尝试启动 Steam++（Watt Toolkit）…未安装时将打开官网 steampp.net。");
            await SendCommandAsync(CreateCommand("launch_steampp"));
        }

        public Visibility QuickToolsVisibility => _quickToolsHidden ? Visibility.Collapsed : Visibility.Visible;
        public bool QuickToolsNoticeDismissed => _quickToolsNoticeDismissed || _quickToolsNoticeDismissRequested;

        public async void DismissQuickToolsNotice()
        {
            _quickToolsNoticeDismissRequested = true;
            OnPropertyChanged(nameof(QuickToolsNoticeDismissed));
            AppendUiLog("已选择“不再提示”Steam++ 入口说明。");
            await SendCommandAsync(CreateCommand("dismiss_quick_tools_notice"));
        }

        public string UnlockTestAllText => _unlockChecking ? "测试中…" : "测试全部";
        public bool UnlockCanTestAll => IsBackendRunning && !_unlockChecking;
        public string UnlockErrorText => _unlockError;
        public Visibility UnlockErrorVisibility => string.IsNullOrEmpty(_unlockError) ? Visibility.Collapsed : Visibility.Visible;

        public bool NodeCheckEnabled
        {
            get => _nodeCheckEnabled;
            set
            {
                if (_nodeCheckEnabled == value) return;
                _nodeCheckEnabled = value;
                _nodeCheckDirty = true;
                OnPropertyChanged();
            }
        }

        public string NodeCheckIntervalText
        {
            get => _nodeCheckIntervalText;
            set
            {
                value = value ?? "";
                if (_nodeCheckIntervalText == value) return;
                _nodeCheckIntervalText = value;
                _nodeCheckDirty = true;
                OnPropertyChanged();
            }
        }

        public string NodeCheckSnoozeText
        {
            get => _nodeCheckSnoozeText;
            set
            {
                value = value ?? "";
                if (_nodeCheckSnoozeText == value) return;
                _nodeCheckSnoozeText = value;
                _nodeCheckDirty = true;
                OnPropertyChanged();
            }
        }

        public string NodeCheckUrl
        {
            get => _nodeCheckUrl;
            set
            {
                value = value ?? "";
                if (_nodeCheckUrl == value) return;
                _nodeCheckUrl = value;
                _nodeCheckDirty = true;
                OnPropertyChanged();
            }
        }

        public string NodeCheckSummaryText
        {
            get => _nodeCheckSummaryText;
            private set
            {
                if (_nodeCheckSummaryText == value) return;
                _nodeCheckSummaryText = value;
                OnPropertyChanged();
            }
        }

        public async void HideQuickTools()
        {
            _quickToolsHidden = true;
            OnPropertyChanged(nameof(QuickToolsVisibility));
            AppendUiLog("已从设置页隐藏“快捷工具”入口（如需恢复，把 settings.json 的 QuickToolsHidden 改为 false 后重启应用）。");
            var cmd = CreateCommand("set_quick_tools_hidden");
            cmd.Add("hidden", JsonValue.CreateBooleanValue(true));
            await SendCommandAsync(cmd);
        }

        // ------------------------- 内部工具 -------------------------

        private static JsonObject CreateCommand(string type)
        {
            var cmd = new JsonObject();
            cmd.Add("type", JsonValue.CreateStringValue(type));
            return cmd;
        }

        private async Task SendCommandAsync(JsonObject command)
        {
            try
            {
                await _backend.SendCommandAsync(command.Stringify());

                // 订阅下载/更新期间后台主循环可能暂时停止刷新状态快照（最长约 30 秒/次，含重试），
                // 推迟自动重启判定，避免频繁拉起新的后台进程。
                var type = command.ContainsKey("type") ? command.GetNamedString("type") : "";
                if (type == "import_profile_url" || type == "update_profile")
                {
                    _nextLaunchUtc = DateTime.UtcNow.AddSeconds(100);
                }
                else if (type == "apply_settings")
                {
                    // TUN 首次启用时后台会请求管理员权限并移交实例，期间状态刷新可能短暂停顿。
                    _nextLaunchUtc = DateTime.UtcNow.AddSeconds(30);
                }
            }
            catch (Exception ex)
            {
                AppendUiLog("发送后台命令失败：" + ex.Message);
            }
        }

        private void SetModeIndex(int value)
        {
            if (_selectedModeIndex == value) return;
            _selectedModeIndex = value;
            OnPropertyChanged(nameof(SelectedModeIndex));
            OnPropertyChanged(nameof(ActiveModeName));
            OnPropertyChanged(nameof(IsRuleMode));
            OnPropertyChanged(nameof(IsGlobalMode));
            OnPropertyChanged(nameof(IsDirectMode));
            OnPropertyChanged(nameof(ModeSummaryText));
        }

        private void SetSystemProxyValue(bool value)
        {
            SystemProxyEnabled = value;
        }

        private void SetSelectedGroupIndex(int value)
        {
            if (_selectedGroupIndex == value) return;
            _selectedGroupIndex = value;
            OnPropertyChanged(nameof(SelectedGroupIndex));
            OnPropertyChanged(nameof(SelectedGroupNameText));
        }

        private void MarkSettingsDirty()
        {
            if (!_applyingState)
            {
                _settingsDirty = true;
            }
        }

        private void RebuildLogText()
        {
            var lines = new List<string>(_backendLogLines.Count + _uiLogLines.Count);
            lines.AddRange(_backendLogLines);
            lines.AddRange(_uiLogLines);
            LogText = string.Join("\r\n", lines);
        }

        private void AppendUiLog(string message)
        {
            _uiLogLines.Add("[" + DateTime.Now.ToString("HH:mm:ss") + "] [UI] " + message);
            if (_uiLogLines.Count > 300)
            {
                _uiLogLines.RemoveRange(0, _uiLogLines.Count - 300);
            }
            RebuildLogText();
        }

        private static string ModeFromIndex(int index)
        {
            return index == 1 ? "global" : index == 2 ? "direct" : "rule";
        }

        private static int IndexFromMode(string mode)
        {
            if (string.Equals(mode, "global", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(mode, "direct", StringComparison.OrdinalIgnoreCase)) return 2;
            return 0;
        }

        private static int LogLevelToIndex(string level)
        {
            switch ((level ?? "info").ToLowerInvariant())
            {
                case "debug": return 0;
                case "warning": return 2;
                case "error": return 3;
                case "silent": return 4;
                default: return 1;
            }
        }

        private static string FormatUpdated(string iso)
        {
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt))
            {
                try
                {
                    return dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                }
                catch
                {
                    return "—";
                }
            }
            return "—";
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.00", CultureInfo.InvariantCulture) + " MB";
            return (mb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }

        private static string FormatSpeed(long bytesPerSecond)
        {
            if (bytesPerSecond < 0) bytesPerSecond = 0;
            return FormatBytes(bytesPerSecond) + "/s";
        }

        private void UpdateTrafficMetrics(BackendState state)
        {
            UploadSpeedText = FormatSpeed(state.UploadSpeed);
            DownloadSpeedText = FormatSpeed(state.DownloadSpeed);
            MemoryUsageText = state.MemoryUsage > 0 ? FormatBytes(state.MemoryUsage) : "0 B";

            DateTime now = DateTime.UtcNow;
            if (now - _lastTrafficSampleAt >= TimeSpan.FromMilliseconds(350))
            {
                _lastTrafficSampleAt = now;
                _uploadHistory.Add(state.UploadSpeed);
                _downloadHistory.Add(state.DownloadSpeed);
                while (_uploadHistory.Count > 60) _uploadHistory.RemoveAt(0);
                while (_downloadHistory.Count > 60) _downloadHistory.RemoveAt(0);
            }
        }

        /// <summary>拷贝最近约 30 秒的上传/下载速率样本（字节/秒），供首页流量图绘制。</summary>
        public void SnapshotTraffic(out double[] upload, out double[] download)
        {
            upload = _uploadHistory.ToArray();
            download = _downloadHistory.ToArray();
        }

        private void SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            OnPropertyChanged(propertyName);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
