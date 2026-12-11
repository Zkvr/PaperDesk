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
