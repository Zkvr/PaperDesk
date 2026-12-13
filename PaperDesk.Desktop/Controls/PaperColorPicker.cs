using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;

namespace PaperDesk.Desktop.Controls;

public sealed class PaperColorPicker : UniformGrid
{
    public static readonly DependencyProperty SelectedColorProperty = DependencyProperty.Register(
        nameof(SelectedColor), typeof(string), typeof(PaperColorPicker), new PropertyMetadata(PaperPalette.Colors[0].Color, Changed));
    public string SelectedColor { get => (string)GetValue(SelectedColorProperty); set => SetValue(SelectedColorProperty, value); }
    public event Action<string>? ColorSelected;

    internal bool IsPastel { get; private set; }

    public PaperColorPicker()
    {
        Columns = 6;
        ShowPalette(false);
    }

    internal void ShowPalette(bool pastel)
    {
        if (pastel == IsPastel && Children.Count != 0) return;
        IsPastel = pastel;
        Children.Clear();
        var style = (Style)FindResource("PaperSwatch");
        foreach (var (name, color) in pastel ? PaperPalette.Pastels : PaperPalette.Colors)
        {
            var button = new Button
            {
                Style = style, Tag = color, ToolTip = L.T(name),
                Content = new Ellipse { Width = 22, Height = 22, Fill = PaperPalette.Brush(color),
                    Stroke = ThemePalette.Brush(Colors.Black, 35), StrokeThickness = .75 }
            };
            AutomationProperties.SetName(button, L.T(name) + L.T(" бумага"));
            button.Click += (_, _) => { SelectedColor = color; ColorSelected?.Invoke(color); };
            Children.Add(button);
        }
        Refresh();
    }

    private static void Changed(DependencyObject obj, DependencyPropertyChangedEventArgs args)
    {
        var picker = (PaperColorPicker)obj;
        var value = PaperPalette.Normalize(picker.SelectedColor);
        picker.ShowPalette(PaperPalette.Pastels.Any(paper => string.Equals(paper.Color, value, StringComparison.OrdinalIgnoreCase)));
        picker.Refresh();
    }

    private void Refresh()
    {
        var color = PaperPalette.Normalize(SelectedColor);
        foreach (Button button in Children)
        {
            var selected = string.Equals(color, (string)button.Tag, StringComparison.OrdinalIgnoreCase);
            if (selected) button.SetResourceReference(Control.BorderBrushProperty, "Accent");
            else button.ClearValue(Control.BorderBrushProperty);
            AutomationProperties.SetItemStatus(button, selected ? L.T("Выбран") : "");
        }
    }
}
