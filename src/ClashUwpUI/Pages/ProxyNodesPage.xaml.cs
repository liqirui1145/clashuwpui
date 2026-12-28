using ClashUwpUI.ViewModels;
using ClashUwpUI.Controls;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    /// <summary>代理节点页：把交互转换成真实 Mihomo 控制命令。</summary>
    public sealed partial class ProxyNodesPage : Page
    {
        public ProxyNodesPage()
        {
            InitializeComponent();
            NodeList.ContainerContentChanging += ListItemAccessibility.OnContainerContentChanging;
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private void ModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ModeCombo.SelectedIndex >= 0 && ModeCombo.SelectedIndex != ViewModel.SelectedModeIndex)
            {
                ViewModel.RequestMode(ModeCombo.SelectedIndex);
            }
        }

        private void GroupCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (GroupCombo.SelectedIndex >= 0 && GroupCombo.SelectedIndex != ViewModel.SelectedGroupIndex)
            {
                ViewModel.RequestGroup(GroupCombo.SelectedIndex);
            }
        }

        private void SystemProxyToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (SystemProxyToggle.IsOn != ViewModel.SystemProxyEnabled)
            {
                ViewModel.RequestSystemProxy(SystemProxyToggle.IsOn);
            }
        }

        private void NodeList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is ProxyNodeViewModel node)
            {
                ViewModel.RequestNode(node);
            }
        }

        private void TestDelay_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestDelayTest();
        }
    }
}
