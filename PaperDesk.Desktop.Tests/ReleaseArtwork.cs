using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;

static class ReleaseArtwork
{
    internal static readonly Color Ink = Color.FromRgb(28, 29, 36);
    internal static readonly Color Blue = Color.FromRgb(55, 74, 235);
    internal static SolidColorBrush Paint(Color color) => new(color);
    internal static SolidColorBrush Paint(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
    internal static readonly ResourceDictionary Art = new()
        { Source = new Uri("pack://application:,,,/PaperDesk;component/Controls/NotebookArt.xaml") };

    internal static Pen Stroke(Brush color, double width) => new(color, width)
        { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    internal static void Paper(DrawingContext dc, Rect area, double pitch = 23, bool dark = false)
    {
        dc.DrawRectangle(Paint(dark ? "#1F2540" : "#FFFCF4"), null, area);
        var hairline = new Pen(Paint(dark ? "#28ACBBFA" : "#1E4965A2"), .82);
        for (var x = pitch * .48; x < area.Right; x += pitch)
            dc.DrawLine(hairline, new Point(x, 0), new Point(x, area.Bottom));
        for (var y = pitch * .3; y < area.Bottom; y += pitch)
            dc.DrawLine(hairline, new Point(0, y), new Point(area.Right, y));
    }

    internal static void Emblem(DrawingContext dc, string name, Rect rect, Brush tint)
    {
        var art = new ContentControl
        {
            Content = Art[name], Foreground = tint, Width = rect.Width, Height = rect.Height,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch
        };
        art.Measure(rect.Size);
        art.Arrange(new Rect(rect.Size));
        art.UpdateLayout();
        dc.DrawRectangle(new VisualBrush(art) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(rect.Size) }, null, rect);
    }

    internal static void Jet(DrawingContext dc, double x, double y, double scale, Brush? accent = null)
    {
        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new ScaleTransform(scale, scale));
        var blue = Stroke(accent ?? Paint(Blue), 2.8);
        blue.DashStyle = new DashStyle([2.6, 3.4], 0);
        dc.DrawGeometry(null, blue, Geometry.Parse("M-24 48C-7 130 59 176 105 149C141 128 100 108 93 132C83 166 125 184 155 176C197 165 208 126 222 92"));
        dc.PushTransform(new RotateTransform(-12, 205, 72));
        var pen = Stroke(Paint(Ink), 3.3);
        void Face(string color, string data) => dc.DrawGeometry(Paint(color), pen, Geometry.Parse(data));
        Face("#FFDF61", "M138 56L292 30L209 133L196 93L170 82Z");
        Face("#FFEBA1", "M292 30L179 77L138 56Z");
        Face("#FFAA43", "M179 77L209 133L196 93L292 30Z");
        Face("#FFDF61", "M209 133L292 30L196 93Z");
        Face("#EBAF56", "M179 77L187 116L197 110");
        dc.Pop();
        dc.DrawGeometry(null, Stroke(accent ?? Paint(Blue), 4), Geometry.Parse("M133 29L115 18M145 25L140 9M127 43L110 42"));
        dc.Pop(); dc.Pop();
    }

    internal static void Wordmark(DrawingContext dc, string name, Point center, double size, FontFamily family, FontWeight weight, Brush brush)
    {
        var typeface = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
        var text = new FormattedText(name, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            typeface, size, brush, 1);
        dc.DrawGeometry(brush, null, text.BuildGeometry(new Point(center.X - text.Width / 2, center.Y - text.Height / 2)));
    }

    internal static RenderTargetBitmap Raster(int width, int height, Action<DrawingContext> draw, double factor = 1)
    {
        var canvas = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(canvas, BitmapScalingMode.HighQuality);
        using (var dc = canvas.RenderOpen()) draw(dc);
        var result = new RenderTargetBitmap((int)(width * factor), (int)(height * factor), 96 * factor, 96 * factor, PixelFormats.Pbgra32);
        result.Render(canvas);
        result.Freeze();
        return result;
    }

    internal static void Png(BitmapSource result, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(result));
        using var output = File.Create(path);
        encoder.Save(output);
    }

    internal static readonly BitmapImage Mark = new(new Uri("pack://application:,,,/PaperDesk;component/Assets/mark.png"));

    internal static int Setup(string folder)
    {
        Directory.CreateDirectory(folder);
        ThemePalette.Apply("notebook");
        BitmapSource Wizard(bool dark) => Raster(328, 628, dc =>
        {
            var accent = dark ? Paint("#B2BDFF") : Paint(Blue);
            var ink = dark ? Paint("#F9F8F3") : Paint(Ink);
            Paper(dc, new Rect(0, 0, 328, 628), dark: dark);
            dc.DrawImage(Mark, new Rect(95, 78, 138, 138));
            var pen = Stroke(accent, 5);
            dc.DrawGeometry(null, pen, Geometry.Parse("M78 118L52 114M83 101L62 82M93 89L86 62"));
            dc.PushTransform(new RotateTransform(13, 218, 192));
            Emblem(dc, "Flower", new Rect(181, 156, 74, 74), Paint(Ink));
            dc.Pop();
            Wordmark(dc, "PaperDesk", new Point(164, 274), 48, PaperType.Onest, FontWeights.ExtraBold, ink);
            Emblem(dc, "Scribble", new Rect(100, 302, 196, 13), accent);
            Jet(dc, -15, 344, .86, accent);
            dc.PushClip(Geometry.Parse("M170 460L270 460L270 540L265 522.6L253 529.9L242.4 526.3L222.5 541.6L197.7 519L188.6 516.6L170 497Z"));
            dc.DrawEllipse(Paint("#FFB86A"), null, new Point(220, 520), 31, 31);
            dc.Pop();
            Emblem(dc, "Alps", new Rect(-41, 472, 416, 135), ink);
        }, 2);
        ThemePalette.Apply("ink");
        Png(Wizard(true), Path.Combine(folder, "night.png"));
        ThemePalette.Apply("notebook");
        Png(Wizard(false), Path.Combine(folder, "notebook.png"));
        Png(Raster(140, 140, dc => dc.DrawImage(Mark, new Rect(8, 8, 124, 124))), Path.Combine(folder, "mark.png"));
        Console.WriteLine("Rendered the installer artwork from PaperDesk's notebook drawings.");
        return 0;
    }
}
