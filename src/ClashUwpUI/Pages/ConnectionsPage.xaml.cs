using ClashUwpUI.ViewModels;
using ClashUwpUI.Controls;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    public sealed partial class ConnectionsPage : Page
    {
        public ConnectionsPage()
        {
            InitializeComponent();
            ConnectionList.ContainerContentChanging += ListItemAccessibility.OnContainerContentChanging;
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private void CloseAll_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestCloseAllConnections();
        }
    }
}
