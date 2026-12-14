using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PaperDesk.Desktop.Views;
using PaperDesk.Desktop.Controls;
using Forms = System.Windows.Forms;

namespace PaperDesk.Desktop.Services;

public sealed partial class DeskController
{
    private bool clipPending;
    internal (System.Drawing.Rectangle Area, BitmapSource Frame, Action<ScreenClipWindow> Configure)? ClipFixture { get; set; }

    internal void CaptureScreenClip(bool quick = false)
    {
        if (disposed || clipPending || HandingOff) return;
        clipPending = true;
        // The tray and manager menus must be closed before capturing their monitor.
        refresh.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Capture(quick));
    }

    private void Capture(bool quick)
    {
        try
        {
            if (disposed) return;
            var fixture = ClipFixture;
            var screen = fixture?.Area ?? Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
            var window = new ScreenClipWindow(screen, fixture?.Frame ?? ScreenClipWindow.Snapshot(screen), Settings.Animations, quick);
            fixture?.Configure(window);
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
            X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height, Color = PaperPalette.Ivory,
            Topmost = FocusedProjectId != null
        }, FocusedProjectId);
        if (FocusedProjectId != null) focusExtras.Add(id);
        ReconcileWindows(animateOpening: false, clipLanding: (id, landingDirection));
        return id;
    }

    private static void ShowClipError() =>
        MessageBox.Show(L.T("Не удалось создать вырезку. Попробуйте ещё раз."), "PaperDesk",
            MessageBoxButton.OK, MessageBoxImage.Warning);
}
