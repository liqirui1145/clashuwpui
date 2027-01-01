using System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.Services
{
    /// <summary>
    /// 读取系统 AccentColor，并监听 ColorValuesChanged；同时支持外观设置里的预设强调色覆盖。
    /// 规范：UWP 色彩系统 — https://learn.microsoft.com/en-us/windows/apps/design/color/
    /// 覆盖时只替换系统强调色颜色资源（SystemAccentColor 及 Light/Dark 变体）和 ClashAccentBrush；
    /// 跟随系统时移除覆盖，让原生控件重新使用系统强调色。
    /// </summary>
    internal sealed class AccentColorService
    {
        private static readonly string[] OverrideKeys =
        {
            "SystemAccentColor",
            "SystemAccentColorLight1",
            "SystemAccentColorLight2",
            "SystemAccentColorLight3",
            "SystemAccentColorDark1",
            "SystemAccentColorDark2",
            "SystemAccentColorDark3"
        };

        private readonly UISettings _uiSettings = new UISettings();
        private CoreDispatcher _dispatcher;
        private bool _started;
        private Color? _overrideColor;

        public void Start(CoreDispatcher dispatcher)
        {
            if (_started)
            {
                return;
            }

            _dispatcher = dispatcher;
            _started = true;

            ApplyCurrent();
            _uiSettings.ColorValuesChanged += OnColorValuesChanged;
        }

        /// <summary>传入 null 表示跟随系统强调色；传入颜色表示使用预设强调色。</summary>
        public void SetOverride(Color? color)
        {
            _overrideColor = color;
            if (!_started)
            {
                return;
            }

            if (_dispatcher != null)
            {
                _ = _dispatcher.RunAsync(CoreDispatcherPriority.Normal, ApplyCurrent);
            }
            else
            {
                ApplyCurrent();
            }
        }

        private void ApplyCurrent()
        {
            if (_overrideColor.HasValue)
            {
                ApplyAccent(_overrideColor.Value, true);
            }
            else
            {
                ApplyAccent(_uiSettings.GetColorValue(UIColorType.Accent), false);
            }
        }

        private async void OnColorValuesChanged(UISettings sender, object args)
        {
            if (_overrideColor.HasValue)
            {
                return;
            }

            // ColorValuesChanged 不保证在 UI 线程触发；先取色，再回到 Dispatcher 改画刷。
            var accent = sender.GetColorValue(UIColorType.Accent);
            if (_dispatcher == null)
            {
                return;
            }

            await _dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                if (!_overrideColor.HasValue)
                {
                    ApplyAccent(accent, false);
                }
            });
        }

        private static void ApplyAccent(Color accent, bool custom)
        {
            var resources = Application.Current?.Resources;
            if (resources == null)
            {
                return;
            }

            // ClashAccentBrush 直接定义在 App.xaml 的根 ResourceDictionary 中（不是合并字典），
            // 所以这里修改同一个 SolidColorBrush 实例即可让 ThemeResource 引用者实时更新。
            if (resources.ContainsKey("ClashAccentBrush") &&
                resources["ClashAccentBrush"] is SolidColorBrush brush)
            {
                brush.Color = accent;
            }

            if (custom)
            {
                // 只覆盖系统强调色资源；控件样式、悬停/按下颜色全部仍走 UWP 原生资源。
                resources["SystemAccentColor"] = accent;
                resources["SystemAccentColorLight1"] = Mix(accent, 0xFF, 0.12);
                resources["SystemAccentColorLight2"] = Mix(accent, 0xFF, 0.28);
                resources["SystemAccentColorLight3"] = Mix(accent, 0xFF, 0.55);
                resources["SystemAccentColorDark1"] = Mix(accent, 0x00, 0.12);
                resources["SystemAccentColorDark2"] = Mix(accent, 0x00, 0.28);
                resources["SystemAccentColorDark3"] = Mix(accent, 0x00, 0.55);
            }
            else
            {
                foreach (string key in OverrideKeys)
                {
                    if (resources.ContainsKey(key))
                    {
                        resources.Remove(key);
                    }
                }
            }
        }

        private static Color Mix(Color color, byte target, double amount)
        {
            byte R = (byte)Math.Round(color.R + (target - color.R) * amount);
            byte G = (byte)Math.Round(color.G + (target - color.G) * amount);
            byte B = (byte)Math.Round(color.B + (target - color.B) * amount);
            return Color.FromArgb(color.A, R, G, B);
        }
    }
}
