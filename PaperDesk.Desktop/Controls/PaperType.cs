namespace PaperDesk.Desktop.Controls;

/// <summary>One local font source for WPF and the offline editor.</summary>
public static class PaperType
{
    private static readonly Uri Base = new("pack://application:,,,/PaperDesk;component/Assets/Fonts/");
    public static FontFamily Onest { get; } = new(Base, "./#Onest");
    public static FontFamily Caveat { get; } = new(Base, "./#Caveat");
    internal static readonly string[] Families = ["Onest", "Caveat", "Segoe UI", "Georgia", "Consolas"];

    internal static FontFamily Face(string name) => name switch
    {
        "Onest" => Onest,
        "Caveat" => Caveat,
        _ => new FontFamily(name)
    };

    internal static string Name(FontFamily family) =>
        family.Equals(Onest) ? "Onest" : family.Equals(Caveat) ? "Caveat" : family.Source;

    internal static Stream? OpenResource(string name) => Application.GetResourceStream(new Uri(Base, name))?.Stream;
}
