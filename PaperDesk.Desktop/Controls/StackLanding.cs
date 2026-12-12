namespace PaperDesk.Desktop.Controls;

// One stationary transparent window lets the incoming sheet cross both window boundaries.
internal static class StackLanding
{
    internal static PaperPose PoseAt(PaperPose start, double progress)
    {
        var remaining = 1 - Ease(progress);
        // A flat sheet bows slightly as it meets the glue. An already lifted one unrolls directly.
        var fold = start.Peel * remaining + Math.Max(0, .72 - start.Peel) *
            Math.Pow(Math.Sin(Math.PI * progress), 2) * (1 - progress);
        return start with { Peel = fold, Flex = start.Flex * remaining,
            FreeGrip = start.FreeGrip * remaining, Shear = start.Shear * remaining };
    }

    private static double Ease(double t) => t * t * (3 - 2 * t);

    internal static Window Create(Window target, Rect from, Rect to, PaperPose pose, PaperSurface underneath, PaperSurface incoming)
    {
        var matrix = PresentationSource.FromVisual(target)!.CompositionTarget!.TransformFromDevice;
        from = Rect.Transform(from, matrix);
        to = Rect.Transform(to, matrix);
        var area = Rect.Union(from, to);
        area.Inflate(Math.Max(from.Width, to.Width) * .12, Math.Max(from.Height, to.Height) * .15);
        var stage = new Canvas();
        var window = new Window { Style = null, Owner = target, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false,
            Focusable = false, IsHitTestVisible = false, Topmost = true, Content = stage,
            Left = area.Left, Top = area.Top, Width = area.Width, Height = area.Height };
        WindowMaterial.SetEnabled(window, false);
        DesktopCardDrag.MakePassThrough(window);
        underneath.Width = to.Width;
        underneath.Height = to.Height;
        Canvas.SetLeft(underneath, to.Left - area.Left);
        Canvas.SetTop(underneath, to.Top - area.Top);
        stage.Children.Add(underneath);

        var flat = new Grid { Width = to.Width, Height = to.Height };
        flat.Children.Add(incoming);
        stage.Children.Add(flat);
        var bent = new BentPaperView { Width = to.Width, Height = to.Height };
        stage.Children.Add(bent);
        var transform = new MatrixTransform();
        flat.RenderTransform = transform;
        bent.RenderTransform = transform;
        if (pose.Peel < .002) pose = PaperPose.Flat with { Grip = new Point(from.X < to.X ? .25 : .75, .94) };
        const double durationMs = 195, wakeMs = 10, contact = .85;
        Draw(0);
        // A transparent overlay can go ~100 ms between WPF rendering callbacks.
        // Keep the frame clock on fast displays and wake the dispatcher during stalls.
        var clock = new System.Diagnostics.Stopwatch();
        var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render)
            { Interval = TimeSpan.FromMilliseconds(wakeMs) };
        var last = 0d;
        var reachedTarget = false;
        timer.Tick += Render;
        window.Loaded += (_, _) => Draw(0);
        window.ContentRendered += Start;
        window.Closed += (_, _) =>
        {
            timer.Stop();
            CompositionTarget.Rendering -= Render;
            bent.Clear();
            window.Content = null;
        };
        return window;

        void Start(object? sender, EventArgs args)
        {
            window.ContentRendered -= Start;
            if (!window.IsVisible) return;
            clock.Start();
            CompositionTarget.Rendering += Render;
            timer.Start();
        }
        void Render(object? sender, EventArgs args)
        {
            var elapsed = clock.Elapsed.TotalMilliseconds;
            if (elapsed - last < (args is RenderingEventArgs ? 2 : wakeMs)) return;
            last = elapsed;
            var t = Math.Min(1, elapsed / durationMs);
            // A delayed frame can skip the entire contact phase. Present it once before removing the overlay.
            if (t >= 1 && reachedTarget) { window.Close(); return; }
            Draw(t);
            reachedTarget = t >= contact;
        }
        void Draw(double t)
        {
            // Start moving immediately, brake into contact and let the last edge settle.
            var travel = 1 - Math.Pow(1 - Math.Min(1, t / contact), 2);
            var delta = (from.TopLeft - to.TopLeft) * (1 - travel);
            transform.Matrix = new Matrix(1 + (from.Width / to.Width - 1) * (1 - travel), 0, 0,
                1 + (from.Height / to.Height - 1) * (1 - travel), to.Left - area.Left + delta.X, to.Top - area.Top + delta.Y);
            if (t == 0 && !window.IsLoaded) return;
            bent.Show(incoming, PoseAt(pose, t), shadow: true);
            if (bent.Visibility == Visibility.Visible) flat.Opacity = 0;
        }
    }
}
