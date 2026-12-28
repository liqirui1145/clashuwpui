using ClashUwpUI.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    /// <summary>模式设置页：RadioButton 与 ViewModel.SelectedModeIndex 同步，并把选择经后台下发到 Mihomo。</summary>
    public sealed partial class ModeSettingsPage : Page
    {
        public ModeSettingsPage()
        {
            InitializeComponent();
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private void ModeRadio_Checked(object sender, RoutedEventArgs e)
        {
            var radio = sender as RadioButton;
            if (radio == null || !(radio.Tag is string tag) || !int.TryParse(tag, out int index))
            {
                return;
            }

            if (ViewModel.SelectedModeIndex != index)
            {
                ViewModel.RequestMode(index);
            }
        }
    }
}
