using System;
using System.ComponentModel;
using ClashUwpUI.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    /// <summary>首页仪表盘：汇总配置、网络接管方式、代理模式与实时流量；操作直接下发到真实内核。</summary>
    public sealed partial class HomePage : Page
    {
        private readonly DispatcherTimer _trafficTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };

        public HomePage()
        {
            InitializeComponent();
            Loaded += HomePage_Loaded;
            Unloaded += HomePage_Unloaded;
            _trafficTimer.Tick += (s, e) => UpdateTrafficChart();
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private void HomePage_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateTrafficChart();
            _trafficTimer.Start();
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        private void HomePage_Unloaded(object sender, RoutedEventArgs e)
        {
            _trafficTimer.Stop();
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }

        /// <summary>
        /// 屏幕阅读器实时播报：内核状态与 IP 纯净度结论变化时，对已设置 LiveSetting 的文本触发 LiveRegionChanged。
        /// </summary>
        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.BackendStatusText))
            {
                RaiseLiveRegion(BackendStatusValueText);
            }
            else if (e.PropertyName == nameof(MainViewModel.PuritySummaryText))
            {
                RaiseLiveRegion(PuritySummaryTextBlock);
            }
        }

        private static void RaiseLiveRegion(FrameworkElement element)
        {
            if (element == null)
            {
                return;
            }

            try
            {
                var peer = FrameworkElementAutomationPeer.FromElement(element)
                    ?? FrameworkElementAutomationPeer.CreatePeerForElement(element);
                peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            catch
            {
            }
        }

        private void UpdateTrafficChart()
        {
            ViewModel.SnapshotTraffic(out double[] upload, out double[] download);
            TrafficChartControl.SetSeries(upload, download);
        }

        private void SystemProxyToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (SystemProxyToggle.IsOn != ViewModel.SystemProxyEnabled)
            {
                ViewModel.RequestSystemProxy(SystemProxyToggle.IsOn);
            }
        }

        private void TunToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (TunToggle.IsOn != ViewModel.TunEnabled)
            {
                ViewModel.TunEnabled = TunToggle.IsOn;
                ViewModel.ApplySettings();
            }
        }

        private void ModeButton_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton radio && radio.Tag is string tag && int.TryParse(tag, out int index))
            {
                if (index != ViewModel.SelectedModeIndex)
                {
                    ViewModel.RequestMode(index);
                }
            }
        }

        private void IpRefresh_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestIpRefresh();
        }

        private void IpEye_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.ToggleIpVisibility();
        }

        private void AutostartToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (AutostartToggle.IsOn != ViewModel.AutostartEnabled)
            {
                ViewModel.RequestAutostart(AutostartToggle.IsOn);
            }
        }

        private void PurityCheck_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestPurityCheck();
        }
    }
}
