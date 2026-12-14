using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Views;
using PaperDesk.Desktop.Win32Interop;
using static ReleaseArtwork;

static partial class UiChecks
{
    private sealed partial class Story
    {
        private BitmapSource Timetable(bool selected, bool receipt = true) => Raster(width, height, dc =>
        {
            var blue = Paint("#173D64");
            var teal = Paint("#006656");
            var vanilla = Paint("#FFFCEF");
            var cloud = Paint("#EEF1F2");
            var sunrise = Paint("#FF763E");
            dc.DrawRectangle(vanilla, null, new Rect(0, 0, width, height));
            dc.PushTransform(new TranslateTransform(564, 0));
            dc.DrawRectangle(Paint("#AAD5F3"), null, new Rect(0, 0, 396, height));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, 396, height)));
            void Fill(Brush brush, string path) => dc.DrawGeometry(brush, null, Geometry.Parse(path));
            dc.DrawEllipse(sunrise, null, new Point(278, 304), 64, 64);
            Fill(Paint("#729CD4"), "M-3 316L88 187L120 238L176 189L302 374L381 275L401 288V540H-4Z");
            Fill(vanilla, "M53 236L88 187L116 231L88 215L78 230L77 214Z M126 233L176 189L223 258L176 225L163 238L154 221Z");
            Fill(Paint("#316AB2"), "M-4 360L39 318L98 341L201 265L272 326L317 272L353 299L407 258V548H-6Z");
            Fill(teal, "M-5 278Q144 357 215 396Q355 341 402 310V540H-5Z");
            Fill(blue, "M-5 349Q197 351 409 476V540H-4Z");
            dc.PushTransform(new RotateTransform(5, 176, 340));
            dc.DrawLine(Stroke(blue, 10), new Point(-20, 346), new Point(453, 346));
            for (var i = 0; i < 6; i++)
            {
                var x = 12 + i * 92;
                dc.DrawLine(Stroke(blue, 10), new Point(x, 346), new Point(x, 502));
                dc.DrawGeometry(null, Stroke(blue, 9), Geometry.Parse(FormattableString.Invariant($"M{x} 415 V395 Q{x} 347 {x + 46} 347 Q{x + 92} 347 {x + 92} 395 V415")));
            }
            Fill(sunrise, "M-1 312H241Q262 312 278 326L292 338Q295 341 290 341H-1Z");
            Fill(vanilla, "M-4 317H241Q258 317 266 323L276 332H-2Z");
            Fill(blue, "M244 319Q257 319 263 323L272 330H244Z");
            for (var j = 0; j < 11; j++) dc.DrawRoundedRectangle(blue, null, new Rect(0 + 22 * j, 319, 16, 11), 2, 2);
            dc.DrawLine(Stroke(blue, 3), new Point(109, 313), new Point(109, 340));
            dc.Pop();
            Type(dc, "N° 07   /   ALPINE LINE", new Point(35, 40), 17, blue);
            Type(dc, "Bolzano", new Point(30, 82), 53, blue);
            Type(dc, "Merano", new Point(83, 142), 50, blue);
            dc.DrawGeometry(null, Stroke(blue, 5), Geometry.Parse("M35 161H68M56 150L68 161L56 173"));
            if (selected && receipt)
            {
                Type(dc, "08:04", new Point(34, 415), 44, vanilla);
                Type(dc, "Selected  /  One way", new Point(37, 463), 18, vanilla);
            }
            else
            {
                Type(dc, "One way", new Point(34, 416), 39, vanilla);
                Type(dc, "Saturday   /   1 adult", new Point(37, 463), 18, vanilla);
            }
            dc.Pop();

            dc.Pop();
            dc.PushTransform(new TranslateTransform(-396, 0));
            Type(dc, "Morning departures", new Point(445, 29), 31, blue);
            var departures = new[] { "07:04", "08:04", "09:04" };
            var arrivals = new[] { "07:48", "08:48", "09:48" };
            for (var i = 0; i < 3; i++)
            {
                var y = 214 + 85 * i;
                var chosen = selected && i == 1;
                dc.DrawRoundedRectangle(chosen ? Paint("#B7EAD7") : cloud, chosen ? Stroke(teal, 2) : null,
                    new Rect(443, y, 469, 71), 12, 12);
                Type(dc, departures[i], new Point(464, y + 24), 26, blue);
                dc.DrawGeometry(null, Stroke(blue, 2.5), Geometry.Parse($"M560 {y + 35}H609L601 {y + 27}M609 {y + 35}L601 {y + 43}"));
                Type(dc, arrivals[i], new Point(629, y + 24), 26, blue);
                Type(dc, "44 min", new Point(752, y + 27), 18, blue, false, FontWeights.Medium);
                dc.DrawEllipse(chosen ? teal : vanilla, Stroke(teal, 2.5), new Point(873, y + 36), 13, 13);
                if (chosen) dc.DrawGeometry(null, Stroke(vanilla, 2.7), Geometry.Parse($"M866 {y + 36}L871 {y + 41}L880 {y + 31}"));
            }
            dc.Pop();
        });

        private void TraceStory()
        {
            width = 960; height = 512;
            var baseAt = new Point(85, 100);
            var departures = new Image { Source = Timetable(false) };
            var display = new Canvas { Width = width, Height = height };
            display.Children.Add(departures);
            var select = new Button
            {
                Width = 469, Height = 71, Opacity = 0, Background = Brushes.Transparent
            };
            Canvas.SetLeft(select, 47);
            Canvas.SetTop(select, 299);
            display.Children.Add(select);
            var selected = false;
            select.Click += (_, _) => departures.Source = Timetable(selected = !selected);
            var host = new Window
            {
                Width = width, Height = height, WindowStyle = WindowStyle.None, ShowActivated = false,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Content = display,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = baseAt.X, Top = baseAt.Y
            };
            WindowMaterial.SetEnabled(host, false);
            host.Show();
            host.UpdateLayout();
            try
            {
                var note = new Note { Title = "Lunch in Merano", Body = "Take the 08:04. Window seat!" };
                desk.Store.Save(note);
                desk.Store.SavePlacement(new Placement
                {
                    NoteId = note.Id, StackId = null, Visible = true, Topmost = true, Width = 530, Height = 422,
                    X = baseAt.X + 13, Y = baseAt.Y + 64, FontSize = 25, Font = "Caveat", Color = "#FFEB83",
                    TracingOpacity = .55
                });
                desk.Start();
                Idle();
                var card = Application.Current.Windows.OfType<StickyWindow>().Single(w => w.IsVisible);
                card.StopMotion();
                card.UpdateLayout();
                var over = new WindowInteropHelper(card).Handle;
                var under = new WindowInteropHelper(host).Handle;
                var station = new Point(478, 335);
                var pt = display.PointToScreen(station);
                var hit = new Native.CursorPoint { X = (int)pt.X, Y = (int)pt.Y };
                Require(Native.WindowFromPoint(hit) == over, "Editing must own the first tap.");
                FrameworkElement? menu = null;
                Point Local(Visual visual, Point point = default) => display.PointFromScreen(visual.PointToScreen(point));
                Point Location(FrameworkElement element) => Local(element, new Point(element.ActualWidth / 2, element.ActualHeight / 2));
                void Show(Point pointer, double click = 0, int hold = 1)
                {
                    var screen = Print(host);
                    var paper = Print(card);
                    var tab = card.ReturnTab == null ? null : Print(card.ReturnTab);
                    var panel = menu == null ? null : Print(menu);
                    Emit(dc =>
                    {
                        dc.DrawImage(screen, At(screen, new Point()));
                        dc.DrawImage(paper, At(paper, Local(card)));
                        if (tab != null) dc.DrawImage(tab, At(tab, Local(card.ReturnTab!)));
                        if (panel != null) dc.DrawImage(panel, At(panel, Local(menu!)));
                        Pointer(dc, pointer, click);
                    }, hold);
                }
                var enter = new Point(960, 517);
                var mode = Location(card.ModeButton);
                Show(enter, hold: 15);
                RunFrames(19, t => Show(Travel(enter, mode, t, 36)));
                RunFrames(3, t => Show(mode, t));
                Click(card.ModeButton);
                Idle();
                menu = PresentationSource.CurrentSources.OfType<HwndSource>()
                    .Select(source => source.RootVisual).OfType<FrameworkElement>()
                    .Single(root => Descendants(root).OfType<Button>().Any(b => AutomationProperties.GetAutomationId(b) == "SheetModeTrace"));
                var fade = System.Diagnostics.Stopwatch.StartNew();
                PumpUntil(() => fade.ElapsedMilliseconds >= 250, "Allow the WPF menu fade to finish.");
                var trace = Descendants(menu).OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "SheetModeTrace");
                var slider = Descendants(menu).OfType<Slider>().Single();
                var from = slider.TranslatePoint(new Point(slider.ActualWidth * .4, slider.ActualHeight / 2), menu);
                var to = slider.TranslatePoint(new Point(slider.ActualWidth * .14, slider.ActualHeight / 2), menu);
                var knob = Local(menu, from);
                var drop = Local(menu, to);
                var choose = Location(trace);
                Show(mode); Hold(10);
                RunFrames(12, t => Show(Travel(mode, knob, t, 8)));
                RunFrames(12, t =>
                {
                    slider.Value = 55 - 5 * Math.Round(4 * Ease(t));
                    Show(Travel(knob, drop, t), Math.Max(0, 1 - t * 5));
                });
                RunFrames(11, t => Show(Travel(drop, choose, t, 12)));
                Hold(5);
                RunFrames(3, t => Show(choose, t));
                Click(trace);
                menu = null;
                PumpUntil(() => card.ReturnTab != null && Native.WindowFromPoint(hit) == under, "Windows must target the timetable.");
                Idle();
                Require(card.Interaction == SheetInteraction.Trace && card.Paper.PaperOpacity == .35 &&
                    desk.Store.GetPlacement(note.Id).TracingOpacity == .35, "The new density must persist before the closing fade ends.");
                Show(choose, hold: 15);
                RunFrames(13, t => Show(Travel(choose, station, t, 6)));
                RunFrames(4, t => Show(station, t));
                // No input injection. Dispatch only to the fixture we actually hit through the sheet.
                Require(Native.WindowFromPoint(hit) == under && display.InputHitTest(station) is DependencyObject target &&
                    (ReferenceEquals(target, select) || select.IsAncestorOf(target)),
                    "The visible train must be reachable through the card.");
                Click(select);
                Require(selected, "Choose the 08:04 departure.");
                Show(station, hold: 23);
                var pencil = (Button)card.ReturnTab!.Content;
                var edit = Location(pencil);
                RunFrames(21, t => Show(Travel(station, edit, t, 38)));
                RunFrames(4, t => Show(edit, t));
                Click(pencil);
                PumpUntil(() => Native.WindowFromPoint(hit) == over && card.Interaction == SheetInteraction.Edit && card.ReturnTab == null,
                    "The edit tab restores input to the live note.");
                // Dismiss the fixture's temporary confirmation as focus moves
                // back to the editor. The chosen row stays selected underneath.
                departures.Source = Timetable(selected, receipt: false);
                Show(edit, hold: 11);
                RunFrames(18, t => Show(Travel(edit, enter, t, -28)));
                Hold(9);
                Console.WriteLine("PASS native hit testing, density preview and return to editing");
            }
            finally { host.Close(); }
        }
    }
}
