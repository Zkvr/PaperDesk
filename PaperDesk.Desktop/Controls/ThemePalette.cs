namespace PaperDesk.Desktop.Controls;

internal sealed record DeskTheme(string Id, string Label, Color Shell, Color Panel, Color Accent)
{
    internal bool Light => Id == "notebook";
}

internal static class ThemePalette
{
    private static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static readonly DeskTheme Graphite = new("graphite", "Графит", Rgb(0x1B1E24), Rgb(0x30353F), Rgb(0xE8C88C));
    internal static readonly DeskTheme[] Choices =
    [
        new("notebook", "Блокнот", Rgb(0xFAF9F5), Rgb(0xFFFEFA), Rgb(0x354AF0)),
        new("ink", "Чернила", Rgb(0x171C2F), Rgb(0x354062), Rgb(0xA6BAFF)),
        Graphite,
        new("ocean", "Океан", Rgb(0x13212D), Rgb(0x2A4C5B), Rgb(0x98DCD9)),
        new("clay", "Глина", Rgb(0x261B1E), Rgb(0x4F3135), Rgb(0xF3B49A))
    ];

    private static ResourceDictionary? active;
    internal static DeskTheme Current { get; private set; } = Graphite;
    internal static DeskTheme ForWindows(bool dark) => Choices[dark ? 1 : 0];
    internal static DeskTheme Find(string? id) => id == "system" ? ForWindows(WindowsTheme.IsDark) :
        Choices.FirstOrDefault(theme => theme.Id == id) ?? Graphite;

    internal static SolidColorBrush Brush(Color color, byte alpha = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private static DrawingBrush GraphPaper(Brush lines)
    {
        const int pitch = 28;
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            context.DrawRectangle(lines, null, new Rect(0, 0, pitch, 1));
            context.DrawRectangle(lines, null, new Rect(0, 1, 1, pitch - 1));
        }
        var brush = new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, pitch, pitch),
            ViewportUnits = BrushMappingMode.Absolute
        };
        brush.Freeze();
        return brush;
    }

    internal static void Apply(string? id)
    {
        if (Application.Current is not { } app) return;
        Current = Find(id);
        var theme = Current;
        var light = theme.Light;
        var ink = light ? Rgb(0x1A1B20) : Rgb(0xF7F5EF);
        var accent = theme.Accent;
        var surface = Brush(theme.Shell);
        var panel = Brush(theme.Panel, light ? (byte)255 : (byte)105);
        var palette = new ResourceDictionary
        {
            ["DeskWindowBackground"] = surface,
            ["DeskFrame"] = surface,
            ["DeskGrid"] = GraphPaper(light ? Brush(Rgb(0x455B9B), 16) : Brush(ink, 8)),
            ["DeskPanel"] = panel,
            ["DeskField"] = light ? Brush(Colors.White) : Brush(theme.Panel, 173),
            ["DeskPopup"] = light ? Brush(Rgb(0xFFFEFA)) : surface,
            ["GlassFill"] = panel,
            ["Ink"] = Brush(ink),
            ["MutedInk"] = Brush(light ? Rgb(0x5D606D) : Rgb(0xC1C4CD)),
            ["SubtleInk"] = Brush(light ? Rgb(0x676978) : Rgb(0xAAAFBE)),
            ["Edge"] = Brush(ink, light ? (byte)34 : (byte)35),
            ["Hairline"] = Brush(ink, 24),
            ["HoverFill"] = Brush(ink, 16),
            ["WarningInk"] = Brush(light ? Rgb(0xB52D20) : Rgb(0xFFADA4)),
            ["Accent"] = Brush(accent),
            ["OnAccent"] = Brush(light ? Colors.White : Rgb(0x191B20)),
            ["AccentTint"] = Brush(accent, light ? (byte)23 : (byte)32),
            ["AccentHover"] = Brush(accent, 81),
            ["AccentOutline"] = Brush(accent, 206),
            ["ScrollThumbBrush"] = Brush(ink, 61),
        };
        // Add before removing so live controls never see an intermediate unthemed frame.
        var dictionaries = app.Resources.MergedDictionaries;
        dictionaries.Add(palette);
        if (active != null) dictionaries.Remove(active);
        active = palette;
        foreach (Window window in app.Windows) WindowMaterial.RefreshCaption(window);
    }
}
