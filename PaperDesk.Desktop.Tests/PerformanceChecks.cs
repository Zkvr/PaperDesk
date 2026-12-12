using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.ViewModels;
using PaperDesk.Desktop.Views;
using PaperDesk.Storage;

static class PerformanceChecks
{
    public static int Seed(string folder, int count, int visible = 0, bool withImages = false)
    {
        if (Directory.Exists(folder)) throw new IOException("Use a new directory for synthetic data.");
        using var store = new NoteStore(Path.Combine(folder, "profiles", "local", "notes.db"));
        var body = string.Concat(Enumerable.Repeat("Synthetic note text with a checklist and a line break.\n", 10));
        for (var i = 0; i < count; i++)
        {
            var note = new Note { Title = $"Synthetic note {i + 1}", Body = "- [ ] Test\n" + body };
            store.Save(note);
            if (withImages && !store.AddImages(note.Id, [ProfileStorageChecks.TestPng]))
                throw new InvalidOperationException("Failed to seed a PNG.");
            if (i < visible) store.SavePlacement(new Placement { NoteId = note.Id, StackId = null, Visible = true, X = 60 + i * 260, Y = 80, Width = 240, Height = 220 });
        }
        var settings = new Settings { Animations = false, ShowNotesAtStartup = visible > 0 };
        if (visible > 0) settings = settings with { Hotkey = "Ctrl+Alt+Shift+F7", SummonHotkey = "Ctrl+Alt+Shift+F8" };
        File.WriteAllText(Path.Combine(folder, "settings.json"), Json.Write(settings));
        return 0;
    }

    public static int Run(string folder)
    {
        var started = Stopwatch.StartNew();
        using var desk = new DeskController(folder);
        desk.Start();
        var startupMs = started.Elapsed.TotalMilliseconds;

        started.Restart();
        var manager = new ManagerWindow(desk) { Width = 1180, Height = 740, ShowActivated = false };
        manager.Show();
        manager.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var managerMs = started.Elapsed.TotalMilliseconds;
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var managerPrivateMiB = process.PrivateMemorySize64 / 1048576d;
        var managerWorkingMiB = process.WorkingSet64 / 1048576d;
        var vm = (ManagerViewModel)manager.DataContext;
        var note = desk.Store.Find(vm.Notes[0].Id)!.Note;
        var saveMs = new double[100];
        var body = note.Body;
        for (var i = 0; i < saveMs.Length; i++)
        {
            var next = i.ToString() + note.Body;
            started.Restart();
            desk.Store.SaveText(note.Id, null, next, note.Title, body);
            saveMs[i] = started.Elapsed.TotalMilliseconds;
            body = next;
        }
        var untouched = vm.Notes.First(card => card.Id != note.Id);
        started.Restart();
        vm.Refresh([note.Id]);
        manager.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var refreshMs = started.Elapsed.TotalMilliseconds;
        if (!ReferenceEquals(untouched, vm.Notes.First(card => card.Id == untouched.Id)) ||
            !vm.Notes.First(card => card.Id == note.Id).Preview.StartsWith("99", StringComparison.Ordinal))
            throw new InvalidOperationException("An edit must update its own preview and reuse untouched card data.");
        manager.Close();
        Array.Sort(saveMs);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            Notes = vm.Notes.Count,
            StartupMs = Math.Round(startupMs, 2),
            ManagerMs = Math.Round(managerMs, 2),
            ManagerPrivateMiB = Math.Round(managerPrivateMiB, 2),
            ManagerWorkingMiB = Math.Round(managerWorkingMiB, 2),
            SaveP50Ms = Math.Round(saveMs[49], 3),
            SaveP95Ms = Math.Round(saveMs[94], 3),
            SaveMaxMs = Math.Round(saveMs[^1], 3),
            RefreshMs = Math.Round(refreshMs, 2)
        }));
        return 0;
    }

    public static int MeasureLanding(bool sheet = false)
    {
        var owner = new Window { Width = 340, Height = 340, ShowActivated = false, ShowInTaskbar = false };
        if (sheet)
        {
            owner.WindowStyle = WindowStyle.None;
            owner.AllowsTransparency = true;
            owner.Background = Brushes.Transparent;
        }
        owner.Show();
        try
        {
            var to = new Rect(owner.PointToScreen(new Point(20, 20)), new Size(280, 270));
            var from = new Rect(to.X - 68, to.Y + 42, to.Width, to.Height);
            for (int pass = 0; pass <= 4; pass++)
            {
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                var overlay = StackLanding.Create(owner, from, to, sheet ? PaperPose.Flat with { Grip = new Point(.8, .9), Peel = .8 } : PaperPose.Flat,
                    new PaperSurface { Fill = Brushes.LightBlue },
                    new PaperSurface { Fill = Brushes.LemonChiffon, Child = new TextBlock { Text = "Synthetic sheet" } });
                var stage = (Canvas)overlay.Content;
                var face = stage.Children.OfType<BentPaperView>().Single();
                var target = Canvas.GetTop(stage.Children[0]);
                var frame = new DispatcherFrame();
                var times = new List<double>();
                var contact = false;
                var wall = new List<double>();
                var offsets = new List<double>();
                var limit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                limit.Tick += (_, _) => frame.Continue = false;
                overlay.Closed += (_, _) => frame.Continue = false;
                void Observe(object? sender, EventArgs e)
                {
                    if (!overlay.IsVisible) return;
                    var now = ((RenderingEventArgs)e).RenderingTime.TotalMilliseconds;
                    if (times.Count == 0 || times[^1] != now) times.Add(now);
                    contact |= Math.Abs(face.RenderTransform.Value.OffsetY - target) < .01;
                    wall.Add(Math.Round(elapsed.Elapsed.TotalMilliseconds, 2));
                    offsets.Add(Math.Round(face.RenderTransform.Value.OffsetY - target, 2));
                }
                try
                {
                    overlay.Show();
                    CompositionTarget.Rendering += Observe;
                    limit.Start();
                    Dispatcher.PushFrame(frame);
                    if (overlay.IsVisible || times.Count == 0) throw new InvalidOperationException("Landing timed out.");
                    Console.WriteLine(JsonSerializer.Serialize(new { pass, contact, wall, offsets,
                        closed = Math.Round(elapsed.Elapsed.TotalMilliseconds, 2), ms = times.Select(t => t - times[0]) }));
                    if (!contact || offsets.Zip(offsets.Skip(1)).Any(pair => pair.Second > pair.First))
                        throw new InvalidOperationException("The incoming sheet must reach contact without reversing.");
                }
                finally
                {
                    limit.Stop();
                    CompositionTarget.Rendering -= Observe;
                    if (overlay.IsVisible) overlay.Close();
                }
            }
        }
        finally { owner.Close(); }
        return 0;
    }

    public static int MeasureLibrary(string folder)
    {
        using var desk = new DeskController(folder);
        desk.Start();
        var manager = new ManagerWindow(desk) { Width = 1180, Height = 740, ShowActivated = false };
        manager.Show();
        try
        {
            var search = (TextBox)manager.FindName("SearchBox");
            var vm = (ManagerViewModel)manager.DataContext;
            var rows = desk.Store.All().Select(r => r.Note).ToArray();
            var images = rows.SelectMany(n => desk.Store.ImageIds(n.Id).Select(id => (n.Id, id))).ToHashSet();
            string[] queries = ["synthetic", "note 1", "note 12", "no matches", "checklist", ""];
            var expected = queries.Select(q => rows.Where(n => n.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                || n.Body.Contains(q, StringComparison.CurrentCultureIgnoreCase)).Select(n => n.Id).ToArray()).ToArray();
            using var process = Process.GetCurrentProcess();
            var samples = new List<double>();
            var exports = new List<double>();
            long allocations = 0;
            TimeSpan cpu = default;
            for (int pass = 0; pass <= 6; pass++)
            {
                var before = process.TotalProcessorTime;
                for (int i = 0; i < queries.Length; i++)
                {
                    var bytes = GC.GetAllocatedBytesForCurrentThread();
                    var start = Stopwatch.GetTimestamp();
                    search.Text = queries[i];
                    manager.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    if (pass > 0)
                    {
                        allocations += GC.GetAllocatedBytesForCurrentThread() - bytes;
                        samples.Add(ms);
                    }
                    if (!vm.Notes.Select(n => n.Id).SequenceEqual(expected[i]))
                        throw new InvalidOperationException("Search results changed identity or order.");
                }
                if (pass > 0) cpu += process.TotalProcessorTime - before;
                var tick = Stopwatch.GetTimestamp();
                var snapshot = desk.Store.Export();
                if (pass > 0) exports.Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
                var backup = Json.Read<Backup>(snapshot);
                if (backup.Placements.Count != rows.Length)
                    throw new InvalidOperationException("Backup lost placements.");
                var exported = backup.Images ?? [];
                if (exported.Count != images.Count || !images.SetEquals(exported.Select(i => (i.NoteId, i.Id))))
                    throw new InvalidOperationException("Backup changed image ownership or identity.");
            }
            Console.WriteLine(JsonSerializer.Serialize(new { Notes = rows.Length, Images = images.Count, SearchMs = samples, ExportMs = exports,
                SearchCpuMs = cpu.TotalMilliseconds, SearchAllocatedBytes = allocations }));
        }
        finally { manager.Close(); }
        return 0;
    }

    public static int CheckScrolling(string folder)
    {
        using var desk = new DeskController(Path.Combine(folder, Guid.NewGuid().ToString("N")));
        for (var i = 0; i < 200; i++)
        {
            var note = new Note { Title = $"Synthetic card {i + 1}" };
            desk.Store.Save(note);
            if (i < 10) desk.Store.SavePlacement(new Placement { NoteId = note.Id, Visible = true, StackId = null });
        }
        var manager = new ManagerWindow(desk) { Width = 1180, Height = 740, ShowActivated = false };
        manager.Show();
        try
        {
            var cards = (ListBox)manager.FindName("Cards");
            CheckLastCard();
            ((Button)manager.FindName("ListViewButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            CheckLastCard();
            cards.SelectAll();
            if (cards.SelectedItems.Count != 200) throw new InvalidOperationException("Bulk selection must include unrealized cards.");

            void CheckLastCard()
            {
                manager.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                var last = cards.Items.OfType<NoteCard>().Last();
                cards.ScrollIntoView(last);
                manager.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                manager.UpdateLayout();
                var containers = UiChecks.Descendants(cards).OfType<ListBoxItem>().ToArray();
                if (cards.Items.Count != 200 || containers.Length >= 100 ||
                    !containers.Any(container => Equals(container.DataContext, last)))
                    throw new InvalidOperationException("The grouped view must realize only nearby cards and scroll to the last note.");
            }
        }
        finally { manager.Close(); }
        Console.WriteLine("PASS grouped grid and list virtualize, reach the last card and select unrealized cards");
        return 0;
    }

    public static int MeasureIdleRender(string folder, bool web, bool software)
    {
        if (software) RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        using var desk = new DeskController(Path.Combine(folder, Guid.NewGuid().ToString("N")));
        using var process = Process.GetCurrentProcess();
        var app = Application.Current;
        var sheets = new List<StickyWindow>();
        var editors = new List<NoteBodyEditor>();
        for (var index = 0; index < 2; index++)
        {
            var note = new Note { Title = $"Synthetic note {index + 1}", Body = "- [ ] Check a detail\n- [x] Save the notes\n\n" +
                string.Concat(Enumerable.Repeat("A quiet sheet with formatted text.\n", 8)) };
            desk.Store.Save(note);
            desk.Store.SavePlacement(new Placement { NoteId = note.Id, StackId = null, Visible = true, X = 100 + index * 345, Y = 100 });
            var sheet = new StickyWindow(desk, note.Id) { ShowActivated = false };
            var editor = (NoteBodyEditor)sheet.FindName("BodyBox");
            if (web) editor.EnableWebEditor(desk, () => { });
            sheets.Add(sheet);
            editors.Add(editor);
            sheet.Show();
        }

        Exception? failure = null;
        app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, (Action)(async () =>
        {
            try
            {
                var startup = Stopwatch.StartNew();
                while (web && editors.Any(editor => !editor.IsWebActive) && startup.Elapsed < TimeSpan.FromSeconds(18))
                    await Task.Delay(100);
                if (web && editors.Any(editor => !editor.IsWebActive)) throw new InvalidOperationException("WebView2 failed to start for the idle sample.");
                await Task.Delay(TimeSpan.FromSeconds(5));
                var before = process.TotalProcessorTime;
                var timer = Stopwatch.StartNew();
                await Task.Delay(TimeSpan.FromSeconds(15));
                var cpu = process.TotalProcessorTime - before;
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    SoftwareRendering = software,
                    WebEditor = web,
                    GpuTier = RenderCapability.Tier >> 16,
                    Notes = sheets.Count,
                    HostPercentOfOneCore = Math.Round(100 * cpu.TotalMilliseconds / timer.Elapsed.TotalMilliseconds, 3)
                }));
            }
            catch (Exception error) { failure = error; }
            finally
            {
                foreach (var sheet in sheets) sheet.CloseFromController();
                app.Shutdown();
            }
        }));
        app.Run();
        if (failure != null) throw new InvalidOperationException("Idle sample failed.", failure);
        return 0;
    }
}
