using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;

static partial class UiChecks
{
    private static void CheckClipMotion(string folder)
    {
        var root = Path.Combine(folder, "profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "settings.json"), "{\"WelcomePending\":false}");
        var png = ScreenClipWindow.Encode(BitmapSource.Create(120, 80, 96, 96, PixelFormats.Bgr24, null,
            Enumerable.Repeat((byte)130, 120 * 80 * 3).ToArray(), 120 * 3));
        Guid clipId;
        using (var desk = new DeskController(root))
        {
            desk.Start();
            var note = new Note { Body = "Синтетический лист для переноса" };
            desk.Store.Save(note);
            desk.ShowSticky(note.Id);
            var loose = WindowFor(note.Id);
            var origin = new Rect(loose.Left, loose.Top, loose.Width, loose.Height);
            Render(loose, "01-drag-flat");
            var saved = desk.Store.GetPlacement(note.Id);
            loose.DragStarted(wholeStack: true, new Point(35, 18));
            loose.DragMoved(new Point(230, 160), new Vector(520, 160), .8, proposed: loose.PointToScreen(new Point()) + new Vector(50, 25));
            Require(loose.Left != origin.Left, "The fixture must displace the note before cancelling");
            var dragClock = Stopwatch.StartNew();
            double peakDrag = 0;
            PumpUntil(() =>
            {
                peakDrag = Math.Max(peakDrag, loose.CurrentPaperPose.Flex.Length);
                return dragClock.ElapsedMilliseconds >= 90;
            }, "Drag sampling must complete");
            Render(loose, "02-drag-moving");
            loose.DragFinished(null, origin);
            PumpUntil(() => loose.CurrentPaperPose.Peel == 0 && loose.CurrentPaperPose.Flex.Length == 0, "Drag must settle");
            Require(Math.Abs(loose.Left - origin.Left) < 1 && Math.Abs(loose.Top - origin.Top) < 1 &&
                desk.Store.GetPlacement(note.Id) == saved, "Cancellation must restore the note without committing the drag");
            Render(loose, "03-drag-settled");
            Console.WriteLine(FormattableString.Invariant($"drag peak flex={peakDrag:F4}"));

            clipId = desk.PlaceClip(png, new Rect(290, 180, 350, 280), new Vector(26, 24));
            var clip = WindowFor(clipId);
            var sheet = (FrameworkElement)clip.FindName("SheetFrame");
            var minimumScale = sheet.RenderTransform.Value.M11;
            Render(clip, "04-clip-landing");
            var sampledLanding = false;
            PumpUntil(() =>
            {
                var scale = sheet.RenderTransform.Value.M11;
                minimumScale = Math.Min(minimumScale, scale);
                if (!sampledLanding && scale > .95 && scale < .995)
                {
                    sampledLanding = true;
                    Render(clip, "05-clip-landing-mid");
                }
                return clip.CurrentPaperPose.Peel == 0 && Math.Abs(scale - 1) < .001;
            }, "Clip landing must settle");
            Render(clip, "06-clip-settled");
            Console.WriteLine(FormattableString.Invariant($"landing min scale={minimumScale:F4} mid={sampledLanding}"));

            var turn = (PaperFlipView)clip.FindName("ClipTurn");
            var button = (Button)clip.FindName("ClipFlipButton");
            Click(button);
            var clock = Stopwatch.StartNew();
            var poses = new List<string>();
            var thresholds = new[] { 38, 82, 114, 154 };
            var stage = 0;
            if (SystemParameters.ClientAreaAnimation) Require(turn.IsRunning, "The flip must animate");
            PumpUntil(() =>
            {
                if (!turn.IsRunning) return true;
                poses.Add(FormattableString.Invariant($"{clock.Elapsed.TotalMilliseconds:F1},{turn.Angle:F2}"));
                if (stage < thresholds.Length && turn.Angle >= thresholds[stage])
                    Render(clip, $"flip-{++stage}");
                return false;
            }, "Flip must finish");
            File.WriteAllLines(Path.Combine(folder, "flip.csv"), poses.Prepend("ms,angle"));
            Console.WriteLine($"flip runtime={clock.ElapsedMilliseconds}ms captured phases={stage}");
            var body = (NoteBodyEditor)clip.FindName("BodyBox");
            Require(body.IsVisible, "Flip must reveal the caption");
            body.Text = "<p><br></p><div>&nbsp;</div>";
            var badge = (Button)clip.FindName("ClipCaptionBadge");
            Click(button);
            PumpUntil(() => !turn.IsRunning, "Front must finish");
            Require(!badge.IsVisible, "Empty editor HTML must not show a badge");
            Click(button);
            PumpUntil(() => !turn.IsRunning, "Back must finish");
            body.Text = "Сверить детали";
            Click(button);
            PumpUntil(() => !turn.IsRunning, "Front must finish");
            Render(clip, "badge-front");
            Require(badge.IsVisible && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(badge)), "The front must expose the caption badge");
            Click(badge);
            PumpUntil(() => !turn.IsRunning, "Badge must open the caption");
            body.Text = "   ";
            ((TextBox)clip.FindName("TitleBox")).Text = "Копия заметки";
            Click(button);
            PumpUntil(() => !turn.IsRunning, "After clearing the caption, front must finish");
            Require(!badge.IsVisible, "Whitespace and a default title must not show the badge");
            Click(button);
            PumpUntil(() => !turn.IsRunning, "Back must finish");
            body.Text = "Сверить детали";
            if (SystemParameters.ClientAreaAnimation)
                Require(peakDrag > .02 && minimumScale < .97 && stage == thresholds.Length,
                    "Drag, landing and flip must show measurable motion");
        }
        File.WriteAllText(Path.Combine(root, "settings.json"), "{\"WelcomePending\":false,\"Animations\":false}");
        using (var reopened = new DeskController(root))
        {
            reopened.Start();
            var clip = WindowFor(clipId);
            Require(reopened.Store.Find(clipId)?.Note.Body == "Сверить детали", "Caption must persist after reopening");
            Require(clip.FindName("ClipCaptionBadge") is Button { IsVisible: true }, "Badge must be restored from persisted caption");
            var another = reopened.PlaceClip(png, new Rect(320, 220, 350, 280), new Vector(26, 24));
            var flat = WindowFor(another);
            Require(((FrameworkElement)flat.FindName("SheetFrame")).RenderTransform.Value.IsIdentity, "Disabled animation must produce a flat card");
            Click((Button)flat.FindName("ClipFlipButton"));
            Require(!((PaperFlipView)flat.FindName("ClipTurn")).IsRunning &&
                ((NoteBodyEditor)flat.FindName("BodyBox")).IsVisible, "Disabled animation must switch sides immediately");
        }
        Console.WriteLine("PASS motion inspection, persistence and disabled animations");

        static StickyWindow WindowFor(Guid id) => Application.Current.Windows.OfType<StickyWindow>().Single(w => w.NoteId == id && w.IsVisible);
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void Render(StickyWindow window, string name) => SaveSized((FrameworkElement)window.Content, Path.Combine(folder, name + ".png"));
    }
}
