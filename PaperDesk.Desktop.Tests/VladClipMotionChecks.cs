using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;

static partial class UiChecks
{
    private static void CheckVladClipMotion(string output)
    {
        foreach (var hand in new[] { -1, 1 })
        for (int step = 0; step <= 40; step++)
        {
            var mesh = PaperFlipView.CurvedSheet(new Size(400, 240), step / 40d, hand);
            var points = mesh.Positions;
            Require(mesh.IsFrozen && points.Max(p => p.Z) <= .001 &&
                mesh.TextureCoordinates.Count == points.Count &&
                mesh.TriangleIndices.Count == PaperFlipView.Rows * PaperFlipView.Strips * 6,
                "The moving edge must stay inside the projection plane with continuous UV coverage.");
            if (step == 20)
            {
                var top = points.Where((_, i) => i % (PaperFlipView.Rows + 1) == 0).ToArray();
                Require(Math.Abs(top[top.Length / 2].X - (top[0].X + top[^1].X) / 2) is > 30 and < 60 &&
                    Math.Abs(points[0].X - points[PaperFlipView.Rows].X) > 24,
                    "The visible spine must be bowed and the held corner must lead.");
            }
            for (int row = 0; row <= PaperFlipView.Rows; row++)
            {
                var arc = 0d;
                var stride = PaperFlipView.Rows + 1;
                for (int i = row + stride; i < points.Count; i += stride) arc += (points[i] - points[i - stride]).Length;
                Require(arc is > 399.95 and < 400.001, "A turning sheet must preserve arc length.");
            }
        }
        Console.WriteLine("PASS 738 curved strips, both directions, corner lead and continuous UV coverage");
        Directory.CreateDirectory(output);
        var profile = Directory.CreateDirectory(Path.Combine(output, "profile-" + Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(profile, "settings.json"), "{\"WelcomePending\":false,\"DesktopLayer\":false}");
        using var desk = new DeskController(profile);
        desk.Start();
        var drawing = new DrawingVisual();
        using (var paint = drawing.RenderOpen())
        {
            paint.DrawRectangle(Brushes.AliceBlue, null, new Rect(0, 0, 440, 300));
            paint.DrawRoundedRectangle(Brushes.SteelBlue, null, new Rect(64, 72, 95, 78), 8, 8);
            paint.DrawEllipse(Brushes.SeaGreen, null, new Point(242, 122), 46, 46);
        }
        var image = new RenderTargetBitmap(440, 300, 96, 96, PixelFormats.Pbgra32);
        image.Render(drawing);
        var released = false;
        desk.ClipFixture = (new System.Drawing.Rectangle(80, 80, 440, 300), image, picker =>
        {
            picker.ContentRendered += (_, _) =>
            {
                released = true;
                picker.SelectRegion(new Rect(44, 52, 310, 160));
            };
        });
        var enabled = SystemParameters.ClientAreaAnimation;
        var samples = new List<(double Ms, double Value, BitmapSource Frame)>();
        StickyWindow? clip = null;
        FrameworkElement? sheet = null;
        var clock = new Stopwatch();
        Capture("landing", () => desk.CaptureScreenClip(quick: true), () =>
        {
            if (!released) return null;
            clip ??= Application.Current.Windows.OfType<StickyWindow>().SingleOrDefault(w => w.IsVisible);
            if (clip == null) return null;
            if (sheet == null)
            {
                Require(desk.Store.ImageIds(clip.NoteId).Count == 1, "The image must be committed before displaying the moving card");
                sheet = (FrameworkElement)clip.FindName("SheetFrame");
            }
            return sheet.RenderTransform.Value.M11;
        }, () => clip != null && clip.CurrentPaperPose.Peel == 0 && samples.Count > 0);
        var minScale = samples.Min(s => s.Value);
        Console.WriteLine(FormattableString.Invariant($"landing min scale={minScale:F4} frames={samples.Count}, final={samples[^1].Value:F4}"));
        Require(samples[^1].Value == 1 && (!enabled ||
            (minScale is > .90 and < .96 && samples.Select(s => s.Value).Distinct().Count() >= 3)),
            "A saved clip must grow slightly and settle at natural size");
        var card = clip!;
        var saved = desk.Store.Find(card.NoteId)!.Note;
        desk.Store.Save(saved with { Body = "Сверить круг и прямоугольник" });
        card.RefreshContent();
        var turn = (PaperFlipView)card.FindName("ClipTurn");
        var flip = (Button)card.FindName("ClipFlipButton");
        foreach (var name in new[] { "flip-to-caption", "flip-to-image" })
        {
            Capture(name, () => flip.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)),
                () => turn.IsRunning ? turn.Angle : 180, () => !turn.IsRunning && samples.Count > 0);
            var active = samples.Where(s => s.Value < 180).ToArray();
            Require(!enabled || (active.Length > 2 && active.Zip(active.Skip(1)).All(p => p.First.Value <= p.Second.Value)),
                "Intermediate flip angles must progress toward the selected face");
            if (enabled)
            {
                foreach (var sample in active)
                {
                    var frame = sample.Frame;
                    var edge = new byte[frame.PixelWidth * 4];
                    foreach (var y in new[] { 0, frame.PixelHeight - 1 })
                    {
                        frame.CopyPixels(new Int32Rect(0, y, frame.PixelWidth, 1), edge, edge.Length, 0);
                        for (var x = 3; x < edge.Length; x += 4)
                            Require(edge[x] <= 225, "The turning sheet must not clip at the top or bottom of its window.");
                    }
                }
                double CrossingTime(double angle)
                {
                    var pair = samples.Zip(samples.Skip(1)).First(p => p.First.Value < angle && p.Second.Value >= angle);
                    var fraction = (angle - pair.First.Value) / (pair.Second.Value - pair.First.Value);
                    return pair.First.Ms + fraction * (pair.Second.Ms - pair.First.Ms);
                }
                var edgeMs = CrossingTime(120) - CrossingTime(60);
                Console.WriteLine(FormattableString.Invariant($"{name} intermediate frames={active.Length}, 60 to 120 degrees in {edgeMs:F1} ms"));
            }
            Require(((NoteBodyEditor)card.FindName("BodyBox")).IsVisible == (name == "flip-to-caption"),
                "Final live face must match the direction of the turn");
        }

        void Capture(string name, Action begin, Func<double?> read, Func<bool> finished)
        {
            samples.Clear();
            TimeSpan? previous = null;
            EventHandler observe = (_, args) =>
            {
                if (args is not RenderingEventArgs tick || tick.RenderingTime == previous) return;
                previous = tick.RenderingTime;
                if (read() is not double value || clip?.Content is not FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } content) return;
                var ms = clock.Elapsed.TotalMilliseconds;
                var frame = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight),
                    96, 96, PixelFormats.Pbgra32);
                frame.Render(content);
                samples.Add((ms, value, frame));
            };
            clock.Restart();
            CompositionTarget.Rendering += observe;
            try
            {
                begin();
                PumpUntil(() => finished() && samples.Count > 0 && (name == "landing"
                    ? samples[^1].Value == 1 : samples[^1].Value == 180), name + " timed out");
            }
            finally { CompositionTarget.Rendering -= observe; }
            var directory = Directory.CreateDirectory(Path.Combine(output, name)).FullName;
            for (var index = 0; index < samples.Count; index++)
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(samples[index].Frame));
                using var file = File.Create(Path.Combine(directory, $"{index:D3}.png"));
                png.Save(file);
            }
            File.WriteAllLines(Path.Combine(directory, "motion.csv"),
                samples.Select((s, i) => FormattableString.Invariant($"{i:D3},{s.Ms:F2},{s.Value:F5}")).Prepend(
                    name == "landing" ? "frame,ms,scale" : "frame,ms,angle"));
        }
    }
}
