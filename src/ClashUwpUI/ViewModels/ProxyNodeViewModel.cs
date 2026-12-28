using System.ComponentModel;
using System.Runtime.CompilerServices;
using Windows.UI.Xaml;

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

        /// <summary>供列表项辅助技术朗读与次级信息展示。</summary>
        public string Subtitle => _type + " · " + LatencyText;

        public Visibility CurrentVisibility => _isCurrent ? Visibility.Visible : Visibility.Collapsed;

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
