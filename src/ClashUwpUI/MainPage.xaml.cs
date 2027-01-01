using System;
using ClashUwpUI.Pages;
using ClashUwpUI.Services;
using ClashUwpUI.ViewModels;
using Windows.Foundation;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI
{
    /// <summary>
    /// 主窗口壳。处理导航、主题服务装配和页面切换；页面共享同一个真实内核 ViewModel。
    /// </summary>
    public sealed partial class MainPage : Page
    {
        private bool _shellInitialized;
        private bool _initialSizeRequested;
        private bool _appearanceHooked;
        private readonly AccessibilitySettings _accessibility = new AccessibilitySettings();

        public MainPage()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            ContentFrame.Navigated += (s, e) =>
            {
                if (e.Content is FrameworkElement page)
                {
                    page.Loaded += OnNavigatedPageLoaded;
                }
                SquareCornerService.Apply(ContentFrame);
                UpdateAppearanceBackground();
            };
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            var app = (App)Application.Current;

            // 启动 AccentColor 监听与 Acrylic/Reveal 的平台回退监听（只启动一次）。
            app.AttachThemeServices(RootLayout);
            app.Appearance.Attach(RootLayout);
            if (!_appearanceHooked)
            {
                _appearanceHooked = true;
                app.Appearance.Changed += OnAppearanceChanged;
                _accessibility.HighContrastChanged += OnHighContrastChanged;
            }
            SquareCornerService.Apply(RootLayout);
            UpdateAppearanceBackground();

            // 规范：Layout / effective pixels — https://learn.microsoft.com/en-us/windows/apps/design/layout/
            // 窗口启动时请求 1024 x 720，直接展示 NavigationView Expanded（Docked 左栏）形态；
            // 仍未达到 1024 时由 NavigationView 自适应到 Compact / Minimal。用户随后可自由缩放。
            if (!_initialSizeRequested)
            {
                _initialSizeRequested = true;
                var appView = ApplicationView.GetForCurrentView();
                if (!appView.IsFullScreenMode)
                {
                    appView.TryResizeView(new Size(1024, 720));
                }
            }

            // 启动 Win32 后台宿主（FullTrustProcessLauncher）并开始轮询内核状态。
            await ViewModel.StartAsync();
            app.IsUiReady = true;
            var pendingToastArgument = app.TakePendingToastArgument();
            if (!string.IsNullOrEmpty(pendingToastArgument))
            {
                await ViewModel.SendNodeAlertActionAsync(pendingToastArgument);
            }

            if (_shellInitialized)
            {
                return;
            }

            _shellInitialized = true;

            // NavigationView 在父页面 Loaded 时可能尚未完成菜单项加载；
            // 延后到 Low 优先级再选中首项，确保左侧“首页”高亮与内容同步。
            await Dispatcher.RunAsync(CoreDispatcherPriority.Low, () =>
            {
                RootNav.SelectedItem = HomeNavItem;
                NavigateToTag("home");
                SquareCornerService.Apply(RootLayout);
                UpdateAppearanceBackground();
            });
        }

        private void OnNavigatedPageLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement page)
            {
                SquareCornerService.Apply(page);
            }
            UpdateAppearanceBackground();
        }

        private async void OnAppearanceChanged(object sender, EventArgs e)
        {
            if (Dispatcher.HasThreadAccess)
            {
                UpdateAppearanceBackground();
                return;
            }

            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, UpdateAppearanceBackground);
        }

        private async void OnHighContrastChanged(AccessibilitySettings sender, object args)
        {
            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, UpdateAppearanceBackground);
        }

        /// <summary>按外观设置刷新背景层：仅首页 / 全应用、铺满 / 适应、不透明度与遮罩。</summary>
        private void UpdateAppearanceBackground()
        {
            var appearance = ((App)Application.Current).Appearance;
            if (AppBackgroundHost == null || AppBackgroundImage == null || AppBackgroundMask == null)
            {
                return;
            }

            bool isHome = ContentFrame.CurrentSourcePageType == typeof(HomePage);
            bool show = appearance.HasBackgroundImage &&
                !appearance.IsHighContrast &&
                (appearance.BackgroundScopeIndex == 1 || isHome);

            if (!show)
            {
                AppBackgroundHost.Visibility = Visibility.Collapsed;
                return;
            }

            AppBackgroundImage.Source = appearance.BackgroundImageSource;
            AppBackgroundImage.Opacity = Math.Max(0, Math.Min(1, appearance.BackgroundOpacityPercent / 100.0));
            AppBackgroundImage.Stretch = appearance.BackgroundFitIndex == 1 ? Stretch.Uniform : Stretch.UniformToFill;
            AppBackgroundMask.Opacity = Math.Max(0, Math.Min(1, appearance.MaskOpacityPercent / 100.0));
            AppBackgroundHost.Visibility = Visibility.Visible;
        }

        private void RootNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
            {
                NavigateToTag(tag);

                // Minimal / Compact 模式下选择后收起面板，避免遮挡内容区。
                if (sender.DisplayMode != NavigationViewDisplayMode.Expanded)
                {
                    sender.IsPaneOpen = false;
                }
            }
        }

        private void NavigateToTag(string tag)
        {
            Type pageType;
            switch (tag)
            {
                case "home":
                    pageType = typeof(HomePage);
                    break;
                case "mode":
                    pageType = typeof(ModeSettingsPage);
                    break;
                case "logs":
                    pageType = typeof(LogsPage);
                    break;
                case "profiles":
                    pageType = typeof(ProfilesPage);
                    break;
                case "connections":
                    pageType = typeof(ConnectionsPage);
                    break;
                case "rules":
                    pageType = typeof(RulesPage);
                    break;
                case "test":
                    pageType = typeof(UnlockTestPage);
                    break;
                case "settings":
                    pageType = typeof(AppSettingsPage);
                    break;
                case "about":
                    pageType = typeof(AboutPage);
                    break;
                default:
                    pageType = typeof(ProxyNodesPage);
                    break;
            }

            if (ContentFrame.CurrentSourcePageType == pageType)
            {
                return;
            }

            ContentFrame.Navigate(pageType);

            // 顶部导航不保留返回栈；避免键盘/鼠标后退回到旧一级页面。
            ContentFrame.BackStack.Clear();
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestRefresh();
        }
    }
}
