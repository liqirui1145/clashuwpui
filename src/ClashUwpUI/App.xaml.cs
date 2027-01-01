using System;
using System.IO;
using ClashUwpUI.Services;
using ClashUwpUI.ViewModels;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.Storage;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace ClashUwpUI
{
    /// <summary>
    /// 应用入口。只负责装配 UI、主题/材质服务和 ViewModel；不创建任何 Clash 内核或网络服务。
    /// </summary>
    public sealed partial class App : Application
    {
        private Frame _rootFrame;
        private string _pendingToastArgument;

        public App()
        {
            UnhandledException += OnAppUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => LogCrash("AppDomain", e.ExceptionObject as Exception);
            try
            {
                InitializeComponent();
                Suspending += OnSuspending;

                // 共享 ViewModel：通过 ClashBackendBridge 与 Win32 后台宿主交换命令和状态快照。
                ViewModel = new MainViewModel();
                AccentColors = new AccentColorService();
                AcrylicMaterials = new AcrylicMaterialService();
                Appearance = new AppearanceService(AccentColors);
            }
            catch (Exception ex)
            {
                LogCrash("App.ctor", ex);
                throw;
            }
        }

        public MainViewModel ViewModel { get; }

        internal AccentColorService AccentColors { get; }

        internal AcrylicMaterialService AcrylicMaterials { get; }

        internal AppearanceService Appearance { get; }

        /// <summary>UI 内容根；同时作为实际主题和 Dispatcher 的来源。</summary>
        internal FrameworkElement ThemeRoot { get; private set; }

        /// <summary>由 MainPage 注入：按 tag 切换主导航（供设置页返回箭头等子页面使用）。</summary>
        internal Action<string> NavigationRequested { get; set; }

        private static void OnAppUnhandledException(object sender, Windows.UI.Xaml.UnhandledExceptionEventArgs e)
        {
            LogCrash("UnhandledException", e.Exception ?? new Exception(e.Message));
        }

        private static void LogCrash(string stage, Exception ex)
        {
            try
            {
                string text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + stage + "]\r\n" +
                    (ex != null ? ex.ToString() : "(null)") + "\r\n\r\n";
                string path = Path.Combine(ApplicationData.Current.LocalFolder.Path, "app-crash.log");
                File.AppendAllText(path, text);
            }
            catch
            {
            }
            try
            {
                string text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + stage + "]\r\n" +
                    (ex != null ? ex.ToString() : "(null)") + "\r\n\r\n";
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "clashuwpui-crash.log"), text);
            }
            catch
            {
            }
        }

        /// <summary>界面是否已完成启动（可以接收 Toast 动作并发送后台命令）。</summary>
        internal bool IsUiReady { get; set; }

        internal string TakePendingToastArgument()
        {
            var argument = _pendingToastArgument;
            _pendingToastArgument = null;
            return argument;
        }

        private void EnsureRootFrame()
        {
            // 允许窗口缩到 320 effective pixels，满足 320 / 720 / 1024 响应式断点。
            // 初始 1024 x 720 的窗口尺寸请求在 MainPage.Loaded 中通过 TryResizeView 完成。
            var appView = ApplicationView.GetForCurrentView();
            appView.SetPreferredMinSize(new Size(320, 320));

            _rootFrame = Window.Current.Content as Frame;
            if (_rootFrame == null)
            {
                _rootFrame = new Frame
                {
                    CacheSize = 4,
                    Language = Windows.Globalization.ApplicationLanguages.Languages[0]
                };
                _rootFrame.NavigationFailed += OnNavigationFailed;
                Window.Current.Content = _rootFrame;
            }
        }

        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            try
            {
                EnsureRootFrame();
                Appearance.ApplyThemeToElement(_rootFrame);

                if (e.PrelaunchActivated == false)
                {
                    if (_rootFrame.Content == null)
                    {
                        _rootFrame.Navigate(typeof(MainPage), e.Arguments);
                    }

                    Window.Current.Activate();
                }
            }
            catch (Exception ex)
            {
                LogCrash("OnLaunched", ex);
                throw;
            }
        }

        /// <summary>
        /// 系统 Toast 按钮点击会以 foreground 激活本应用，参数在 Argument 里（action=snooze / action=switch）。
        /// 应用已就绪时直接转成后台命令；冷启动时先存起来，等 MainPage.Loaded 启动完后台再发。
        /// </summary>
        protected override void OnActivated(IActivatedEventArgs e)
        {
            base.OnActivated(e);

            string argument = null;
            if (e is ToastNotificationActivatedEventArgs toastArgs)
            {
                argument = toastArgs.Argument ?? "";
            }

            if (IsUiReady)
            {
                if (!string.IsNullOrEmpty(argument))
                {
                    _ = ViewModel.SendNodeAlertActionAsync(argument);
                }
                Window.Current.Activate();
                return;
            }

            if (!string.IsNullOrEmpty(argument))
            {
                _pendingToastArgument = argument;
            }

            EnsureRootFrame();
            Appearance.ApplyThemeToElement(_rootFrame);
            if (_rootFrame.Content == null)
            {
                _rootFrame.Navigate(typeof(MainPage), "");
            }
            Window.Current.Activate();
        }

        /// <summary>MainPage.Loaded 调用：只启动一次系统材质监听。</summary>
        internal void AttachThemeServices(FrameworkElement root)
        {
            ThemeRoot = root;
            AccentColors.Start(root.Dispatcher);
            AcrylicMaterials.Attach(root);
        }

        private void OnNavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            throw new Exception("无法加载页面：" + e.SourcePageType.FullName);
        }

        private void OnSuspending(object sender, SuspendingEventArgs e)
        {
            // 本阶段没有后台任务需要保存；保留标准 UWP 挂起入口。
            var deferral = e.SuspendingOperation.GetDeferral();
            deferral.Complete();
        }
    }
}
