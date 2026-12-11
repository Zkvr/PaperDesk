using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;

static partial class UiChecks
{
    private static void CheckClipQuick(string folder)
    {
        var profile = Path.Combine(folder, "profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        File.WriteAllText(Path.Combine(profile, "settings.json"), "{\"WelcomePending\":false}");
        using var desk = new DeskController(profile);
        desk.Start();

        var area = new System.Drawing.Rectangle(40, 40, 480, 340);
        var frame = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgr24, null,
            Enumerable.Repeat((byte)125, area.Width * area.Height * 3).ToArray(), area.Width * 3);
        var opened = 0;
        var closed = 0;
        var tinyStayedOpen = false;
        desk.ClipFixture = (area, frame, window =>
        {
            var attempt = ++opened;
            window.Closed += (_, _) => closed++;
            window.ContentRendered += (_, _) =>
            {
                if (attempt == 3)
                {
                    desk.CaptureScreenClip(quick: true);
                    window.SelectRegion(new Rect(45, 50, 150, 85));
                    return;
                }
                if (attempt == 1)
                {
                    window.SelectRegion(new Rect(45, 50, 3, 3));
                    tinyStayedOpen = window.IsVisible && window.Png == null;
                }
                window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window),
                    Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            };
        });

        desk.CaptureScreenClip(quick: true);
        PumpUntil(() => closed == 1, "The undersized selection must remain cancellable");
        Require(tinyStayedOpen && desk.Store.All().Count == 0, "A 3-by-3 selection must not produce an image or a note");
        Console.WriteLine("PASS undersized selection leaves the window open; Esc closes with no write");

        desk.CaptureScreenClip(quick: true);
        PumpUntil(() => closed == 2, "Escape before selection must dismiss the quick capture");
        Require(desk.Store.All().Count == 0, "Escape before selection must not write a note");
        Console.WriteLine("PASS Esc before selection writes nothing; callback remains available");

        desk.CaptureScreenClip(quick: true);
        desk.CaptureScreenClip(quick: true);
        PumpUntil(() => closed >= 3 && desk.Store.All().Count > 0, "Valid selection must save without Enter");
        var drained = false;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => drained = true);
        PumpUntil(() => drained, "Capture queue must drain");
        Require(opened == 3 && closed == 3 && desk.Store.All().Count == 1,
            "The duplicate callbacks must not open another dialog or create another note");
        var id = desk.Store.All().Single().Note.Id;
        var ids = desk.Store.ImageIds(id);
        Require(ids.Count == 1 && desk.Store.ReadImage(id, ids.Single()) is { } png &&
            PaperDesk.Desktop.Controls.NotePictures.Decode(png) is { } picture &&
            picture.PixelWidth > 100 && picture.PixelHeight > 50,
            "The sole card must contain the captured image");
        Console.WriteLine("PASS valid selection saves one card and one PNG without Enter; duplicates before and during the dialog are suppressed");
    }

    private static void CheckClipRoute(string folder)
    {
        var profile = Path.Combine(folder, "profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        File.WriteAllText(Path.Combine(profile, "settings.json"), "{\"WelcomePending\":false}");
        using var desk = new DeskController(profile);
        desk.Start();

        var area = new System.Drawing.Rectangle(40, 40, 500, 340);
        var page = new DrawingVisual();
        using (var draw = page.RenderOpen())
        {
            draw.DrawRectangle(Brushes.AliceBlue, null, new Rect(0, 0, 500, 340));
            draw.DrawRectangle(Brushes.SteelBlue, null, new Rect(60, 90, 160, 145));
            draw.DrawRectangle(Brushes.SeaGreen, null, new Rect(220, 90, 160, 145));
        }
        var frame = new RenderTargetBitmap(500, 340, 96, 96, PixelFormats.Pbgra32);
        frame.Render(page);
        var confirm = false;
        var closed = 0;
        desk.ClipFixture = (area, frame, window =>
        {
            window.Closed += (_, _) => closed++;
            window.ContentRendered += (_, _) =>
            {
                window.SelectRegion(new Rect(60, 78, 300, 160));
                var content = (FrameworkElement)window.Content;
                content.UpdateLayout();
                SaveSized(content, Path.Combine(folder, confirm ? "02-confirm-selection.png" : "01-cancel-selection.png"));
                window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window),
                    Environment.TickCount, confirm ? Key.Enter : Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            };
        });

        desk.CaptureScreenClip();
        PumpUntil(() => closed == 1, "The manual command must open and dismiss the selection window");
        Require(desk.Store.All().Count == 0, "Cancellation must leave the store empty");
        Console.WriteLine("PASS manual capture command -> WPF selection -> routed Esc -> no note");

        confirm = true;
        var clock = Stopwatch.StartNew();
        var samples = new List<string> { "ms,peel,flex_x,flex_y" };
        var moving = new HashSet<double>();
        StickyWindow? card = null;
        var frames = new List<BitmapSource>();
        EventHandler sample = (_, _) =>
        {
            if (closed != 2) return;
            card ??= Application.Current.Windows.OfType<StickyWindow>().FirstOrDefault(w => w.IsVisible);
            if (card?.Content is not FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } content) return;
            var pose = card.CurrentPaperPose;
            samples.Add(FormattableString.Invariant($"{clock.Elapsed.TotalMilliseconds:F1},{pose.Peel:F5},{pose.Flex.X:F5},{pose.Flex.Y:F5}"));
            if (pose.Peel <= 0 || !moving.Add(pose.Peel) || (moving.Count != 1 && moving.Count != 3)) return;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            frames.Add(bitmap);
        };
        CompositionTarget.Rendering += sample;
        try
        {
            desk.CaptureScreenClip();
            PumpUntil(() => card is { CurrentPaperPose.Peel: 0 } && desk.Store.All().Count == 1,
                "The manual command must save a confirmed clip and the card must settle");
        }
        finally { CompositionTarget.Rendering -= sample; }
        var id = desk.Store.All().Single().Note.Id;
        Require(desk.Store.ImageIds(id).Count == 1 && card!.NoteId == id && card.StackId == null,
            "Confirmation must show a loose clip with an attachment");
        for (var i = 0; i < frames.Count; i++)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(frames[i]));
            using var output = File.Create(Path.Combine(folder, $"0{i + 3}-landing-motion.png"));
            encoder.Save(output);
        }
        File.WriteAllLines(Path.Combine(folder, "motion.csv"), samples);
        SaveSized((FrameworkElement)card!.Content, Path.Combine(folder, "05-landing-settled.png"));
        if (SystemParameters.ClientAreaAnimation) Require(moving.Count >= 3, "Must observe several moving states of the actual card");
        Console.WriteLine($"PASS manual capture retry -> routed Enter -> saved loose card -> settled. Moving samples: {moving.Count}");
    }

    private static void PumpUntil(Func<bool> done, string failure)
    {
        var frame = new DispatcherFrame();
        var clock = Stopwatch.StartNew();
        var passed = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        timer.Tick += (_, _) =>
        {
            passed = done();
            if (passed || clock.ElapsedMilliseconds >= 3500) frame.Continue = false;
        };
        timer.Start();
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
        Require(passed, failure);
    }
}
