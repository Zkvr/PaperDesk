using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;

internal static class VladDragChecks
{
    internal static int Run(string output)
    {
        Check(animations: true);
        Check(animations: false);
        return 0;

        void Check(bool animations)
        {
            var folder = Directory.CreateDirectory(Path.Combine(output, animations ? "drag" : "drag-disabled")).FullName;
            var profile = Directory.CreateDirectory(Path.Combine(folder, "profile-" + Guid.NewGuid().ToString("N"))).FullName;
            File.WriteAllText(Path.Combine(profile, "settings.json"), Json.Write(new Settings { Animations = animations, NativeEditor = true }));
            using var desk = new DeskController(profile);
            var note = new Note { Title = "Список на субботу", Body = "Книга\nОткрытка\nКонверт" };
            desk.Store.Save(note);
            desk.Store.SavePlacement(new Placement { NoteId = note.Id, StackId = null, X = 100, Y = 100, Width = 310, Height = 290, Visible = true });
            desk.Start();
            var sticky = Application.Current.Windows.OfType<StickyWindow>().Single(w => w.NoteId == note.Id);
            sticky.UpdateLayout();
            sticky.StopMotion();
            var origin = new Rect(sticky.Left, sticky.Top, sticky.Width, sticky.Height);
            var initial = sticky.PointToScreen(new Point());
            var root = (FrameworkElement)sticky.Content;
            var sheet = (PaperSurface)sticky.FindName("Paper");
            var clock = Stopwatch.StartNew();
            var snapshots = new List<string> { "frame,elapsedMs,windowXpx,windowYpx,flex,lift,edgePixelChanges" };
            var dpi = VisualTreeHelper.GetDpi(sticky);
            var previous = default(byte[]);
            double peak = 0;
            int pixelDelta = 0, index = 0;
            sticky.DragStarted(true, new Point(sheet.ActualWidth * .5, 12));
            Capture();
            for (var i = 1; i <= 12; i++)
            {
                var proposed = initial + new Vector(8 * i * dpi.DpiScaleX, 2 * i * dpi.DpiScaleY);
                sticky.DragMoved(proposed + new Vector(100, 25), new Vector(480, 120), proposed: proposed);
                Pump(17);
                if (i % 3 == 0) Capture();
            }
            var displaced = sticky.PointToScreen(new Point()) - initial;
            sticky.DragFinished(sticky.PointToScreen(new Point(120, 40)), origin);
            Pump(80);
            Capture();
            Pump(700);
            Capture();
            File.WriteAllLines(Path.Combine(folder, "frames.csv"), snapshots);
            Console.WriteLine(FormattableString.Invariant($"drag animations={animations}, system={SystemParameters.ClientAreaAnimation}, moved={displaced.X:F0},{displaced.Y:F0}px, peakFlex={peak:F3}, maxHeldEdgePixels={pixelDelta}, finalFlex={sticky.CurrentPaperPose.Flex.Length:F4}"));
            var expected = animations && SystemParameters.ClientAreaAnimation;
            if (Math.Abs(displaced.X - Math.Round(96 * dpi.DpiScaleX)) > 1 || Math.Abs(displaced.Y - Math.Round(24 * dpi.DpiScaleY)) > 1 ||
                (expected ? peak < .1 || pixelDelta < 40 : peak != 0) || sticky.CurrentPaperPose.Flex.Length > .01)
                throw new InvalidOperationException("The upper handle must move the window, flex its edges only while motion is enabled, and settle flat.");

            void Capture()
            {
                var offset = sticky.PointToScreen(new Point()) - initial;
                var w = (int)Math.Ceiling(root.ActualWidth);
                var h = (int)Math.Ceiling(root.ActualHeight);
                var card = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                card.Render(root);
                var bytes = new byte[w * h * 4];
                card.CopyPixels(bytes, w * 4, 0);
                previous ??= bytes;
                var changed = 0;
                for (int y = 16; y < h - 16; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (x > 40 && x < w - 40) continue;
                        var k = (y * w + x) * 4;
                        if (Math.Abs(bytes[k+3] - previous[k+3]) >= 32) changed++;
                    }
                if (index <= 4) pixelDelta = Math.Max(pixelDelta, changed);
                var pose = sticky.CurrentPaperPose;
                peak = Math.Max(peak, pose.Flex.Length);
                snapshots.Add(FormattableString.Invariant($"{index},{clock.ElapsedMilliseconds},{offset.X:F1},{offset.Y:F1},{pose.Flex.Length:F4},{pose.Peel:F4},{changed}"));
                // Use the actual HWND displacement inside a synthetic background; never sample a desktop.
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.SlateGray, null, new Rect(0, 0, w + 135, h + 62));
                    dc.DrawImage(card, new Rect(18 + offset.X / dpi.DpiScaleX, 18 + offset.Y / dpi.DpiScaleY, w, h));
                }
                var stage = new RenderTargetBitmap(w + 135, h + 62, 96, 96, PixelFormats.Pbgra32);
                stage.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(stage));
                using var stream = File.Create(Path.Combine(folder, $"drag-{index++:00}.png"));
                encoder.Save(stream);
            }
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
