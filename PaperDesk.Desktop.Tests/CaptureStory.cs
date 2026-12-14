using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Views;
using static ReleaseArtwork;

static partial class UiChecks
{
    private sealed partial class Story
    {
        private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        private BitmapSource Guide()
        {
            return Raster(width, height, dc =>
            {
                dc.DrawRectangle(Paint("#F5F0E6"), null, new Rect(0, 0, width, height));
                var green = Paint("#214C3E");
                var sand = Paint("#CB5427");
                dc.DrawImage(landscape, new Rect(455, -9, 530, 530));
                dc.DrawLine(new Pen(green, 1), new Point(40, 74), new Point(408, 74));
                dc.DrawLine(new Pen(green, 1), new Point(40, 428), new Point(408, 428));
                dc.DrawGeometry(green, null, Geometry.Parse("M42 54L55 28L69 54Z M59 54L72 32L84 54Z"));
                Type(dc, "FIELD GUIDE", new Point(97, 36), 17, green);
                Type(dc, "N° 03", new Point(358, 36), 17, green);
                Type(dc, "Northern Italy", new Point(41, 126), 37, sand, true);
                Type(dc, "Into the", new Point(37, 184), 79, green);
                Type(dc, "Dolomites", new Point(37, 265), 77, green);
                Type(dc, "The walk to the mountain hut.", new Point(40, 364), 23, green, false, FontWeights.Medium);
                Type(dc, "7.4 km round trip", new Point(40, 455), 18, green, false, FontWeights.Medium);
                Type(dc, "SEPTEMBER", new Point(305, 455), 16, green);
            });
        }

        // Step the same spring and mesh used in the live window, at the export
        // frame rate, while moving the real HWND and committing its final bounds.
        private static void Carry(StickyWindow card, Point destination, Point grip, Action<Point, double> render, int frames = 25, bool peel = false)
        {
            var motion = new PaperMotion();
            var origin = new Rect(card.Left, card.Top, card.ActualWidth, card.ActualHeight);
            var gripOnPaper = card.TranslatePoint(grip, card.Paper);
            var anchor = new Point(gripOnPaper.X / card.Paper.ActualWidth, gripOnPaper.Y / card.Paper.ActualHeight);
            var contact = new PaperContact(card.Paper.ActualHeight, !peel);
            motion.Hold(anchor, peel);
            card.DragStarted(!peel, gripOnPaper);
            var previous = origin.TopLeft;
            var pointer = previous + (Vector)grip;
            RunFrames(frames, t =>
            {
                var place = Travel(origin.TopLeft, destination, t, peel ? 82 : 43);
                var velocity = (place - previous) * 25;
                pointer = place + (Vector)grip;
                var travel = place - origin.TopLeft;
                var move = contact.Move(travel, out var fraction);
                var lateral = travel.X / Math.Max(12, travel.Length);
                card.DragMoved(pointer, velocity, fraction, lateral, origin.TopLeft + move);
                motion.Pull(velocity, fraction, lateral);
                motion.Advance(.04, 0);
                card.PaintFlex(motion.Pose);
                render(pointer, Math.Max(0, 1 - t * 7));
                previous = place;
            });
            card.DragFinished(pointer, origin);
            if (!card.IsVisible) { Idle(); return; } // The receiving window owns a merged stack.
            motion.LetGo();
            for (var i = 1; i <= 7; i++)
            {
                motion.Advance(.04, .04 * i);
                card.PaintFlex(motion.Pose);
                render(pointer, 0);
            }
            card.StopMotion();
            Idle();
        }

        private void CaptureStory()
        {
            width = 960; height = 512;
            desk.Start();
            var area = new System.Drawing.Rectangle(67, 87, width, height);
            var offset = new Vector(area.Left, area.Top);
            var guide = Guide();
            var start = new Point(486, 85);
            var end = new Point(891, 416);
            var outer = new Point(938, 522);
            var region = new Rect(start, end);
            void Plate(DrawingContext dc) => dc.DrawImage(guide, new Rect(0, 0, width, height));
            Emit(Plate, 12);
            desk.ClipFixture = (area, guide, picker =>
            {
                picker.ContentRendered += (_, _) =>
                {
                    Require(picker.ActualWidth == width && picker.ActualHeight == height, "Use a 100% DPI capture monitor.");
                    void Selection(Point point)
                    {
                        var preview = Print(picker);
                        Emit(dc =>
                        {
                            dc.DrawImage(preview, new Rect(0, 0, width, height));
                            Pointer(dc, point, cross: true);
                        });
                    }
                    RunFrames(12, t => Selection(Travel(new Point(376, 252), start, t, 10)));
                    RunFrames(20, t =>
                    {
                        var cursor = Travel(start, end, t, 19);
                        picker.PreviewSelection(new Rect(start, cursor));
                        Selection(cursor);
                    });
                    Hold(5);
                    picker.SelectRegion(region);
                };
            });
            desk.CaptureScreenClip(quick: true);
            PumpUntil(() => Application.Current.Windows.OfType<StickyWindow>().Any(w => w.IsVisible), "The clip must land.");
            var card = Application.Current.Windows.OfType<StickyWindow>().Single(w => w.IsVisible);
            var id = card.NoteId;
            var picture = desk.Store.ReadImage(id, desk.Store.ImageIds(id).Single())!;
            Require(picture.SequenceEqual(ScreenClipWindow.Encode(ScreenClipWindow.Crop(guide, new Size(width, height), region))),
                "Recorded clip should contain the selected pixels.");
            card.StopMotion();
            card.UpdateLayout();
            Point Control(FrameworkElement element) => new Point(card.Left, card.Top) - offset +
                (Vector)Center(element, (FrameworkElement)card.Content);
            void Sheet(Point pointer, double click = 0)
            {
                var front = Print(card);
                var bounds = At(front, new Point(card.Left, card.Top) - offset);
                Emit(dc =>
                {
                    Plate(dc);
                    dc.DrawImage(front, bounds);
                    Pointer(dc, pointer, click);
                });
            }

            var grip = card.DragHandle.TranslatePoint(new Point(9, 16), card);
            var grabAt = new Point(card.Left, card.Top) - offset + (Vector)grip;
            Sheet(end); Hold(10);
            RunFrames(14, t => Sheet(Travel(end, grabAt, t, 19)));
            var target = new Point(9, 79) + offset;
            Carry(card, target, grip, (p, click) => Sheet(p - offset, click));
            Require((new Point(card.Left, card.Top) - target).Length < 3, "The photo should land next to its source.");
            var flip = Control(card.ClipFlipButton);
            RunFrames(10, t => Sheet(Travel(target - offset + (Vector)grip, flip, t, 12)));
            void Turn()
            {
                Click(card.ClipFlipButton);
                Require(card.ClipTurn.IsRunning, "Clip motion must be enabled.");
                RunFrames(16, t =>
                {
                    card.ClipTurn.Seek(Ease(t));
                    Sheet(flip, Math.Max(0, 1 - t * 5));
                });
                PumpUntil(() => !card.ClipTurn.IsRunning, "Wait for the clip to turn.");
            }
            Turn();
            Require(card.BodyBox.IsVisible, "The back of the photo must accept a caption.");
            var field = Control(card.TitleBox) - new Vector(69, 0);
            RunFrames(9, t => Sheet(Travel(flip, field, t, 9)));
            card.TitleBox.Focus();
            var rest = new Point(385, 310);
            const string title = "First light";
            const string caption = "Meet here at 06:20.";
            foreach (var letter in title)
            {
                card.TitleBox.AppendText(letter.ToString());
                card.TitleBox.CaretIndex = card.TitleBox.Text.Length;
                Idle();
                Sheet(Travel(field, rest, card.TitleBox.Text.Length / (double)title.Length, 8));
            }
            card.BodyBox.FocusForInput();
            Idle();
            var editor = Descendants(card.BodyBox).OfType<TextBox>().Single(box => box.IsVisible);
            foreach (var letter in caption)
            {
                editor.AppendText(letter.ToString());
                editor.CaretIndex = editor.Text.Length;
                Idle();
                Sheet(rest);
            }
            Hold(18);
            RunFrames(11, t => Sheet(Travel(rest, flip, t, -10)));
            Turn();
            Require(desk.Store.Find(id)?.Note is { Body: caption, Title: title } && card.ClipCaptionBadge.IsVisible, "The caption needs to stay attached.");
            Sheet(flip); Hold(14);
            var hide = Control(card.HideButton);
            RunFrames(10, t => Sheet(Travel(flip, hide, t, 7)));
            RunFrames(4, t => Sheet(hide, t));
            Click(card.HideButton);
            PumpUntil(() => !card.IsVisible, "Hiding the photo should reveal the guide.");
            Require(desk.Store.Find(id)?.Note.Body == caption && !desk.Store.GetPlacement(id).Visible, "Hiding must keep the original.");
            RunFrames(12, t => Emit(dc =>
            {
                Plate(dc);
                Pointer(dc, Travel(hide, outer, t, 25));
            }));
            Emit(Plate, 4);
        }
    }
}
