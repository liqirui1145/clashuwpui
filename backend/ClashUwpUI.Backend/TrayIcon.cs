using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace ClashUwpUI.Backend;

/// <summary>
/// 轻量 Win32 托盘图标 + 右键菜单（纯 P/Invoke，不引入 WinForms，避免额外内存占用）。
/// 托盘常驻：关闭 UWP 窗口后由后台宿主继续持有内核；菜单可打开主界面 / 切换系统代理 / 切换 TUN / 退出。
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint WM_DESTROY = 0x0002;
    private const uint WM_COMMAND = 0x0111;
    private const uint WM_TIMER = 0x0113;
    private const uint WM_NULL = 0x0000;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_CONTEXTMENU = 0x007B;
    private const uint WM_TRAY = 0x8000 + 1; // WM_APP + 1
    private const uint NIM_ADD = 0x0;
    private const uint NIM_MODIFY = 0x1;
    private const uint NIM_DELETE = 0x2;
    private const uint NIF_MESSAGE = 0x01;
    private const uint NIF_ICON = 0x02;
    private const uint NIF_TIP = 0x04;
    private const uint NIF_INFO = 0x10;
    private const uint NIIF_WARNING = 0x2;
    private const uint NIN_BALLOONUSERCLICK = 0x0405;
    private const uint MF_STRING = 0x0;
    private const uint MF_CHECKED = 0x8;
    private const uint MF_SEPARATOR = 0x800;
    private const uint MF_GRAYED = 0x1;
    private const uint TPM_RIGHTBUTTON = 0x0002;
    private const uint TPM_BOTTOMALIGN = 0x0020;
    private const int MenuOpen = 1;
    private const int MenuSystemProxy = 2;
    private const int MenuTun = 3;
    private const int MenuQuit = 4;
    private const string WindowClassName = "ClashUwpUITrayWindow";
    private const uint WsOverlapped = 0x00000000;
    private const uint WsExToolWindow = 0x00000080;

    private readonly string _stateDir;
    private readonly string _statePath;
    private readonly string _exePath;
    private readonly string _familyName;
    private readonly Action<string, string> _log;
    private readonly object _gate = new();
    private readonly ManualResetEventSlim _ready = new(false);

    private Thread? _thread;
    private IntPtr _hwnd;
    private IntPtr _iconSmall;
    private bool _disposed;
    private bool _sysProxyOn;
    private bool _tunOn;
    private WndProcDelegate? _wndProc;
    private WNDCLASSEXW _windowClass;

    public TrayIcon(string stateDir, string familyName, string exePath, Action<string, string> log)
    {
        _stateDir = stateDir;
        _statePath = Path.Combine(stateDir, "state.json");
        _familyName = familyName ?? "";
        _exePath = exePath ?? "";
        _log = log;
    }

    public void Start()
    {
        _thread = new Thread(RunMessageLoop)
        {
            IsBackground = true,
            Name = "ClashUwpUI Tray"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(3));
    }

    /// <summary>托盘图标是否已成功注册（用于宿主日志判断）。</summary>
    public bool IsActive { get; private set; }

    private void RunMessageLoop()
    {
        try
        {
            IntPtr hInstance = GetModuleHandleW(null);
            _wndProc = WndProc;
            _windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                style = 0,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = hInstance,
                lpszClassName = WindowClassName
            };
            ushort atom = RegisterClassExW(ref _windowClass);
            if (atom == 0 && Marshal.GetLastWin32Error() != 1410) // ERROR_CLASS_ALREADY_EXISTS
            {
                _log("warning", "注册托盘窗口类失败：" + Marshal.GetLastWin32Error());
                _ready.Set();
                return;
            }

            _hwnd = CreateWindowExW(0, WindowClassName, "ClashUwpUI", WsOverlapped, 0, 0, 0, 0,
                IntPtr.Zero, IntPtr.Zero, hInstance, IntPtr.Zero);
            if (_hwnd == IntPtr.Zero)
            {
                _log("warning", "创建托盘隐藏窗口失败：" + Marshal.GetLastWin32Error());
                _ready.Set();
                return;
            }

            // 从自身 exe 图标资源提取小图标。
            try
            {
                if (ExtractIconExW(_exePath, 0, out _, out _iconSmall, 1) == 0)
                {
                    _iconSmall = IntPtr.Zero;
                }
            }
            catch
            {
                _iconSmall = IntPtr.Zero;
            }

            RefreshState();
            var data = CreateNotifyData();
            data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
            data.uCallbackMessage = WM_TRAY;
            data.hIcon = _iconSmall;
            data.szTip = BuildTooltip();
            if (!Shell_NotifyIconW(NIM_ADD, ref data))
            {
                _log("warning", "Shell_NotifyIcon(NIM_ADD) 失败，托盘图标不可用。");
                IsActive = false;
            }
            else
            {
                IsActive = true;
                SetTimer(_hwnd, (UIntPtr)1, 2000, IntPtr.Zero);
            }

            _ready.Set();

            while (GetMessageW(out MSG msg, IntPtr.Zero, 0, 0))
            {
                TranslateMessage(ref msg);
                DispatchMessageW(ref msg);
            }
        }
        catch (Exception ex)
        {
            _log("warning", "托盘线程异常：" + ex.Message);
            _ready.Set();
        }
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_TRAY:
            {
                int evt = (int)(lParam.ToInt64() & 0xFFFF);
                if (evt == WM_LBUTTONUP || evt == WM_LBUTTONDBLCLK)
                {
                    OpenMainWindow();
                    return IntPtr.Zero;
                }
                if (evt == WM_RBUTTONUP || evt == WM_CONTEXTMENU)
                {
                    ShowContextMenu();
                    return IntPtr.Zero;
                }
                if (evt == NIN_BALLOONUSERCLICK)
                {
                    OpenMainWindow();
                    return IntPtr.Zero;
                }
                return IntPtr.Zero;
            }
            case WM_COMMAND:
            {
                int id = (int)(wParam.ToInt64() & 0xFFFF);
                HandleMenu(id);
                return IntPtr.Zero;
            }
            case WM_TIMER:
            {
                UpdateTrayTip();
                return IntPtr.Zero;
            }
            case WM_DESTROY:
            {
                RemoveTrayIcon();
                PostQuitMessage(0);
                return IntPtr.Zero;
            }
            default:
                return DefWindowProcW(hWnd, msg, wParam, lParam);
        }
    }

    private NOTIFYICONDATAW CreateNotifyData()
    {
        return new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1,
            szTip = "",
            szInfo = "",
            szInfoTitle = ""
        };
    }

    private void RefreshState()
    {
        try
        {
            if (!File.Exists(_statePath))
            {
                return;
            }

            string json;
            using (var stream = new FileStream(_statePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                json = reader.ReadToEnd();
            }

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            _sysProxyOn = root.TryGetProperty("system_proxy_enabled", out var sp) && sp.ValueKind == JsonValueKind.True;
            if (root.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.Object &&
                settings.TryGetProperty("tun_enabled", out var tun))
            {
                _tunOn = tun.ValueKind == JsonValueKind.True;
            }
        }
        catch
        {
            // 状态快照读取失败时沿用上一次的开关状态。
        }
    }

    private string BuildTooltip()
    {
        return "ClashUwpUI · 系统代理:" + (_sysProxyOn ? "开" : "关") + " · TUN:" + (_tunOn ? "开" : "关");
    }

    private void UpdateTrayTip()
    {
        RefreshState();
        try
        {
            var data = CreateNotifyData();
            data.uFlags = NIF_TIP;
            data.szTip = BuildTooltip();
            Shell_NotifyIconW(NIM_MODIFY, ref data);
        }
        catch
        {
        }
    }

    /// <summary>通过托盘图标发送 Windows 通知（气泡/操作中心）。返回 Shell_NotifyIcon 是否受理。</summary>
    public bool ShowNotification(string title, string message)
    {
        try
        {
            if (!IsActive)
            {
                return false;
            }

            title = title ?? "";
            message = message ?? "";
            if (title.Length > 63) title = title.Substring(0, 63);
            if (message.Length > 254) message = message.Substring(0, 253) + "…";

            var data = CreateNotifyData();
            data.uFlags = NIF_INFO;
            data.szInfoTitle = title;
            data.szInfo = message;
            data.uTimeoutOrVersion = 10000;
            data.dwInfoFlags = NIIF_WARNING;
            return Shell_NotifyIconW(NIM_MODIFY, ref data);
        }
        catch
        {
            return false;
        }
    }

    private void ShowContextMenu()
    {
        RefreshState();
        IntPtr menu = CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            AppendMenuW(menu, MF_STRING, (UIntPtr)MenuOpen, "打开主界面");
            AppendMenuW(menu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenuW(menu, MF_STRING | (_sysProxyOn ? MF_CHECKED : 0), (UIntPtr)MenuSystemProxy, "系统代理");
            AppendMenuW(menu, MF_STRING | (_tunOn ? MF_CHECKED : 0), (UIntPtr)MenuTun, "TUN 模式");
            AppendMenuW(menu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenuW(menu, MF_STRING, (UIntPtr)MenuQuit, "退出 ClashUwpUI");

            GetCursorPos(out POINT pt);
            SetForegroundWindow(_hwnd);
            TrackPopupMenu(menu, TPM_RIGHTBUTTON | TPM_BOTTOMALIGN, pt.X, pt.Y, 0, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private void HandleMenu(int id)
    {
        switch (id)
        {
            case MenuOpen:
                OpenMainWindow();
                break;
            case MenuSystemProxy:
                RefreshState();
                WriteCommand("{\"type\":\"set_system_proxy\",\"enabled\":" + (_sysProxyOn ? "false" : "true") + "}");
                break;
            case MenuTun:
                RefreshState();
                WriteCommand("{\"type\":\"set_tun\",\"enabled\":" + (_tunOn ? "false" : "true") + "}");
                break;
            case MenuQuit:
                WriteCommand("{\"type\":\"quit\"}");
                break;
        }
    }

    private void OpenMainWindow()
    {
        try
        {
            if (string.IsNullOrEmpty(_familyName))
            {
                _log("warning", "无法确定包 FamilyName，不能打开主界面。");
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "shell:AppsFolder\\" + _familyName + "!App",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _log("warning", "打开主界面失败：" + ex.Message);
        }
    }

    private void WriteCommand(string json)
    {
        try
        {
            lock (_gate)
            {
                string name = "cmd-" + DateTime.UtcNow.Ticks.ToString("D18") + "-tray.json";
                string finalPath = Path.Combine(_stateDir, name);
                string tmpPath = finalPath + ".tmp";
                File.WriteAllText(tmpPath, json, new UTF8Encoding(false));
                File.Move(tmpPath, finalPath);
            }
        }
        catch (Exception ex)
        {
            _log("warning", "写入托盘命令失败：" + ex.Message);
        }
    }

    private void RemoveTrayIcon()
    {
        try
        {
            if (_hwnd != IntPtr.Zero)
            {
                KillTimer(_hwnd, (UIntPtr)1);
                var data = CreateNotifyData();
                Shell_NotifyIconW(NIM_DELETE, ref data);
            }

            if (_iconSmall != IntPtr.Zero)
            {
                DestroyIcon(_iconSmall);
                _iconSmall = IntPtr.Zero;
            }

            if (_hwnd != IntPtr.Zero)
            {
                DestroyWindow(_hwnd);
                _hwnd = IntPtr.Zero;
            }
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            IntPtr hwnd = _hwnd;
            if (hwnd != IntPtr.Zero)
            {
                PostMessageW(hwnd, WM_DESTROY, IntPtr.Zero, IntPtr.Zero);
            }

            _thread?.Join(1500);
        }
        catch
        {
        }
    }

    // ------------------------- Win32 interop -------------------------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int nExitCode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string lpszFile, int nIconIndex, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIcons);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetTimer(IntPtr hWnd, UIntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);

    [DllImport("user32.dll")]
    private static extern bool KillTimer(IntPtr hWnd, UIntPtr uIDEvent);
}
