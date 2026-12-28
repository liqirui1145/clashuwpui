using System;
using ClashUwpUI.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    /// <summary>日志页：只处理剪贴板（UI 层）与日志文本的清空。</summary>
    public sealed partial class LogsPage : Page
    {
        public LogsPage()
        {
            InitializeComponent();
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private void CopyLogs_Click(object sender, RoutedEventArgs e)
        {
            var text = ViewModel.LogText;
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            try
            {
                var package = new DataPackage
                {
                    RequestedOperation = DataPackageOperation.Copy
                };
                package.SetText(text);
                Clipboard.SetContent(package);

                // 为保持 16299 兼容，不调用较新的 Clipboard.Flush()；应用运行期间剪贴板内容可正常粘贴。
            }
            catch (Exception)
            {
                // 复制失败时保留现有日志内容，不覆盖真实内核日志。
                LogBox.SelectAll();
            }
        }

        private void ClearLogs_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.ClearLogs();
        }
    }
}
