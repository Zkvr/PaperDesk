using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace PaperDesk.Desktop.Controls;

public sealed class PaperFlipView : Decorator
{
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
        var sheet = new Model3DGroup { Transform = new RotateTransform3D(turn) };
        sheet.Children.Add(Side(size, front, reverse: false));
        sheet.Children.Add(Side(size, back, reverse: true));
        var scene = new Model3DGroup();
        scene.Children.Add(new AmbientLight(Colors.White));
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
        var motion = new DoubleAnimation(0, 180, TimeSpan.FromMilliseconds(420))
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
        turn.BeginAnimation(AxisAngleRotation3D.AngleProperty, motion);
        return true;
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

    private static GeometryModel3D Side(Size size, BitmapSource bitmap, bool reverse)
    {
        var x = size.Width / 2;
        var y = size.Height / 2;
        var first = reverse ? 1 : 0;
        var last = 1 - first;
        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection([new(-x, y, 0), new(-x, -y, 0), new(x, -y, 0), new(x, y, 0)]),
            TextureCoordinates = new PointCollection([new(first, 0), new(first, 1), new(last, 1), new(last, 0)]),
            TriangleIndices = new Int32Collection(reverse ? [0, 2, 1, 0, 3, 2] : [0, 1, 2, 0, 2, 3])
        };
        return new GeometryModel3D(mesh, new DiffuseMaterial(new ImageBrush(bitmap) { Stretch = Stretch.Fill }));
    }
}
