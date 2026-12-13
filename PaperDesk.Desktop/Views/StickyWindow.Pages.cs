using System.Diagnostics;
using System.Windows.Input;
using PaperDesk.Desktop.Controls;

namespace PaperDesk.Desktop.Views;

public partial class StickyWindow
{
    private Guid? preparedNote;
    private int turnDirection;
    private Point? turnPress;
    private double lastDistance, turnSpeed;
    private long turnSample;
    private bool endingTurn;

    private void ConfigurePageTurns()
    {
        NextSheet.PreviewMouseLeftButtonDown += (_, e) => Press(e, 1);
        PreviousSheet.PreviewMouseLeftButtonDown += (_, e) => Press(e, -1);
        PreviewMouseMove += (_, e) =>
        {
            if (turnPress == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) CancelPageTurn();
            else MovePageGrip(e.GetPosition(this));
            e.Handled = true;
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (turnPress == null) return;
            MovePageGrip(e.GetPosition(this));
            ReleasePageGrip();
            e.Handled = true;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (turnPress != null)
            {
                if (e.Key == Key.Escape) CancelPageTurn();
                e.Handled = true;
            }
            else if (PageTurn.IsRunning) CancelPageTurn();
        };
        PreviewMouseDown += (_, _) => { if (turnPress == null && PageTurn.IsRunning) CancelPageTurn(); };
        LostMouseCapture += (_, _) => { if (turnPress != null && !IsMouseCaptured) CancelPageTurn(); };
        Deactivated += (_, _) => { if (turnPress != null) CancelPageTurn(); };
        SizeChanged += (_, _) => { if (PageTurn.IsRunning) CancelPageTurn(); };
        StackNavigation.PreviewMouseWheel += (_, e) =>
        {
            if (turnPress != null || e.Delta == 0) return;
            desk.MoveStack(NoteId, e.Delta < 0 ? 1 : -1);
            e.Handled = true;
        };

        void Press(MouseButtonEventArgs e, int direction)
        {
            if (Keyboard.Modifiers != ModifierKeys.None || !MotionEnabled || dragging || IsCrumpling || !CaptureMouse()) return;
            BeginPageGrip(e.GetPosition(this), direction);
            e.Handled = true;
        }
    }

    internal void BeginPageGrip(Point point, int direction)
    {
        ResetPaperMotion();
        turnDirection = Math.Sign(direction);
        turnPress = point;
        lastDistance = turnSpeed = 0;
        turnSample = Stopwatch.GetTimestamp();
    }

    internal void MovePageGrip(Point point)
    {
        if (turnPress is not Point origin || StackId is not Guid group || !MotionEnabled) return;
        var travel = origin - point;
        var distance = (travel.X + travel.Y * .62) * turnDirection;
        if (preparedNote == null)
        {
            if (travel.Length < SystemParameters.MinimumHorizontalDragDistance) return;
            var notes = desk.StackNotes(group);
            var target = NoteStack.NextInOrder(notes, NoteId, turnDirection);
            if (target == Guid.Empty || target == NoteId) { CancelPageTurn(); return; }
            BodyBox.EndEdit();
            Flush();
            if (!PreparePageTurn(target, turnDirection, notes)) { CancelPageTurn(); return; }
        }
        var now = Stopwatch.GetTimestamp();
        if (Math.Abs(distance - lastDistance) > .3)
        {
            var seconds = Math.Clamp(Stopwatch.GetElapsedTime(turnSample, now).TotalSeconds, .008, .16);
            turnSpeed = Math.Clamp((distance - lastDistance) / seconds, -1800, 1800);
            turnSample = now;
            lastDistance = distance;
        }
        var fraction = Math.Clamp(distance / Math.Max(86, Paper.ActualWidth * .66), 0, 1);
        PageTurn.Seek(fraction * .97);
    }

    internal void ReleasePageGrip()
    {
        if (turnPress == null) return;
        turnPress = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (preparedNote == null) { desk.MoveStack(NoteId, turnDirection); return; }
        if (Stopwatch.GetElapsedTime(turnSample).TotalMilliseconds > 100) turnSpeed = 0;
        var commit = PageTurn.Progress > .42 && turnSpeed > -520 || PageTurn.Progress > .12 && turnSpeed > 640;
        if (commit && StackId is Guid group && desk.Stack(group).ActiveNoteId == NoteId &&
            NoteStack.NextInOrder(desk.StackNotes(group), NoteId, turnDirection) == preparedNote)
        {
            desk.MoveStack(NoteId, turnDirection);
            if (preparedNote == null) return;
        }
        CompletePageTurn(false);
    }

    private bool PreparePageTurn(Guid target, int direction, IReadOnlyList<Note> notes)
    {
        if (!IsVisible || Paper.RenderSize.Width < 30 || Paper.RenderSize.Height < 30 || direction == 0) return false;
        // A composition WebView2 isn't part of RenderTargetBitmap. For these faces render the
        // real note once through the same offline WPF renderer used for desktop drag previews.
        var from = !BodyBox.IsWebActive ? SheetPrint.Capture(Paper) : RenderSheet(NoteId);
        var to = RenderSheet(target);
        PageTurn.Prepare(from, to, direction);
        PageTurn.Effect = shadowOpacity > 0 ? PaperShadow : null;
        preparedNote = target;
        FlatFace.Opacity = 0;
        return true;

        SheetPrint RenderSheet(Guid id)
        {
            var copy = new StickyWindow(desk, id, animateOpening: false, cardPreview: true)
            {
                StackId = StackId, Width = Width, Height = Height
            };
            try
            {
                copy.RefreshContent(notes);
                copy.Paper.Effect = null;
                var content = (UIElement)copy.Content;
                content.Measure(RenderSize);
                content.Arrange(new Rect(RenderSize));
                content.UpdateLayout();
                return SheetPrint.Capture(copy.Paper);
            }
            finally { copy.Close(); }
        }
    }

    private void CompletePageTurn(bool commit)
    {
        preparedNote = null;
        PageTurn.Settle(commit, () => FlatFace.Opacity = 1, turnSpeed);
        turnSpeed = 0;
    }

    internal void CancelPageTurn()
    {
        if (endingTurn) return;
        endingTurn = true;
        try
        {
            if (turnPress != null && IsMouseCaptured) ReleaseMouseCapture();
            preparedNote = null;
            turnPress = null;
            turnSpeed = 0;
            if (PageTurn.IsRunning)
            {
                PageTurn.Clear();
                FlatFace.Opacity = 1;
            }
        }
        finally { endingTurn = false; }
    }
}
