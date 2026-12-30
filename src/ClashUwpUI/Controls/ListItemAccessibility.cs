using ClashUwpUI.ViewModels;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Controls
{
    /// <summary>
    /// 为 ListView 容器设置屏幕阅读器名称与说明。
    /// ItemContainerStyle 中的 {Binding} 在打包 XAML 上不生效，改为在容器实化时显式赋值。
    /// </summary>
    internal static class ListItemAccessibility
    {
        public static void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue || args.ItemContainer == null)
            {
                return;
            }

            string name = null;
            string help = null;
            if (args.Item is ProxyNodeViewModel node)
            {
                name = node.Name;
                help = node.Subtitle;
            }
            else if (args.Item is ProfileViewModel profile)
            {
                name = profile.Name;
                help = profile.Subtitle;
            }
            else if (args.Item is ConnectionViewModel connection)
            {
                name = connection.Name;
                help = connection.Subtitle;
            }
            else if (args.Item is RuleViewModel rule)
            {
                name = rule.Name;
                help = rule.Subtitle;
            }
            else if (args.Item is UnlockItemViewModel unlock)
            {
                name = unlock.AccessibilityText;
                help = "使用卡片右上角的刷新按钮重新测试该服务";
            }

            if (!string.IsNullOrEmpty(name))
            {
                AutomationProperties.SetName(args.ItemContainer, name);
            }

            if (!string.IsNullOrEmpty(help))
            {
                AutomationProperties.SetHelpText(args.ItemContainer, help);
            }
        }
    }
}
