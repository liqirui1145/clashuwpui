using System;
using ClashUwpUI.Controls;
using ClashUwpUI.Services;
using ClashUwpUI.ViewModels;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.Pages
{
    /// <summary>代理页：真实策略组与成员的卡片网格，点击卡片把节点切换命令下发给内核。</summary>
    public sealed partial class ProxyNodesPage : Page
    {
        private const double CardGap = 12;
        private const double CardHeight = 110;

        public ProxyNodesPage()
        {
            InitializeComponent();
            NodeGrid.ContainerContentChanging += ListItemAccessibility.OnContainerContentChanging;
            NodeGrid.ContainerContentChanging += NodeGrid_ContainerContentChanging;
            NodeGrid.SizeChanged += (s, e) => UpdateCardLayout();
            NodeGrid.Loaded += (s, e) => UpdateCardLayout();
            Loaded += ProxyNodesPage_Loaded;
            Unloaded += ProxyNodesPage_Unloaded;
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private AppearanceService Appearance => ((App)Application.Current).Appearance;

        private void ProxyNodesPage_Loaded(object sender, RoutedEventArgs e)
        {
            Appearance.Changed += OnAppearanceChanged;
            ApplyNodeAppearance();
        }

        private void ProxyNodesPage_Unloaded(object sender, RoutedEventArgs e)
        {
            Appearance.Changed -= OnAppearanceChanged;
        }

        private async void OnAppearanceChanged(object sender, EventArgs e)
        {
            if (Dispatcher.HasThreadAccess)
            {
                ApplyNodeAppearance();
                return;
            }

            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, ApplyNodeAppearance);
        }

        private void ApplyNodeAppearance()
        {
            AppearanceService appearance = Appearance;
            foreach (ProxyNodeViewModel node in ViewModel.Nodes)
            {
                node.ShowProtocolTag = appearance.ShowProtocolTag;
                node.ShowCurrentTag = appearance.ShowCurrentTag;
                node.CompactCard = appearance.CardDensityIndex == 1;
            }
        }

        private void GroupCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (GroupCombo.SelectedIndex >= 0 && GroupCombo.SelectedIndex != ViewModel.SelectedGroupIndex)
            {
                ViewModel.RequestGroup(GroupCombo.SelectedIndex);
            }
        }

        private void NodeList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is ProxyNodeViewModel node)
            {
                ViewModel.RequestNode(node);
            }
        }

        private void TestDelay_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestDelayTest();
        }

        private void NodeGrid_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            Services.SquareCornerService.Apply(args.ItemContainer);
            // 首次实化条目时 ItemsPanelRoot 才可用，这里补一次布局计算。
            UpdateCardLayout();
        }

        /// <summary>
        /// 按 GridView 可用宽度设置 ItemsWrapGrid 的卡片尺寸（参考 Clash Verge 的多列卡片，但适配 UWP epx）：
        /// &gt;= 1000 四列；700~999 三列；440~699 两列；更窄单列。
        /// GridViewItem 的右/下 12px 外边距包含在 ItemWidth 槽位内，所以 ItemWidth = floor(宽度 / 列数)，
        /// 这样 N 个槽位正好放进可用宽度，卡片内容宽度为 ItemWidth - 12。
        /// </summary>
        private void UpdateCardLayout()
        {
            double width = NodeGrid.ActualWidth;
            if (width < 40)
            {
                return;
            }

            ItemsWrapGrid wrap = NodeGrid.ItemsPanelRoot as ItemsWrapGrid;
            if (wrap == null)
            {
                wrap = FindDescendant<ItemsWrapGrid>(NodeGrid);
                if (wrap == null)
                {
                    return;
                }
            }

            int columns = width >= 1000 ? 4 : width >= 700 ? 3 : width >= 440 ? 2 : 1;
            wrap.ItemWidth = Math.Max(120, Math.Floor(width / columns));
            wrap.ItemHeight = CardHeight;
        }

        private static T FindDescendant<T>(DependencyObject root) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is T typed)
                {
                    return typed;
                }

                T found = FindDescendant<T>(child);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
