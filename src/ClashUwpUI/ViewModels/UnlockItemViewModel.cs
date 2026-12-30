using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClashUwpUI.Services;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.ViewModels
{
    /// <summary>解锁测试单项的 UI 绑定模型（流媒体 / AI 服务）。</summary>
    public sealed class UnlockItemViewModel : INotifyPropertyChanged
    {
        public static readonly (string Key, string Name)[] Defaults =
        {
            ("bilibili_cn", "哔哩哔哩大陆"),
            ("bilibili_hk", "哔哩哔哩港澳台"),
            ("bahamut", "Bahamut Anime"),
            ("chatgpt_ios", "ChatGPT iOS"),
            ("chatgpt_web", "ChatGPT Web"),
            ("disney_plus", "Disney+"),
            ("gemini", "Gemini"),
            ("netflix", "Netflix"),
            ("prime_video", "Prime Video"),
            ("youtube_premium", "Youtube Premium")
        };

        private string _status = "pending";
        private string _region = "";
        private string _detail = "";
        private string _checkedAt = "";
        private bool _isRefreshEnabled = false;

        private static readonly SolidColorBrush GoodTextBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x4C, 0xD0, 0x8A));
        private static readonly SolidColorBrush GoodBgBrush = new SolidColorBrush(Color.FromArgb(0x26, 0x4C, 0xD0, 0x8A));
        private static readonly SolidColorBrush BadTextBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x5D, 0x5D));
        private static readonly SolidColorBrush BadBgBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0x5D, 0x5D));
        private static readonly SolidColorBrush WarnTextBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xE8, 0xA3, 0x3D));
        private static readonly SolidColorBrush WarnBgBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xE8, 0xA3, 0x3D));
        private static readonly SolidColorBrush MutedTextBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x8F, 0x9B, 0xB0));
        private static readonly SolidColorBrush MutedBgBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0x8F, 0x9B, 0xB0));
        private static readonly SolidColorBrush TestingTextBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x6C, 0xB8, 0xFF));
        private static readonly SolidColorBrush TestingBgBrush = new SolidColorBrush(Color.FromArgb(0x26, 0x6C, 0xB8, 0xFF));

        public UnlockItemViewModel(string key, string name)
        {
            Key = key ?? "";
            Name = name ?? "";
        }

        public string Key { get; }
        public string Name { get; }

        public string StatusText
        {
            get
            {
                switch (_status)
                {
                    case "yes": return "支持" + Suffix(_detail);
                    case "no": return "不支持" + Suffix(_detail);
                    case "soon": return "即将上线" + Suffix(_detail);
                    case "originals": return "仅自制剧" + Suffix(_detail);
                    case "failed": return "测试失败" + Suffix(_detail);
                    case "testing": return "测试中…";
                    default: return "待测试";
                }
            }
        }

        public string StatusGlyph
        {
            get
            {
                switch (_status)
                {
                    case "yes": return "\uE73E";
                    case "no": return "\uE711";
                    case "soon":
                    case "originals": return "\uE823";
                    case "failed": return "\uE9CE";
                    case "testing": return "\uE72C";
                    default: return "\uE9CE";
                }
            }
        }

        public SolidColorBrush StatusBrush => StatusTextBrush();
        public SolidColorBrush StatusBackgroundBrush => StatusTextBackgroundBrush();
        public SolidColorBrush AccentBrush => StatusTextBrush();

        public Visibility RegionVisibility => string.IsNullOrEmpty(_region) ? Visibility.Collapsed : Visibility.Visible;
        public string RegionText => _region;
        public string CheckedAtText => _checkedAt;
        public string RefreshAccessibleName => "重新测试 " + Name;

        public string AccessibilityText
        {
            get
            {
                var text = Name + "，" + StatusText;
                if (!string.IsNullOrEmpty(_region)) text += "，地区 " + _region;
                if (!string.IsNullOrEmpty(_checkedAt)) text += "，测试时间 " + _checkedAt;
                return text;
            }
        }

        public bool IsRefreshEnabled
        {
            get => _isRefreshEnabled;
            set
            {
                if (_isRefreshEnabled == value) return;
                _isRefreshEnabled = value;
                OnPropertyChanged();
            }
        }

        public void UpdateFrom(BackendUnlockItem source, bool canTest)
        {
            if (source == null) return;
            _status = (source.Status ?? "pending").ToLowerInvariant();
            _region = (source.Region ?? "").ToUpperInvariant();
            _detail = source.Detail ?? "";
            _checkedAt = source.CheckedAt ?? "";
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusGlyph));
            OnPropertyChanged(nameof(StatusBrush));
            OnPropertyChanged(nameof(StatusBackgroundBrush));
            OnPropertyChanged(nameof(AccentBrush));
            OnPropertyChanged(nameof(RegionVisibility));
            OnPropertyChanged(nameof(RegionText));
            OnPropertyChanged(nameof(CheckedAtText));
            OnPropertyChanged(nameof(AccessibilityText));
            IsRefreshEnabled = canTest;
        }

        public void SetTestEnabled(bool enabled)
        {
            IsRefreshEnabled = enabled;
        }

        private SolidColorBrush StatusTextBrush()
        {
            switch (_status)
            {
                case "yes": return GoodTextBrush;
                case "no":
                case "failed": return BadTextBrush;
                case "soon":
                case "originals": return WarnTextBrush;
                case "testing": return TestingTextBrush;
                default: return MutedTextBrush;
            }
        }

        private SolidColorBrush StatusTextBackgroundBrush()
        {
            switch (_status)
            {
                case "yes": return GoodBgBrush;
                case "no":
                case "failed": return BadBgBrush;
                case "soon":
                case "originals": return WarnBgBrush;
                case "testing": return TestingBgBrush;
                default: return MutedBgBrush;
            }
        }

        private static string Suffix(string detail)
        {
            return string.IsNullOrEmpty(detail) ? "" : "（" + detail + "）";
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
