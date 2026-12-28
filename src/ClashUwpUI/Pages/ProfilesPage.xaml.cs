using System;
using System.Threading.Tasks;
using ClashUwpUI.ViewModels;
using ClashUwpUI.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    /// <summary>配置订阅页：导入、更新、切换、删除真实 Clash 配置档案。</summary>
    public sealed partial class ProfilesPage : Page
    {
        public ProfilesPage()
        {
            InitializeComponent();
            ProfileList.ContainerContentChanging += ListItemAccessibility.OnContainerContentChanging;
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private void ProfileList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProfileList.SelectedItem is ProfileViewModel profile)
            {
                ViewModel.SetSelectedProfile(profile);
            }
        }

        private async void ImportUrl_Click(object sender, RoutedEventArgs e)
        {
            var url = (UrlBox.Text ?? "").Trim();
            var name = (NameBox.Text ?? "").Trim();
            await ViewModel.ImportProfileUrlAsync(name, url);

            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                // 提交后清空输入框，避免订阅令牌长时间停留在界面上。
                UrlBox.Text = "";
                NameBox.Text = "";
            }
        }

        private void UpdateProfile_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.UpdateSelectedProfile();
        }

        private void ActivateProfile_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.ActivateSelectedProfile();
        }

        private void DeleteProfile_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.DeleteSelectedProfile();
        }

        private async void ImportLocal_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var picker = new FileOpenPicker
                {
                    SuggestedStartLocation = PickerLocationId.DocumentsLibrary
                };
                picker.FileTypeFilter.Add(".yaml");
                picker.FileTypeFilter.Add(".yml");
                var file = await picker.PickSingleFileAsync();
                if (file == null)
                {
                    return;
                }

                string text = await FileIO.ReadTextAsync(file);
                await ViewModel.ImportProfileFileAsync(file.Name, text);
            }
            catch (Exception ex)
            {
                ViewModel.ReportUiMessage("读取本地 YAML 失败：" + ex.Message);
            }
        }
    }
}
