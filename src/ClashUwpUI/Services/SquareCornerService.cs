using Windows.Foundation.Metadata;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.Services
{
    /// <summary>
    /// 把界面中所有 Control 的 CornerRadius 设为 0（90° 纯直角）。
    /// Control.CornerRadius 是 Windows 10 1809 (17763) 才有的属性；在 1709 上自动跳过，保持原生轮廓。
    /// 运行时遍历视觉树，覆盖 Button / TextBox / ComboBox / ToggleSwitch / GridViewItem / CommandBar 等原生控件。
    /// </summary>
    internal static class SquareCornerService
    {
        private static readonly bool Supported =
            ApiInformation.IsPropertyPresent("Windows.UI.Xaml.Controls.Control", "CornerRadius");

        public static void Apply(DependencyObject root)
        {
            if (root == null || !Supported)
            {
                return;
            }

            ApplyCore(root);
        }

        private static void ApplyCore(DependencyObject node)
        {
            if (node is Control control)
            {
                try
                {
                    control.CornerRadius = new CornerRadius(0);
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
