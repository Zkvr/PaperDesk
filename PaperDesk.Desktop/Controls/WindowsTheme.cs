using System.Runtime.InteropServices;
using Windows.UI.ViewManagement;

namespace PaperDesk.Desktop.Controls;

internal static class WindowsTheme
{
    private static readonly Lazy<UISettings?> Source = new(() =>
    {
        try { return new UISettings(); }
        catch (Exception ex) when (ex is COMException or TypeLoadException or PlatformNotSupportedException) { return null; }
    });

    internal static bool IsDark
    {
        get
        {
            try
            {
                if (Source.Value is { } settings)
                {
                    var color = settings.GetColorValue(UIColorType.Foreground);
                    return (5 * color.G + 2 * color.R + color.B) > 8 * 128;
                }
            }
            catch (Exception error) when (error is COMException or UnauthorizedAccessException) { }
            return SystemColors.WindowColor.R < 128;
        }
    }

    internal static void Listen(Windows.Foundation.TypedEventHandler<UISettings, object> handler, bool subscribe)
    {
        if (Source.Value is not { } settings) return;
        try
        {
            if (subscribe) settings.ColorValuesChanged += handler;
            else settings.ColorValuesChanged -= handler;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException) { }
    }
}
