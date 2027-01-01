using System;
using ClashUwpUI.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    /// <summary>外观页：主题、强调色、背景图与节点卡片显示；设置立即生效并持久化到 LocalState\appearance.json。</summary>
    public sealed partial class AppearancePage : Page
    {
        public AppearancePage()
        {
            InitializeComponent();
        }

        public AppearanceService Appearance { get; } = ((App)Application.Current).Appearance;

        private async void SelectBackground_Click(object sender, RoutedEventArgs e)
        {
            await Appearance.PickBackgroundAsync();
        }

        private async void ClearBackground_Click(object sender, RoutedEventArgs e)
        {
            await Appearance.ClearBackgroundAsync();
        }
    }
}
