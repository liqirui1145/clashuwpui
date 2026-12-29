using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace ClashUwpUI.ViewModels
{
    public sealed class ProfileViewModel
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Subtitle { get; set; }
        public string Host { get; set; }
        public string Type { get; set; }
        public string TypeText { get; set; }
        public string UpdatedText { get; set; }
        public string SizeText { get; set; }
        public bool IsSelected { get; set; }
        public Visibility SelectedVisibility => IsSelected ? Visibility.Visible : Visibility.Collapsed;
    }

    public sealed class ConnectionViewModel
    {
        public string Name { get; set; }
        public string Subtitle { get; set; }
        public string Detail { get; set; }
    }

    public sealed class RuleViewModel
    {
        public string Name { get; set; }
        public string Subtitle { get; set; }
        public string Type { get; set; }
        public string Payload { get; set; }
        public string Proxy { get; set; }
    }

    public sealed class PurityFactorViewModel
    {
        public string Label { get; set; }
        public string Detail { get; set; }
        public string DeltaText { get; set; }
        public string StatusGlyph { get; set; }
        public SolidColorBrush StatusBrush { get; set; }
    }
}
