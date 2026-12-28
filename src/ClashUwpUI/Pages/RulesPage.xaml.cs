using ClashUwpUI.ViewModels;
using ClashUwpUI.Controls;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Pages
{
    public sealed partial class RulesPage : Page
    {
        public RulesPage()
        {
            InitializeComponent();
            RuleList.ContainerContentChanging += ListItemAccessibility.OnContainerContentChanging;
        }

        public MainViewModel ViewModel { get; } = ((App)Windows.UI.Xaml.Application.Current).ViewModel;
    }
}
