using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Win32Interop;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace PaperDesk.Desktop.Views;

internal sealed class ScreenClipWindow : Window
{
    private readonly BitmapSource frame;
    private readonly Drawing.Rectangle workArea;
    private readonly Canvas canvas = new();
    private readonly System.Windows.Shapes.Path shade = new() { Fill = new SolidColorBrush(Color.FromArgb(126, 15, 17, 22)), IsHitTestVisible = false };
    private readonly Rectangle outline = new() { Stroke = PaperPalette.Brush(PaperPalette.Colors[0].Color), StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Rectangle cut = new()
    {
        Fill = new SolidColorBrush(Color.FromArgb(120, 18, 19, 23)), Stroke = PaperPalette.Brush(PaperPalette.Colors[0].Color),
        StrokeThickness = 1, StrokeDashArray = new DoubleCollection([4, 3]), IsHitTestVisible = false, Visibility = Visibility.Collapsed
    };
    private readonly TextBlock hint = new()
    {
        Foreground = Brushes.White, FontFamily = PaperType.Onest, FontWeight = FontWeights.Medium,
        FontSize = 14, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly PaperSurface paper = new() { ClipContentToPaper = true, Fill = PaperPalette.Brush(PaperPalette.Ivory), Corners = "round" };
    private readonly BentPaperView bent = new();
    private readonly Grid preview = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly PaperDragResponse motion;
    private readonly Border caption;
    private Rect selection = Rect.Empty;
    private BitmapSource? image;
    private Point? down;
    private Point last;
    private Vector grab;
    private Size carrySize;
    private bool carrying, completed;
    private readonly bool animate;
    private readonly bool quick;

    internal byte[]? Png { get; private set; }
    internal Rect DropBounds { get; private set; }
    internal bool EncodingFailed { get; private set; }
    internal Vector LandingDirection { get; private set; }

    internal ScreenClipWindow(Drawing.Rectangle screen, BitmapSource frame, bool animations, bool quick = false)
    {
        this.frame = frame;
        workArea = Forms.Screen.FromRectangle(screen).WorkingArea;
        this.quick = quick;
        animate = animations && SystemParameters.ClientAreaAnimation;
        motion = new PaperDragResponse(PaintPaper);
        Title = L.T("Вырезать фрагмент");
        Left = screen.Left; Top = screen.Top; Width = screen.Width; Height = screen.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; Topmost = true; Cursor = Cursors.Cross;
        SourceInitialized += (_, _) =>
        {
            if (!Native.SetWindowPos(new WindowInteropHelper(this).Handle, 0, screen.X, screen.Y, screen.Width, screen.Height, 0x0014))
                throw new Win32Exception();
        };

        var root = new Grid { Background = Brushes.Black };
        root.Children.Add(new Image { Source = frame, Stretch = Stretch.Fill });
        root.Children.Add(canvas);
        canvas.Children.Add(shade);
        canvas.Children.Add(cut);
        canvas.Children.Add(outline);
        preview.Children.Add(paper);
        preview.Children.Add(bent);
        canvas.Children.Add(preview);
        var instruction = new DockPanel();
        instruction.Children.Add(new InkIcon
        {
            Kind = "Clip", Width = 19, Height = 19, Margin = new Thickness(0, 0, 10, 0),
            Foreground = PaperPalette.Brush(PaperPalette.Colors[0].Color)
        });
        instruction.Children.Add(hint);
        caption = new Border
        {
            Child = instruction, Background = new SolidColorBrush(Color.FromRgb(26, 27, 32)),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(18, 12, 18, 12),
            Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false
        };
        root.Children.Add(caption);
        Content = root;
        SizeChanged += (_, _) => DrawSelection();
        PreviewMouseLeftButtonDown += StartGesture;
        PreviewMouseMove += MoveGesture;
        PreviewMouseLeftButtonUp += EndGesture;
        LostMouseCapture += (_, _) => { if (!completed && down.HasValue) Close(); };
        Deactivated += (_, _) => { if (!completed && IsVisible) Close(); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            else if (e.Key == Key.Enter && image != null && !down.HasValue)
            {
                e.Handled = true;
                SaveAt(PreviewBounds(selection.TopLeft));
            }
        };
        Closing += (_, _) => { completed = true; down = null; motion.Stop(); };
        Closed += (_, _) => ReleaseMouseCapture();
    }

    internal static BitmapSource Snapshot(Drawing.Rectangle screen)
    {
        if (screen.Width <= 0 || screen.Height <= 0 || (long)screen.Width * screen.Height > 32L * 1024 * 1024)
            throw new InvalidDataException();
        using var bitmap = new Drawing.Bitmap(screen.Width, screen.Height, Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var graphics = Drawing.Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(screen.Location, Drawing.Point.Empty, screen.Size, Drawing.CopyPixelOperation.SourceCopy);
        var handle = bitmap.GetHbitmap();
        try
        {
            var result = Imaging.CreateBitmapSourceFromHBitmap(handle, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            result.Freeze();
            return result;
        }
        finally { DeleteObject(handle); }
    }

    private void StartGesture(object sender, MouseButtonEventArgs e)
    {
        var point = Clamped(e.GetPosition(canvas));
        carrying = image != null && selection.Contains(point);
        if (!CaptureMouse()) { Close(); return; }
        down = last = point;
        if (!carrying)
        {
            image = null;
            PreviewSelection(new Rect(point, point));
        }
        else
        {
            var grip = new Point((point.X - selection.X) / selection.Width, (point.Y - selection.Y) / selection.Height);
            carrySize = PreviewBounds(point).Size;
            grab = new Vector(carrySize.Width * grip.X, carrySize.Height * grip.Y);
            PreparePreview();
            CarryTo(point, 0);
            if (animate) motion.Grab(grip, peel: true);
            DrawSelection();
        }
        e.Handled = true;
    }

    private void MoveGesture(object sender, MouseEventArgs e)
    {
        var point = Clamped(e.GetPosition(canvas));
        Cursor = carrying || image != null && selection.Contains(point) ? Cursors.Hand : Cursors.Cross;
        if (down is not Point start) return;
        if (carrying)
        {
            CarryTo(point, Math.Min(1, (point - start).Length / 85));
            if (animate) motion.Follow((point - last) * 35, Math.Min(1, (point - start).Length / 100));
        }
        else PreviewSelection(new Rect(start, point));
        last = point;
        e.Handled = true;
    }

    private void EndGesture(object sender, MouseButtonEventArgs e)
    {
        if (down is not Point start) return;
        var point = Clamped(e.GetPosition(canvas));
        down = null;
        ReleaseMouseCapture();
        e.Handled = true;
        if (carrying)
        {
            carrying = false;
            motion.Stop();
            if ((point - start).Length >= 6) SaveAt(PreviewBounds(point - grab));
            else
            {
                bent.Clear();
                paper.Opacity = 1;
                preview.Visibility = Visibility.Collapsed;
                DrawSelection();
            }
        }
        else
        {
            SelectRegion(new Rect(start, point));
        }
    }

    internal void PreviewSelection(Rect bounds)
    {
        selection = bounds;
        DrawSelection();
    }

    internal void SelectRegion(Rect bounds)
    {
        selection = bounds;
        image = selection.Width >= 8 && selection.Height >= 8 ? Crop(frame, canvas.RenderSize, selection) : null;
        if (image == null) selection = Rect.Empty;
        DrawSelection();
        if (quick && image != null) SaveAt(PreviewBounds(selection.TopLeft + new Vector(26, 24)));
    }

    private Point Clamped(Point point) => new(Math.Clamp(point.X, 0, canvas.ActualWidth), Math.Clamp(point.Y, 0, canvas.ActualHeight));

    private Rect PreviewBounds(Point start) => new(start, new Size(
        Math.Clamp(selection.Width, 210, 500), Math.Clamp(selection.Height, 164, 390)));

    private void PreparePreview()
    {
        paper.Child = new Image { Source = image, Stretch = Stretch.Uniform };
        preview.Visibility = Visibility.Visible;
    }

    private void CarryTo(Point point, double progress)
    {
        var width = Mix(selection.Width, carrySize.Width, progress);
        var height = Mix(selection.Height, carrySize.Height, progress);
        Canvas.SetLeft(preview, point.X - grab.X * width / carrySize.Width);
        Canvas.SetTop(preview, point.Y - grab.Y * height / carrySize.Height);
        preview.Width = width;
        preview.Height = height;
    }

    private void PaintPaper(PaperPose pose)
    {
        bent.Show(paper, pose, shadow: true);
        paper.Opacity = bent.IsVisible ? 0 : 1;
    }

    private void DrawSelection()
    {
        var full = new RectangleGeometry(new Rect(canvas.RenderSize));
        var lifted = carrying;
        shade.Data = !selection.IsEmpty && !lifted
            ? new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(selection)) : full;
        outline.Visibility = selection.IsEmpty || lifted ? Visibility.Collapsed : Visibility.Visible;
        cut.Visibility = lifted && !selection.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        caption.Visibility = lifted ? Visibility.Collapsed : Visibility.Visible;
        if (!selection.IsEmpty)
        {
            Canvas.SetLeft(outline, selection.X);
            Canvas.SetTop(outline, selection.Y);
            outline.Width = selection.Width;
            outline.Height = selection.Height;
            Canvas.SetLeft(cut, selection.X);
            Canvas.SetTop(cut, selection.Y);
            cut.Width = selection.Width;
            cut.Height = selection.Height;
        }
        hint.Text = image == null ? L.T("Выделите фрагмент · Esc — отмена")
            : L.T("Потяните фрагмент на стол · Enter — оставить на месте · Esc — отмена");
        if (quick) hint.Text = L.T("Выделите фрагмент и отпустите мышь · Esc — отмена");
    }

    private void SaveAt(Rect bounds)
    {
        byte[] png;
        try { png = Encode(image!); }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or NotSupportedException or ExternalException)
        {
            EncodingFailed = true;
            DialogResult = false;
            return;
        }
        var margin = StickyLayout.FaceMargin(bounds.Width + 28, bounds.Height + 28).Left;
        var fromDevice = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        DropBounds = StickyLayout.DesktopDropBounds(
            canvas.PointToScreen(bounds.TopLeft - new Vector(margin, margin)), fromDevice,
            new Size(bounds.Width + margin * 2, bounds.Height + margin * 2), new Point(0, 0), workArea);
        var origin = fromDevice.Transform(canvas.PointToScreen(selection.TopLeft));
        LandingDirection = DropBounds.TopLeft + new Vector(margin, margin) - origin;
        Png = png;
        completed = true;
        DialogResult = true;
    }

    private static double Mix(double start, double end, double t) => start + (end - start) * t;

    internal static BitmapSource Crop(BitmapSource source, Size viewport, Rect bounds)
    {
        var x = source.PixelWidth / viewport.Width;
        var y = source.PixelHeight / viewport.Height;
        var left = Math.Clamp((int)Math.Floor(bounds.Left * x), 0, source.PixelWidth - 1);
        var top = Math.Clamp((int)Math.Floor(bounds.Top * y), 0, source.PixelHeight - 1);
        var right = Math.Clamp((int)Math.Ceiling(bounds.Right * x), left + 1, source.PixelWidth);
        var bottom = Math.Clamp((int)Math.Ceiling(bounds.Bottom * y), top + 1, source.PixelHeight);
        var crop = new CroppedBitmap(source, new Int32Rect(left, top, right - left, bottom - top));
        crop.Freeze();
        return crop;
    }

    internal static byte[] Encode(BitmapSource source)
    {
        foreach (var limit in new[] { NoteImage.MaxPixelsPerSide, 1200 })
        {
            var scale = (double)limit / Math.Max(source.PixelWidth, source.PixelHeight);
            BitmapSource sized = scale < 1 ? new TransformedBitmap(source, new ScaleTransform(scale, scale)) : source;
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(sized, PixelFormats.Bgr24, null, 0)));
            using var output = new MemoryStream();
            png.Save(output);
            var bytes = output.ToArray();
            if (NoteImage.IsValid(bytes)) return bytes;
        }
        throw new InvalidDataException("Unable to encode the screen clip.");
    }

    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(nint handle);
}
