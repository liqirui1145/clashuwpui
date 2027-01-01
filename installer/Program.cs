// ClashUwpUI 离线安装程序
// 界面全部是 Win32 原生控件（STATIC / BUTTON / EDIT / msctls_progress32），
// 通过 user32/gdi32/comctl32 的 P/Invoke 创建，不使用 WinForms 或 WPF。
//
// 流程：
//   1. 把内嵌的证书、appxbundle、x64 依赖释放到临时目录；
//   2. 证书缺失时，仅这一步申请管理员权限（自己 runas --cert-only 子进程），导入
//      LocalMachine\TrustedPeople；证书已存在则不弹 UAC；
//   3. 以当前登录用户（通常非提权）执行 Add-AppxPackage，安装/原位更新 UWP 包；
//   4. 校验注册结果并按勾选启动应用。
//
// 依赖：.NET Framework 4.8（Windows 10 自带），由 csc.exe 编译为单个 EXE。

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace ClashUwpUISetup
{
    internal static class Program
    {
        // ---------------- Win32 constants ----------------
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_SYSMENU = 0x00080000;
        private const int WS_MINIMIZEBOX = 0x00020000;
        private const int WS_CHILD = 0x40000000;
        private const int WS_VISIBLE = 0x10000000;
        private const int WS_VSCROLL = 0x00200000;
        private const int WS_BORDER = 0x00800000;
        private const int WS_TABSTOP = 0x00010000;
        private const int WS_EX_CONTROLPARENT = 0x00010000;
        private const int WS_EX_APPWINDOW = 0x00040000;

        private const int SS_LEFT = 0x00000000;
        private const int SS_NOPREFIX = 0x00000080;
        private const int SS_ETCHEDHORZ = 0x00000010;
        private const int BS_PUSHBUTTON = 0x00000000;
        private const int BS_DEFPUSHBUTTON = 0x00000001;
        private const int BS_AUTOCHECKBOX = 0x00000003;
        private const int ES_MULTILINE = 0x0004;
        private const int ES_AUTOVSCROLL = 0x0040;
        private const int ES_NOHIDESEL = 0x0100;
        private const int ES_READONLY = 0x0800;

        private const int WM_CREATE = 0x0001;
        private const int WM_DESTROY = 0x0002;
        private const int WM_CLOSE = 0x0010;
        private const int WM_COMMAND = 0x0111;
        private const int WM_SETFONT = 0x0030;
        private const int WM_APP = 0x8000;

        private const int BM_GETCHECK = 0x00F0;
        private const int BM_SETCHECK = 0x00F1;
        private const int PBM_SETPOS = 0x0402;
        private const int PBM_SETRANGE32 = 0x0406;
        private const int EM_SETSEL = 0x00B1;
        private const int EM_SCROLLCARET = 0x0115;

        private const int BN_CLICKED = 0;
        private const int IDOK = 1;
        private const int IDCANCEL = 2;
        private const int IDC_LAUNCH = 1003;

        private const uint ICC_STANDARD_CLASSES = 0x00004000;
        private const uint ICC_PROGRESS_CLASS = 0x00000020;

        private const int LOGPIXELSX = 88;
        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;
        private const int IDI_APPLICATION = 32512;
        private const int IDC_ARROW = 32512;
        private const int COLOR_BTNFACE_PLUS1 = 16;
        private const int SW_SHOW = 5;

        // ---------------- Win32 interop ----------------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEXW
        {
            public uint cbSize;
            public uint style;
            public WndProcDlg lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public IntPtr lpszMenuName;
            public IntPtr lpszClassName;
            public IntPtr hIconSm;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        private delegate IntPtr WndProcDlg(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INITCOMMONCONTROLSEX
        {
            public uint dwSize;
            public uint dwICC;
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowExW(int dwExStyle, string lpClassName, string lpWindowName,
            int dwStyle, int x, int y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu,
            IntPtr hInstance, IntPtr lpParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetWindowTextW(IntPtr hWnd, string text);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool UpdateWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool IsDialogMessageW(IntPtr hDlg, ref MSG lpMsg);

        [DllImport("user32.dll")]
        private static extern void PostQuitMessage(int nExitCode);

        [DllImport("user32.dll")]
        private static extern bool EnableWindow(IntPtr hWnd, bool bEnable);

        [DllImport("user32.dll")]
        private static extern IntPtr SetFocus(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool AdjustWindowRectEx(ref RECT lpRect, int dwStyle, bool bMenu, int dwExStyle);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFontW(int cHeight, int cWidth, int cEscapement, int cOrientation,
            int cWeight, uint bItalic, uint bUnderline, uint bStrikeOut, uint iCharSet, uint iOutPrecision,
            uint iClipPrecision, uint iQuality, uint iPitchAndFamily, string pszFaceName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBoxW(IntPtr hWnd, string lpText, string lpCaption, uint uType);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadCursorW(IntPtr hInstance, IntPtr lpCursorName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport("comctl32.dll")]
        private static extern bool InitCommonControlsEx(ref INITCOMMONCONTROLSEX icc);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        // ---------------- state ----------------
        private static readonly object Sync = new object();
        private static readonly StringBuilder LogBuf = new StringBuilder();
        private static readonly WndProcDlg WndProcDelegate = WndProc;

        private static IntPtr hMain;
        private static IntPtr hProgress;
        private static IntPtr hStatus;
        private static IntPtr hLog;
        private static IntPtr hInstall;
        private static IntPtr hClose;
        private static IntPtr hLaunchChk;

        private static IntPtr fTitle;
        private static IntPtr fText;
        private static IntPtr fBold;
        private static IntPtr fLog;

        private static float scale = 1f;
        private static int dpi = 96;

        private static int uiPercent;
        private static string uiStatus = "";
        private static string uiLog = "";

        private static int state;          // 0 idle, 1 working, 2 success, 3 failed
        private static int percent;
        private static string status = "就绪";
        private static bool launchChecked = true;
        private static string packageFamilyName = "";

        // ---------------- entry ----------------
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                return MainCore(args);
            }
            catch (Exception ex)
            {
                CrashLog("Main: " + ex.ToString());
                MessageBoxW(IntPtr.Zero, ex.Message, "ClashUwpUI 安装程序", 0x10);
                return 9;
            }
        }

        private static int MainCore(string[] args)
        {
            if (args != null && args.Length >= 2 && args[0] == "--cert-only")
            {
                return CertOnly(args[1]);
            }

            int build = GetWindowsBuild();
            if (build < 16299)
            {
                MessageBoxW(IntPtr.Zero,
                    "ClashUwpUI 需要 Windows 10 1709（Build 16299）或更高版本。\r\n当前系统 Build：" + build,
                    "ClashUwpUI 安装程序", 0x10);
                return 2;
            }
            if (!Environment.Is64BitOperatingSystem)
            {
                MessageBoxW(IntPtr.Zero, "ClashUwpUI 仅支持 64 位 Windows。", "ClashUwpUI 安装程序", 0x10);
                return 2;
            }
            return RunUi();
        }

        private static void CrashLog(string text)
        {
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "ClashUwpUI-Setup-crash.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text + "\r\n");
            }
            catch
            {
            }
        }

        private static int GetWindowsBuild()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (key != null)
                    {
                        object value = key.GetValue("CurrentBuildNumber");
                        if (value != null)
                        {
                            int parsed;
                            if (int.TryParse(value.ToString(), out parsed))
                            {
                                return parsed;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return Environment.OSVersion.Version.Build;
        }

        // ---------------- elevated helper ----------------
        private static int CertOnly(string certPath)
        {
            try
            {
                if (!File.Exists(certPath))
                {
                    return 2;
                }
                X509Certificate2 cert = new X509Certificate2(certPath);
                if (!IsTrusted(cert))
                {
                    ImportCert(certPath);
                }
                return IsTrusted(cert) ? 0 : 3;
            }
            catch
            {
                return 4;
            }
        }

        private static bool IsTrusted(X509Certificate2 cert)
        {
            try
            {
                using (X509Store store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine))
                {
                    store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                    foreach (X509Certificate2 c in store.Certificates)
                    {
                        if (string.Equals(c.Thumbprint, cert.Thumbprint, StringComparison.OrdinalIgnoreCase))
                        {
                            store.Close();
                            return true;
                        }
                    }
                    store.Close();
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void ImportCert(string certPath)
        {
            using (X509Store store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine))
            {
                store.Open(OpenFlags.ReadWrite);
                store.Add(new X509Certificate2(certPath));
                store.Close();
            }
        }

        private static bool IsAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        private static void RunCertHelper(string certPath)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = Assembly.GetExecutingAssembly().Location;
            psi.Arguments = "--cert-only \"" + certPath + "\"";
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            try
            {
                using (Process p = Process.Start(psi))
                {
                    if (p == null)
                    {
                        throw new Exception("无法启动管理员权限的证书导入进程。");
                    }
                    p.WaitForExit();
                    if (p.ExitCode != 0)
                    {
                        throw new Exception("证书导入进程返回错误码 " + p.ExitCode + "。");
                    }
                }
            }
            catch (System.ComponentModel.Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223)
                {
                    throw new Exception("已取消管理员授权，证书未导入。");
                }
                throw;
            }
        }

        // ---------------- Win32 UI ----------------
        private static int RunUi()
        {
            dpi = GetDpi();
            scale = dpi / 96f;

            INITCOMMONCONTROLSEX icc = new INITCOMMONCONTROLSEX();
            icc.dwSize = (uint)Marshal.SizeOf(typeof(INITCOMMONCONTROLSEX));
            icc.dwICC = ICC_STANDARD_CLASSES | ICC_PROGRESS_CLASS;
            InitCommonControlsEx(ref icc);

            IntPtr hInst = GetModuleHandleW(null);
            string className = "ClashUwpUISetupWindow";
            IntPtr classNamePtr = Marshal.StringToHGlobalUni(className);

            IntPtr icon = LoadIconW(hInst, (IntPtr)IDI_APPLICATION);
            if (icon == IntPtr.Zero)
            {
                icon = LoadIconW(IntPtr.Zero, (IntPtr)IDI_APPLICATION);
            }

            WNDCLASSEXW wc = new WNDCLASSEXW();
            wc.cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEXW));
            wc.lpfnWndProc = WndProcDelegate;
            wc.hInstance = hInst;
            wc.hIcon = icon;
            wc.hIconSm = icon;
            wc.hCursor = LoadCursorW(IntPtr.Zero, (IntPtr)IDC_ARROW);
            wc.hbrBackground = (IntPtr)COLOR_BTNFACE_PLUS1;
            wc.lpszMenuName = IntPtr.Zero;
            wc.lpszClassName = classNamePtr;

            ushort atom = RegisterClassExW(ref wc);
            if (atom == 0)
            {
                MessageBoxW(IntPtr.Zero, "无法注册安装器窗口类。", "ClashUwpUI 安装程序", 0x10);
                return 3;
            }

            int style = WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX;
            int exStyle = WS_EX_APPWINDOW | WS_EX_CONTROLPARENT;
            RECT rc = new RECT();
            rc.right = S(620);
            rc.bottom = S(460);
            AdjustWindowRectEx(ref rc, style, false, exStyle);
            int w = rc.right - rc.left;
            int h = rc.bottom - rc.top;
            int x = Math.Max(0, (GetSystemMetrics(SM_CXSCREEN) - w) / 2);
            int y = Math.Max(0, (GetSystemMetrics(SM_CYSCREEN) - h) / 2);

            hMain = CreateWindowExW(exStyle, className, "ClashUwpUI 安装程序 " + BuildInfo.AppVersion,
                style, x, y, w, h, IntPtr.Zero, IntPtr.Zero, hInst, IntPtr.Zero);
            if (hMain == IntPtr.Zero)
            {
                MessageBoxW(IntPtr.Zero, "无法创建安装器窗口。", "ClashUwpUI 安装程序", 0x10);
                return 4;
            }

            ShowWindow(hMain, SW_SHOW);
            UpdateWindow(hMain);
            SetForegroundWindow(hMain);
            if (hInstall != IntPtr.Zero)
            {
                SetFocus(hInstall);
            }

            MSG msg;
            while (GetMessageW(out msg, IntPtr.Zero, 0, 0))
            {
                if (!IsDialogMessageW(hMain, ref msg))
                {
                    TranslateMessage(ref msg);
                    DispatchMessageW(ref msg);
                }
            }
            return 0;
        }

        private static int GetDpi()
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            int value = 96;
            if (dc != IntPtr.Zero)
            {
                value = GetDeviceCaps(dc, LOGPIXELSX);
                ReleaseDC(IntPtr.Zero, dc);
            }
            if (value < 96)
            {
                value = 96;
            }
            return value;
        }

        private static int S(int value)
        {
            return (int)Math.Round(value * scale);
        }

        private static IntPtr CreateUiFont(float pt, int weight, string face)
        {
            int height = -(int)Math.Round(pt * dpi / 72.0);
            return CreateFontW(height, 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, face);
        }

        private static IntPtr Make(string cls, int id, string text, int style, int x, int y, int w, int h, IntPtr font)
        {
            IntPtr handle = CreateWindowExW(0, cls, text, style, S(x), S(y), S(w), S(h), hMain, (IntPtr)id,
                IntPtr.Zero, IntPtr.Zero);
            if (handle != IntPtr.Zero && font != IntPtr.Zero)
            {
                SendMessageW(handle, WM_SETFONT, font, (IntPtr)1);
            }
            return handle;
        }

        private static string BodyText()
        {
            return "安装内容（软件本体仍是原生 UWP Appx）：\r\n" +
                   "① 导入随包开发证书 ClashUwpUI-Dev 到本机“受信任人”；首次需要一次 UAC 授权。\r\n" +
                   "② 安装 .NET Native 2.2 与 VCLibs 依赖（已有更高版本则自动跳过）。\r\n" +
                   "③ 安装或更新 ClashUwpUI，保留订阅与外观数据；完成后可从开始菜单启动。\r\n" +
                   "安装包已含 Appx、证书与依赖，无需联网。";
        }

        private static void CreateControls()
        {
            fTitle = CreateUiFont(17f, 700, "Microsoft YaHei UI");
            fText = CreateUiFont(9f, 400, "Microsoft YaHei UI");
            fBold = CreateUiFont(9.5f, 700, "Microsoft YaHei UI");
            fLog = CreateUiFont(8.5f, 400, "Consolas");

            int staticStyle = WS_CHILD | WS_VISIBLE | SS_LEFT | SS_NOPREFIX;
            Make("STATIC", 0, "ClashUwpUI", staticStyle, 24, 14, 400, 40, fTitle);
            Make("STATIC", 0, "原生 UWP 前端 · mihomo 内核 · 离线安装程序", staticStyle, 24, 58, 572, 22, fText);
            Make("STATIC", 0, "", WS_CHILD | WS_VISIBLE | SS_ETCHEDHORZ, 24, 86, 572, 2, fText);
            Make("STATIC", 0, "版本 " + BuildInfo.AppVersion + "  ·  Windows 10 1709+ x64  ·  GPL-3.0",
                staticStyle, 24, 96, 572, 22, fText);
            Make("STATIC", 0, BodyText(), staticStyle, 24, 122, 572, 134, fText);

            hProgress = Make("msctls_progress32", 0, "", WS_CHILD | WS_VISIBLE, 24, 264, 572, 18, IntPtr.Zero);
            SendMessageW(hProgress, PBM_SETRANGE32, (IntPtr)0, (IntPtr)100);
            SendMessageW(hProgress, PBM_SETPOS, (IntPtr)0, IntPtr.Zero);

            hStatus = Make("STATIC", 0, "就绪。点击“开始安装”。", staticStyle, 24, 288, 572, 24, fBold);
            hLog = Make("EDIT", 0, "",
                WS_CHILD | WS_VISIBLE | WS_VSCROLL | WS_BORDER | WS_TABSTOP | ES_MULTILINE | ES_AUTOVSCROLL |
                ES_READONLY | ES_NOHIDESEL, 24, 316, 572, 86, fLog);

            hLaunchChk = Make("BUTTON", IDC_LAUNCH, "安装完成后启动 ClashUwpUI",
                WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_AUTOCHECKBOX, 24, 414, 360, 24, fText);
            SendMessageW(hLaunchChk, BM_SETCHECK, (IntPtr)1, IntPtr.Zero);

            hInstall = Make("BUTTON", IDOK, "开始安装",
                WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_DEFPUSHBUTTON, 424, 410, 100, 34, fText);
            hClose = Make("BUTTON", IDCANCEL, "关闭",
                WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_PUSHBUTTON, 532, 410, 64, 34, fText);
        }

        private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                return WndProcCore(hWnd, msg, wParam, lParam);
            }
            catch (Exception ex)
            {
                CrashLog("WndProc(0x" + msg.ToString("X") + "): " + ex.ToString());
                return DefWindowProcW(hWnd, msg, wParam, lParam);
            }
        }

        private static IntPtr WndProcCore(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            switch (msg)
            {
                case WM_CREATE:
                    hMain = hWnd;
                    CreateControls();
                    return IntPtr.Zero;

                case WM_COMMAND:
                {
                    int id = (int)(((long)wParam) & 0xFFFF);
                    int code = (int)((((long)wParam) >> 16) & 0xFFFF);
                    if (code == BN_CLICKED)
                    {
                        if (id == IDOK)
                        {
                            int st;
                            lock (Sync) { st = state; }
                            if (st == 0 || st == 3)
                            {
                                StartInstall();
                            }
                        }
                        else if (id == IDCANCEL)
                        {
                            if (!IsWorking())
                            {
                                DestroyWindow(hWnd);
                            }
                        }
                    }
                    return IntPtr.Zero;
                }

                case WM_APP:
                    RefreshUi();
                    return IntPtr.Zero;

                case WM_CLOSE:
                    if (IsWorking())
                    {
                        return IntPtr.Zero;
                    }
                    DestroyWindow(hWnd);
                    return IntPtr.Zero;

                case WM_DESTROY:
                    PostQuitMessage(0);
                    return IntPtr.Zero;
            }
            return DefWindowProcW(hWnd, msg, wParam, lParam);
        }

        private static bool IsWorking()
        {
            lock (Sync) { return state == 1; }
        }

        private static void RefreshUi()
        {
            int st, pc;
            string stText, lg;
            lock (Sync)
            {
                st = state;
                pc = percent;
                stText = status;
                lg = LogBuf.ToString();
            }

            if (st == 0)
            {
                SetWindowTextW(hInstall, "开始安装");
                EnableWindow(hInstall, true);
                SetWindowTextW(hClose, "关闭");
                EnableWindow(hClose, true);
                EnableWindow(hLaunchChk, true);
            }
            else if (st == 1)
            {
                EnableWindow(hInstall, false);
                EnableWindow(hClose, false);
                EnableWindow(hLaunchChk, false);
            }
            else if (st == 2)
            {
                SetWindowTextW(hInstall, "已安装");
                EnableWindow(hInstall, false);
                SetWindowTextW(hClose, "完成");
                EnableWindow(hClose, true);
                EnableWindow(hLaunchChk, false);
                SetFocus(hClose);
            }
            else
            {
                SetWindowTextW(hInstall, "重试");
                EnableWindow(hInstall, true);
                SetWindowTextW(hClose, "关闭");
                EnableWindow(hClose, true);
                EnableWindow(hLaunchChk, true);
            }

            if (pc != uiPercent)
            {
                uiPercent = pc;
                SendMessageW(hProgress, PBM_SETPOS, (IntPtr)pc, IntPtr.Zero);
            }
            if (!string.Equals(stText, uiStatus, StringComparison.Ordinal))
            {
                uiStatus = stText;
                SetWindowTextW(hStatus, stText);
            }
            if (!string.Equals(lg, uiLog, StringComparison.Ordinal))
            {
                uiLog = lg;
                SetWindowTextW(hLog, lg);
                SendMessageW(hLog, EM_SETSEL, (IntPtr)lg.Length, (IntPtr)lg.Length);
                SendMessageW(hLog, EM_SCROLLCARET, IntPtr.Zero, IntPtr.Zero);
            }
        }

        private static void SetState(int newState, int newPercent, string newStatus)
        {
            lock (Sync)
            {
                state = newState;
                percent = newPercent;
                status = newStatus;
            }
            PostMessageW(hMain, WM_APP, IntPtr.Zero, IntPtr.Zero);
        }

        private static void Upd(int newPercent, string newStatus)
        {
            lock (Sync)
            {
                percent = newPercent;
                status = newStatus;
            }
            PostMessageW(hMain, WM_APP, IntPtr.Zero, IntPtr.Zero);
        }

        private static void LogLine(string line)
        {
            if (line == null)
            {
                return;
            }
            lock (Sync)
            {
                LogBuf.AppendLine(line);
            }
            PostMessageW(hMain, WM_APP, IntPtr.Zero, IntPtr.Zero);
        }

        // ---------------- install worker ----------------
        private static void StartInstall()
        {
            bool launch = SendMessageW(hLaunchChk, BM_GETCHECK, IntPtr.Zero, IntPtr.Zero) == (IntPtr)1;
            lock (Sync)
            {
                state = 1;
                percent = 0;
                status = "正在准备…";
                launchChecked = launch;
                packageFamilyName = "";
                LogBuf.Length = 0;
            }
            uiLog = "";
            RefreshUi();

            Thread t = new Thread(WorkerMain);
            t.IsBackground = true;
            t.Name = "ClashUwpUI-Setup";
            t.Start();
        }

        private static void WorkerMain()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "ClashUwpUI-Setup-" + Process.GetCurrentProcess().Id);
            try
            {
                LogLine("ClashUwpUI 安装程序 " + BuildInfo.AppVersion);
                LogLine("系统：" + Environment.OSVersion.VersionString + " · x64");

                Upd(2, "正在释放安装文件…");
                if (Directory.Exists(tmp))
                {
                    try { Directory.Delete(tmp, true); } catch { }
                }
                Directory.CreateDirectory(tmp);

                string certPath = Path.Combine(tmp, "ClashUwpUI-Dev.cer");
                Extract("payload_cer", certPath);
                X509Certificate2 cert = new X509Certificate2(certPath);
                LogLine("证书：" + cert.Subject + " · 有效期至 " + cert.NotAfter.ToString("yyyy-MM-dd"));
                if (cert.NotAfter.ToLocalTime() < DateTime.Now)
                {
                    throw new Exception("随包开发证书已过期（" + cert.NotAfter.ToString("yyyy-MM-dd") +
                                        "），无法通过 Appx 签名验证，请联系发布者更新安装程序。");
                }

                Upd(6, "正在检查证书信任状态…");
                if (!IsTrusted(cert))
                {
                    Upd(8, "需要管理员授权：正在导入本机受信任人证书…");
                    if (IsAdmin())
                    {
                        ImportCert(certPath);
                        LogLine("已导入证书（当前进程已提权）。");
                    }
                    else
                    {
                        RunCertHelper(certPath);
                        LogLine("已通过管理员授权导入证书。");
                    }
                    if (!IsTrusted(cert))
                    {
                        throw new Exception("证书导入后校验失败，请确认 UAC 授权并重试。");
                    }
                }
                else
                {
                    LogLine("证书已在本机受信任人存储中，跳过 UAC。");
                }

                Upd(12, "正在释放应用包与依赖…");
                string bundlePath = Path.Combine(tmp, BuildInfo.BundleFileName);
                Extract("payload_bundle", bundlePath);
                string dep1 = Path.Combine(tmp, "Microsoft.NET.Native.Framework.2.2.appx");
                string dep2 = Path.Combine(tmp, "Microsoft.NET.Native.Runtime.2.2.appx");
                string dep3 = Path.Combine(tmp, "Microsoft.VCLibs.x64.14.00.appx");
                Extract("payload_dep_framework", dep1);
                Extract("payload_dep_runtime", dep2);
                Extract("payload_dep_vclibs", dep3);
                LogLine("安装包：" + BuildInfo.BundleFileName + "（" + new FileInfo(bundlePath).Length + " 字节）");

                Upd(20, "正在安装运行依赖（.NET Native 2.2 / VCLibs）…");
                string depsScript = Path.Combine(tmp, "deps.ps1");
                File.WriteAllText(depsScript, BuildDepsScript(new string[] { dep1, dep2, dep3 }),
                    new UTF8Encoding(true));
                string depsOut;
                int depsRc = RunPowerShell(depsScript, out depsOut);
                if (depsRc != 0)
                {
                    LogLine("依赖安装脚本退出码：" + depsRc + "（继续尝试安装主包）");
                }

                Upd(45, "正在安装或更新 ClashUwpUI（保留应用数据）…");
                string installScript = Path.Combine(tmp, "install.ps1");
                File.WriteAllText(installScript, BuildInstallScript(bundlePath), new UTF8Encoding(true));
                string installOut;
                int installRc = RunPowerShell(installScript, out installOut);
                if (installRc != 0)
                {
                    throw new Exception("Appx 安装失败（PowerShell 退出码 " + installRc + "）。详情见上方日志。");
                }

                string pfn = ExtractMarker(installOut, "PFN:");
                if (string.IsNullOrEmpty(pfn))
                {
                    string verifyScript = Path.Combine(tmp, "verify.ps1");
                    File.WriteAllText(verifyScript,
                        "(Get-AppxPackage -Name 'ClashUwpUI' | Select-Object -First 1).PackageFamilyName",
                        new UTF8Encoding(true));
                    string verifyOut;
                    RunPowerShell(verifyScript, out verifyOut);
                    pfn = (verifyOut ?? "").Trim();
                }
                if (string.IsNullOrEmpty(pfn))
                {
                    throw new Exception("未查询到已注册的 ClashUwpUI 包。");
                }
                lock (Sync) { packageFamilyName = pfn; }
                LogLine("已安装：ClashUwpUI · 包族 " + pfn);

                try { Directory.Delete(tmp, true); } catch { }

                LogLine("安装完成。日志：" + Path.Combine(Path.GetTempPath(), "ClashUwpUI-Setup.log"));
                lock (Sync)
                {
                    state = 2;
                    percent = 100;
                    status = "安装完成。点击“完成”关闭本窗口。";
                }
                PostMessageW(hMain, WM_APP, IntPtr.Zero, IntPtr.Zero);

                if (launchChecked)
                {
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo("explorer.exe",
                            "shell:AppsFolder\\" + pfn + "!App");
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                        LogLine("已请求启动 ClashUwpUI。");
                    }
                    catch (Exception ex)
                    {
                        LogLine("启动失败（可从开始菜单手动打开）：" + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                LogLine("错误：" + ex.Message);
                lock (Sync)
                {
                    state = 3;
                    status = "安装失败：" + ex.Message;
                }
                PostMessageW(hMain, WM_APP, IntPtr.Zero, IntPtr.Zero);
            }

            try
            {
                string full;
                lock (Sync) { full = LogBuf.ToString(); }
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "ClashUwpUI-Setup.log"), full,
                    new UTF8Encoding(true));
            }
            catch
            {
            }
        }

        private static void Extract(string resourceName, string destination)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null)
                {
                    throw new Exception("安装器缺少内嵌资源：" + resourceName);
                }
                using (FileStream fs = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buffer = new byte[81920];
                    int n;
                    while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        fs.Write(buffer, 0, n);
                    }
                }
            }
        }

        private static string PsQuote(string value)
        {
            return "'" + value.Replace("'", "''") + "'";
        }

        private static string BuildDepsScript(string[] deps)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Continue'");
            sb.AppendLine("[Console]::OutputEncoding = [System.Text.Encoding]::UTF8");
            sb.AppendLine("$deps = @(");
            for (int i = 0; i < deps.Length; i++)
            {
                sb.Append("  " + PsQuote(deps[i]));
                if (i < deps.Length - 1)
                {
                    sb.Append(",");
                }
                sb.AppendLine();
            }
            sb.AppendLine(")");
            sb.AppendLine("foreach ($d in $deps) {");
            sb.AppendLine("  $n = [System.IO.Path]::GetFileName($d)");
            sb.AppendLine("  try {");
            sb.AppendLine("    Add-AppxPackage -Path $d -ErrorAction Stop");
            sb.AppendLine("    Write-Output ('DEP_OK ' + $n)");
            sb.AppendLine("  } catch {");
            sb.AppendLine("    Write-Output ('DEP_SKIP ' + $n + ' :: ' + $_.Exception.Message)");
            sb.AppendLine("  }");
            sb.AppendLine("}");
            sb.AppendLine("exit 0");
            return sb.ToString();
        }

        private static string BuildInstallScript(string bundlePath)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("[Console]::OutputEncoding = [System.Text.Encoding]::UTF8");
            sb.AppendLine("$bundle = " + PsQuote(bundlePath));
            sb.AppendLine("try {");
            sb.AppendLine("  $existing = Get-AppxPackage -Name 'ClashUwpUI' -ErrorAction SilentlyContinue");
            sb.AppendLine("  if ($existing) {");
            sb.AppendLine("    try {");
            sb.AppendLine("      Write-Output '检测到已安装版本，尝试原位更新（保留应用数据）…'");
            sb.AppendLine("      Add-AppxPackage -Path $bundle -ForceUpdateFromAnyVersion -ForceApplicationShutdown -ErrorAction Stop");
            sb.AppendLine("      Write-Output 'UPDATE_OK'");
            sb.AppendLine("    } catch {");
            sb.AppendLine("      Write-Output ('原位更新失败，回退为卸载后重装：' + $_.Exception.Message)");
            sb.AppendLine("      $existing | Remove-AppxPackage");
            sb.AppendLine("      Add-AppxPackage -Path $bundle -ErrorAction Stop");
            sb.AppendLine("      Write-Output 'REINSTALL_OK'");
            sb.AppendLine("    }");
            sb.AppendLine("  } else {");
            sb.AppendLine("    Add-AppxPackage -Path $bundle -ErrorAction Stop");
            sb.AppendLine("    Write-Output 'INSTALL_OK'");
            sb.AppendLine("  }");
            sb.AppendLine("  $app = Get-AppxPackage -Name 'ClashUwpUI' | Select-Object -First 1");
            sb.AppendLine("  if (-not $app) { throw '未找到已注册的 ClashUwpUI 包' }");
            sb.AppendLine("  Write-Output ('PACKAGE:' + $app.PackageFullName)");
            sb.AppendLine("  Write-Output ('PFN:' + $app.PackageFamilyName)");
            sb.AppendLine("  exit 0");
            sb.AppendLine("} catch {");
            sb.AppendLine("  Write-Output ('ERROR:' + $_.Exception.Message)");
            sb.AppendLine("  exit 1");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static int RunPowerShell(string scriptPath, out string stdout)
        {
            StringBuilder captured = new StringBuilder();
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" +
                            scriptPath + "\"";
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            // Windows PowerShell 5.1 的 stderr（解析期错误等）走控制台 OEM 代码页；
            // stdout 在脚本开头被设为 UTF-8，两种流分开解码才不会整段乱码。
            psi.StandardErrorEncoding =
                Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            psi.WorkingDirectory = Path.GetDirectoryName(scriptPath);

            DataReceivedEventHandler outHandler = delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null)
                {
                    captured.AppendLine(e.Data);
                    LogLine(e.Data);
                }
            };
            DataReceivedEventHandler errHandler = delegate(object sender, DataReceivedEventArgs e)
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    LogLine("[stderr] " + e.Data);
                }
            };

            using (Process p = new Process())
            {
                p.StartInfo = psi;
                p.OutputDataReceived += outHandler;
                p.ErrorDataReceived += errHandler;
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                p.WaitForExit();
                stdout = captured.ToString();
                return p.ExitCode;
            }
        }

        private static string ExtractMarker(string output, string marker)
        {
            if (output == null)
            {
                return null;
            }
            string[] lines = output.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
            foreach (string line in lines)
            {
                string t = line.Trim();
                if (t.StartsWith(marker, StringComparison.Ordinal))
                {
                    return t.Substring(marker.Length).Trim();
                }
            }
            return null;
        }
    }
}
