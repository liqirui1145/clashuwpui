using System;
using ClashUwpUI.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    /// <summary>关于页：版本、内核与组件、项目链接、数据来源与声明。</summary>
    public sealed partial class AboutPage : Page
    {
        private const string RepositoryUrl = "https://github.com/liqirui1145/clashuwpui";

        public AboutPage()
        {
            InitializeComponent();
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private void CopyRepository_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var package = new DataPackage();
                package.SetText(RepositoryUrl);
                Clipboard.SetContent(package);
                CopyHint.Text = "已复制到剪贴板";
            }
            catch
            {
                CopyHint.Text = "复制失败，请手动选择链接复制";
            }

            // 屏幕阅读器实时播报复制结果。
            try
            {
                var peer = FrameworkElementAutomationPeer.FromElement(CopyHint)
                    ?? FrameworkElementAutomationPeer.CreatePeerForElement(CopyHint);
                peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            catch
            {
            }
        }
    }
}
