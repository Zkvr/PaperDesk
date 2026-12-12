using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace PaperDesk.Desktop.Controls;

public sealed class PaperFlipView : Decorator
{
    private const int TurnMs = 420;
    private AxisAngleRotation3D? rotation;
    internal bool IsRunning => rotation != null;
    internal double Angle => rotation?.Angle ?? 0;

    public PaperFlipView()
    {
        Visibility = Visibility.Collapsed;
        IsHitTestVisible = false;
    }

    internal bool Play(FrameworkElement face, Action turnOver, Action finished, bool reverse)
    {
        face.UpdateLayout();
        var size = face.RenderSize;
        if (size.Width <= 0 || size.Height <= 0) return false;

        var front = Snapshot(face, size);
        turnOver();
        face.UpdateLayout();
        var back = Snapshot(face, size);
        var turn = new AxisAngleRotation3D(new Vector3D(0, reverse ? -1 : 1, 0), 0);
        var bend = new ScaleTransform3D(1, 1, .001);
        var depth = new TranslateTransform3D();
        var pose = new Transform3DGroup();
        pose.Children.Add(bend);
        pose.Children.Add(new RotateTransform3D(turn));
        pose.Children.Add(depth);
        var sheet = new GeometryModel3D(CurvedSheet(size), new DiffuseMaterial(new ImageBrush(front)))
        {
            Transform = pose,
            BackMaterial = new DiffuseMaterial(new ImageBrush(back) { RelativeTransform = new ScaleTransform(-1, 1, .5, .5) })
        };
        var scene = new Model3DGroup();
        scene.Children.Add(new AmbientLight(Color.FromRgb(212, 212, 212)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(43, 43, 43), new Vector3D(0, 0, -1)));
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
        rotation = turn;
        Visibility = Visibility.Visible;
        var motion = new DoubleAnimation(0, 180, TimeSpan.FromMilliseconds(TurnMs))
        {
            AccelerationRatio = .22,
            DecelerationRatio = .22
        };
        motion.Completed += (_, _) =>
        {
            if (rotation != turn) return;
            Clear();
            finished();
        };
        // Keep the near edge inside the window and relax the bow as the new side lands.
        bend.BeginAnimation(ScaleTransform3D.ScaleZProperty, Lift(.001, 1));
        depth.BeginAnimation(TranslateTransform3D.OffsetZProperty, Lift(0, -.46 * size.Width));
        turn.BeginAnimation(AxisAngleRotation3D.AngleProperty, motion);
        return true;

        static DoubleAnimation Lift(double from, double to) => new(from, to, TimeSpan.FromMilliseconds(TurnMs / 2))
        {
            AccelerationRatio = .44, DecelerationRatio = .42, AutoReverse = true
        };
    }

    internal void Clear()
    {
        var running = rotation;
        rotation = null;
        running?.BeginAnimation(AxisAngleRotation3D.AngleProperty, null);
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

    internal static MeshGeometry3D CurvedSheet(Size size)
    {
        const int strips = 16;
        var mesh = new MeshGeometry3D();
        for (var i = 0; i <= strips; i++)
        {
            var u = (double)i / strips;
            var x = (u - .5) * size.Width;
            var z = .08 * size.Width * Math.Sin(Math.PI * u);
            mesh.Positions.Add(new Point3D(x, size.Height / 2, z));
            mesh.Positions.Add(new Point3D(x, -size.Height / 2, z));
            mesh.TextureCoordinates.Add(new Point(u, 0));
            mesh.TextureCoordinates.Add(new Point(u, 1));
            if (i == 0) continue;
            var left = 2 * (i - 1);
            foreach (var index in new[] { left, left + 1, left + 3, left, left + 3, left + 2 })
                mesh.TriangleIndices.Add(index);
        }
        mesh.Freeze();
        return mesh;
    }
}
