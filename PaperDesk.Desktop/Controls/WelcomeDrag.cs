using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Win32Interop;

namespace PaperDesk.Desktop.Controls;

/// <summary>A loose page on the welcome screen. Nothing is written until the drop is accepted.</summary>
internal sealed class WelcomeDrag
{
    private readonly Window owner;
    private readonly Button sheet;
    private readonly FrameworkElement board;
    private readonly DeskController desk;
    private readonly Action<Guid> open;
    private Point? press;
    private Point grip, previous;
    private Window? preview;
    private PaperDragResponse? motion;
    private long lastMove;
    private PaperPose pose;

    internal WelcomeDrag(Window owner, Button sheet, FrameworkElement board, DeskController desk, Action<Guid> open)
    {
        this.owner = owner;
        this.sheet = sheet;
        this.board = board;
        this.desk = desk;
        this.open = open;
        sheet.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.None || !desk.Settings.WelcomePending || !owner.CaptureMouse()) return;
            Begin(e.GetPosition(owner));
            e.Handled = true;
        };
        owner.PreviewMouseMove += (_, e) =>
        {
            if (press == null) return;
            if (e.LeftButton != MouseButtonState.Pressed || !Native.GetCursorPos(out var cursor)) { Cancel(); return; }
            Move(e.GetPosition(owner), cursor);
            e.Handled = true;
        };
        owner.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (press == null) return;
            e.Handled = true;
            if (Native.GetCursorPos(out var cursor)) Drop(cursor);
            else Cancel();
        };
        owner.PreviewKeyDown += (_, e) =>
        {
            if (press == null || e.Key != Key.Escape) return;
            e.Handled = true;
            Cancel();
        };
        owner.LostMouseCapture += (_, _) => { if (Mouse.Captured != owner) Cancel(); };
        owner.Deactivated += (_, _) => Cancel();
        owner.Closed += (_, _) => Cancel();
        sheet.IsVisibleChanged += (_, _) => { if (!sheet.IsVisible) Cancel(); };
    }

    internal void Begin(Point start)
    {
        previous = start;
        lastMove = System.Diagnostics.Stopwatch.GetTimestamp();
        pose = PaperPose.Flat;
        press = start;
        var local = owner.TranslatePoint(start, sheet);
        grip = new Point(Math.Clamp(local.X / Math.Max(1, sheet.ActualWidth), .05, .95),
            Math.Clamp(local.Y / Math.Max(1, sheet.ActualHeight), .05, .95));
    }

    internal void Move(Point next, Native.CursorPoint cursor)
    {
        if (press is not Point start) return;
        var delta = next - start;
        if (preview == null)
        {
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            var face = (PaperSurface)owner.FindResource("ExamplePaper");
            var bent = new BentPaperView();
            preview = new Window
            {
                Content = new Grid { Margin = new Thickness(22), Children = { face, bent } },
                Width = face.Width + 44, Height = face.Height + 44, AllowsTransparency = true,
                Background = Brushes.Transparent, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize, IsHitTestVisible = false, Focusable = false,
                ShowActivated = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.Manual
            };
            DesktopCardDrag.MakePassThrough(preview);
            DesktopCardDrag.ShowPreview(preview, owner, cursor, grip);
            if (preview == null) return;
            sheet.Opacity = .28;
            if (desk.Settings.Animations && SystemParameters.ClientAreaAnimation)
            {
                motion = new PaperDragResponse(pose =>
                {
                    this.pose = pose;
                    bent.Show(face, pose, shadow: true);
                    face.Opacity = bent.IsVisible ? 0 : 1;
                });
                motion.Grab(grip, peel: true);
            }
            else face.ApplyShadow(new System.Windows.Media.Effects.DropShadowEffect(), "soft");
        }
        DesktopCardDrag.MovePreview(preview, cursor, grip);
        var seconds = Math.Clamp(System.Diagnostics.Stopwatch.GetElapsedTime(lastMove).TotalSeconds, .006, .1);
        motion?.Follow((next - previous) / seconds, Math.Min(1, delta.Length / 105));
        lastMove = System.Diagnostics.Stopwatch.GetTimestamp();
        previous = next;
        owner.Cursor = OverBoard(cursor) || WorkspacePolicy.SurfaceAt(cursor) != DropSurface.None ? Cursors.SizeAll : Cursors.No;
    }

    private bool OverBoard(Native.CursorPoint cursor)
    {
        var local = board.PointFromScreen(new Point(cursor.X, cursor.Y));
        return new Rect(board.RenderSize).Contains(local) && Native.WindowFromPoint(cursor) == new WindowInteropHelper(owner).Handle;
    }

    internal void Drop(Native.CursorPoint cursor)
    {
        if (press == null) return;
        var point = new Point(cursor.X, cursor.Y);
        var surface = preview != null ? WorkspacePolicy.SurfaceAt(cursor) : DropSurface.None;
        var onDesk = surface != DropSurface.None;
        var accepted = onDesk || OverBoard(cursor) && (preview != null || new Rect(sheet.RenderSize).Contains(sheet.PointFromScreen(point)));
        var transform = PresentationSource.FromVisual(preview ?? owner)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        Cancel();
        if (!accepted || !sheet.IsVisible || CreateExample() is not Guid id) return;
        if (!onDesk || !desk.PlaceOnDesktop(id, point, transform, grip, surface, pose)) open(id);
    }

    internal Guid? CreateExample()
    {
        if (!desk.Settings.WelcomePending) return null;
        // A normal inline attachment keeps the pen drawing editable like any other picture.
        const int width = 1035, height = 378;
        var drawing = new ContentControl
        {
            Content = owner.FindResource("Alps"), Foreground = PaperPalette.Brush(PaperPalette.Ink),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center
        };
        drawing.Measure(new Size(width, height));
        drawing.Arrange(new Rect(0, 0, width, height));
        drawing.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var buffer = new MemoryStream();
        encoder.Save(buffer);
        return desk.CreateWelcomeExample(buffer.ToArray());
    }

    internal void Cancel()
    {
        if (press == null) return;
        press = null;
        motion?.Stop();
        motion = null;
        var ghost = preview;
        preview = null;
        sheet.Opacity = 1;
        owner.ClearValue(FrameworkElement.CursorProperty);
        if (Mouse.Captured == owner) owner.ReleaseMouseCapture();
        ghost?.Close();
    }
}
