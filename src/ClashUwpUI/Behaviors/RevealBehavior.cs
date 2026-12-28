using ClashUwpUI.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.Behaviors
{
    /// <summary>
    /// 为 ListViewItem 的模板附加 Reveal 能力检查。
    /// Loaded 时查找模板中的 RevealLayer：
    /// - Win10 1709~21H2 且 API 可用：保持 Visible，由模板 VisualState 激活 RevealBrush.State；
    /// - Win11 (build >= 22000)、高对比度、API 缺失：折叠 RevealLayer，禁用 Reveal，
    ///   普通 HoverFill / SelectedFill 仍然生效。
    ///
    /// 规范：Reveal — https://learn.microsoft.com/en-us/windows/uwp/design/style/reveal
    ///       Reveal-Focus — https://learn.microsoft.com/en-us/windows/uwp/design/style/reveal-focus
    /// </summary>
    public static class RevealBehavior
    {
        public static readonly DependencyProperty ManageProperty =
            DependencyProperty.RegisterAttached(
                "Manage",
                typeof(bool),
                typeof(RevealBehavior),
                new PropertyMetadata(false, OnManageChanged));

        public static bool GetManage(DependencyObject element)
        {
            return (bool)element.GetValue(ManageProperty);
        }

        public static void SetManage(DependencyObject element, bool value)
        {
            element.SetValue(ManageProperty, value);
        }

        private static void OnManageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var element = d as FrameworkElement;
            if (element == null)
            {
                return;
            }

            element.Loaded -= OnLoaded;
            if (e.NewValue is bool enabled && enabled)
            {
                if (element.IsLoaded)
                {
                    ApplyCapability(element);
                }
                else
                {
                    element.Loaded += OnLoaded;
                }
            }
        }

        private static void OnLoaded(object sender, RoutedEventArgs e)
        {
            var element = sender as FrameworkElement;
            if (element == null)
            {
                return;
            }

            element.Loaded -= OnLoaded;
            ApplyCapability(element);
        }

        private static void ApplyCapability(FrameworkElement element)
        {
            var revealLayer = FindDescendantByName(element, "RevealLayer");
            if (revealLayer == null)
            {
                return;
            }

            revealLayer.Visibility = PlatformCapabilities.SupportsReveal
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private static FrameworkElement FindDescendantByName(DependencyObject parent, string name)
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                var childElement = child as FrameworkElement;
                if (childElement != null && childElement.Name == name)
                {
                    return childElement;
                }

                var nested = FindDescendantByName(child, name);
                if (nested != null)
                {
                    return nested;
                }
            }

            return null;
        }
    }
}
