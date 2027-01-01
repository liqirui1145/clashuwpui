using System;
using System.Collections.Generic;
using System.Linq;
using ClashUwpUI.Pages;
using ClashUwpUI.Services;
using ClashUwpUI.ViewModels;
using Windows.Foundation;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

namespace ClashUwpUI
{
    /// <summary>
    /// 主窗口壳。处理导航、主题服务装配和页面切换；页面共享同一个真实内核 ViewModel。
    /// 进入“设置”时一级导航栏原位替换为二级导航栏（返回箭头+搜索+设置大类），返回后恢复一级导航并清空右侧内容。
    /// </summary>
    public sealed partial class MainPage : Page
    {
        private bool _shellInitialized;
        private bool _initialSizeRequested;
        private bool _appearanceHooked;
        private readonly AccessibilitySettings _accessibility = new AccessibilitySettings();

        private readonly List<NavigationViewItem> _primaryMenuItems = new List<NavigationViewItem>();
        private readonly List<NavigationViewItem> _settingsMenuItems = new List<NavigationViewItem>();
        private readonly Dictionary<string, string> _settingsKeywords = new Dictionary<string, string>();
        private bool _settingsMode;
        private bool _suppressNav;
        private bool _suppressSearch;
        private bool _blankContent;
        private string _currentSettingsKey = "kernel";
        private string _pendingSettingsCategory;

        public MainPage()
        {
            InitializeComponent();
            Loaded += OnLoaded;

            foreach (object obj in RootNav.MenuItems)
            {
                if (obj is NavigationViewItem item)
                {
                    _primaryMenuItems.Add(item);
                }
            }

            AddSettingsItem("内核与端口", "\uE774", "kernel",
                "内核 端口 混合 代理端口 日志 级别 延迟 测试 地址 port log level delay test url");
            AddSettingsItem("网络与代理", "\uE968", "network",
                "网络 代理 局域网 ipv6 统一延迟 TUN 协议栈 系统代理 绕过 allow lan unified stack proxy bypass");
            AddSettingsItem("定时巡检", "\uE916", "nodecheck",
                "定时 节点 巡检 测速 提醒 稍后 切换 间隔 网址 node check snooze");
            AddSettingsItem("快捷工具", "\uE768", "quicktools",
                "快捷 工具 Steam++ Watt Toolkit 启动 launch");
            AddSettingsItem("内核控制", "\uE713", "kernelcontrol",
                "内核 控制 状态 版本 控制器 重启 应用 restart apply");

            ContentFrame.Navigated += OnContentFrameNavigated;
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private void AddSettingsItem(string name, string glyph, string key, string keywords)
        {
            var item = new NavigationViewItem
            {
                Content = name,
                Tag = "settings:" + key,
                Visibility = Visibility.Collapsed
            };
            item.Icon = new FontIcon
            {
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                Glyph = glyph
            };
            _settingsMenuItems.Add(item);
            _settingsKeywords[key] = keywords;
            RootNav.MenuItems.Add(item);
        }

        private void OnContentFrameNavigated(object sender, NavigationEventArgs e)
        {
            if (e.Content is FrameworkElement page)
            {
                page.Loaded += OnNavigatedPageLoaded;
            }

            if (_settingsMode && e.Content is AppSettingsPage settingsPage)
            {
                string pending = _pendingSettingsCategory ?? _currentSettingsKey;
                _pendingSettingsCategory = null;
                settingsPage.SelectCategory(pending);
            }

            SquareCornerService.Apply(ContentFrame);
            UpdateAppearanceBackground();
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            var app = (App)Application.Current;

            // 启动 AccentColor 监听与 Acrylic/Reveal 的平台回退监听（只启动一次）。
            app.AttachThemeServices(RootLayout);
            app.NavigationRequested = SelectMainTag;
            app.Appearance.Attach(RootLayout);
            if (!_appearanceHooked)
            {
                _appearanceHooked = true;
                app.Appearance.Changed += OnAppearanceChanged;
                _accessibility.HighContrastChanged += OnHighContrastChanged;
            }
            SquareCornerService.Apply(RootLayout);
            UpdateAppearanceBackground();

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

        /// <summary>按外观设置刷新背景层：仅首页 / 全应用、铺满 / 适应、不透明度与遮罩。返回后空白面板也保留壁纸。</summary>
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
                (appearance.BackgroundScopeIndex == 1 || isHome || _blankContent);

            // 一级/二级导航栏共用 NavigationView 面板背景：用户开启“导航栏跟随壁纸”且壁纸显示时，
            // 面板透明，同步透出同一张壁纸并沿用范围、填充、不透明度与遮罩；关闭时保持原生 Acrylic/主题背景。
            ((App)Application.Current).AcrylicMaterials.SetBackgroundActive(show && appearance.NavBarFollowsBackground);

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
            if (_suppressNav)
            {
                return;
            }

            if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
            {
                if (tag == "settings")
                {
                    EnterSettingsMode();
                    return;
                }
                if (tag.StartsWith("settings:", StringComparison.Ordinal))
                {
                    ShowSettingsCategory(tag.Substring("settings:".Length));
                    return;
                }

                _blankContent = false;
                PageCommandBar.Visibility = Visibility.Visible;
                ContentFrame.Visibility = Visibility.Visible;
                NavigateToTag(tag);
                UpdateAppearanceBackground();

                // Minimal / Compact 模式下选择后收起面板，避免遮挡内容区。
                if (sender.DisplayMode != NavigationViewDisplayMode.Expanded)
                {
                    sender.IsPaneOpen = false;
                }
            }
        }

        /// <summary>点一级导航“设置”：一级导航栏原位替换为二级导航栏（返回箭头+搜索+设置大类）。</summary>
        private void EnterSettingsMode()
        {
            if (_settingsMode)
            {
                return;
            }

            _settingsMode = true;
            _currentSettingsKey = "kernel";
            _blankContent = false;
            PageCommandBar.Visibility = Visibility.Visible;
            ContentFrame.Visibility = Visibility.Visible;
            SettingsPaneHeader.Visibility = Visibility.Visible;

            _suppressSearch = true;
            SettingsSearchBox.Text = "";
            _suppressSearch = false;

            _suppressNav = true;
            foreach (NavigationViewItem item in _primaryMenuItems)
            {
                item.Visibility = Visibility.Collapsed;
            }
            foreach (NavigationViewItem item in _settingsMenuItems)
            {
                item.Visibility = Visibility.Visible;
            }
            _suppressNav = false;

            RootNav.SelectedItem = _settingsMenuItems[0];
            ShowSettingsCategory("kernel");
        }

        /// <summary>点二级导航返回箭头：恢复一级导航，右侧面板清空（保留主题底色/壁纸）。</summary>
        private void SettingsPaneBack_Click(object sender, RoutedEventArgs e)
        {
            ExitSettingsToBlank();
        }

        private void ExitSettingsToBlank()
        {
            if (!_settingsMode)
            {
                return;
            }

            _suppressNav = true;
            _settingsMode = false;
            _suppressSearch = true;
            SettingsSearchBox.Text = "";
            _suppressSearch = false;

            foreach (NavigationViewItem item in _primaryMenuItems)
            {
                item.Visibility = Visibility.Visible;
            }
            RootNav.SelectedItem = null;
            foreach (NavigationViewItem item in _primaryMenuItems)
            {
                item.IsSelected = false;
            }
            foreach (NavigationViewItem item in _settingsMenuItems)
            {
                item.Visibility = Visibility.Collapsed;
            }
            SettingsPaneHeader.Visibility = Visibility.Collapsed;
            _suppressNav = false;

            _blankContent = true;
            PageCommandBar.Visibility = Visibility.Collapsed;
            ContentFrame.Visibility = Visibility.Collapsed;
            UpdateAppearanceBackground();
        }

        private void SettingsSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (!_settingsMode || _suppressSearch)
            {
                return;
            }
            FilterSettingsMenu(sender.Text ?? "");
        }

        private void FilterSettingsMenu(string query)
        {
            query = (query ?? "").Trim();
            List<NavigationViewItem> filtered;
            if (query.Length == 0)
            {
                filtered = new List<NavigationViewItem>(_settingsMenuItems);
            }
            else
            {
                filtered = _settingsMenuItems.Where(item =>
                {
                    string name = (item.Content as string) ?? "";
                    string tag = (item.Tag as string) ?? "";
                    string key = tag.StartsWith("settings:", StringComparison.Ordinal) ? tag.Substring("settings:".Length) : tag;
                    string keywords;
                    if (!_settingsKeywords.TryGetValue(key, out keywords)) keywords = "";
                    return name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                           keywords.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                }).ToList();
            }

            _suppressNav = true;
            var visibleSet = new HashSet<NavigationViewItem>(filtered);
            foreach (NavigationViewItem item in _settingsMenuItems)
            {
                item.Visibility = visibleSet.Contains(item) ? Visibility.Visible : Visibility.Collapsed;
            }
            _suppressNav = false;

            if (filtered.Count == 0)
            {
                RootNav.SelectedItem = null;
                if (ContentFrame.Content is AppSettingsPage page)
                {
                    page.ShowNoMatch();
                }
                return;
            }

            NavigationViewItem target = filtered.FirstOrDefault(i =>
                string.Equals(i.Tag as string, "settings:" + _currentSettingsKey, StringComparison.Ordinal)) ?? filtered[0];
            RootNav.SelectedItem = target;
            string targetKey = (target.Tag as string) ?? "";
            if (targetKey.StartsWith("settings:", StringComparison.Ordinal))
            {
                targetKey = targetKey.Substring("settings:".Length);
            }
            ShowSettingsCategory(targetKey);
        }

        /// <summary>右侧内容显示指定设置分类；页面未加载时先导航再切分类。</summary>
        private void ShowSettingsCategory(string key)
        {
            if (string.IsNullOrEmpty(key)) key = "kernel";
            _currentSettingsKey = key;
            _blankContent = false;
            PageCommandBar.Visibility = Visibility.Visible;
            ContentFrame.Visibility = Visibility.Visible;

            if (ContentFrame.Content is AppSettingsPage page)
            {
                page.SelectCategory(key);
                UpdateAppearanceBackground();
            }
            else
            {
                _pendingSettingsCategory = key;
                NavigateToTag("settings");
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
                case "appearance":
                    pageType = typeof(AppearancePage);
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

        /// <summary>供子页面按 tag 切换主导航（优先恢复一级导航后再选）。</summary>
        private void SelectMainTag(string tag)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return;
            }

            if (_settingsMode)
            {
                ExitSettingsToBlank();
            }

            foreach (NavigationViewItem item in _primaryMenuItems)
            {
                if (item.Tag is string itemTag && string.Equals(itemTag, tag, StringComparison.Ordinal))
                {
                    if (ReferenceEquals(RootNav.SelectedItem, item))
                    {
                        NavigateToTag(tag);
                    }
                    else
                    {
                        RootNav.SelectedItem = item;
                    }
                    return;
                }
            }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestRefresh();
        }
    }
}
