namespace PaperDesk.Desktop.Controls;

public static class PaperPalette
{
    internal const string Ivory = "#F9F4E3";
    internal const string Ink = "#22212C";
    public static readonly (string Name, string Color)[] Colors =
    [
        (L.T("Жёлтая"), "#FFEB83"), (L.T("Розовая"), "#FFBFCE"), (L.T("Мятная"), "#BDE6CF"),
        (L.T("Голубая"), "#BADBF8"), (L.T("Лавандовая"), "#DACEF8"), (L.T("Кремовая"), "#F5DFC2"),
        (L.T("Персиковая"), "#FFC290"), (L.T("Коралловая"), "#FFAB98"), (L.T("Шалфейная"), "#D4E4A6"),
        (L.T("Бирюзовая"), "#A7E4E6"), (L.T("Сиреневая"), "#C5B6FB"), (L.T("Слоновая кость"), Ivory)
    ];
    // Earlier releases used these shades. Keep every shade selectable without rewriting saved notes.
    internal static readonly (string Name, string Color)[] Pastels = Colors.Zip(new[]
    {
        "#F4E5AD", "#EACCD3", "#CCE0CE", "#CDDCE9", "#DAD0E7", "#EADDC9",
        "#F0C5A4", "#EDC2BC", "#D9DEB4", "#B7DBDA", "#CFC2E8", "#F4F0E5"
    }, (swatch, color) => (swatch.Name, color)).ToArray();

    private static readonly Dictionary<string, SolidColorBrush> Swatches = Colors.Concat(Pastels).ToDictionary(
        paper => paper.Color, paper => CreateBrush(paper.Color), StringComparer.OrdinalIgnoreCase);
    public static string Normalize(string color) => color.ToUpperInvariant() switch { "#FFF1AA" => "#F4E5AD", "#D7F0DA" => "#CCE0CE", "#DCEBFF" => "#CDDCE9", "#EAE1FA" => "#DAD0E7", "#FADFE8" => "#EACCD3", _ => color };
    public static SolidColorBrush Brush(string color)
    {
        var normalized = Normalize(color);
        return Swatches.TryGetValue(normalized, out var brush) ? brush : CreateBrush(normalized);
    }

    private static SolidColorBrush CreateBrush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
