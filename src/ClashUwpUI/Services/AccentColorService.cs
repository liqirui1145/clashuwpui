using System;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.Services
{
    /// <summary>
    /// 读取系统 AccentColor，并监听 ColorValuesChanged。
    /// 规范：UWP 色彩系统 — https://learn.microsoft.com/en-us/windows/apps/design/color/
    /// </summary>
    internal sealed class AccentColorService
    {
        private readonly UISettings _uiSettings = new UISettings();
        private CoreDispatcher _dispatcher;
        private bool _started;

        public void Start(CoreDispatcher dispatcher)
        {
            if (_started)
            {
                return;
            }

            _dispatcher = dispatcher;
            _started = true;

            ApplyAccent(_uiSettings.GetColorValue(UIColorType.Accent));
            _uiSettings.ColorValuesChanged += OnColorValuesChanged;
        }

        private async void OnColorValuesChanged(UISettings sender, object args)
        {
            // ColorValuesChanged 不保证在 UI 线程触发；先取色，再回到 Dispatcher 改画刷。
            var accent = sender.GetColorValue(UIColorType.Accent);
            if (_dispatcher == null)
            {
                return;
            }

            await _dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => ApplyAccent(accent));
        }

        private static void ApplyAccent(Windows.UI.Color accent)
        {
            var resources = Application.Current.Resources;

            // ClashAccentBrush 直接定义在 App.xaml 的根 ResourceDictionary 中（不是合并字典），
            // 所以这里修改同一个 SolidColorBrush 实例即可让 ThemeResource 引用者实时更新。
            if (resources.ContainsKey("ClashAccentBrush") &&
                resources["ClashAccentBrush"] is SolidColorBrush brush)
            {
                brush.Color = accent;
            }
        }
    }
}
