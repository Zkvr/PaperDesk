using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Views;
using static ReleaseArtwork;

static partial class UiChecks
{
    private sealed partial class Story
    {
        private void Breakfast(DrawingContext dc)
        {
            // A hand-drawn place setting on a gingham tablecloth, revealed by
            // stacking two live sheets. This is the background, not an app UI.
            var cream = Paint("#FFFCF1");
            var stripe = Paint("#167BA6EA");
            dc.DrawRectangle(cream, null, new Rect(0, 0, width, height));
            for (var x = 0; x < width; x += 44) dc.DrawRectangle(stripe, null, new Rect(x, 0, 22, height));
            for (var y = 0; y < height; y += 44) dc.DrawRectangle(stripe, null, new Rect(0, y, width, 22));
            var outline = Stroke(ink, 3.5);
            void Shape(string hex, string path) => dc.DrawGeometry(Paint(hex), outline, Geometry.Parse(path));
            dc.PushTransform(new TranslateTransform(264, 260));
            dc.PushTransform(new RotateTransform(-6));
            dc.DrawEllipse(Paint("#243F4764"), null, new Point(-8, 86), 143, 49);
            dc.DrawEllipse(cream, outline, new Point(0, 78), 146, 50);
            dc.DrawEllipse(Paint("#A1C2FA"), outline, new Point(0, 72), 146, 49);
            dc.DrawEllipse(Paint("#F9F5E9"), Stroke(ink, 2), new Point(0, 70), 113, 31);
            for (var i = 3; i >= 0; i--)
            {
                dc.PushTransform(new TranslateTransform(i % 2 == 0 ? 1 : -4, i * 22 - 22));
                Shape("#FFE297", "M-95 0C-104 -44 90 -44 95 0L95 20C90 62 -97 55 -95 20Z");
                dc.DrawEllipse(Paint("#ED9B45"), outline, new Point(0, 2), 95, 32);
                dc.Pop();
            }
            Shape("#EA7340", "M-67 -29C-63 -57 40 -51 61 -33C86 -18 50 -11 46 4V53C46 75 28 74 28 54L28 18C26 9 10 5 6 16L5 31C4 48 -12 47 -13 27L-13 12C-16 -2 -67 -1 -67 -29Z");
            Shape("#FFDD49", "M-31 -37L-17 -56L29 -47L30 -33L18 -16L-30 -22Z");
            Shape("#FFF6A0", "M-31 -37L-17 -56L29 -47L16 -29Z");
            dc.DrawGeometry(null, outline, Geometry.Parse("M16 -29L18 -16M-101 -41L-122 -60M-78 -59L-83 -87M117 -12Q127 -18 132 -36Q136 -19 151 -14Q136 -8 134 8Q129 -8 117 -12Z"));
            dc.DrawEllipse(Paint("#6F83EF"), outline, new Point(-76, -50), 13, 13);
            dc.DrawEllipse(Paint("#4156DD"), outline, new Point(-53, -56), 14, 14);
            dc.DrawEllipse(Paint("#6579EC"), outline, new Point(-57, -38), 11, 11);
            Type(dc, "Short stack", new Point(-104, -154), 47, ink, true);
            dc.Pop();
            dc.Pop();
            Emblem(dc, "Flower", new Rect(433, 30, 75, 75), ink);
        }

        private void StackStory()
        {
            width = 960; height = 512;
            var stage = new Vector(93, 94);
            var left = new Point(64, 82) + stage;
            var right = new Point(508, 42) + stage;
            var breakfast = desk.CreateStack("Sunday breakfast");
            Guid Add(string title, string body, string tint, Point at, Guid? id)
            {
                var note = new Note { Title = title, Body = body };
                desk.Store.Save(note);
                desk.Store.SavePlacement(new Placement
                {
                    NoteId = note.Id, StackId = id, X = at.X, Y = at.Y, Width = 382, Height = 383,
                    Color = tint, Font = "Caveat", FontSize = 25, Visible = true
                });
                return note.Id;
            }
            var list = Add("At the market", "- [x] Eggs\n- [x] Milk\n- [ ] Blueberries\n- [ ] Maple syrup", "#FFEB83", left, null);
            var recipe = Add("Fluffy pancakes", "A cup of flour, a cup of milk\nand two eggs.\n\nFlip when you see bubbles.", "#A9E3D0", right, breakfast);
            desk.Store.SaveStack(desk.Stack(breakfast) with { X = right.X, Y = right.Y, Width = 382, Height = 383, ActiveNoteId = recipe });
            desk.Start();
            Idle();
            var table = Raster(width, height, Breakfast);
            StickyWindow[] Sheets() => Application.Current.Windows.OfType<StickyWindow>().Where(w => w.IsVisible).ToArray();
            foreach (var sheet in Sheets()) { sheet.StopMotion(); sheet.UpdateLayout(); }
            var top = Sheets().Single(w => w.NoteId == list);
            var outside = new Point(-55, 347);
            var grip = top.DragHandle.TranslatePoint(new Point(9, 16), top);
            var grab = left + (Vector)grip;
            void Render(Point cursor, double click = 0, int hold = 1)
            {
                Emit(dc =>
                {
                    dc.DrawImage(table, new Rect(0, 0, width, height));
                    foreach (var sheet in Sheets().OrderBy(w => w.NoteId == list))
                    {
                        var paper = Print(sheet);
                        dc.DrawImage(paper, At(paper, new Point(sheet.Left, sheet.Top) - stage));
                    }
                    Pointer(dc, cursor - stage, click);
                }, hold);
            }
            Render(outside, hold: 15);
            RunFrames(14, t => Render(Travel(outside, grab, t, 28)));
            Carry(top, right, grip, (p, click) => Render(p, click), 24);
            top = Sheets().Single();
            top.StopMotion();
            top.UpdateLayout();
            Require(top.NoteId == list && top.StackId == breakfast && desk.StackNotes(breakfast).Count == 2,
                "The moving shopping list must land in the recipe stack.");
            var drop = right + (Vector)grip;
            Render(drop, hold: 24);
            var edge = Center(top.PeelHandle, (FrameworkElement)top.Content);
            RunFrames(15, t => Render(Travel(drop, right + (Vector)edge, t, -24)));
            Hold(4);
            Carry(top, left, edge, (p, click) => Render(p, click), 34, peel: true);
            Require(Sheets().Length == 2 && top.StackId == null && desk.Stack(breakfast).ActiveNoteId == recipe &&
                (new Point(top.Left, top.Top) - left).Length < 2, "Peel the list away and reveal the recipe.");
            RunFrames(17, t => Render(Travel(left + (Vector)edge, outside, t, -7)));
            Hold(8);
            Console.WriteLine("PASS same two sheets and positions after merging and peeling");
        }
    }
}
