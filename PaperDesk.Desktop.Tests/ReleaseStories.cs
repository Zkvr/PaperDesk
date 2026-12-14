using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;
using static ReleaseArtwork;

static partial class UiChecks
{
    // A repeatable set using real controls and a private library. No desktop
    // pixels are sampled. The only image input is the supplied sample photograph.
    private sealed partial class Story
    {
        private readonly string output;
        private readonly byte[] photo;
        private readonly BitmapSource landscape;
        private readonly DeskController desk;
        private readonly Brush ink = Paint(Ink), accent = Paint(Blue);
        private int frame;
        private int width = 1120, height = 544;
        private string FramePath(int number) => Path.Combine(output, $"frame-{number:D4}.png");
        private Story(string output, byte[] photo, DeskController desk)
        {
            this.output = output;
            this.photo = photo;
            this.desk = desk;
            landscape = NotePictures.Decode(photo)!;
        }

        public static int Shoot(string folder, string image, string scene)
        {
            var photo = File.ReadAllBytes(image);
            Require(NoteImage.IsValid(photo), "Provide a local sample PNG.");
            if (Directory.Exists(folder)) throw new IOException("Choose a new folder for the film.");
            var profile = Directory.CreateDirectory(Path.Combine(folder, "synthetic")).FullName;
            File.WriteAllText(Path.Combine(profile, "settings.json"), Json.Write(new Settings
            {
                Language = "en", Theme = "notebook", NativeEditor = true, CheckForUpdates = false,
                Animations = true, Hotkey = "", SummonHotkey = "", ClipHotkey = "", AutoStart = false
            }));
            using var controller = new DeskController(profile);
            var shot = new Story(folder, photo, controller);
            switch (scene)
            {
                case "hero": shot.Hero(); break;
                case "clip": shot.CaptureStory(); break;
                case "trace": shot.TraceStory(); break;
                case "projects": shot.ProjectStory(); break;
                case "gallery": shot.Gallery(); break;
                case "stack": shot.StackStory(); break;
                default: throw new ArgumentOutOfRangeException(nameof(scene));
            }
            if (shot.frame > 0) Console.WriteLine($"PASS {scene} · {shot.frame} frames at 25 fps");
            return 0;
        }

        private void Emit(Action<DrawingContext> draw, int count = 1)
        {
            Png(Raster(width, height, draw), FramePath(frame++));
            if (count > 1) Hold(count - 1);
        }

        private void Hold(int count)
        {
            var file = FramePath(frame - 1);
            for (var i = 0; i < count; i++) File.Copy(file, FramePath(frame++));
        }

        private static void Idle()
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static BitmapSource Print(FrameworkElement element)
        {
            element.UpdateLayout();
            var size = element.RenderSize;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);
            bitmap.Freeze();
            return bitmap;
        }

        private static BitmapSource Print(Window window) => Print((FrameworkElement)window.Content);
        private static Rect At(BitmapSource image, Point topLeft) => new(topLeft, new Size(image.PixelWidth, image.PixelHeight));
        private static Point Center(FrameworkElement item, Visual root) =>
            item.TransformToAncestor(root).Transform(new Point(item.ActualWidth / 2, item.ActualHeight / 2));
        private static double Ease(double t) => t * t * (3 - 2 * t);
        private static Point Travel(Point from, Point to, double t, double bend = 0) =>
            from + (to - from) * Ease(t) + new Vector(0, -Math.Sin(t * Math.PI) * bend);

        private void Pointer(DrawingContext dc, Point at, double click = 0, bool cross = false)
        {
            dc.PushTransform(new TranslateTransform(at.X, at.Y));
            if (click > 0) dc.DrawEllipse(Paint("#28FFFEFE"), Stroke(accent, 2.8), new Point(), 7 + click * 14, 7 + click * 14);
            dc.PushTransform(new ScaleTransform(1 - .12 * click, 1 - .12 * click));
            if (cross)
            {
                var lines = Geometry.Parse("M-12 0H12 M0 -12V12");
                dc.DrawGeometry(null, Stroke(Brushes.White, 4), lines);
                dc.DrawGeometry(null, Stroke(ink, 2), lines);
            }
            else
            {
                var arrow = Geometry.Parse("M0 0L1.2 25.5L7.6 19L13 30L18.6 27.1L13.1 16.7L22 15Z");
                dc.DrawGeometry(ink, Stroke(Paint("#44000000"), 4.7), arrow);
                dc.DrawGeometry(ink, Stroke(Brushes.White, 2.5), arrow);
            }
            dc.Pop();
            dc.Pop();
        }

        private static void RunFrames(int frames, Action<double> render)
        {
            for (var i = 1; i <= frames; i++) render(i / (double)frames);
        }

        private void Type(DrawingContext dc, string line, Point origin, double pt, Brush color, bool script = false, FontWeight? weight = null)
        {
            var font = new Typeface(script ? PaperType.Caveat : PaperType.Onest, FontStyles.Normal,
                weight ?? (script ? FontWeights.Bold : FontWeights.ExtraBold), FontStretches.Normal);
            var text = new FormattedText(line, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, pt, color, 1);
            var shape = text.BuildGeometry(new Point());
            dc.PushTransform(new TranslateTransform(origin.X - shape.Bounds.X, origin.Y - shape.Bounds.Y));
            dc.DrawGeometry(color, null, shape);
            dc.Pop();
        }

        private static void SoftShadow(DrawingContext dc, Rect area, double depth = 1, double round = 5)
        {
            for (var i = 15; i > 0; i--)
            {
                var pad = i * 1.14 * depth;
                var shape = new Rect(area.X - pad, area.Y + 9 * depth - pad, area.Width + pad * 2, area.Height + pad * 2);
                dc.DrawRoundedRectangle(Paint(Color.FromArgb((byte)(i > 12 ? 1 : i > 7 ? 3 : 6), 41, 30, 21)), null,
                    shape, round + pad, round + pad);
            }
        }

        private void CaptionFrame(DrawingContext dc)
        {
            dc.PushTransform(new RotateTransform(11, 945, 198));
            var mount = new Rect(824, 46, 236, 283);
            SoftShadow(dc, mount, .76);
            dc.DrawRectangle(Paint("#FFFEFB"), new Pen(Paint("#16000000"), 1), mount);
            dc.DrawImage(landscape, new Rect(835, 57, 214, 214));
            Wordmark(dc, "Alps", new Point(1014, 296), 26, PaperType.Caveat, FontWeights.Bold, ink);
            dc.PushTransform(new RotateTransform(-18, 951, 49));
            dc.DrawGeometry(Paint("#B7EBD6A8"), null, Geometry.Parse("M889 34L1006 34L1003 38L1008 41L1004 45L1006 49L1002 53L1007 57L1003 60L1006 63L889 63L891 58L887 55L891 51L887 46L892 41Z"));
            dc.Pop();
            dc.Pop();
        }

        private void Hero()
        {
            var group = desk.CreateStack("Dolomites");
            Guid Add(string title, string body, string color)
            {
                var note = new Note { Title = title, Body = body };
                desk.Store.Save(note);
                desk.Store.SavePlacement(new Placement { StackId = group, NoteId = note.Id, Color = color, Font = "Caveat",
                    FontSize = 25, Visible = true });
                return note.Id;
            }
            var weekend = Add("Weekend trip", "- [x] Book the cabin\n- [ ] Pack the camera\n- [ ] Grab snacks\n\nMeet at the station at eight.", "#FFEB83");
            var view = desk.Store.CreateClip(photo, new Placement { Color = PaperPalette.Ivory });
            desk.Store.SavePlacement(desk.Store.GetPlacement(view) with { StackId = group, Visible = true });
            var train = Add("The way home", "Last train at 18:12\nPlatform four\n\nSave a seat by the window.", "#CDBDFF");
            desk.Store.SaveStack(desk.Stack(group) with { X = 158, Y = 90, Width = 374, Height = 398, ActiveNoteId = weekend,
                SheetOrder = [weekend, view, train] });
            desk.Start();
            Idle();
            var card = Application.Current.Windows.OfType<StickyWindow>().Single(w => w.IsVisible);
            card.StopMotion();
            card.UpdateLayout();
            Require(card.NoteId == weekend, "The checklist opens first.");
            var paperAt = new Point(583, 94);
            var next = paperAt + (Vector)Center(card.NextSheet, (FrameworkElement)card.Content);
            var outside = new Point(1102, 552);
            var background = Raster(width, height, dc =>
            {
                Paper(dc, new Rect(0, 0, width, height), 32);
                dc.DrawImage(Mark, new Rect(53, 48, 55, 55));
                Type(dc, "PaperDesk", new Point(122, 64), 33, ink);
                dc.DrawLine(new Pen(Paint("#7B7B83"), 1), new Point(319, 61), new Point(319, 91));
                Type(dc, "1.0  ·  Windows", new Point(340, 68), 20, Paint("#52525C"), false, FontWeights.Medium);
                Type(dc, "Sticky notes", new Point(57, 162), 78, ink);
                Type(dc, "that feel like", new Point(57, 251), 78, ink);
                dc.PushTransform(new RotateTransform(-3, 292, 399));
                Type(dc, "real paper.", new Point(55, 349), 116, accent, true);
                Emblem(dc, "Scribble", new Rect(292, 459, 206, 12), accent);
                dc.Pop();
                CaptionFrame(dc);
                var edge = new Rect(paperAt + new Vector(15, 14), new Size(350, 377));
                SoftShadow(dc, edge, 1.15);
                var pen = Stroke(accent, 4.5);
                dc.DrawGeometry(null, pen, Geometry.Parse("M570 138L535 125M583 108L554 77M606 92L598 61 M1028 374Q1033 348 1042 344Q1046 365 1061 369Q1045 372 1041 392Q1037 377 1028 374Z"));
                dc.DrawGeometry(null, Stroke(accent, 3.2), Geometry.Parse("M1011 393Q1018 390 1020 380Q1021 391 1032 394Q1023 395 1020 405Q1018 396 1011 393Z"));
            });
            var sticker = Raster(112, 112, dc =>
            {
                dc.PushTransform(new RotateTransform(11, 56, 56));
                Emblem(dc, "Flower", new Rect(1, 1, 110, 110), ink);
                dc.Pop();
            });
            void Render(Point pointer, double click = 0, int hold = 1)
            {
                var live = Print(card);
                Emit(dc =>
                {
                    dc.DrawImage(background, new Rect(0, 0, width, height));
                    dc.DrawImage(live, At(live, paperAt));
                    dc.DrawImage(sticker, new Rect(915, 399, 112, 112));
                    Pointer(dc, pointer, click);
                }, hold);
            }
            Render(outside, hold: 15);
            RunFrames(14, t => Render(Travel(outside, next, t, 14)));
            foreach (var target in new[] { view, train, weekend })
            {
                var anchor = new Point(next.X - paperAt.X, next.Y - paperAt.Y);
                var end = next - new Vector(160, 124);
                card.BeginPageGrip(anchor, 1);
                RunFrames(21, t =>
                {
                    var point = Travel(next, end, t, 21);
                    card.MovePageGrip(anchor + (point - next));
                    Render(point, Math.Max(0, 1 - t * 5));
                });
                card.ReleasePageGrip();
                PumpUntil(() => !card.PageTurn.IsRunning, "The filmed page must land.");
                Require(card.NoteId == target && desk.Stack(group).ActiveNoteId == target, "The next sheet must become the active note.");
                card.UpdateLayout();
                var rest = target == weekend ? outside : next;
                RunFrames(13, t => Render(Travel(end, rest, t, -13)));
                Hold(target == weekend ? 9 : 18);
            }
            Console.WriteLine("PASS three live turns, returning to the original page and stack order");
        }
    }
}
