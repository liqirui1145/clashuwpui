using ClashUwpUI.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    /// <summary>应用设置页：把真实内核配置写入 MainViewModel 并发送到后台宿主。</summary>
    public sealed partial class AppSettingsPage : Page
    {
        public AppSettingsPage()
        {
            InitializeComponent();
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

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
