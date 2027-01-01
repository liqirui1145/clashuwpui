using System;
using Windows.Foundation.Metadata;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Shapes;

namespace ClashUwpUI.Services
{
    /// <summary>
    /// 全局 90° 直角保障（用户硬规矩：任何元素、任何框必须 90° 直角）。
    /// 1) 视觉树里每个 Control 的 CornerRadius = 0（1809+ 才有该属性，旧版本跳过）；
    /// 2) 每个 Border 的 CornerRadius = 0（模板内部、卡片、标签、弹出层都覆盖）；
    /// 3) 每个 Rectangle 的 RadiusX / RadiusY = 0；
    /// 4) 用定时器扫描 VisualTreeHelper.GetOpenPopups(Window.Current)，把
    ///    ComboBox 下拉、Flyout、ToolTip、ContentDialog 等弹出层的子视觉树也清零。
    /// 原生 ToggleSwitch 模板里的胶囊轨道和圆形滑块已在 Themes/Styles.xaml 的
    /// ClashToggleSwitchStyle 里替换为矩形模板，其它控件模板内部的圆角由本服务清零。
    /// </summary>
    internal static class SquareCornerService
    {
        private static readonly bool ControlCornerSupported =
            ApiInformation.IsPropertyPresent("Windows.UI.Xaml.Controls.Control", "CornerRadius");

        private static DispatcherTimer _popupTimer;
        private static bool _applying;

        public static void Apply(DependencyObject root)
        {
            if (root == null)
            {
                return;
            }

            EnsurePopupTimer();
            ApplyCore(root);
            ApplyOpenPopups();
        }

        private static void EnsurePopupTimer()
        {
            if (_popupTimer != null)
            {
                return;
            }

            _popupTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(300)
            };
            _popupTimer.Tick += (s, e) => ApplyOpenPopups();
            _popupTimer.Start();
        }

        private static void ApplyOpenPopups()
        {
            if (_applying)
            {
                return;
            }

            _applying = true;
            try
            {
                var window = Window.Current;
                if (window == null)
                {
                    return;
                }

                var popups = VisualTreeHelper.GetOpenPopups(window);
                if (popups == null)
                {
                    return;
                }

                foreach (Popup popup in popups)
                {
                    if (popup?.Child is DependencyObject child)
                    {
                        ApplyCore(child);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                _applying = false;
            }
        }

        private static void ApplyCore(DependencyObject node)
        {
            if (node == null)
            {
                return;
            }

            // 用户明确允许的圆形/胶囊例外：单选圆点（RadioButton）与开关拉杆（ToggleSwitch）
            // 使用 Windows 原生模板外观，不参与直角清零；其余元素/框体仍保持 90° 直角。
            if (node is ToggleSwitch || node is RadioButton)
            {
                return;
            }

            if (node is Control control)
            {
                if (ControlCornerSupported)
                {
                    try
                    {
                        var zero = new CornerRadius(0);
                        if (control.CornerRadius != zero)
                        {
                            control.CornerRadius = zero;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            else if (node is Border border)
            {
                try
                {
                    var zero = new CornerRadius(0);
                    if (border.CornerRadius != zero)
                    {
                        border.CornerRadius = zero;
                    }
                }
                catch
                {
                }
            }
            else if (node is Rectangle rectangle)
            {
                try
                {
                    if (rectangle.RadiusX != 0) rectangle.RadiusX = 0;
                    if (rectangle.RadiusY != 0) rectangle.RadiusY = 0;
                }
                catch
                {
                }
            }

            int count;
            try
            {
                count = VisualTreeHelper.GetChildrenCount(node);
            }
            catch
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                DependencyObject child;
                try
                {
                    child = VisualTreeHelper.GetChild(node, i);
                }
                catch
                {
                    continue;
                }

                ApplyCore(child);
            }
        }
    }
}
