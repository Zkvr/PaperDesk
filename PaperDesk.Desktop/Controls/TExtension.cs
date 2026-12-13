using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;

namespace PaperDesk.Desktop.Controls;

/// <summary>One language change invalidates both live controls and virtualized item templates.</summary>
public sealed class TExtension : Binding, IValueConverter
{
    private sealed class Locale : INotifyPropertyChanged
    {
        public string Name => L.Language;
        public event PropertyChangedEventHandler? PropertyChanged;
        internal void Refresh() => PropertyChanged?.Invoke(this, new(nameof(Name)));
    }

    private static readonly Locale Current = new();
    public string Text { get; set; } = "";

    public TExtension() : base(nameof(Locale.Name))
    {
        Source = Current;
        Mode = BindingMode.OneWay;
        Converter = this;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => L.T(Text);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

    internal static void Apply(string? language)
    {
        L.SetLanguage(language);
        Current.Refresh();
    }
}
