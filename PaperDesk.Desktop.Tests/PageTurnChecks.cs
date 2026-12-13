using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;

static partial class UiChecks
{
    private static int CheckPageTurn(string folder)
    {
        Directory.CreateDirectory(folder);
        for (var frame = 0; frame <= 100; frame++)
        for (var col = 0; col <= 10; col++)
        {
            var strip = new PageCurl(frame * .01, col * .1, 1);
            var prior = strip.At(0);
            var length = 0d;
            for (var j = 1; j <= 128; j++)
            {
                var point = strip.At(j / 128d);
                Require(point.Y >= -.001 && point.Y <= 1.001 && point.Z >= -.001 && point.Z <= 1.001, "No overlap with the desk or clipping.");
                length += Math.Sqrt(Math.Pow(point.Y - prior.Y, 2) + Math.Pow(point.Z - prior.Z, 2));
                prior = point;
            }
            Require(Math.Abs(length - 1) < .001, "The material must not grow as its projected surface shrinks.");
        }
        Console.WriteLine("PASS 1111 curl profiles preserve paper length and keep the spine on the stack");
        var profile = Path.Combine(folder, "synthetic-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        var settings = new Settings { NativeEditor = true, Theme = "notebook", ClipHotkey = "", Hotkey = "", SummonHotkey = "" };
        File.WriteAllText(Path.Combine(profile, "settings.json"), Json.Write(settings));
        using var desk = new DeskController(profile);
        var entries = new[]
        {
            new Note { Title = "At the lake", Body = "☑ Coffee at dawn\n☐ Walk the shore\n☐ Find the blue cabin" },
            new Note { Title = "The way home", Body = "Train 18:12\nPlatform 4\n\nSave a seat by the window." },
            new Note { Title = "One more day", Body = "Map · gloves · camera" }
        };
        var colors = new[] { "#FFEB83", "#A9E3D0", "#FAADBE" };
        var stack = desk.CreateStack("Alpine journal");
        for (var i = 0; i < entries.Length; i++)
        {
            desk.Store.Save(entries[i]);
            desk.Store.SavePlacement(new Placement { StackId = stack, NoteId = entries[i].Id, Color = colors[i], Font = "Caveat",
                FontSize = 23, Visible = true });
        }
        var original = entries[0].Id;
        desk.Store.SaveStack(desk.Stack(stack) with { Width = 380, Height = 410, ActiveNoteId = original,
            SheetOrder = entries.Select(n => n.Id).ToArray() });
        desk.Start();
        var sheet = Application.Current.Windows.OfType<StickyWindow>().Single();
        sheet.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        sheet.StopMotion();
        var frameRoot = (FrameworkElement)sheet.Content;
        var handle = new WindowInteropHelper(sheet).Handle;
        var start = new Point(318, 353);
        void Capture(string name)
        {
            sheet.UpdateLayout();
            SaveSized(frameRoot, Path.Combine(folder, name + ".png"));
        }
        Capture("rest");
        if (SystemParameters.ClientAreaAnimation)
        {
            var clock = Stopwatch.StartNew();
            sheet.BeginPageGrip(start, 1);
            sheet.MovePageGrip(start - new Vector(21, 0));
            Require(sheet.PageTurn.IsRunning && sheet.NoteId == original, "A peek must keep both data and original face.");
            Console.WriteLine($"First turn prepared in {clock.ElapsedMilliseconds} ms");
            foreach (var phase in new[] { 0, 15, 30, 45, 54, 68, 80, 90, 99 })
            {
                sheet.PageTurn.Seek(phase / 100d);
                Capture("forward-" + phase);
            }
            sheet.MovePageGrip(start - new Vector(6, 0));
            sheet.ReleasePageGrip();
            PumpUntil(() => !sheet.PageTurn.IsRunning, "The turn must relax on cancellation.");
            Require(desk.Stack(stack).ActiveNoteId == original && sheet.NoteId == original, "A reversed drag must leave no change.");
            sheet.BeginPageGrip(start, 1);
            sheet.MovePageGrip(start - new Vector(160, 5));
            sheet.CancelPageTurn();
            Require(sheet.NoteId == original && sheet.FlatFace.Opacity == 1, "Escape must unwind the preview.");
            sheet.BeginPageGrip(start, 1);
            sheet.MovePageGrip(start - new Vector(155, 0));
            sheet.ReleasePageGrip();
            PumpUntil(() => !sheet.PageTurn.IsRunning, "The page must land on the second sheet.");
            Require(sheet.NoteId == entries[1].Id && desk.Stack(stack).ActiveNoteId == sheet.NoteId && sheet.BodyBox.Text == entries[1].Body,
                "The next sheet must become the live editor.");
            Capture("turned");
            sheet.BeginPageGrip(new Point(34, 336), -1);
            sheet.MovePageGrip(new Point(175, 336));
            Capture("reverse");
            sheet.ReleasePageGrip();
            PumpUntil(() => !sheet.PageTurn.IsRunning, "The reverse must finish.");
            Require(sheet.NoteId == original, "The returning page must come from the earlier position.");
            Console.WriteLine("PASS real captures, peek, cancel, commit, reverse and correct live editor");
        }
        var timer = Stopwatch.StartNew();
        for (var i = 0; i < 12; i++)
            desk.MoveStack(sheet.NoteId, 1);
        PumpUntil(() => !sheet.PageTurn.IsRunning, "A quick series of turns must settle.");
        Require(sheet.NoteId == original && sheet.FlatFace.Opacity == 1 && new WindowInteropHelper(sheet).Handle == handle,
            "The same window must survive rapid turns and keep its place.");
        Console.WriteLine($"PASS 12 quick turns and settle in {timer.ElapsedMilliseconds} ms");
        desk.UpdateSettings(desk.Settings with { Animations = false });
        desk.MoveStack(original, 1);
        Require(sheet.NoteId == entries[1].Id && !sheet.PageTurn.IsRunning && sheet.FlatFace.Opacity == 1, "Reduced motion is immediate.");
        Console.WriteLine("PASS no intermediate frame with animations disabled");
        return 0;
    }
}
