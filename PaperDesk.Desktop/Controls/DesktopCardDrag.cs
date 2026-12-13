using System.Windows.Input;
using System.Windows.Interop;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.ViewModels;
using PaperDesk.Desktop.Views;
using PaperDesk.Desktop.Win32Interop;

namespace PaperDesk.Desktop.Controls;

internal sealed class DesktopCardDrag
{
    private readonly Window owner;
    private readonly ListBox cards;
    private readonly DeskController desk;
    private readonly Func<bool> selecting;
    private NoteCard? card;
    private NoteStore? sourceStore;
    private Point press, grip;
    private StickyWindow? preview;
    private StickyWindow? dropTarget;
    private bool canDrop;
    private Point lastPoint;
    private long lastMove;

    internal DesktopCardDrag(Window owner, ListBox cards, DeskController desk, Func<bool> selecting)
    {
        this.owner = owner;
        this.cards = cards;
        this.desk = desk;
        this.selecting = selecting;
        cards.PreviewMouseLeftButtonDown += Begin;
        cards.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler(Capture), handledEventsToo: true);
        owner.PreviewMouseMove += Move;
        owner.PreviewMouseLeftButtonUp += Finish;
        owner.Deactivated += (_, _) => Cancel();
        owner.Closed += (_, _) => Cancel();
        owner.LostMouseCapture += (_, e) =>
        {
            if (card != null && e.OriginalSource == owner && Mouse.Captured != owner) Cancel();
        };
        owner.QueryCursor += (_, e) =>
        {
            if (preview == null) return;
            e.Cursor = canDrop ? Cursors.SizeAll : Cursors.No;
            e.Handled = true;
        };
        owner.PreviewKeyDown += (_, e) =>
        {
            if (card == null || e.Key != Key.Escape) return;
            e.Handled = preview != null;
            Cancel();
        };
    }

    private void Begin(object sender, MouseButtonEventArgs e)
    {
        if (selecting() || Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource is not DependencyObject source) return;
        if (ItemsControl.ContainerFromElement(cards, source) is not ListBoxItem { Content: NoteCard note } item ||
            desk.Store.Find(note.Id)?.Note is not { ArchivedAt: null, DeletedAt: null }) return;
        card = note;
        sourceStore = desk.Store;
        press = e.GetPosition(owner);
        var local = e.GetPosition(item);
        grip = new Point(Math.Clamp(local.X / Math.Max(1, item.ActualWidth), 0, 1),
            Math.Clamp(local.Y / Math.Max(1, item.ActualHeight), 0, 1));
    }

    private void Capture(object sender, MouseButtonEventArgs e)
    {
        // ListBox already selected the pressed card. Its capture would enable drag selection and autoscroll.
        if (card != null && !owner.CaptureMouse()) Cancel();
    }

    private void Move(object sender, MouseEventArgs e)
    {
        if (card == null) return;
        if (selecting() || !ReferenceEquals(sourceStore, desk.Store))
        {
            Cancel();
            return;
        }
        if (preview == null)
        {
            var delta = e.GetPosition(owner) - press;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        }
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            Cancel();
            return;
        }
        if (!Native.GetCursorPos(out var point)) return;
        if (preview == null)
        {
            preview = CreatePreview(desk, card.Id);
            ShowPreview(preview, owner, point, grip);
            lastPoint = e.GetPosition(owner);
            lastMove = System.Diagnostics.Stopwatch.GetTimestamp();
            preview?.CarryCard(grip);
        }

        if (preview == null || card == null) return; // Showing a window may reenter a cancellation handler.
        MovePreview(preview, point, grip);
        var next = e.GetPosition(owner);
        var seconds = Math.Clamp(System.Diagnostics.Stopwatch.GetElapsedTime(lastMove).TotalSeconds, .006, .1);
        if (next != lastPoint)
        {
            preview.FollowCard((next - lastPoint) / seconds);
            lastPoint = next;
            lastMove = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        Highlight(desk.FindCardDropTarget(card.Id, point));
        var allowed = dropTarget != null || WorkspacePolicy.SurfaceAt(point) != DropSurface.None;
        if (allowed != canDrop) { canDrop = allowed; Mouse.UpdateCursor(); }
        e.Handled = true;
    }

    internal static void ShowPreview(Window preview, Window owner, Native.CursorPoint point, Point grip)
    {
        var startTransform = PresentationSource.FromVisual(owner)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var start = StickyLayout.DesktopDropBounds(new Point(point.X, point.Y), startTransform, new Size(preview.Width, preview.Height), grip);
        preview.Left = start.Left;
        preview.Top = start.Top;
        preview.Show();
    }

    internal static void MovePreview(Window preview, Native.CursorPoint point, Point grip)
    {
        var source = PresentationSource.FromVisual(preview);
        var composition = source?.CompositionTarget;
        if (composition == null) return;
        var bounds = StickyLayout.DesktopDropBounds(new Point(point.X, point.Y), composition.TransformFromDevice,
            new Size(preview.Width, preview.Height), grip);
        var pixel = composition.TransformToDevice.Transform(bounds.TopLeft);
        var handle = new WindowInteropHelper(preview).Handle;
        var x = (int)Math.Round(pixel.X);
        var y = (int)Math.Round(pixel.Y);
        if (!Native.GetWindowRect(handle, out var current) || current.Left != x || current.Top != y)
            Native.MoveWithoutActivate(handle, x, y);
    }

    private void Finish(object sender, MouseButtonEventArgs e)
    {
        if (card == null) return;
        if (preview == null) { Cancel(); return; }
        e.Handled = true;
        var note = card;
        var store = sourceStore;
        var transform = PresentationSource.FromVisual(preview)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        try
        {
            if (note == null || selecting() || !ReferenceEquals(store, desk.Store) || !Native.GetCursorPos(out var point)) return;
            if (desk.FindCardDropTarget(note.Id, point) is { } target) desk.StackCard(note.Id, target, preview);
            else if (WorkspacePolicy.SurfaceAt(point) is var surface && surface != DropSurface.None)
                desk.PlaceOnDesktop(note.Id, new Point(point.X, point.Y), transform, grip, surface, preview.CurrentPaperPose);
        }
        finally { Cancel(); }
    }

    private void Highlight(StickyWindow? target)
    {
        if (target == dropTarget) return;
        dropTarget?.HighlightDrop(false);
        dropTarget = target;
        dropTarget?.HighlightDrop(true);
    }

    internal void Cancel()
    {
        if (card == null && preview == null) return;
        Highlight(null);
        var ghost = preview;
        preview = null;
        canDrop = false;
        card = null;
        sourceStore = null;
        if (Mouse.Captured == owner) owner.ReleaseMouseCapture();
        if (ghost == null) return;
        ghost.Close();
        Mouse.UpdateCursor();
    }

    internal static StickyWindow CreatePreview(DeskController desk, Guid id)
    {
        var window = new StickyWindow(desk, id, animateOpening: false, cardPreview: true)
        {
            ShowActivated = false, Focusable = false, IsHitTestVisible = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Topmost = true
        };
        MakePassThrough(window);
        return window;
    }

    internal static void MakePassThrough(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            const int style = -16, disabled = 0x08000000;
            const int extendedStyle = -20, passThrough = 0x20, toolWindow = 0x80, noActivate = 0x08000000;
            var handle = new WindowInteropHelper(window).Handle;
            Native.SetWindowLong(handle, style, Native.GetWindowLong(handle, style) | disabled);
            Native.SetWindowLong(handle, extendedStyle, Native.GetWindowLong(handle, extendedStyle) | passThrough | toolWindow | noActivate);
        };
    }
}
