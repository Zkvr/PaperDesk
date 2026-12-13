using System.Diagnostics;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace PaperDesk.Desktop.Controls;

public sealed class PaperFlipView : Decorator
{
    internal const int Strips = 24, Rows = 8;
    private const double TurnMs = 360;
    private static readonly (PointCollection UV, Int32Collection Triangles) Topology = SheetMesh.Grid(Strips, Rows);
    private GeometryModel3D? sheet;
    private DropShadowEffect? cast;
    private Size size;
    private int hand;
    private long started;
    private Action? completed;
    internal bool IsRunning => sheet != null;
    internal double Angle { get; private set; }

    public PaperFlipView()
    {
        Visibility = Visibility.Collapsed;
        IsHitTestVisible = false;
    }

    internal bool Play(FrameworkElement face, Action turnOver, Action finished, bool reverse)
    {
        face.UpdateLayout();
        size = face.RenderSize;
        if (size.Width <= 0 || size.Height <= 0) return false;

        Clear();
        cast = (face.Effect as DropShadowEffect)?.CloneCurrentValue();
        var front = Snapshot(face, size);
        turnOver();
        face.UpdateLayout();
        var back = Snapshot(face, size);
        hand = reverse ? -1 : 1;
        sheet = new GeometryModel3D
        {
            Material = new DiffuseMaterial(new ImageBrush(front)),
            BackMaterial = new DiffuseMaterial(new ImageBrush(back) { RelativeTransform = new ScaleTransform(-1, 1, .5, .5) })
        };
        var scene = new Model3DGroup();
        scene.Children.Add(new AmbientLight(Color.FromRgb(157, 156, 154)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(132, 135, 142), new Vector3D(.46, .42, -1)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(67, 58, 51), new Vector3D(-.85, .12, .7)));
        scene.Children.Add(sheet);
        var distance = size.Width * 2.8;
        var viewport = new Viewport3D
        {
            ClipToBounds = false,
            Camera = new PerspectiveCamera(new Point3D(0, 0, distance), new Vector3D(0, 0, -1),
                new Vector3D(0, 1, 0), 2 * Math.Atan(size.Width / (2 * distance)) * 180 / Math.PI)
        };
        viewport.Children.Add(new ModelVisual3D { Content = scene });
        Child = viewport;
        Effect = cast;
        Visibility = Visibility.Visible;
        completed = finished;
        Seek(0);
        started = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += Frame;
        return true;
    }

    private void Frame(object? sender, EventArgs e)
    {
        var t = Math.Min(1, Stopwatch.GetElapsedTime(started).TotalMilliseconds / TurnMs);
        Seek(t * t * (3 - 2 * t));
        if (t < 1) return;
        var finish = completed;
        Clear();
        finish?.Invoke();
    }

    internal void Seek(double progress)
    {
        if (sheet == null) return;
        var t = Math.Clamp(progress, 0, 1);
        Angle = 180 * t;
        sheet.Geometry = CurvedSheet(size, t, hand);
        if (cast != null)
        {
            var lift = Math.Sin(Math.PI * t);
            cast.Direction = 300 + 26 * hand * Math.Sin(2 * Math.PI * t);
            cast.ShadowDepth = 2.4 + 4.1 * lift;
            cast.BlurRadius = 7 + 7 * lift;
        }
    }

    internal void Clear()
    {
        if (sheet != null) CompositionTarget.Rendering -= Frame;
        sheet = null;
        cast = null;
        completed = null;
        Effect = null;
        Child = null;
        Visibility = Visibility.Collapsed;
    }

    private static BitmapSource Snapshot(FrameworkElement face, Size size)
    {
        var scale = Math.Min(VisualTreeHelper.GetDpi(face).DpiScaleX, 1600 / Math.Max(size.Width, size.Height));
        var picture = new RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(face);
        picture.Freeze();
        return picture;
    }

    internal static MeshGeometry3D CurvedSheet(Size size, double progress, int hand)
    {
        // Integrate a unit tangent along each horizontal strip. The held corner
        // leads, then the lower corner catches up as the sheet rolls onto its back.
        var points = new Point3D[(Strips + 1) * (Rows + 1)];
        var lift = Math.Sin(Math.PI * progress);
        var delay = Math.Min(.195, .23 * size.Height / size.Width);
        var near = 0d;
        for (var row = 0; row <= Rows; row++)
        {
            var v = (double)row / Rows;
            var angle = hand * (Math.PI * progress + (1 - 2 * v) * delay * lift);
            var (sin, cos) = Math.SinCos(angle);
            var curvature = (1.01 - .25 * v) * lift;
            var arc = size.Width / Math.Max(.000001, curvature);
            for (var col = 0; col <= Strips; col++)
            {
                var u = (double)col / Strips - .5;
                var (s, c) = Math.SinCos(angle + curvature * u);
                var x = curvature < .000001 ? size.Width * u * cos : arc * (s - sin);
                var z = curvature < .000001 ? 0 : arc * (c - cos);
                points[col * (Rows + 1) + row] = new Point3D(x, size.Height * (.5 - v), z);
                near = Math.Max(near, z);
            }
        }
        // Keep the entire rolling edge in the host window even on very wide clips.
        for (var i = 0; i < points.Length; i++) points[i].Z -= near + size.Width * .012 * lift;
        var mesh = new MeshGeometry3D
        {
            TextureCoordinates = Topology.UV, TriangleIndices = Topology.Triangles,
            Positions = new Point3DCollection(points)
        };
        mesh.Freeze();
        return mesh;
    }
}
