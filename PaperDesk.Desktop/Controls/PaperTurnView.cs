using System.Diagnostics;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace PaperDesk.Desktop.Controls;

/// <summary>A strip of paper of unit length, travelling over the glued edge of a pad.</summary>
internal readonly struct PageCurl
{
    private readonly double contact, radius, opening, baseAngle;
    internal double Ridge { get; }
    internal double Shadow { get; }

    internal PageCurl(double progress, double column, double side)
    {
        // The corner in the hand leads the opposite corner. The delay disappears at rest.
        var corner = Math.Clamp(column * 2 - 1, -1, 1) * side;
        var t = Math.Clamp(progress + corner * .091 * Math.Sin(progress * Math.PI), 0, 1);
        var roll = Math.Min(1, t / .78);
        contact = 1 - roll;
        opening = Math.PI * (1 - Math.Max(0, (t - .78) / .22));
        baseAngle = (Math.PI - opening) * .5;
        // Never tuck the moving tip through the bound edge. At the end the arc opens
        // into a vertical sheet and slips behind the stack rather than shrinking flat.
        radius = t <= .78 ? Math.Max(.142, (roll - .58 * contact) / Math.PI) : 1 / Math.Max(.000001, opening);
        var shoulder = Math.Min(roll, radius * opening / 2);
        Ridge = At(contact + shoulder).Y;
        Shadow = Math.Min(1, At(contact + shoulder).Z / .22) * Math.Min(1, (1 - t) / .18);
    }

    // Length along each strip is preserved through the tangent, cylindrical bend
    // and returning straight section on the back of the sheet.
    internal (double Y, double Z, double Angle) At(double position)
    {
        var length = position - contact;
        if (length <= 0) return (position, 0, 0);
        if (opening < .000001) return (0, length, Math.PI * .5);
        var angle = baseAngle + Math.Min(opening, length / radius);
        var excess = Math.Max(0, length - opening * radius);
        var (sine, cosine) = Math.SinCos(angle);
        return (contact + radius * (sine - Math.Sin(baseAngle)) + excess * cosine,
            radius * (Math.Cos(baseAngle) - cosine) + excess * sine, angle);
    }
}

internal sealed record SheetPrint(BitmapSource Face, Brush Tint, Brush? Grain, Geometry Outline, Size Size)
{
    internal static SheetPrint Capture(PaperSurface sheet)
    {
        sheet.UpdateLayout();
        var size = sheet.RenderSize;
        var scale = Math.Min(VisualTreeHelper.GetDpi(sheet).DpiScaleX, 1600 / Math.Max(size.Width, size.Height));
        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(size.Width * scale)),
            Math.Max(1, (int)Math.Ceiling(size.Height * scale)), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(sheet);
        bitmap.Freeze();
        var outline = sheet.Child?.Clip?.CloneCurrentValue() ?? new RectangleGeometry(new Rect(size));
        outline.Freeze();
        return new(bitmap, sheet.Fill, PaperSurface.TextureBrush(sheet.Texture), outline, size);
    }

    internal Brush Verso()
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.DrawGeometry(Tint, null, Outline);
            if (Grain != null) dc.DrawGeometry(Grain, null, Outline);
            dc.PushClip(Outline);
            dc.PushOpacity(.065);
            dc.DrawImage(Face, new Rect(Size));
            dc.Pop();
            // The edge catches the light as the unprinted side turns towards
            // the viewer. Keep the rim inside the real rounded fold.
            var light = new LinearGradientBrush
            {
                StartPoint = new Point(0, .57), EndPoint = new Point(0, 1),
                GradientStops = new GradientStopCollection
                {
                    new(Color.FromArgb(0, 255, 254, 245), 0),
                    new(Color.FromArgb(66, 255, 254, 245), .82),
                    new(Color.FromArgb(89, 255, 251, 235), .98),
                    new(Color.FromArgb(124, 255, 255, 255), 1)
                }
            };
            dc.DrawRectangle(light, null, new Rect(Size));
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(67, 110, 75, 43)), 1.8), Outline);
            dc.Pop();
        }
        var brush = new DrawingBrush(group) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(Size) };
        if (brush.CanFreeze) brush.Freeze();
        return brush;
    }
}

/// <summary>Two real sheet prints, one moving mesh. The live editor stays available under the turn.</summary>
public sealed class PaperTurnView : Decorator
{
    private const int Columns = 14, Rows = 44;
    private static readonly (PointCollection UV, Int32Collection Triangles) Topology = SheetMesh.Grid(Columns, Rows);
    private readonly Point[] ridge = new Point[Columns + 1];
    private readonly Point[] fringe = new Point[Columns + 1];
    private SheetPrint? lower;
    private MeshGeometry3D? mesh;
    private double sign, shadowStrength;
    private bool subscribed;
    private long started;
    private double start, end, duration;
    private Action? completed;
    internal bool IsRunning => mesh != null;
    internal double Progress { get; private set; }

    public PaperTurnView()
    {
        IsHitTestVisible = false;
        Visibility = Visibility.Collapsed;
    }

    internal void Prepare(SheetPrint from, SheetPrint to, int direction)
    {
        Clear();
        sign = Math.Sign(direction);
        lower = direction > 0 ? to : from;
        var turning = direction > 0 ? from : to;
        var size = turning.Size;
        mesh = new MeshGeometry3D { TextureCoordinates = Topology.UV, TriangleIndices = Topology.Triangles };
        // The returning curl overlaps the front. A single double-sided model
        // lets the verso write depth through its transparent corner before the
        // face is drawn. Paint the face first, then its nearer reverse side.
        var face = new GeometryModel3D(mesh, new DiffuseMaterial(new ImageBrush(turning.Face)));
        var reverse = new GeometryModel3D { Geometry = mesh, BackMaterial = new DiffuseMaterial(turning.Verso()) };
        var scene = new Model3DGroup();
        scene.Children.Add(new AmbientLight(Color.FromRgb(153, 151, 148)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(147, 151, 158), new Vector3D(.22, .58, -1)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(92, 83, 74), new Vector3D(-.15, -.48, .9)));
        scene.Children.Add(face);
        scene.Children.Add(reverse);
        var viewport = new Viewport3D
        {
            Camera = new OrthographicCamera(new Point3D(size.Width / 2, -size.Height / 2, 4096),
                new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), size.Width) { NearPlaneDistance = 1, FarPlaneDistance = 8192 },
            ClipToBounds = false
        };
        viewport.Children.Add(new ModelVisual3D { Content = scene });
        Child = viewport;
        Visibility = Visibility.Visible;
        Seek(0);
    }

    internal void Seek(double progress)
    {
        if (lower == null || mesh == null) return;
        Progress = Math.Clamp(progress, 0, 1);
        var t = sign > 0 ? Progress : 1 - Progress;
        var width = lower.Size.Width;
        var height = lower.Size.Height;
        var vertices = new Point3DCollection((Columns + 1) * (Rows + 1));
        var normals = new Vector3DCollection((Columns + 1) * (Rows + 1));
        shadowStrength = 0;
        for (var col = 0; col <= Columns; col++)
        {
            var u = (double)col / Columns;
            var curve = new PageCurl(t, u, sign);
            var x = width * u;
            var y = height * curve.Ridge;
            ridge[col] = new Point(x, y - .55);
            fringe[col] = new Point(x, y + Math.Min(height * .12, 42) * curve.Shadow);
            shadowStrength += curve.Shadow / (Columns + 1);
            for (var row = 0; row <= Rows; row++)
            {
                var point = curve.At((double)row / Rows);
                var (sin, cos) = Math.SinCos(point.Angle);
                // The camera is orthographic. Shrinking just the high side of
                // the curl exposes a dark strip of the shaded face at each edge.
                vertices.Add(new Point3D(x, -point.Y * height, point.Z * height));
                normals.Add(new Vector3D(0, sin, cos));
            }
        }
        vertices.Freeze(); normals.Freeze();
        mesh.Positions = vertices;
        mesh.Normals = normals;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (lower == null) return;
        var size = lower.Size;
        // The sheet below releases the tiny amount of shear held by the fingers.
        var settle = Math.Sin(Math.PI * Progress);
        dc.DrawImage(lower.Face, new Rect(1.7 * settle, 2.3 * settle, size.Width, size.Height));
        if (shadowStrength < .008) return;
        dc.PushClip(lower.Outline);
        for (var band = 0; band < 7; band++)
        {
            var fraction = (band + 1) / 7d;
            var path = new StreamGeometry();
            using (var ctx = path.Open())
            {
                ctx.BeginFigure(ridge[0], true, true);
                for (var i = 1; i <= Columns; i++) ctx.LineTo(ridge[i], true, false);
                for (var i = Columns; i >= 0; i--) ctx.LineTo(ridge[i] + (fringe[i] - ridge[i]) * fraction, true, false);
            }
            path.Freeze();
            dc.DrawGeometry(ThemePalette.Brush(Color.FromRgb(58, 38, 23), (byte)((19 - band * 2.65) * shadowStrength)), null, path);
        }
        dc.Pop();
    }

    internal void Settle(bool commit, Action finished, double speed = 0)
    {
        if (!IsRunning) { finished(); return; }
        completed = finished;
        start = Progress;
        end = commit ? 1 : 0;
        duration = Math.Clamp((commit ? 335 : 220) * Math.Pow(Math.Abs(end - start), .74) /
            (1 + Math.Min(1, Math.Abs(speed) / 2000) * .36), 65, 335);
        started = Stopwatch.GetTimestamp();
        if (!subscribed) CompositionTarget.Rendering += Frame;
        subscribed = true;
    }

    private void Frame(object? sender, EventArgs e)
    {
        var t = Math.Min(1, Stopwatch.GetElapsedTime(started).TotalMilliseconds / duration);
        var eased = start < .01 && end > 0 ? t * t * (3 - 2 * t) : 1 - Math.Pow(1 - t, 2.25);
        Seek(start + (end - start) * eased);
        if (t >= 1) Clear();
    }

    internal void Clear()
    {
        if (subscribed) CompositionTarget.Rendering -= Frame;
        subscribed = false;
        Child = null;
        lower = null;
        mesh = null;
        Visibility = Visibility.Collapsed;
        var done = completed;
        completed = null;
        done?.Invoke();
    }
}

internal static class SheetMesh
{
    internal static (PointCollection UV, Int32Collection Triangles) Grid(int columns, int rows)
    {
        var uv = new PointCollection();
        var triangles = new Int32Collection();
        for (var col = 0; col <= columns; col++)
        for (var row = 0; row <= rows; row++)
        {
            uv.Add(new Point((double)col / columns, (double)row / rows));
            if (row == rows || col == columns) continue;
            var a = col * (rows + 1) + row;
            var b = a + rows + 1;
            triangles.Add(a); triangles.Add(a + 1); triangles.Add(b);
            triangles.Add(b); triangles.Add(a + 1); triangles.Add(b + 1);
        }
        triangles.Freeze();
        uv.Freeze();
        return (uv, triangles);
    }
}
