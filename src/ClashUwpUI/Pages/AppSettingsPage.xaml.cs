using System;
using System.Threading.Tasks;
using ClashUwpUI.ViewModels;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace ClashUwpUI.Pages
{
    /// <summary>设置内容页：只负责右侧内容面板，左侧二级导航由 MainPage 在主导航栏原位替换显示。</summary>
    public sealed partial class AppSettingsPage : Page
    {
        private const string NoticeDismissedKey = "QuickToolsNoticeDismissed";

        private const string QuickToolsNoticeText =
            "本入口存在的目的是为了给那些订阅速率实在太糟糕的人设置的，这种情况下一般连人机验证平台和GitHub都打不开，这里面可以加速GitHub等网站（X、谷歌系、Meta系、Telegram等的不支持）。不要说我是再给Steam++打广告了，Steam++本身也是开源软件，我赚什么？！你要是有什么“第三方入口洁癖”的，还请自觉卸载本软件去用其他Clash分支，我这里真容不下你这尊大佛！！！\n\nPs：你要是有一点代码能力的可以自行删除此框，让AI Agent帮你删掉也行：）";

        private bool _noticeShowing;

        public AppSettingsPage()
        {
            InitializeComponent();
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        /// <summary>由 MainPage 的二级导航调用：切换右侧显示的分类与标题。</summary>
        public void SelectCategory(string key)
        {
            if (string.IsNullOrEmpty(key)) key = "kernel";
            if (KernelPanel == null || NetworkPanel == null || NodeCheckPanel == null ||
                QuickToolsPanel == null || KernelControlPanel == null || EmptyPanel == null ||
                SettingsCategoryTitle == null || SettingsContentScroll == null)
            {
                return;
            }

            EmptyPanel.Visibility = Visibility.Collapsed;
            KernelPanel.Visibility = key == "kernel" ? Visibility.Visible : Visibility.Collapsed;
            NetworkPanel.Visibility = key == "network" ? Visibility.Visible : Visibility.Collapsed;
            NodeCheckPanel.Visibility = key == "nodecheck" ? Visibility.Visible : Visibility.Collapsed;
            QuickToolsPanel.Visibility = key == "quicktools" ? Visibility.Visible : Visibility.Collapsed;
            KernelControlPanel.Visibility = key == "kernelcontrol" ? Visibility.Visible : Visibility.Collapsed;

            string title;
            if (key == "network") title = "网络与代理";
            else if (key == "nodecheck") title = "定时节点巡检";
            else if (key == "quicktools") title = "快捷工具";
            else if (key == "kernelcontrol") title = "内核控制";
            else title = "内核与端口";
            SettingsCategoryTitle.Text = title;

            try { SettingsContentScroll.ChangeView(null, 0, null, true); }
            catch { }
        }

        /// <summary>二级导航搜索无匹配项时显示提示。</summary>
        public void ShowNoMatch()
        {
            if (KernelPanel == null || EmptyPanel == null) return;
            KernelPanel.Visibility = Visibility.Collapsed;
            NetworkPanel.Visibility = Visibility.Collapsed;
            NodeCheckPanel.Visibility = Visibility.Collapsed;
            QuickToolsPanel.Visibility = Visibility.Collapsed;
            KernelControlPanel.Visibility = Visibility.Collapsed;
            EmptyPanel.Visibility = Visibility.Visible;
            SettingsCategoryTitle.Text = "设置";
            try { SettingsContentScroll.ChangeView(null, 0, null, true); }
            catch { }
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            Loaded -= OnLoadedShowNotice;
            Loaded += OnLoadedShowNotice;
        }

        private async void OnLoadedShowNotice(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoadedShowNotice;
            await ShowQuickToolsNoticeIfNeededAsync();
        }

        private async Task ShowQuickToolsNoticeIfNeededAsync()
        {
            if (_noticeShowing || IsQuickToolsNoticeDismissed())
            {
                return;
            }

            _noticeShowing = true;
            try
            {
                var dialog = new ContentDialog
                {
                    Title = "提示",
                    Content = new TextBlock
                    {
                        Text = QuickToolsNoticeText,
                        TextWrapping = TextWrapping.Wrap
                    },
                    CloseButtonText = "不再提示",
                    DefaultButton = ContentDialogButton.Close
                };
                dialog.CloseButtonClick += (s, args) =>
                {
                    RememberNoticeDismissed();
                    ViewModel.DismissQuickToolsNotice();
                };
                await dialog.ShowAsync();
            }
            catch
            {
                // 页面切换或已有其他弹窗时忽略；下次进入设置会再次尝试。
            }
            finally
            {
                _noticeShowing = false;
            }
        }

        private bool IsQuickToolsNoticeDismissed()
        {
            if (ViewModel.QuickToolsNoticeDismissed)
            {
                return true;
            }

            try
            {
                var container = ApplicationData.Current.LocalSettings;
                if (container.Values.ContainsKey(NoticeDismissedKey))
                {
                    var value = container.Values[NoticeDismissedKey];
                    if (value is bool dismissed && dismissed)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }

            return false;
        }

        private void RememberNoticeDismissed()
        {
            try
            {
                ApplicationData.Current.LocalSettings.Values[NoticeDismissedKey] = true;
            }
            catch
            {
            }
        }

        private void SettingToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (!(sender is ToggleSwitch toggle))
            {
                return;
            }

            switch (toggle.Tag as string)
            {
                case "allowlan":
                    if (toggle.IsOn != ViewModel.AllowLan) ViewModel.AllowLan = toggle.IsOn;
                    break;
                case "ipv6":
                    if (toggle.IsOn != ViewModel.Ipv6) ViewModel.Ipv6 = toggle.IsOn;
                    break;
                case "unifieddelay":
                    if (toggle.IsOn != ViewModel.UnifiedDelay) ViewModel.UnifiedDelay = toggle.IsOn;
                    break;
                case "tun":
                    if (toggle.IsOn != ViewModel.TunEnabled) ViewModel.TunEnabled = toggle.IsOn;
                    break;
            }
        }

        private void LogLevelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LogLevelCombo.SelectedIndex >= 0 && LogLevelCombo.SelectedIndex != ViewModel.LogLevelIndex)
            {
                ViewModel.LogLevelIndex = LogLevelCombo.SelectedIndex;
            }
        }

        private void TunStackCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TunStackCombo.SelectedIndex >= 0 && TunStackCombo.SelectedIndex != ViewModel.TunStackIndex)
            {
                ViewModel.TunStackIndex = TunStackCombo.SelectedIndex;
            }
        }

        private void ApplySettings_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.ApplySettings();
        }

        private void RestartCore_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestRestartCore();
        }

        private void SaveNodeCheck_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestSaveNodeCheck();
        }

        private void NodeCheckNow_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestNodeCheckNow();
        }

        private void LaunchSteamPp_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.LaunchSteamPp();
        }

        private void HideQuickTools_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.HideQuickTools();
        }
    }
}
