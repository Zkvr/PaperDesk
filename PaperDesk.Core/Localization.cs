using System.Globalization;
using System.Text.Json;

namespace PaperDesk.Core;

public static class L
{
    private static readonly Lazy<Dictionary<string, string>> English = new(() =>
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream("PaperDesk.strings.en.json")
            ?? throw new InvalidOperationException("English resources are missing.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    });

    // Do not change the process's numeric/date culture or parse a user's files in another locale.
    public static string Language { get; private set; } = "system";
    public static void SetLanguage(string? language) => Language = language is "ru" or "en" ? language : "system";
    public static bool IsRussian => Language == "ru" || Language == "system" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
    public static CultureInfo DisplayCulture => CultureInfo.GetCultureInfo(IsRussian ? "ru-RU" : "en-US");
    public static string T(string russian) => IsRussian
        ? russian : English.Value.GetValueOrDefault(russian, russian);

    public static string F(string russian, params object[] values) =>
        string.Format(DisplayCulture, T(russian), values);
}
