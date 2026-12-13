using System.Windows.Documents;

namespace PaperDesk.Desktop.Controls;

/// <summary>A read-only excerpt. Keep checkbox marks distinct from the words on recycled cards.</summary>
public sealed class PreviewText : TextBlock
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(string), typeof(PreviewText), new PropertyMetadata("", Changed));

    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    private static readonly FontFamily Symbols = new("Segoe UI Symbol");
    private static readonly Brush Check = ThemePalette.Brush(Color.FromRgb(44, 60, 184));

    private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var preview = (PreviewText)target;
        var text = args.NewValue as string ?? "";
        if (!text.Contains('☐') && !text.Contains('☑'))
        {
            preview.Text = text;
            return;
        }
        preview.Inlines.Clear();
        var first = true;
        foreach (var line in text.Split('\n'))
        {
            if (!first) preview.Inlines.Add(new LineBreak());
            first = false;
            if (line.Length < 2 || line[1] != ' ' || line[0] is not ('☐' or '☑'))
            {
                preview.Inlines.Add(new Run(line));
                continue;
            }
            var done = line[0] == '☑';
            var marker = new Run(line[..2]) { FontFamily = Symbols, FontSize = 14 };
            if (done) marker.Foreground = Check;
            var label = new Run(line[2..]);
            if (done) label.TextDecorations = System.Windows.TextDecorations.Strikethrough;
            preview.Inlines.Add(marker);
            preview.Inlines.Add(label);
        }
    }
}
