using System.Runtime.InteropServices;
using System.Text;
using PaperDesk.Desktop.Services;
using Screen = System.Windows.Forms.Screen;
using Bounds = System.Drawing.Rectangle;

namespace PaperDesk.Desktop.Win32Interop;

internal enum DropSurface { None, Desktop, Application }

// A single foreground sample per desk, irrespective of how many notes are open.
// No window titles, hooks, input forwarding or inspection of application content.
internal readonly record struct QuietArea(Bounds Bounds, bool AllScreens = false)
{
    internal bool Covers(Bounds sheet) => AllScreens || !Bounds.IsEmpty && Bounds.IntersectsWith(sheet);
}

internal sealed class WorkspacePolicy
{
    private uint lastProcess;
    private nint lastWindow;
    private string? lastName;

    internal static string[] Names(string? text) => (text ?? "")
        .Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(name => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4].Trim() : name)
        .Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    internal static bool IsImmersive(Bounds client, Bounds monitor, bool zoomed, bool caption, bool shellPresentation)
    {
        if (shellPresentation) return true;
        // A maximized window's *outer* rect extends past the screen by the invisible resize frame.
        // Compare its client in physical screen pixels. A borderless maximized game may also be zoomed.
        if (monitor.Width <= 0 || monitor.Height <= 0 || zoomed && caption) return false;
        return client.Left <= monitor.Left + 1 && client.Top <= monitor.Top + 1 &&
            client.Right >= monitor.Right - 1 && client.Bottom >= monitor.Bottom - 1;
    }

    internal static QuietArea Evaluate(Settings settings, string? name, Bounds client, Bounds screen,
        bool zoomed, bool caption, int shellState)
    {
        if (name != null && settings.KeepVisibleApps?.Contains(name, StringComparer.OrdinalIgnoreCase) == true)
            return default;
        if (name != null && settings.HideForApps?.Contains(name, StringComparer.OrdinalIgnoreCase) == true)
            return new(default, true);
        if (!settings.HideInFullScreen) return default;
        if (shellState == 4) return new(default, true); // Windows presentation mode, including external displays.
        return IsImmersive(client, screen, zoomed, caption, shellState == 3) ? new(screen) : default;
    }

    internal QuietArea? Sample(Settings settings)
    {
        var rules = settings.HideForApps is { Length: > 0 } || settings.KeepVisibleApps is { Length: > 0 };
        if (!settings.HideInFullScreen && !rules) return default(QuietArea);
        var h = Native.GetForegroundWindow();
        // Windows briefly returns NULL during Alt+Tab. Retain the previous decision in that gap.
        if (h == 0 || Native.GetWindowThreadProcessId(h, out var process) == 0) return null;
        if (process == Environment.ProcessId) return default(QuietArea);
        var className = ClassName(h);
        if (className is "WorkerW" or "Progman" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return default(QuietArea);
        if (rules && (h != lastWindow || process != lastProcess))
        {
            lastProcess = process;
            lastWindow = h;
            lastName = ProcessName(process);
        }
        var origin = new Native.CursorPoint();
        if (!GetClientRect(h, out var rect) || !ClientToScreen(h, ref origin)) return null;
        var client = new Bounds(origin.X, origin.Y, rect.Right, rect.Bottom);
        var screen = Screen.FromHandle(h).Bounds;
        var shellState = 0;
        if (settings.HideInFullScreen && SHQueryUserNotificationState(out shellState) < 0) shellState = 0;
        const int caption = 0x00C00000;
        return Evaluate(settings, rules ? lastName : null, client, screen, IsZoomed(h),
            (Native.GetWindowLong(h, -16) & caption) == caption, shellState);
    }

    private static string? ProcessName(uint process)
    {
        try
        {
            using var app = System.Diagnostics.Process.GetProcessById((int)process);
            return app.ProcessName;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null; // Foreground changed or Windows does not disclose the process.
        }
    }

    private static string ClassName(nint h)
    {
        var buffer = new StringBuilder(80);
        Native.GetClassName(h, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    internal static DropSurface SurfaceAt(Native.CursorPoint point)
    {
        var hit = Native.WindowFromPoint(point);
        if (hit == 0 || Native.GetWindowThreadProcessId(hit, out var process) == 0 ||
            process == Environment.ProcessId) return DropSurface.None;
        var root = Native.GetAncestor(hit, 2);
        if (root == 0 || Native.GetWindowThreadProcessId(root, out var owner) == 0 ||
            owner == Environment.ProcessId) return DropSurface.None;
        if (DesktopLayer.IsDesktopAt(point)) return DropSurface.Desktop;
        return ClassName(root) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "#32768" or "tooltips_class32"
            ? DropSurface.None : DropSurface.Application;
    }

    [DllImport("user32.dll")] private static extern bool GetClientRect(nint h, out Native.Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint h, ref Native.CursorPoint point);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint h);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
}
