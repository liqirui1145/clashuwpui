using System;
using System.ComponentModel;
using ClashUwpUI.Controls;
using ClashUwpUI.Services;
using ClashUwpUI.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.Pages
{
    /// <summary>测试页（解锁测试）：把解锁测试命令下发给后台，并把后台结果按卡片展示。</summary>
    public sealed partial class UnlockTestPage : Page
    {
        private const double CardHeight = 148;

        public UnlockTestPage()
        {
            InitializeComponent();
            UnlockGrid.ContainerContentChanging += ListItemAccessibility.OnContainerContentChanging;
            UnlockGrid.ContainerContentChanging += UnlockGrid_ContainerContentChanging;
            UnlockGrid.SizeChanged += (s, e) => UpdateCardLayout();
            UnlockGrid.Loaded += (s, e) => UpdateCardLayout();
            Loaded += UnlockTestPage_Loaded;
            Unloaded += UnlockTestPage_Unloaded;
        }

        public MainViewModel ViewModel { get; } = ((App)Application.Current).ViewModel;

        private void UnlockTestPage_Loaded(object sender, RoutedEventArgs e)
        {
            foreach (var item in ViewModel.UnlockItems)
            {
                item.PropertyChanged -= UnlockItem_PropertyChanged;
                item.PropertyChanged += UnlockItem_PropertyChanged;
            }
        }

        private void UnlockTestPage_Unloaded(object sender, RoutedEventArgs e)
        {
            foreach (var item in ViewModel.UnlockItems)
            {
                item.PropertyChanged -= UnlockItem_PropertyChanged;
            }
        }

        private void UnlockItem_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (!(sender is UnlockItemViewModel item) || e.PropertyName != nameof(UnlockItemViewModel.AccessibilityText))
            {
                return;
            }

            var container = UnlockGrid.ContainerFromItem(item) as GridViewItem;
            if (container != null)
            {
                AutomationProperties.SetName(container, item.AccessibilityText);
            }
        }

        private void TestAll_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.RequestUnlockTestAll();
        }

        private void ItemRefresh_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.DataContext is UnlockItemViewModel item)
            {
                ViewModel.RequestUnlockTestItem(item);
            }
        }

        private void UnlockGrid_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            SquareCornerService.Apply(args.ItemContainer);
            UpdateCardLayout();
        }

        /// <summary>
        /// 按 GridView 可用宽度设置 ItemsWrapGrid 的卡片尺寸：
        /// 宽度 >= 540 epx 两列，更窄单列。ItemWidth = floor(宽度 / 列数)，
        /// 每个 GridViewItem 右/下 12px 外边距计入槽位，卡片内容宽度 = ItemWidth - 12。
        /// </summary>
        private void UpdateCardLayout()
        {
            double width = UnlockGrid.ActualWidth;
            if (width < 40)
            {
                return;
            }

            ItemsWrapGrid wrap = UnlockGrid.ItemsPanelRoot as ItemsWrapGrid;
            if (wrap == null)
            {
                wrap = FindDescendant<ItemsWrapGrid>(UnlockGrid);
                if (wrap == null)
                {
                    return;
                }
            }

            int columns = width >= 540 ? 2 : 1;
            wrap.ItemWidth = Math.Max(220, Math.Floor(width / columns));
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
