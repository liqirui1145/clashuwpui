using System;
using System.Collections.Generic;
using Windows.Foundation.Metadata;
using Windows.System.Power;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.Services
{
    /// <summary>
    /// Acrylic 回退保障层：
    /// 1) 原生 AcrylicBrush 带 FallbackColor，系统关闭透明效果 / 节电 / 高对比度时自动回退；
    /// 2) 本服务再监听 AdvancedEffectsEnabled、EnergySaverStatus、HighContrast，
    ///    主动把导航面板资源替换为不透明 SolidColorBrush，避免不同 Windows 10 版本表现差异；
    /// 3) 高对比度完全交给 Themes/Materials.xaml 的 HighContrast 主题字典（系统窗口色）。
    ///
    /// 规范：UWP Acrylic — https://learn.microsoft.com/en-us/windows/apps/design/style/acrylic
    ///
    /// 注意：仍然先用 ApiInformation.IsPropertyPresent / IsEventPresent 判断
    /// UISettings.AdvancedEffectsEnabled（1703/v4 引入，1709 可用），
    /// 让同一份二进制在更老或裁剪过的系统版本上也不会访问不存在的成员。
    /// </summary>
    internal sealed class AcrylicMaterialService
    {
        private static readonly string[] PaneBackgroundKeys =
        {
            "NavigationViewExpandedPaneBackground",
            "NavigationViewDefaultPaneBackground",
            "NavigationViewCompactPaneBackground"
        };

        private readonly UISettings _uiSettings = new UISettings();
        private readonly AccessibilitySettings _accessibility = new AccessibilitySettings();
        private readonly SolidColorBrush _transparentPaneBrush = new SolidColorBrush(Colors.Transparent);
        private readonly List<PaneBrushEntry> _paneBrushes = new List<PaneBrushEntry>();
        private readonly List<PaneOverride> _paneOverrides = new List<PaneOverride>();

        private CoreDispatcher _dispatcher;
        private FrameworkElement _root;
        private bool _attached;
        private bool _hasTransparencyApi;
        private bool _backgroundActive;
        private bool _paneBrushesScanned;

        private enum PanePropertyKind
        {
            ControlBackground,
            PanelBackground,
            BorderBackground,
            SplitViewPaneBackground
        }

        private sealed class PaneBrushEntry
        {
            public string ThemeKey;
            public string Key;
            public Brush Brush;
        }

        private sealed class PaneOverride
        {
            public object Target;
            public PanePropertyKind Kind;
            public Brush Original;
            public string Key;
        }

        /// <summary>
        /// 背景图显示期间（一级/二级导航共用同一个 NavigationView 面板），把面板背景设为透明，
        /// 让导航栏与内容区一起遵循背景图的范围、铺满/适应、不透明度和遮罩设置。
        /// 背景隐藏或高对比度时恢复原有 Acrylic/主题回退。
        /// </summary>
        public void SetBackgroundActive(bool active)
        {
            if (_backgroundActive == active)
            {
                // 页面切换或模板重建后需要重新盖住导航面板（只改 Brush 实例不够，主题字典的换值不会刷新已绑定的 ThemeResource）。
                if (active)
                {
                    Refresh();
                }
                return;
            }
            _backgroundActive = active;
            Refresh();
        }

        public void Attach(FrameworkElement root)
        {
            if (_attached)
            {
                return;
            }

            _attached = true;
            _dispatcher = root.Dispatcher;
            _root = root;

            root.ActualThemeChanged += OnActualThemeChanged;
            _accessibility.HighContrastChanged += OnHighContrastChanged;
            PowerManager.EnergySaverStatusChanged += OnEnergySaverStatusChanged;

            _hasTransparencyApi =
                ApiInformation.IsPropertyPresent("Windows.UI.ViewManagement.UISettings", "AdvancedEffectsEnabled") &&
                ApiInformation.IsEventPresent("Windows.UI.ViewManagement.UISettings", "AdvancedEffectsEnabledChanged");

            if (_hasTransparencyApi)
            {
                _uiSettings.AdvancedEffectsEnabledChanged += OnAdvancedEffectsChanged;
            }

            Refresh();
        }

        private void OnActualThemeChanged(FrameworkElement sender, object args)
        {
            Refresh();
        }

        private async void OnHighContrastChanged(AccessibilitySettings sender, object args)
        {
            await RunOnUiAsync();
        }

        private async void OnAdvancedEffectsChanged(UISettings sender, object args)
        {
            await RunOnUiAsync();
        }

        private async void OnEnergySaverStatusChanged(object sender, object args)
        {
            await RunOnUiAsync();
        }

        private async System.Threading.Tasks.Task RunOnUiAsync()
        {
            var dispatcher = _dispatcher;
            if (dispatcher == null)
            {
                return;
            }

            await dispatcher.RunAsync(CoreDispatcherPriority.Normal, Refresh);
        }

        private void Refresh()
        {
            if (!_attached)
            {
                return;
            }

            var resources = Application.Current.Resources;

            // 高对比度由 ThemeDictionaries/HighContrast 提供系统色纯色画刷；
            // 清掉显式覆盖，让主题字典生效。
            if (_accessibility.HighContrast)
            {
                RemoveExplicitFallback(resources);
                RestorePaneOverrides();
                return;
            }

            if (_backgroundActive)
            {
                foreach (var key in PaneBackgroundKeys)
                {
                    resources[key] = _transparentPaneBrush;
                }
                ApplyPaneOverrides();
                return;
            }

            RestorePaneOverrides();

            if (!PlatformCapabilities.SupportsAcrylic)
            {
                RemoveExplicitFallback(resources);
                return;
            }

            bool transparencyDisabled = _hasTransparencyApi && !ReadAdvancedEffectsEnabled();
            bool energySaverOn = ReadEnergySaverOn();

            if (!transparencyDisabled && !energySaverOn)
            {
                // 允许亚克力：恢复 Themes/Materials.xaml 中按主题定义的 HostBackdrop AcrylicBrush。
                RemoveExplicitFallback(resources);
                return;
            }

            // 根元素使用主题继承，其 ActualTheme 已解析为 Dark / Light。
            bool dark = _root != null && _root.ActualTheme == ElementTheme.Dark;

            var fallback = dark
                ? Color.FromArgb(255, 32, 32, 32)
                : Color.FromArgb(255, 243, 243, 243);

            foreach (var key in PaneBackgroundKeys)
            {
                resources[key] = new SolidColorBrush(fallback);
            }
        }

        private bool ReadAdvancedEffectsEnabled()
        {
            try
            {
                return _uiSettings.AdvancedEffectsEnabled;
            }
            catch
            {
                // 若系统在查询瞬间不可用，按“透明效果开启”处理，由原生 AcrylicBrush.FallbackColor 兜底。
                return true;
            }
        }

        private static bool ReadEnergySaverOn()
        {
            try
            {
                return PowerManager.EnergySaverStatus == EnergySaverStatus.On;
            }
            catch
            {
                return false;
            }
        }

        private static void RemoveExplicitFallback(ResourceDictionary resources)
        {
            foreach (var key in PaneBackgroundKeys)
            {
                // 仅移除本服务写入根字典的覆盖；主题字典中的同名资源不受影响。
                if (resources.ContainsKey(key))
                {
                    resources.Remove(key);
                }
            }
        }

        // ------------------------- 导航面板透明（真正盖掉模板里的 AcrylicBrush） -------------------------
        //
        // NavigationView 的模板内部用 {ThemeResource NavigationViewExpandedPaneBackground} 等 AcrylicBrush。
        // 只把这些键写进 Application.Current.Resources 并不会让已绑定的 ThemeResource 重算；AcrylicBrush 也不能
        // 像普通 SolidColorBrush 那样改 Color。因此这里在视觉树里找到实际承载面板背景的元素（SplitView.PaneBackground、
        // 或 Background 为面板 AcrylicBrush / 主题字典面板画刷的元素）并临时替换成透明画刷；关闭开关 / 恢复背景时还原。

        private void ApplyPaneOverrides()
        {
            RestorePaneOverrides();
            if (!_backgroundActive || _root == null)
            {
                return;
            }
            EnsurePaneBrushes();
            WalkPaneTree(_root);
        }

        private void EnsurePaneBrushes()
        {
            if (_paneBrushesScanned)
            {
                return;
            }
            _paneBrushesScanned = true;
            try
            {
                if (Application.Current != null)
                {
                    ScanPaneBrushes(Application.Current.Resources);
                }
            }
            catch
            {
            }
        }

        private void ScanPaneBrushes(ResourceDictionary dict)
        {
            if (dict == null)
            {
                return;
            }
            try
            {
                foreach (string themeKey in new string[] { "Default", "Light", "HighContrast" })
                {
                    if (!dict.ThemeDictionaries.ContainsKey(themeKey)) continue;
                    var themeDict = dict.ThemeDictionaries[themeKey] as ResourceDictionary;
                    if (themeDict == null) continue;
                    foreach (string key in PaneBackgroundKeys)
                    {
                        if (!themeDict.ContainsKey(key)) continue;
                        var brush = themeDict[key] as Brush;
                        if (brush != null) AddPaneBrush(themeKey, key, brush);
                    }
                }
            }
            catch
            {
            }
            try
            {
                foreach (ResourceDictionary merged in dict.MergedDictionaries)
                {
                    ScanPaneBrushes(merged);
                }
            }
            catch
            {
            }
        }

        private void AddPaneBrush(string themeKey, string key, Brush brush)
        {
            foreach (PaneBrushEntry entry in _paneBrushes)
            {
                if (ReferenceEquals(entry.Brush, brush)) return;
            }
            _paneBrushes.Add(new PaneBrushEntry { ThemeKey = themeKey, Key = key, Brush = brush });
        }

        private bool IsPaneBrush(Brush brush, out string key)
        {
            key = null;
            if (brush == null)
            {
                return false;
            }
            foreach (PaneBrushEntry entry in _paneBrushes)
            {
                if (ReferenceEquals(entry.Brush, brush))
                {
                    key = entry.Key;
                    return true;
                }
            }
            // NavigationView 默认用 AcrylicBrush 画面板背景；页面内容里没有其它 AcrylicBrush。
            if (brush is AcrylicBrush)
            {
                return true;
            }
            return false;
        }

        private void WalkPaneTree(DependencyObject node)
        {
            if (node == null)
            {
                return;
            }
            int count = 0;
            try
            {
                count = VisualTreeHelper.GetChildrenCount(node);
            }
            catch
            {
                count = 0;
            }
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = null;
                try
                {
                    child = VisualTreeHelper.GetChild(node, i);
                }
                catch
                {
                    child = null;
                }
                if (child == null)
                {
                    continue;
                }
                string key;
                try
                {
                    SplitView splitView = child as SplitView;
                    if (splitView != null && IsPaneBrush(splitView.PaneBackground, out key))
                    {
                        _paneOverrides.Add(new PaneOverride
                        {
                            Target = splitView,
                            Kind = PanePropertyKind.SplitViewPaneBackground,
                            Original = splitView.PaneBackground,
                            Key = key
                        });
                        splitView.PaneBackground = _transparentPaneBrush;
                    }

                    Control control = child as Control;
                    if (control != null && IsPaneBrush(control.Background, out key))
                    {
                        _paneOverrides.Add(new PaneOverride
                        {
                            Target = control,
                            Kind = PanePropertyKind.ControlBackground,
                            Original = control.Background,
                            Key = key
                        });
                        control.Background = _transparentPaneBrush;
                    }
                    else
                    {
                        Panel panel = child as Panel;
                        if (panel != null && IsPaneBrush(panel.Background, out key))
                        {
                            _paneOverrides.Add(new PaneOverride
                            {
                                Target = panel,
                                Kind = PanePropertyKind.PanelBackground,
                                Original = panel.Background,
                                Key = key
                            });
                            panel.Background = _transparentPaneBrush;
                        }
                        else
                        {
                            Border border = child as Border;
                            if (border != null && IsPaneBrush(border.Background, out key))
                            {
                                _paneOverrides.Add(new PaneOverride
                                {
                                    Target = border,
                                    Kind = PanePropertyKind.BorderBackground,
                                    Original = border.Background,
                                    Key = key
                                });
                                border.Background = _transparentPaneBrush;
                            }
                        }
                    }
                }
                catch
                {
                }
                WalkPaneTree(child);
            }
        }

        private void RestorePaneOverrides()
        {
            foreach (PaneOverride item in _paneOverrides)
            {
                try
                {
                    Brush target = ResolvePaneBrush(item.Key) ?? item.Original;
                    switch (item.Kind)
                    {
                        case PanePropertyKind.SplitViewPaneBackground:
                            ((SplitView)item.Target).PaneBackground = target;
                            break;
                        case PanePropertyKind.ControlBackground:
                            ((Control)item.Target).Background = target;
                            break;
                        case PanePropertyKind.PanelBackground:
                            ((Panel)item.Target).Background = target;
                            break;
                        case PanePropertyKind.BorderBackground:
                            ((Border)item.Target).Background = target;
                            break;
                    }
                }
                catch
                {
                }
            }
            _paneOverrides.Clear();
        }

        private Brush ResolvePaneBrush(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }
            string themeKey = "Default";
            try
            {
                if (_accessibility.HighContrast)
                {
                    themeKey = "HighContrast";
                }
                else if (_root != null && _root.ActualTheme == ElementTheme.Light)
                {
                    themeKey = "Light";
                }
            }
            catch
            {
            }
            foreach (PaneBrushEntry entry in _paneBrushes)
            {
                if (entry.ThemeKey == themeKey && entry.Key == key)
                {
                    return entry.Brush;
                }
            }
            return null;
        }
    }
}
