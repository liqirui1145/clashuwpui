using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace ClashUwpUI.Controls
{
    /// <summary>MDL2 标准设置行容器：只负责排版，不承载任何业务逻辑。</summary>
    public sealed partial class SettingRow : UserControl
    {
        public static readonly DependencyProperty TitleProperty =
            DependencyProperty.Register(
                nameof(Title),
                typeof(string),
                typeof(SettingRow),
                new PropertyMetadata(string.Empty));

        public static readonly DependencyProperty DescriptionProperty =
            DependencyProperty.Register(
                nameof(Description),
                typeof(string),
                typeof(SettingRow),
                new PropertyMetadata(string.Empty));

        public static readonly DependencyProperty Description2Property =
            DependencyProperty.Register(
                nameof(Description2),
                typeof(string),
                typeof(SettingRow),
                new PropertyMetadata(string.Empty, OnDescription2Changed));

        public static readonly DependencyProperty GlyphProperty =
            DependencyProperty.Register(
                nameof(Glyph),
                typeof(string),
                typeof(SettingRow),
                new PropertyMetadata(string.Empty));

        public static readonly DependencyProperty SettingContentProperty =
            DependencyProperty.Register(
                nameof(SettingContent),
                typeof(object),
                typeof(SettingRow),
                new PropertyMetadata(null));

        public SettingRow()
        {
            InitializeComponent();
            SizeChanged += OnRowSizeChanged;
            Loaded += OnRowLoaded;
        }

        private void OnRowSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateLayoutMode(e.NewSize.Width);
        }

        private void OnRowLoaded(object sender, RoutedEventArgs e)
        {
            UpdateLayoutMode(ActualWidth);
            UpdateDescription2(Description2);
        }

        private static void OnDescription2Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is SettingRow row)
            {
                row.UpdateDescription2(e.NewValue as string);
            }
        }

        private void UpdateDescription2(string text)
        {
            if (Description2Text == null)
            {
                return;
            }

            Description2Text.Text = text ?? string.Empty;
            Description2Text.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// 行宽不足 560 epx 时把控件换到标题下方；>= 560 时排在右侧。
        /// 直接设置 Grid 附着属性，避免 UserControl 内嵌 AdaptiveTrigger/VSM 不触发的问题。
        /// </summary>
        private void UpdateLayoutMode(double width)
        {
            bool stacked = width < 560;

            Grid.SetRow(ControlHost, stacked ? 1 : 0);
            Grid.SetColumn(ControlHost, stacked ? 0 : 2);
            Grid.SetColumnSpan(ControlHost, stacked ? 3 : 1);
            ControlHost.Margin = stacked ? new Thickness(0, 8, 0, 0) : new Thickness(0);
            ControlHost.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        }

        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }

        public string Description
        {
            get => (string)GetValue(DescriptionProperty);
            set => SetValue(DescriptionProperty, value);
        }

        public string Description2
        {
            get => (string)GetValue(Description2Property);
            set => SetValue(Description2Property, value);
        }

        public string Glyph
        {
            get => (string)GetValue(GlyphProperty);
            set => SetValue(GlyphProperty, value);
        }

        public object SettingContent
        {
            get => GetValue(SettingContentProperty);
            set => SetValue(SettingContentProperty, value);
        }
    }
}
