using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ClashUwpUI.ViewModels;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Data.Json;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace ClashUwpUI.Services
{
    /// <summary>
    /// 外观设置：主题（跟随系统/浅色/深色）、强调色（跟随系统或预设色）、
    /// 首页/全应用背景图（本地图片复制 + 降采样缩略图 + 不透明度 + 遮罩）、
    /// 节点卡片密度与节点标记开关。全部持久化到 LocalState\appearance.json。
    ///
    /// 硬性规矩：统一 UWP 视觉风格；任何元素/任何框 90° 直角，不引入圆角。
    /// 背景图只叠在主题底色之上、内容之下；高对比度时自动回退为纯色背景。
    /// </summary>
    public sealed class AppearanceService : INotifyPropertyChanged
    {
        private const string SettingsFileName = "appearance.json";
        private const string FolderName = "appearance";
        private const string BackgroundFilePrefix = "background";
        private const string BackgroundThumbName = "background-thumb.png";
        private const double MaxBackgroundDimension = 1920.0;
        // 壁纸显示时叠在卡片底色上的暖米色；实际颜色 = 主题卡片底色与它按「卡片米色遮罩」百分比混合。
        private static readonly Color CardBeigeColor = Color.FromArgb(0xFF, 0xEA, 0xDA, 0xBE);

        // 0 = 跟随系统，1..7 = 预设色（蓝、青、绿、紫、橙、红、灰）。
        private static readonly Color[] AccentPresets =
        {
            Color.FromArgb(0xFF, 0x00, 0x78, 0xD7),
            Color.FromArgb(0xFF, 0x00, 0x78, 0xD7),
            Color.FromArgb(0xFF, 0x00, 0xB7, 0xC3),
            Color.FromArgb(0xFF, 0x10, 0x7C, 0x10),
            Color.FromArgb(0xFF, 0x87, 0x64, 0xB8),
            Color.FromArgb(0xFF, 0xCA, 0x50, 0x10),
            Color.FromArgb(0xFF, 0xC4, 0x2B, 0x1C),
            Color.FromArgb(0xFF, 0x69, 0x79, 0x7E)
        };

        private readonly AccentColorService _accent;
        private readonly AccessibilitySettings _accessibility = new AccessibilitySettings();

        private AppearanceData _data = new AppearanceData();
        private FrameworkElement _root;
        private CoreDispatcher _dispatcher;
        private ImageSource _backgroundImageSource;
        private string _backgroundStatusText = "未设置背景图";
        private bool _highContrastHooked;
        private readonly List<CardBrushEntry> _cardBrushes = new List<CardBrushEntry>();
        private bool _cardBrushesScanned;

        internal AppearanceService(AccentColorService accent)
        {
            _accent = accent;
            Load();
            SyncNodeDisplayDefaults();
            ApplyAccentPreference();
            LoadBackgroundOnStartupAsync();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>任何外观参数（主题、强调色、背景、节点显示）变化都会触发。</summary>
        public event EventHandler Changed;

        // ------------------------- 绑定属性 -------------------------

        public int ThemeIndex
        {
            get => _data.ThemeIndex;
            set
            {
                value = ClampInt(value, 0, 2);
                if (_data.ThemeIndex == value) return;
                _data.ThemeIndex = value;
                ApplyThemeToRoot();
                Persist();
                OnPropertyChanged();
                RaiseChanged();
            }
        }

        public int AccentIndex
        {
            get => _data.AccentIndex;
            set
            {
                value = ClampInt(value, 0, AccentPresets.Length - 1);
                if (_data.AccentIndex == value) return;
                _data.AccentIndex = value;
                ApplyAccentPreference();
                Persist();
                OnPropertyChanged();
                RaiseChanged();
            }
        }

        public int BackgroundScopeIndex
        {
            get => _data.BackgroundScopeIndex;
            set
            {
                value = ClampInt(value, 0, 1);
                if (_data.BackgroundScopeIndex == value) return;
                _data.BackgroundScopeIndex = value;
                Persist();
                UpdateBackgroundStatus();
                OnPropertyChanged();
                RaiseChanged();
            }
        }

        public int BackgroundFitIndex
        {
            get => _data.BackgroundFitIndex;
            set
            {
                value = ClampInt(value, 0, 1);
                if (_data.BackgroundFitIndex == value) return;
                _data.BackgroundFitIndex = value;
                Persist();
                UpdateBackgroundStatus();
                OnPropertyChanged();
                RaiseChanged();
            }
        }

        public double BackgroundOpacityPercent
        {
            get => _data.BackgroundOpacityPercent;
            set
            {
                value = ClampPercent(value);
                if (Math.Abs(_data.BackgroundOpacityPercent - value) < 0.01) return;
                _data.BackgroundOpacityPercent = value;
                Persist();
                OnPropertyChanged();
                OnPropertyChanged(nameof(BackgroundOpacityText));
                UpdateBackgroundStatus();
                RaiseChanged();
            }
        }

        public double MaskOpacityPercent
        {
            get => _data.MaskOpacityPercent;
            set
            {
                value = ClampPercent(value);
                if (Math.Abs(_data.MaskOpacityPercent - value) < 0.01) return;
                _data.MaskOpacityPercent = value;
                Persist();
                OnPropertyChanged();
                OnPropertyChanged(nameof(MaskOpacityText));
                RaiseChanged();
            }
        }

        public string BackgroundOpacityText => ((int)Math.Round(_data.BackgroundOpacityPercent)).ToString(CultureInfo.InvariantCulture) + "%";

        public string MaskOpacityText => ((int)Math.Round(_data.MaskOpacityPercent)).ToString(CultureInfo.InvariantCulture) + "%";

        /// <summary>壁纸显示时卡片叠层的整体不透明度（0–100）：100% 与“规则”页卡片的浅色半透明叠层一致，越小越透。仅 wallpaper 显示时生效。</summary>
        public double CardOpacityPercent
        {
            get => _data.CardOpacityPercent;
            set
            {
                value = ClampPercent(value);
                if (Math.Abs(_data.CardOpacityPercent - value) < 0.01) return;
                _data.CardOpacityPercent = value;
                Persist();
                OnPropertyChanged();
                OnPropertyChanged(nameof(CardOpacityText));
                RaiseChanged();
            }
        }

        /// <summary>在“规则”页同款浅色半透明叠层里混入米色的比例（0–100）：0% 与规则页卡片完全一致，数值越大越暖。</summary>
        public double CardBeigePercent
        {
            get => _data.CardBeigePercent;
            set
            {
                value = ClampPercent(value);
                if (Math.Abs(_data.CardBeigePercent - value) < 0.01) return;
                _data.CardBeigePercent = value;
                Persist();
                OnPropertyChanged();
                OnPropertyChanged(nameof(CardBeigeText));
                RaiseChanged();
            }
        }

        public string CardOpacityText => ((int)Math.Round(_data.CardOpacityPercent)).ToString(CultureInfo.InvariantCulture) + "%";

        public string CardBeigeText => ((int)Math.Round(_data.CardBeigePercent)).ToString(CultureInfo.InvariantCulture) + "%";

        /// <summary>背景图显示时，一级/二级导航栏是否一起透出壁纸并沿用其显示设置（用户可关闭，关闭后保持原生 Acrylic/主题背景）。</summary>
        public bool NavBarFollowsBackground
        {
            get => _data.NavBarFollowsBackground;
            set
            {
                if (_data.NavBarFollowsBackground == value) return;
                _data.NavBarFollowsBackground = value;
                Persist();
                OnPropertyChanged();
                RaiseChanged();
            }
        }

        public int CardDensityIndex
        {
            get => _data.CardDensityIndex;
            set
            {
                value = ClampInt(value, 0, 1);
                if (_data.CardDensityIndex == value) return;
                _data.CardDensityIndex = value;
                SyncNodeDisplayDefaults();
                Persist();
                OnPropertyChanged();
                RaiseChanged();
            }
        }

        public bool ShowProtocolTag
        {
            get => _data.ShowProtocolTag;
            set
            {
                if (_data.ShowProtocolTag == value) return;
                _data.ShowProtocolTag = value;
                SyncNodeDisplayDefaults();
                Persist();
                OnPropertyChanged();
                RaiseChanged();
            }
        }

        public bool ShowCurrentTag
        {
            get => _data.ShowCurrentTag;
            set
            {
                if (_data.ShowCurrentTag == value) return;
                _data.ShowCurrentTag = value;
                SyncNodeDisplayDefaults();
                Persist();
                OnPropertyChanged();
                RaiseChanged();
            }
        }

        public ImageSource BackgroundImageSource => _backgroundImageSource;

        public bool HasBackgroundImage => _backgroundImageSource != null && !string.IsNullOrEmpty(_data.BackgroundImageFile);

        public string BackgroundStatusText
        {
            get => _backgroundStatusText;
            private set
            {
                if (_backgroundStatusText == value) return;
                _backgroundStatusText = value;
                OnPropertyChanged();
            }
        }

        public bool IsHighContrast
        {
            get
            {
                try { return _accessibility.HighContrast; }
                catch { return false; }
            }
        }

        // ------------------------- 主题 / 强调色 -------------------------

        /// <summary>MainPage.Loaded 时调用：保存根元素并应用主题。</summary>
        public void Attach(FrameworkElement root)
        {
            _root = root;
            _dispatcher = root != null ? root.Dispatcher : null;
            if (!_highContrastHooked)
            {
                _highContrastHooked = true;
                try
                {
                    _accessibility.HighContrastChanged += OnHighContrastChanged;
                }
                catch
                {
                }
            }
            ApplyThemeToRoot();
        }

        /// <summary>App.OnLaunched 在导航前调用，避免启动瞬间主题闪烁。</summary>
        public void ApplyThemeToElement(FrameworkElement element)
        {
            if (element == null) return;
            element.RequestedTheme = ThemeFromIndex(_data.ThemeIndex);
        }

        private void ApplyThemeToRoot()
        {
            if (_root == null) return;
            ApplyThemeToElement(_root);
        }

        private static ElementTheme ThemeFromIndex(int index)
        {
            if (index == 1) return ElementTheme.Light;
            if (index == 2) return ElementTheme.Dark;
            return ElementTheme.Default;
        }

        private void ApplyAccentPreference()
        {
            if (_accent == null) return;
            if (_data.AccentIndex > 0 && _data.AccentIndex < AccentPresets.Length)
            {
                _accent.SetOverride(AccentPresets[_data.AccentIndex]);
            }
            else
            {
                _accent.SetOverride(null);
            }
        }

        // ------------------------- 背景图 -------------------------

        private async void LoadBackgroundOnStartupAsync()
        {
            try
            {
                if (string.IsNullOrEmpty(_data.BackgroundImageFile))
                {
                    return;
                }
                await LoadBackgroundImageAsync();
            }
            catch
            {
                // 读取失败时保持纯色背景。
            }
        }

        private async Task LoadBackgroundImageAsync()
        {
            try
            {
                StorageFolder folder = await ApplicationData.Current.LocalFolder.GetFolderAsync(FolderName);
                StorageFile file = await folder.GetFileAsync(_data.BackgroundImageFile);
                using (IRandomAccessStream stream = await file.OpenAsync(FileAccessMode.Read))
                {
                    var bitmap = new BitmapImage();
                    await bitmap.SetSourceAsync(stream);
                    _backgroundImageSource = bitmap;
                }
                UpdateBackgroundStatus();
                OnPropertyChanged(nameof(BackgroundImageSource));
                OnPropertyChanged(nameof(HasBackgroundImage));
                RaiseChanged();
            }
            catch
            {
                _backgroundImageSource = null;
                _data.BackgroundImageFile = "";
                Persist();
                UpdateBackgroundStatus();
                OnPropertyChanged(nameof(BackgroundImageSource));
                OnPropertyChanged(nameof(HasBackgroundImage));
                RaiseChanged();
            }
        }

        /// <summary>用系统标准 FileOpenPicker 选本地图片，复制并生成降采样缩略图。</summary>
        public async Task PickBackgroundAsync()
        {
            try
            {
                var picker = new FileOpenPicker
                {
                    SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                    ViewMode = PickerViewMode.Thumbnail
                };
                picker.FileTypeFilter.Add(".jpg");
                picker.FileTypeFilter.Add(".jpeg");
                picker.FileTypeFilter.Add(".png");
                picker.FileTypeFilter.Add(".bmp");

                StorageFile picked = await picker.PickSingleFileAsync();
                if (picked == null)
                {
                    return;
                }

                BackgroundStatusText = "正在处理背景图…";
                StorageFolder folder = await ApplicationData.Current.LocalFolder.CreateFolderAsync(FolderName, CreationCollisionOption.OpenIfExists);
                string ext = string.IsNullOrEmpty(picked.FileType) ? ".png" : picked.FileType.ToLowerInvariant();

                StorageFile original = await folder.CreateFileAsync(BackgroundFilePrefix + ext, CreationCollisionOption.ReplaceExisting);
                await picked.CopyAndReplaceAsync(original);
                StorageFile thumb = await CreateThumbnailAsync(original, folder);

                var keep = new List<string> { original.Name, thumb.Name };
                await DeleteStaleBackgroundFilesAsync(folder, keep);

                _data.BackgroundImageFile = thumb.Name;
                Persist();

                await LoadBackgroundImageAsync();
            }
            catch (Exception ex)
            {
                BackgroundStatusText = "设置背景图失败：" + ex.Message;
                RaiseChanged();
            }
        }

        public async Task ClearBackgroundAsync()
        {
            try
            {
                StorageFolder folder = await ApplicationData.Current.LocalFolder.GetFolderAsync(FolderName);
                await DeleteStaleBackgroundFilesAsync(folder, new List<string>());
            }
            catch
            {
                // 文件夹可能尚未创建。
            }

            _data.BackgroundImageFile = "";
            Persist();
            _backgroundImageSource = null;
            UpdateBackgroundStatus();
            OnPropertyChanged(nameof(BackgroundImageSource));
            OnPropertyChanged(nameof(HasBackgroundImage));
            RaiseChanged();
        }

        private static async Task<StorageFile> CreateThumbnailAsync(StorageFile original, StorageFolder folder)
        {
            uint scaledWidth;
            uint scaledHeight;

            using (IRandomAccessStream readStream = await original.OpenAsync(FileAccessMode.Read))
            {
                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(readStream);
                uint pixelWidth = decoder.PixelWidth;
                uint pixelHeight = decoder.PixelHeight;
                double maxDimension = Math.Max(pixelWidth, pixelHeight);
                double scale = maxDimension > MaxBackgroundDimension ? MaxBackgroundDimension / maxDimension : 1.0;
                scaledWidth = (uint)Math.Max(1, Math.Round(pixelWidth * scale));
                scaledHeight = (uint)Math.Max(1, Math.Round(pixelHeight * scale));

                var transform = new BitmapTransform
                {
                    ScaledWidth = scaledWidth,
                    ScaledHeight = scaledHeight,
                    InterpolationMode = BitmapInterpolationMode.Linear
                };

                using (SoftwareBitmap softwareBitmap = await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied,
                    transform,
                    ExifOrientationMode.RespectExifOrientation,
                    ColorManagementMode.ColorManageToSRgb))
                {
                    StorageFile thumb = await folder.CreateFileAsync(BackgroundThumbName, CreationCollisionOption.ReplaceExisting);
                    using (IRandomAccessStream writeStream = await thumb.OpenAsync(FileAccessMode.ReadWrite))
                    {
                        writeStream.Size = 0;
                        BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, writeStream);
                        encoder.SetSoftwareBitmap(softwareBitmap);
                        await encoder.FlushAsync();
                    }
                    return thumb;
                }
            }
        }

        private static async Task DeleteStaleBackgroundFilesAsync(StorageFolder folder, List<string> keepNames)
        {
            var files = await folder.GetFilesAsync();
            foreach (StorageFile file in files)
            {
                if (!file.Name.StartsWith(BackgroundFilePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                bool keep = false;
                foreach (string name in keepNames)
                {
                    if (string.Equals(name, file.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        keep = true;
                        break;
                    }
                }
                if (keep) continue;
                try { await file.DeleteAsync(); }
                catch { }
            }
        }

        private void UpdateBackgroundStatus()
        {
            if (string.IsNullOrEmpty(_data.BackgroundImageFile) || _backgroundImageSource == null)
            {
                BackgroundStatusText = "未设置背景图";
                return;
            }
            string scope = _data.BackgroundScopeIndex == 1 ? "全应用" : "仅首页";
            string fit = _data.BackgroundFitIndex == 1 ? "适应" : "铺满";
            BackgroundStatusText = string.Format(
                CultureInfo.InvariantCulture,
                "已设置背景图：{0} · {1} · 图片不透明度 {2}%",
                scope,
                fit,
                (int)Math.Round(_data.BackgroundOpacityPercent));
        }

        // ------------------------- 节点卡片显示 -------------------------

        /// <summary>
        /// 当前页面是否正在显示背景图（show=true 且非高对比度）：
        /// 把卡片画刷改成「主题底色 + 米色遮罩」混合后的半透明色，参考规则页卡片那种叠层质感；
        /// 不显示背景图时恢复 Materials.xaml 里的原始不透明颜色。只改卡片的 SolidColorBrush 实例，不改任何布局/圆角。
        /// </summary>
        public void SetCardSurfaceTransparency(bool show)
        {
            try
            {
                EnsureCardBrushes();
                if (_cardBrushes.Count == 0) return;
                bool active = show && !IsHighContrast;
                double opacity = ClampPercent(_data.CardOpacityPercent) / 100.0;
                double beige = ClampPercent(_data.CardBeigePercent) / 100.0;
                foreach (CardBrushEntry entry in _cardBrushes)
                {
                    if (!active)
                    {
                        entry.Brush.Color = entry.BaseColor;
                        continue;
                    }
                    if (entry.IsBorder)
                    {
                        // 与 Themes/Materials.xaml 的 ClashRevealListBorderBrush 一致：深色白 36%，浅色黑 32%。
                        byte edgeAlpha = (byte)Math.Round((entry.IsLight ? 0x52 : 0x5C) * opacity);
                        entry.Brush.Color = entry.IsLight
                            ? Color.FromArgb(edgeAlpha, 0, 0, 0)
                            : Color.FromArgb(edgeAlpha, 255, 255, 255);
                        continue;
                    }
                    // 与 ClashRevealListBackgroundBrush 一致：深色 #17FFFFFF（白 9%），浅色 #12000000（黑 7%）。
                    int tintAlpha = entry.IsLight ? 0x12 : 0x17;
                    byte r;
                    byte g;
                    byte b;
                    if (entry.IsLight)
                    {
                        r = (byte)Math.Round(CardBeigeColor.R * beige);
                        g = (byte)Math.Round(CardBeigeColor.G * beige);
                        b = (byte)Math.Round(CardBeigeColor.B * beige);
                    }
                    else
                    {
                        r = (byte)Math.Round(255 + (CardBeigeColor.R - 255) * beige);
                        g = (byte)Math.Round(255 + (CardBeigeColor.G - 255) * beige);
                        b = (byte)Math.Round(255 + (CardBeigeColor.B - 255) * beige);
                    }
                    byte a = (byte)Math.Round(tintAlpha * opacity);
                    entry.Brush.Color = Color.FromArgb(a, r, g, b);
                }
            }
            catch
            {
            }
        }

        private void EnsureCardBrushes()
        {
            if (_cardBrushesScanned) return;
            _cardBrushesScanned = true;
            try
            {
                if (Application.Current != null)
                {
                    ScanCardBrushes(Application.Current.Resources);
                }
            }
            catch
            {
            }
        }

        private void ScanCardBrushes(ResourceDictionary dict)
        {
            if (dict == null) return;
            try
            {
                // 只处理 Default（深色）与 Light 主题字典；HighContrast 保持系统纯色，绝不做半透明。
                foreach (string themeKey in new string[] { "Default", "Light" })
                {
                    if (!dict.ThemeDictionaries.ContainsKey(themeKey)) continue;
                    var themeDict = dict.ThemeDictionaries[themeKey] as ResourceDictionary;
                    if (themeDict == null) continue;
                    foreach (string brushKey in new string[] { "ClashCardBackgroundBrush", "ClashCardBackgroundSecondaryBrush", "ClashCardBorderBrush" })
                    {
                        if (!themeDict.ContainsKey(brushKey)) continue;
                        var brush = themeDict[brushKey] as SolidColorBrush;
                        if (brush != null) AddCardBrush(brush, themeKey == "Light", brushKey == "ClashCardBorderBrush");
                    }
                }
            }
            catch
            {
            }
            try
            {
                foreach (ResourceDictionary merged in dict.MergedDictionaries)
                {
                    ScanCardBrushes(merged);
                }
            }
            catch
            {
            }
        }

        private void AddCardBrush(SolidColorBrush brush, bool isLight, bool isBorder)
        {
            foreach (CardBrushEntry entry in _cardBrushes)
            {
                if (ReferenceEquals(entry.Brush, brush)) return;
            }
            _cardBrushes.Add(new CardBrushEntry { Brush = brush, BaseColor = brush.Color, IsLight = isLight, IsBorder = isBorder });
        }

        private sealed class CardBrushEntry
        {
            public SolidColorBrush Brush;
            public Color BaseColor;
            public bool IsLight;
            public bool IsBorder;
        }

        // ------------------------- 节点卡片显示（续） -------------------------

        private void SyncNodeDisplayDefaults()
        {
            ProxyNodeViewModel.DefaultShowProtocolTag = _data.ShowProtocolTag;
            ProxyNodeViewModel.DefaultShowCurrentTag = _data.ShowCurrentTag;
            ProxyNodeViewModel.DefaultCompactCard = _data.CardDensityIndex == 1;
        }

        private async void OnHighContrastChanged(AccessibilitySettings sender, object args)
        {
            CoreDispatcher dispatcher = _dispatcher;
            if (dispatcher == null) return;
            try
            {
                await dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    OnPropertyChanged(nameof(IsHighContrast));
                    RaiseChanged();
                });
            }
            catch
            {
            }
        }

        // ------------------------- 持久化 -------------------------

        private static string SettingsPath =>
            Path.Combine(ApplicationData.Current.LocalFolder.Path, SettingsFileName);

        private void Load()
        {
            try
            {
                string path = SettingsPath;
                if (!File.Exists(path)) return;
                string json = File.ReadAllText(path, System.Text.Encoding.UTF8);
                JsonObject obj = JsonObject.Parse(json);
                _data = new AppearanceData();
                _data.ThemeIndex = ClampInt(GetInt(obj, "Theme", 0), 0, 2);
                _data.AccentIndex = ClampInt(GetInt(obj, "Accent", 0), 0, AccentPresets.Length - 1);
                _data.BackgroundImageFile = GetString(obj, "BackgroundImage", "");
                _data.BackgroundScopeIndex = ClampInt(GetInt(obj, "BackgroundScope", 0), 0, 1);
                _data.BackgroundFitIndex = ClampInt(GetInt(obj, "BackgroundFit", 0), 0, 1);
                _data.BackgroundOpacityPercent = ClampPercent(GetDouble(obj, "BackgroundOpacity", 35));
                _data.MaskOpacityPercent = ClampPercent(GetDouble(obj, "MaskOpacity", 45));
                // 1.12.7 起改为“规则”页同款浅色叠层语义，新键名避免沿用 1.12.6 的旧数值。
                _data.CardOpacityPercent = ClampPercent(GetDouble(obj, "CardSurfaceOpacity", 100));
                _data.CardBeigePercent = ClampPercent(GetDouble(obj, "CardSurfaceBeige", 0));
                _data.NavBarFollowsBackground = GetBool(obj, "NavBarFollowsBackground", true);
                _data.CardDensityIndex = ClampInt(GetInt(obj, "CardDensity", 0), 0, 1);
                _data.ShowProtocolTag = GetBool(obj, "ShowProtocolTag", true);
                _data.ShowCurrentTag = GetBool(obj, "ShowCurrentTag", true);
            }
            catch
            {
                _data = new AppearanceData();
            }
        }

        private void Persist()
        {
            try
            {
                var obj = new JsonObject();
                obj.Add("Theme", JsonValue.CreateNumberValue(_data.ThemeIndex));
                obj.Add("Accent", JsonValue.CreateNumberValue(_data.AccentIndex));
                obj.Add("BackgroundImage", JsonValue.CreateStringValue(_data.BackgroundImageFile ?? ""));
                obj.Add("BackgroundScope", JsonValue.CreateNumberValue(_data.BackgroundScopeIndex));
                obj.Add("BackgroundFit", JsonValue.CreateNumberValue(_data.BackgroundFitIndex));
                obj.Add("BackgroundOpacity", JsonValue.CreateNumberValue(_data.BackgroundOpacityPercent));
                obj.Add("MaskOpacity", JsonValue.CreateNumberValue(_data.MaskOpacityPercent));
                obj.Add("CardSurfaceOpacity", JsonValue.CreateNumberValue(_data.CardOpacityPercent));
                obj.Add("CardSurfaceBeige", JsonValue.CreateNumberValue(_data.CardBeigePercent));
                obj.Add("NavBarFollowsBackground", JsonValue.CreateBooleanValue(_data.NavBarFollowsBackground));
                obj.Add("CardDensity", JsonValue.CreateNumberValue(_data.CardDensityIndex));
                obj.Add("ShowProtocolTag", JsonValue.CreateBooleanValue(_data.ShowProtocolTag));
                obj.Add("ShowCurrentTag", JsonValue.CreateBooleanValue(_data.ShowCurrentTag));
                File.WriteAllText(SettingsPath, obj.Stringify(), new System.Text.UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private static int GetInt(JsonObject obj, string key, int fallback)
        {
            try
            {
                if (obj.ContainsKey(key)) return (int)obj.GetNamedNumber(key, fallback);
            }
            catch { }
            return fallback;
        }

        private static double GetDouble(JsonObject obj, string key, double fallback)
        {
            try
            {
                if (obj.ContainsKey(key)) return obj.GetNamedNumber(key, fallback);
            }
            catch { }
            return fallback;
        }

        private static string GetString(JsonObject obj, string key, string fallback)
        {
            try
            {
                if (obj.ContainsKey(key)) return obj.GetNamedString(key, fallback) ?? fallback;
            }
            catch { }
            return fallback;
        }

        private static bool GetBool(JsonObject obj, string key, bool fallback)
        {
            try
            {
                if (obj.ContainsKey(key)) return obj.GetNamedBoolean(key, fallback);
            }
            catch { }
            return fallback;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static double ClampPercent(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
            if (value < 0) return 0;
            if (value > 100) return 100;
            return Math.Round(value, 0);
        }

        private void RaiseChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private sealed class AppearanceData
        {
            public int ThemeIndex;
            public int AccentIndex;
            public string BackgroundImageFile = "";
            public int BackgroundScopeIndex;
            public int BackgroundFitIndex;
            public double BackgroundOpacityPercent = 35;
            public double MaskOpacityPercent = 45;
            public double CardOpacityPercent = 100;
            public double CardBeigePercent = 0;
            public bool NavBarFollowsBackground = true;
            public int CardDensityIndex;
            public bool ShowProtocolTag = true;
            public bool ShowCurrentTag = true;
        }
    }
}
