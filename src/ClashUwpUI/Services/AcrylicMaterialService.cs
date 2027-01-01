using System;
using Windows.Foundation.Metadata;
using Windows.System.Power;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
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

        private CoreDispatcher _dispatcher;
        private FrameworkElement _root;
        private bool _attached;
        private bool _hasTransparencyApi;
        private bool _backgroundActive;

        /// <summary>
        /// 背景图显示期间（一级/二级导航共用同一个 NavigationView 面板），把面板背景设为透明，
        /// 让导航栏与内容区一起遵循背景图的范围、铺满/适应、不透明度和遮罩设置。
        /// 背景隐藏或高对比度时恢复原有 Acrylic/主题回退。
        /// </summary>
        public void SetBackgroundActive(bool active)
        {
            if (_backgroundActive == active)
            {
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
                return;
            }

            if (_backgroundActive)
            {
                foreach (var key in PaneBackgroundKeys)
                {
                    resources[key] = new SolidColorBrush(Colors.Transparent);
                }
                return;
            }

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
    }
}
