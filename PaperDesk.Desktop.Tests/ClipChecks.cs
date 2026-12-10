using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;
using PaperDesk.Storage;

static partial class UiChecks
{
    private static void CheckClipGesture()
    {
        var area = new System.Drawing.Rectangle(40, 40, 480, 340);
        var frame = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgr24, null,
            Enumerable.Repeat((byte)125, area.Width * area.Height * 3).ToArray(), area.Width * 3);
        GetCursorPos(out var pointer);
        var moved = false;
        var pressed = false;
        try
        {
            var cancelled = Run([() => Move(40, 45), Down, () => Move(195, 130), Up, () => Move(120, 90), Down,
                PressEscape]);
            Require(cancelled.Png == null && GetCapture() == 0, "Escape must cancel a carried clip and release capture");
            Up();

            var dropped = Run([() => Move(40, 45), Down, () => Move(195, 130), Up,
                () => Move(120, 90), Down, () => Move(340, 230), Up]);
            Require(dropped.Png is { } png && NotePictures.Decode(png) is { } picture &&
                Math.Abs(picture.PixelWidth - 155) <= 2 && Math.Abs(picture.PixelHeight - 85) <= 2 && GetCapture() == 0,
                "A live selection and drag must return the original pixels and release capture");

            var quick = Run([() => Move(40, 45), Down, () => Move(195, 130), Up], quick: true);
            Require(quick.Png is { } instantPng && NotePictures.Decode(instantPng)?.PixelWidth is >= 153 and <= 157,
                "Quick capture must drop a clip on the first mouse release");
        }
        finally { Up(); if (moved) SetCursorPos(pointer.X, pointer.Y); }
        Console.WriteLine("PASS native mouse selection, carry, cancellation, drop and capture cleanup");

        ScreenClipWindow Run(Action[] steps, bool quick = false)
        {
            var window = new ScreenClipWindow(area, frame, animations: true, quick);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
            var step = 0;
            Exception? failure = null;
            var handle = nint.Zero;
            var focusAttempts = 0;
            window.Loaded += (_, _) =>
            {
                handle = new WindowInteropHelper(window).Handle;
                window.Activate();
                timer.Start();
            };
            timer.Tick += (_, _) =>
            {
                try
                {
                    if (GetForegroundWindow() != handle && step == 0 && focusAttempts++ < 10)
                    {
                        window.Activate();
                        return;
                    }
                    Require(GetForegroundWindow() == handle, $"The isolated clip test window needs input focus (step {step})");
                    if (step < steps.Length) steps[step++]();
                    else if (step++ > steps.Length + 14) throw new InvalidOperationException("The clip gesture did not complete");
                }
                catch (Exception ex) { failure = ex; window.Close(); }
            };
            window.Closed += (_, _) => timer.Stop();
            window.ShowDialog();
            if (failure != null) throw failure;
            return window;
        }

        void Move(int x, int y)
        {
            Require(SetCursorPos(area.X + x, area.Y + y), "Move the cursor within the clip fixture");
            moved = true;
        }
        void Down() { mouse_event(0x0002, 0, 0, 0, 0); pressed = true; }
        void Up() { if (pressed) { mouse_event(0x0004, 0, 0, 0, 0); pressed = false; } }
        static void PressEscape() { keybd_event(0x1B, 0, 0, 0); keybd_event(0x1B, 0, 2, 0); }
    }

    private static void CheckClips(string folder)
    {
        var sourcePixels = Enumerable.Range(0, 24).SelectMany(p => new byte[] { (byte)p, 75, 96 }).ToArray();
        var source = BitmapSource.Create(6, 4, 96, 96, PixelFormats.Bgr24, null, sourcePixels, 18);
        var crop = ScreenClipWindow.Crop(source, new Size(3, 2), new Rect(1, .5, 1.5, 1));
        var cropPixels = new byte[18];
        crop.CopyPixels(cropPixels, 9, 0);
        Require(crop.PixelWidth == 3 && crop.PixelHeight == 2 && cropPixels[0] == 8 && cropPixels[15] == 16,
            "The crop must correspond to the selected pixels at a non-unit display scale");
        var png = ScreenClipWindow.Encode(crop);
        var root = Directory.CreateDirectory(Path.Combine(Path.GetFullPath(folder), "clip-" + Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(root, "settings.json"), Json.Write(new Settings()));
        Guid id;
        using (var desk = new DeskController(root))
        {
            desk.Start();
            id = desk.PlaceClip(png, new Rect(120, 100, 330, 280), new Vector(26, 24));
            var window = WindowFor(id);
            Require(desk.Store.GetPlacement(id).StackId == null && window.StackId == null,
                "Capture without a stack must create a visible loose card");
            Require((window.CurrentPaperPose.Peel > 0) == SystemParameters.ClientAreaAnimation,
                "Only the saved card animates its placement");
            var cover = (Image)window.FindName("ClipFace");
            var body = (NoteBodyEditor)window.FindName("BodyBox");
            var flip = (Button)window.FindName("ClipFlipButton");
            var turn = (PaperFlipView)window.FindName("ClipTurn");
            Require(cover.IsVisible && !body.IsVisible && flip.IsVisible,
                "The clip starts picture-side up");
            ((Button)window.FindName("ClipPreviewButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var viewer = Application.Current.Windows.OfType<Window>().Single(dialog => dialog.Owner == window);
            var zoom = Descendants(viewer).OfType<Button>().Single(button => Equals(button.Content, "100%"));
            zoom.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Require(Descendants(viewer).OfType<ScrollViewer>().Single().HorizontalScrollBarVisibility == ScrollBarVisibility.Auto,
                "The full-size view must allow scrolling a large capture");
            viewer.Close();
            flip.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            WaitForFlip(turn, Path.Combine(folder, "clip-flip-front.png"));
            Require(!cover.IsVisible && body.IsVisible, "Flipping reveals the caption editor");
            body.Text = "Сравнить в пятницу";
            flip.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            WaitForFlip(turn, Path.Combine(folder, "clip-flip-back.png"));
            Require(cover.IsVisible && desk.Store.Find(id)?.Note.Body == "Сравнить в пятницу",
                "Flipping back preserves the caption and the front");
            var backup = Path.Combine(root, "clip-backup.json");
            desk.Store.ExportFile(backup);
            var restoredRoot = ProfileBackups.Restore(backup, root);
            using var restored = new NoteStore(Path.Combine(restoredRoot, "profiles", "local", "notes.db"));
            Require(png.SequenceEqual(restored.ReadImage(id, restored.ImageIds(id).Single())!) &&
                restored.Find(id)?.Note is { IsClip: true, Body: "Сравнить в пятницу" },
                "A backup must restore an actual encoded clip with its original image and caption");
            CheckCaptureDestination(desk, Path.Combine(folder, "capture-frames"));
        }

        File.WriteAllText(Path.Combine(root, "settings.json"), Json.Write(new Settings { Animations = false }));
        using (var reopened = new DeskController(root))
        {
            reopened.Start();
            var window = WindowFor(id);
            var clip = reopened.Store.Find(id)?.Note;
            var cover = (Image)window.FindName("ClipFace");
            Require(clip is { IsClip: true, Body: "Сравнить в пятницу" } && cover.Source != null && cover.IsVisible,
                "Restart must reopen the clip with its picture and caption");

            var duplicate = reopened.Store.Duplicate(id)!.Value;
            reopened.ShowSticky(duplicate);
            var duplicateWindow = WindowFor(duplicate);
            Require(((Image)duplicateWindow.FindName("ClipFace")).IsVisible &&
                ((Button)duplicateWindow.FindName("ClipFlipButton")).IsVisible &&
                ((NoteBodyEditor)duplicateWindow.FindName("BodyBox")).Text == "Сравнить в пятницу",
                "A duplicated clip must open picture-side up, with its flip action and caption");
            var next = reopened.PlaceClip(png, new Rect(140, 120, 330, 280), new Vector(26, 24));
            Require(WindowFor(next).CurrentPaperPose.Peel == 0, "A new clip stays flat when animations are disabled");
        }
        Console.WriteLine("PASS capture destination, explicit stack assignment, cancellation, repeat capture, clip flip, caption, backup, reopening and duplication");

        static StickyWindow WindowFor(Guid id) => Application.Current.Windows.OfType<StickyWindow>()
            .Single(window => window.NoteId == id && window.IsVisible);

        static void CheckCaptureDestination(DeskController desk, string frames)
        {
            Directory.CreateDirectory(frames);
            var area = new System.Drawing.Rectangle(40, 40, 640, 380);
            var page = new StackPanel { Background = Brushes.AliceBlue, Width = area.Width, Height = area.Height };
            page.Children.Add(new TextBlock { Text = "Синтетическая страница", FontSize = 32, Margin = new Thickness(34, 72, 0, 10) });
            page.Children.Add(new TextBlock { Text = "Образец изображения · A1 / B2 / C3", FontSize = 20, Margin = new Thickness(34, 0, 0, 14) });
            var stripes = new UniformGrid { Rows = 1, Height = 110, Margin = new Thickness(34, 0, 34, 0) };
            foreach (var color in new[] { Brushes.SteelBlue, Brushes.SeaGreen, Brushes.IndianRed })
                stripes.Children.Add(new Border { Background = color });
            page.Children.Add(stripes);
            page.Measure(new Size(area.Width, area.Height));
            page.Arrange(new Rect(0, 0, area.Width, area.Height));
            var frame = new RenderTargetBitmap(area.Width, area.Height, 96, 96, PixelFormats.Pbgra32);
            frame.Render(page);
            var member = new Note { Title = "Исходный лист стопки" };
            desk.Store.Save(member);
            var stack = desk.CreateStack("Тестовая стопка");
            desk.AssignStack([member.Id], stack);
            Require(WindowFor(member.Id).StackId == stack, "The existing stack must be visible");
            var selection = new Rect(30, 106, 350, 158);
            var count = desk.Store.All().Count;
            var cancelled = new ScreenClipWindow(area, frame, animations: true);
            cancelled.ContentRendered += (_, _) =>
            {
                cancelled.SelectRegion(selection);
                Render(cancelled, "02-manual-selection");
                cancelled.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(cancelled),
                    Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            };
            Require(cancelled.ShowDialog() != true && cancelled.Png == null && desk.Store.All().Count == count,
                "Escape must dismiss a selected region without creating a card or changing the stack");
            SaveSized(page, Path.Combine(frames, "03-page-after-cancel.png"));
            foreach (var animations in new[] { true, false })
            {
                var overlay = new ScreenClipWindow(area, frame, animations, quick: true);
                var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                timeout.Tick += (_, _) => overlay.Close();
                overlay.ContentRendered += (_, _) =>
                {
                    if (animations) Render(overlay, "01-quick-open");
                    overlay.SelectRegion(selection);
                };
                overlay.Closed += (_, _) => timeout.Stop();
                timeout.Start();
                Require(overlay.ShowDialog() == true && overlay.Png is { } bytes && NoteImage.IsValid(bytes),
                    "Quick selection must return the PNG without waiting for a landing animation");
                Require(overlay.DropBounds.Width >= StickyLayout.MinWidth && overlay.DropBounds.Height >= StickyLayout.MinHeight,
                    "Quick capture must return bounds that the saved card can use");
                var id = desk.PlaceClip(overlay.Png!, overlay.DropBounds, overlay.LandingDirection);
                var card = WindowFor(id);
                Require(desk.Store.GetPlacement(id).StackId == null && card.StackId == null &&
                    desk.Store.GetStack(stack)?.ActiveNoteId == member.Id,
                    "Quick capture must create a loose card even when a stack is open");
                if (!animations)
                {
                    desk.AssignStack([id], stack);
                    Require(desk.Store.GetPlacement(id).StackId == stack && desk.Store.GetStack(stack)?.ActiveNoteId == id &&
                        WindowFor(id).StackId == stack,
                        "Only explicit assignment moves a clip to the selected stack and makes it the top sheet");
                    Render(WindowFor(id), "06-explicit-stack");
                    continue;
                }
                Render(card, "04-loose-landing");
                var pump = new DispatcherFrame();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                var deadline = Environment.TickCount64 + 3000;
                timer.Tick += (_, _) =>
                {
                    if (card.CurrentPaperPose.Peel == 0 || Environment.TickCount64 >= deadline) pump.Continue = false;
                };
                timer.Start();
                try { Dispatcher.PushFrame(pump); }
                finally { timer.Stop(); }
                Require(card.CurrentPaperPose.Peel == 0, "The saved card must settle without another input");
                Render(card, "05-loose-settled");
            }
            var monitor = new System.Drawing.Rectangle(1920, 0, 1280, 1000);
            var edge = StickyLayout.DesktopDropBounds(new Point(1913, 990), Matrix.Identity,
                new Size(230, 180), new Point(0, 0), monitor);
            Require(edge == new Rect(1920, 820, 230, 180),
                "A selection at the monitor edge must stay on the captured monitor and inside its work area");

            void Render(Window window, string name)
            {
                var content = (FrameworkElement)window.Content;
                content.UpdateLayout();
                SaveSized(content, Path.Combine(frames, name + ".png"));
            }
        }

        static void WaitForFlip(PaperFlipView turn, string output)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            Require(turn.IsRunning, "The face change must start a spatial flip");
            var observed = false;
            var limit = DateTime.UtcNow.AddSeconds(3);
            var pump = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            timer.Tick += (_, _) =>
            {
                if (turn.Angle is > 25 and < 155 && !observed)
                {
                    observed = true;
                    SaveSized(turn, output);
                }
                if (!turn.IsRunning || DateTime.UtcNow >= limit) pump.Continue = false;
            };
            timer.Start();
            try { Dispatcher.PushFrame(pump); }
            finally { timer.Stop(); }
            Require(observed && !turn.IsRunning, "The clip must show an intermediate angle and finish the flip");
        }
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetCapture();
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, nuint extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
}
