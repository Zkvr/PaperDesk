using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;
using PaperDesk.Desktop.Win32Interop;
using Bounds = System.Drawing.Rectangle;

static partial class UiChecks
{
    // A real second PID with an inert, synthetic surface. No mouse injection or screen capture.
    private static int RunWorkspaceHost()
    {
        var host = new Window
        {
            Width = 580, Height = 470, ShowActivated = false, Topmost = true, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = Brushes.AliceBlue,
            Content = new TextBlock { Text = "PaperDesk  /  Test surface", Margin = new Thickness(30) }
        };
        var hits = 0;
        host.PreviewMouseDown += (_, _) => ++hits;
        host.PreviewMouseUp += (_, _) => ++hits;
        host.Show();
        host.UpdateLayout();
        Console.WriteLine(new WindowInteropHelper(host).Handle.ToInt64());
        Console.Out.Flush();
        _ = Task.Run(async () =>
        {
            await Task.WhenAny(Console.In.ReadLineAsync(), Task.Delay(25000));
            host.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        });
        Dispatcher.Run();
        return hits == 0 ? 0 : 1;
    }

    private static int CheckWorkspace(string folder)
    {
        var settings = new Settings { WelcomePending = true, Hotkey = "", SummonHotkey = "", ClipHotkey = "",
            Animations = false, NativeEditor = true, Theme = "notebook" };
        var screen = new Bounds(-1920, -30, 1920, 1080);
        var work = new Bounds(-1920, 10, 1920, 1000);
        var normal = new Bounds(80, 40, 350, 370);
        var inside = new Bounds(-1600, 140, 400, 400);
        QuietArea Decision(Bounds client, bool zoom = false, bool frame = false, int state = 5, Settings? rules = null) =>
            WorkspacePolicy.Evaluate(rules ?? settings, "Editor", client, screen, zoom, frame, state);
        Require(!Decision(work, true, true).Covers(inside) && !Decision(screen, true, true).Covers(inside),
            "A maximized window with a title bar is still a workspace.");
        Require(Decision(screen).Covers(inside) && !Decision(screen).Covers(normal) && Decision(screen, true).Covers(inside),
            "An F11 surface or a zoomed borderless game must suppress only the monitor in use.");
        Require(Decision(work, state: 3).Covers(inside) && Decision(work, state: 4).Covers(normal),
            "Direct3D full screen and a Windows presentation are distinct from a busy shell.");
        Require(!Decision(work, state: 2).Covers(inside) && !Decision(screen, rules: settings with { HideInFullScreen = false }).Covers(inside),
            "A busy shell alone must not trigger hiding. Automatic mode can be disabled.");
        Require(Decision(work, rules: settings with { HideInFullScreen = false, HideForApps = ["editor"] }).Covers(normal)
            && !Decision(screen, rules: settings with { KeepVisibleApps = ["EDITOR"] }).Covers(inside)
            && WorkspacePolicy.Names(" demo.EXE, DEMO;app 2.exe ").SequenceEqual(["demo", "app 2"]),
            "Process rules must be case insensitive and independent of automatic mode.");
        Console.WriteLine("PASS maximized, F11, borderless, monitor isolation, presentation, game signals and overrides");
        var profile = Path.Combine(folder, "synthetic-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        File.WriteAllText(Path.Combine(profile, "settings.json"), Json.Write(settings));
        using var desk = new DeskController(profile);
        var manager = new ManagerWindow(desk) { Width = 940, Height = 610, ShowActivated = false };
        manager.Show();
        manager.UpdateLayout();
        var childPath = Path.Combine(AppContext.BaseDirectory, "PaperDesk.Desktop.Tests.exe");
        using var child = Process.Start(new ProcessStartInfo(childPath, "--workspace-host")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
        })!;
        try
        {
            var handle = (nint)long.Parse(child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult()!);
            Require(Native.GetWindowThreadProcessId(handle, out var owner) != 0 && owner == child.Id,
                "The target must be the synthetic child, never a user application.");
            Native.GetWindowRect(handle, out var target);
            var cursor = new Native.CursorPoint { X = (target.Left + target.Right) / 2, Y = (target.Top + target.Bottom) / 2 };
            PumpUntil(() => Native.WindowFromPoint(cursor) == handle, "Cover the test point with the auxiliary window.");
            var foreground = Native.GetForegroundWindow();
            var sample = (Button)manager.FindName("SampleSheet");
            var point = sample.TranslatePoint(new Point(sample.ActualWidth * .5, sample.ActualHeight * .5), manager);
            manager.SampleDrag.Begin(point);
            manager.SampleDrag.Move(point - new Vector(90, 50), cursor);
            Require(WorkspacePolicy.SurfaceAt(cursor) == DropSurface.Application, "Drag ghost must be transparent to hit testing.");
            manager.SampleDrag.Drop(cursor);
            var note = desk.Store.All().Single().Note;
            var sheet = Application.Current.Windows.OfType<StickyWindow>().Single(w => w.NoteId == note.Id);
            var hwnd = new WindowInteropHelper(sheet).Handle;
            PumpUntil(() => Native.WindowFromPoint(cursor) == hwnd && sheet.IsLoaded, "Sheet should appear in front of the external window.");
            var placement = desk.Store.GetPlacement(note.Id);
            Require(placement is { Topmost: true, Visible: true, StackId: null } && sheet.Topmost &&
                Native.SurfaceBehind(hwnd, cursor) == DropSurface.Application, "Drag over a window pins a loose note.");
            Require(foreground == Native.GetForegroundWindow(), "Dropping must not change the foreground window.");
            Console.WriteLine("PASS real preview, second-process drop, pinning and foreground retained");
            sheet.SetInteraction(SheetInteraction.Read);
            Require(sheet.TitleBox.IsReadOnly && sheet.Pictures.WebNote is { CanAttach: false } && sheet.Topmost,
                "Reading must keep the note in sight without editing text or pictures.");
            sheet.SetInteraction(SheetInteraction.Trace);
            PumpUntil(() => sheet.ReturnTab is { IsVisible: true } && Native.WindowFromPoint(cursor) == handle,
                "A tracing sheet must let Windows hit the external application.");
            Require(sheet.Paper.PaperOpacity == .55 && sheet.Opacity == 1, "Tracing dims paper, not the ink.");
            var saved = desk.Store.GetPlacement(note.Id);
            desk.SetQuietArea(new(default, true));
            Require(!sheet.IsVisible && sheet.ReturnTab == null && desk.IsPaused(sheet), "The tab must hide with the sheet.");
            desk.SetQuietArea(default);
            PumpUntil(() => sheet.IsVisible && sheet.ReturnTab != null && Native.WindowFromPoint(cursor) == handle,
                "Return to tracing without activating the sheet.");
            Require(Native.GetForegroundWindow() == foreground && saved == desk.Store.GetPlacement(note.Id),
                "Suppression must preserve the layout and focus.");
            var button = (Button)sheet.ReturnTab!.Content;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpUntil(() => sheet.Interaction == SheetInteraction.Edit && sheet.ReturnTab == null &&
                Native.WindowFromPoint(cursor) == hwnd, "Pencil tab restores normal hit testing.");
            Require(!sheet.TitleBox.IsReadOnly && sheet.Paper.PaperOpacity == 1, "The original paper must return.");
            sheet.ModeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var menu = PresentationSource.CurrentSources.OfType<HwndSource>()
                .Select(source => source.RootVisual).OfType<FrameworkElement>()
                .Single(root => Descendants(root).OfType<Button>().Any(b => AutomationProperties.GetAutomationId(b) == "SheetModeTrace"));
            var density = Descendants(menu).OfType<Slider>().Single();
            var trace = Descendants(menu).OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "SheetModeTrace");
            density.Value = 35;
            Require(density.IsMoveToPointEnabled && sheet.Paper.PaperOpacity == .35 && sheet.Interaction == SheetInteraction.Edit,
                "The tracing slider previews the paper before changing mode.");
            trace.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(sheet.Interaction == SheetInteraction.Trace && sheet.Paper.PaperOpacity == .35 &&
                desk.Store.GetPlacement(note.Id).TracingOpacity == .35, "The selected density must be committed immediately.");
            sheet.ReturnTab!.UpdateLayout();
            Require(((Button)sheet.ReturnTab.Content).ActualHeight >= 32 && !sheet.DragHandle.IsVisible,
                "The edit tab replaces the inactive drag handle and must be easy to hit.");
            desk.SummonNotes();
            Require(sheet.Interaction == SheetInteraction.Edit, "Summon must recover tracing notes.");
            desk.SetQuietArea(new(default, true));
            desk.HideSticky(note.Id);
            desk.SetQuietArea(default);
            Require(!desk.Store.GetPlacement(note.Id).Visible && !sheet.IsVisible, "Do not resurrect a manually closed note.");
            Console.WriteLine("PASS native hit testing, read, tracing, recovery tab, summon, hide/restore and manual close");
        }
        finally
        {
            manager.Close();
            if (!child.HasExited) child.StandardInput.WriteLine("done");
            Require(child.WaitForExit(6000) && child.ExitCode == 0, "The synthetic receiver must not receive a stray click.");
        }
        return 0;
    }
}
