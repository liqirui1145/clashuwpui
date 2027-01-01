using System.ComponentModel;
using System.Runtime.CompilerServices;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.ViewModels
{
    /// <summary>代理组成员（节点或嵌套策略组）的 UI 绑定模型。</summary>
    public sealed class ProxyNodeViewModel : INotifyPropertyChanged
    {
        private string _name;
        private string _type;
        private int _latency;
        private bool _isCurrent;
        private bool _isAlive;
        private bool _isSelectable;
        private bool _showProtocolTag = DefaultShowProtocolTag;
        private bool _showCurrentTag = DefaultShowCurrentTag;
        private bool _compactCard = DefaultCompactCard;

        // 外观设置的默认值：新建节点视图模型时沿用，已存在的节点由 ProxyNodesPage 逐个刷新。
        public static bool DefaultShowProtocolTag { get; set; } = true;
        public static bool DefaultShowCurrentTag { get; set; } = true;
        public static bool DefaultCompactCard { get; set; } = false;

        // 延迟配色：在深色与浅色主题下都保持足够对比度。
        private static readonly SolidColorBrush GoodBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x2E, 0x9E, 0x4F));
        private static readonly SolidColorBrush WarnBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xC7, 0x8A, 0x00));
        private static readonly SolidColorBrush BadBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xD3, 0x3B, 0x3B));
        private static readonly SolidColorBrush MutedBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x8A, 0x8A, 0x8A));

        public ProxyNodeViewModel(string name, string type, int latency, bool isCurrent, bool isSelectable, bool isAlive = true)
        {
            _name = name;
            _type = type;
            _latency = latency;
            _isCurrent = isCurrent;
            _isSelectable = isSelectable;
            _isAlive = isAlive;
        }

        public string Name
        {
            get => _name;
            private set
            {
                if (_name == value) return;
                _name = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Subtitle));
            }
        }

        public string Type
        {
            get => _type;
            private set
            {
                if (_type == value) return;
                _type = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Subtitle));
            }
        }

        public int Latency
        {
            get => _latency;
            private set
            {
                if (_latency == value) return;
                _latency = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(LatencyText));
                OnPropertyChanged(nameof(LatencyBrush));
                OnPropertyChanged(nameof(Subtitle));
            }
        }

        public bool IsCurrent
        {
            get => _isCurrent;
            private set
            {
                if (_isCurrent == value) return;
                _isCurrent = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentVisibility));
                OnPropertyChanged(nameof(Subtitle));
            }
        }

        public bool IsAlive
        {
            get => _isAlive;
            private set
            {
                if (_isAlive == value) return;
                _isAlive = value;
                OnPropertyChanged();
            }
        }

        public bool IsSelectable
        {
            get => _isSelectable;
            private set
            {
                if (_isSelectable == value) return;
                _isSelectable = value;
                OnPropertyChanged();
            }
        }

        public string LatencyText
        {
            get
            {
                if (_latency > 0) return _latency + " ms";
                return _latency == 0 ? "超时" : "—";
            }
        }

        /// <summary>节点卡片上的延迟文字颜色（&lt;=200ms 绿、&lt;=500ms 琥珀、更高/超时为红、未测试为灰）。</summary>
        public SolidColorBrush LatencyBrush => _latency == 0
            ? BadBrush
            : _latency < 0
                ? MutedBrush
                : _latency <= 200 ? GoodBrush : _latency <= 500 ? WarnBrush : BadBrush;

        /// <summary>供列表项辅助技术朗读与次级信息展示。</summary>
        public string Subtitle => _type + " · " + LatencyText;

        public Visibility CurrentVisibility => _isCurrent && _showCurrentTag ? Visibility.Visible : Visibility.Collapsed;

        public Visibility TypeVisibility => _showProtocolTag ? Visibility.Visible : Visibility.Collapsed;

        public bool ShowProtocolTag
        {
            get => _showProtocolTag;
            set
            {
                if (_showProtocolTag == value) return;
                _showProtocolTag = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(TypeVisibility));
            }
        }

        public bool ShowCurrentTag
        {
            get => _showCurrentTag;
            set
            {
                if (_showCurrentTag == value) return;
                _showCurrentTag = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentVisibility));
            }
        }

        public bool CompactCard
        {
            get => _compactCard;
            set
            {
                if (_compactCard == value) return;
                _compactCard = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CardPadding));
            }
        }

        /// <summary>节点卡片内边距：标准密度 vs 紧凑密度（全部直角、无圆角变化）。</summary>
        public Thickness CardPadding => _compactCard ? new Thickness(10, 6, 10, 6) : new Thickness(12, 10, 12, 10);

        public void UpdateFrom(BackendMemberView source)
        {
            Name = source.Name;
            Type = source.Type;
            Latency = source.Latency;
            IsCurrent = source.Current;
            IsAlive = source.Alive;
            IsSelectable = source.Selectable;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    /// <summary>用于映射后端成员数据到节点视图模型的小型结构。</summary>
    public sealed class BackendMemberView
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public int Latency { get; set; }
        public bool Current { get; set; }
        public bool Alive { get; set; }
        public bool Selectable { get; set; }
    }
}
