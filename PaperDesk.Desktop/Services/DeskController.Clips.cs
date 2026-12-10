using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using PaperDesk.Desktop.Views;
using Forms = System.Windows.Forms;

namespace PaperDesk.Desktop.Services;

public sealed partial class DeskController
{
    private bool clipPending;

    internal void CaptureScreenClip(bool quick = false)
    {
        if (disposed || clipPending) return;
        clipPending = true;
        // The tray and manager menus must be closed before capturing their monitor.
        refresh.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Capture(quick));
    }

    private void Capture(bool quick)
    {
        try
        {
            if (disposed) return;
            var screen = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
            var window = new ScreenClipWindow(screen, ScreenClipWindow.Snapshot(screen), Settings.Animations, quick);
            if (window.ShowDialog() == true && window.Png is { } png && !disposed)
                PlaceClip(png, window.DropBounds, window.LandingDirection);
            else if (window.EncodingFailed)
                ShowClipError();
        }
        catch (Exception error) when (error is Win32Exception or ExternalException or IOException or
            InvalidDataException or ArgumentException or Microsoft.Data.Sqlite.SqliteException)
        {
            ShowClipError();
        }
        finally { clipPending = false; }
    }

    internal Guid PlaceClip(byte[] png, Rect bounds, Vector? landingDirection = null)
    {
        var id = Store.CreateClip(png, new Placement
        {
            X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height
        });
        notesSuppressed = false;
        ReconcileWindows(animateOpening: false, clipLanding: landingDirection is Vector direction ? (id, direction) : null);
        return id;
    }

    private static void ShowClipError() =>
        MessageBox.Show(L.T("Не удалось создать вырезку. Попробуйте ещё раз."), "PaperDesk",
            MessageBoxButton.OK, MessageBoxImage.Warning);
}
