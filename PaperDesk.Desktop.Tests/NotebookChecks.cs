using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Media;
using PaperDesk.Desktop.Win32Interop;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.ViewModels;
using PaperDesk.Desktop.Views;

static partial class UiChecks
{
    private static int CheckWelcomeDrag(string folder)
    {
        Directory.CreateDirectory(folder);
        var profile = Path.Combine(folder, "synthetic-" + Guid.NewGuid().ToString("N"));
        using var desk = new DeskController(profile);
        var manager = new ManagerWindow(desk) { Width = 985, Height = 620, ShowActivated = false, Topmost = true };
        try
        {
            manager.Show();
            manager.StopMotion();
            manager.UpdateLayout();
            var sample = (Button)manager.FindName("SampleSheet");
            var point = sample.TranslatePoint(new Point(sample.ActualWidth * .5, sample.ActualHeight * .5), manager);
            var destination = point - new Vector(155, 86);
            var screen = manager.PointToScreen(destination);
            var cursor = new Native.CursorPoint { X = (int)screen.X, Y = (int)screen.Y };

            // Exercise the real preview HWND without moving the system pointer or reading desktop pixels.
            void Lift()
            {
                manager.SampleDrag.Begin(point);
                manager.SampleDrag.Move(destination, cursor);
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Require(sample.Opacity < 1 && desk.Store.All().Count == 0, "Lifting the example must not create data.");
            }
            Lift();
            var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(manager), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            manager.RaiseEvent(escape);
            Require(escape.Handled && sample.Opacity == 1 && desk.Store.All().Count == 0, "Escape must cancel the sample drag.");
            Console.WriteLine("PASS Escape restores the original sheet without creating a note");

            var blocker = new Window
            {
                Title = "Synthetic drop target", Width = 985, Height = 620, Background = Brushes.Beige,
                Topmost = true, Owner = manager, ShowActivated = false, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            try
            {
                blocker.Show();
                Lift();
                Require(Native.WindowFromPoint(cursor) == new System.Windows.Interop.WindowInteropHelper(blocker).Handle,
                    "The test window should cover the drop destination.");
                manager.SampleDrag.Drop(cursor);
                Require(sample.Opacity == 1 && desk.Store.All().Count == 0, "Do not save over a PaperDesk dialog.");
                Console.WriteLine("PASS dropping over a PaperDesk dialog has no effect");
            }
            finally { blocker.Close(); }
            Lift();
            manager.SampleDrag.Drop(cursor);
            manager.UpdateLayout();
            var created = desk.Store.All().Single().Note;
            Require(Checklist.Read(created.Body).Count == 3 && !desk.Settings.WelcomePending &&
                !desk.Store.GetPlacement(created.Id).Visible &&
                ((NoteBodyEditor)manager.FindName("EditBody")).Text == created.Body, "A drop on the board must open one editable checklist.");
            Require(desk.Store.ImageLayouts(created.Id).Single().Layout is { Mode: ImageTextMode.Inline, Anchor: 3 },
                "The mountains should remain an editable attachment after the checklist.");
            PumpUntil(() => Descendants(manager).OfType<Image>().Any(i => i.Name == "Thumbnail" && i.Source != null),
                "The example should display its thumbnail.");
            manager.UpdateLayout();
            SaveSized((Border)manager.FindName("RootFrame"), Path.Combine(folder, "example.png"));
            Console.WriteLine("PASS dropping on the board opens one editable checklist");
            Require(manager.SampleDrag.CreateExample() == null && desk.Store.All().Count == 1,
                "Repeated events must not duplicate the example.");
        }
        finally { manager.Close(); }
        return 0;
    }

    // Reproducible, window-only captures. Never load an existing profile or capture the monitor.
    private static int CheckNotebook(string folder, bool english)
    {
        Directory.CreateDirectory(folder);
        var profile = Path.Combine(folder, "synthetic-" + Guid.NewGuid().ToString("N"));
        using var desk = new DeskController(profile);
        var manager = new ManagerWindow(desk) { Width = 1220, Height = 800, ShowActivated = false };
        var root = (Border)manager.FindName("RootFrame");
        var cards = (ListBox)manager.FindName("Cards");
        var search = (TextBox)manager.FindName("SearchBox");
        void Click(string name) => ((Button)manager.FindName(name)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void Capture(string name, FrameworkElement? view = null)
        {
            view ??= root;
            view.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            view.UpdateLayout();
            SaveSized(view, Path.Combine(folder, name + ".png"));
        }
        try
        {
            Require(desk.Settings.Theme == "system" && ThemePalette.Find(null).Id == "graphite" &&
                ThemePalette.Current == ThemePalette.ForWindows(WindowsTheme.IsDark),
                "New profiles follow Windows and existing profiles retain the historical default.");
            manager.Show();
            manager.StopMotion();
            Capture("welcome");
            manager.Width = manager.MinWidth;
            manager.Height = manager.MinHeight;
            Capture("welcome-small");
            manager.Width = 1220;
            manager.Height = 800;
            Require(((FrameworkElement)manager.FindName("WelcomePanel")).IsVisible && desk.Store.All().Count == 0,
                "The first run must be opt-in.");
            Click("WelcomeDismissButton");
            Capture("empty");

            var (trip, clip) = SeedNotebook(desk.Store, english, Landscape(960, 600));
            ((ManagerViewModel)manager.DataContext).Refresh();
            search.Text = "…";
            search.Clear();
            manager.UpdateLayout();
            PumpUntil(() => Descendants(cards).OfType<Image>().Any(i => i.Name == "Thumbnail" && i.Source != null),
                "The clip needs to load in the note grid");
            Capture("board");
            cards.SelectedItem = cards.Items.Cast<NoteCard>().Single(n => n.Id == trip);
            Capture("editor");
            var editor = (NoteBodyEditor)manager.FindName("EditBody");
            Require(editor.Text == desk.Store.Find(trip)!.Note.Body, "Selecting a card must bind its body.");
            var settings = new SettingsWindow(desk) { ShowActivated = false };
            try
            {
                settings.Show();
                Capture("appearance", settings);
                foreach (var theme in ThemePalette.Choices)
                {
                    var tab = Descendants(settings).OfType<RadioButton>().Single(button =>
                        System.Windows.Automation.AutomationProperties.GetName(button) == PaperDesk.Core.L.T(theme.Label));
                    tab.IsChecked = true;
                    Capture("editor-" + theme.Id);
                    Color ColorOf(string key) => ((SolidColorBrush)manager.FindResource(key)).Color;
                    foreach (var ink in new[] { "Ink", "SubtleInk", "MutedInk", "WarningInk", "Accent" })
                        Require(Contrast(ColorOf(ink), ColorOf("DeskFrame")) >= 4.5, theme.Id + " contrast for " + ink);
                    Require(Contrast(ColorOf("OnAccent"), ColorOf("Accent")) >= 4.5, theme.Id + " contrast for actions");
                    Require(editor.Text == desk.Store.Find(trip)!.Note.Body && desk.Settings.Theme == theme.Id,
                        "Theme switching must preserve the open editor and its note.");
                }
                Descendants(settings).OfType<RadioButton>().Single(button =>
                    System.Windows.Automation.AutomationProperties.GetName(button) == PaperDesk.Core.L.T("Блокнот")).IsChecked = true;
                settings.Width = settings.MinWidth;
                settings.Height = 430;
                Capture("appearance-small", settings);
            }
            finally { settings.Close(); }
            desk.SetTheme(ThemePalette.Choices[0].Id);
            var help = new HelpWindow(manager, desk) { ShowActivated = false };
            try
            {
                help.Show();
                Capture("help", help);
                foreach (var (key, file) in new[] { ("Жесты", "gestures"), ("Горячие клавиши", "keys") })
                {
                    var tab = Descendants(help).OfType<RadioButton>().Single(button => Equals(button.Content, PaperDesk.Core.L.T(key)));
                    tab.IsChecked = true;
                    Capture(file, help);
                }
                help.Width = help.MinWidth;
                Capture("keys-small", help);
            }
            finally { help.Close(); }
            manager.Width = 950;
            manager.Height = 600;
            Capture("compact");
            manager.Width = manager.MinWidth;
            manager.Height = manager.MinHeight;
            Capture("small");
            var sections = (ScrollViewer)manager.FindName("SectionViewport");
            Require(sections.ScrollableHeight == 0 && ((FrameworkElement)manager.FindName("SettingsButton")).IsVisible,
                "The smallest supported layout must fit the navigation and settings.");
            Require(((FrameworkElement)manager.FindName("EditBody")).ActualHeight > 90,
                "A compact inspector needs at least three editable lines.");
            manager.Width = 950;
            manager.Height = 600;
            Click("ListViewButton");
            manager.UpdateLayout();
            PumpUntil(() => Descendants(cards).OfType<Image>().Any(i => i.Name == "Thumbnail" && i.Source != null),
                "The clip needs to load in the note list");
            Capture("list");
            cards.UnselectAll();
            Click("SelectButton");
            cards.SelectedItems.Add(cards.Items[0]);
            cards.SelectedItems.Add(cards.Items[1]);
            Capture("select");
            Click("SelectButton");
            Click("GridViewButton");
            search.Text = "qxx001";
            Capture("search");
            Require(cards.Items.Count == 0, "Empty results must not show stale cards.");
            Click("ClearSearchButton");
            Require(search.Text == "" && cards.Items.Count == 8, "Reset search must immediately restore all notes.");
            var sheet = new StickyWindow(desk, trip, animateOpening: false) { ShowActivated = false };
            try { sheet.Show(); Capture("sheet", (FrameworkElement)sheet.Content); }
            finally { sheet.CloseFromController(); }
            var image = new StickyWindow(desk, clip, animateOpening: false) { ShowActivated = false };
            try { image.Show(); Capture("clip", (FrameworkElement)image.Content); }
            finally { image.CloseFromController(); }
            var blank = new StickyWindow(desk, desk.CreateNote(), animateOpening: false) { ShowActivated = false };
            try
            {
                blank.Show();
                Capture("blank", (FrameworkElement)blank.Content);
                Require(((TextBlock)blank.FindName("TitlePlaceholder")).IsVisible &&
                    ((TextBlock)blank.FindName("BodyPlaceholder")).IsVisible, "A blank sticky must hint at both fields.");
            }
            finally { blank.CloseFromController(); }
            Console.WriteLine("PASS first run, notebook, clip, editor, themes, help, settings, compact grid, list, selection and search");
        }
        finally { manager.Close(); }
        return 0;

    }

    private static int WriteNotebookDemo(string folder, string image, bool english)
    {
        if (Directory.Exists(folder) || File.Exists(folder))
            throw new IOException("Samples require a new, empty destination.");
        var png = File.ReadAllBytes(image);
        Require(NoteImage.IsValid(png), "Expected a PNG within the note image limits.");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "settings.json"), Json.Write(new Settings
        {
            Theme = "notebook", Language = english ? "en" : "ru", ShowNotesAtStartup = true,
            WelcomePending = false, AutoStart = false, CheckForUpdates = false,
            Hotkey = "", SummonHotkey = "", ClipHotkey = ""
        }));
        using var desk = new DeskController(folder);
        var (project, trip, clip) = SeedFolders(desk, png, english);
        var store = desk.Store;
        store.SavePlacement(store.GetPlacement(trip) with { Font = "Caveat", FontSize = 23 });
        store.SavePlacement(store.GetPlacement(clip) with { BesideStack = true });
        Require(store.All().Count == 8 && store.ImageIds(clip).Count == 1 && store.AllStacks().Count(s => s.Project) == 4 &&
            desk.ProjectSheets(project).Count == 3 && !desk.Settings.CheckForUpdates && !desk.Settings.AutoStart,
            "The example must include the trip, clip and four folders without changing system preferences.");
        Console.WriteLine("PASS independent example profile with eight notes, four projects, no autorun and no global shortcuts");
        return 0;
    }

    private static (Guid Trip, Guid Clip) SeedNotebook(PaperDesk.Storage.NoteStore store, bool english, byte[] image)
    {
        var project = Guid.NewGuid();
        var trip = Add("План поездки", "Weekend trip",
            "- [x] Снять домик\n- [ ] Взять камеру\n- [ ] Купить перекус\n\nВстретимся у вокзала\nв восемь утра. #горы",
            "- [x] Book the cabin\n- [ ] Pack the camera\n- [ ] Grab snacks\n\nMeet at the station at eight. #alps",
            0, true, true);
        Add("По дороге", "On the road", "Кофе у реки.\nВечером заглянуть в книжный.", "Coffee by the river.\nStop by the bookshop later.", 4, true);
        store.SaveStack(new DesktopStack(project, english ? "Dolomites" : "Доломиты", 120, 120, 360, 396, trip));
        var clip = store.CreateClip(image, new Placement
            { Color = PaperPalette.Colors[11].Color, StackId = null, Visible = true, X = 550, Y = 130, Width = 310, Height = 374 });
        Add("В мастерскую", "For the studio", "Бумага для акварели\nТонкая кисть\nБелая гуашь", "Watercolor paper\nA fine brush\nWhite gouache", 1, true, loose: true);
        Add("Рецепт", "Pancakes", "2 яйца, 150 г муки, стакан молока. Добавить щепотку корицы.", "2 eggs, 150 g flour and a cup of milk. Add a pinch of cinnamon.", 2);
        Add("Суббота в городе", "Saturday in town", "Выставка в старом депо до 19:00. Вход со двора.", "Exhibition at the old depot until 7 pm. Enter from the courtyard.", 3);
        Add("Послушать", "To listen to", "Музыка для длинной дороги. Собрать летний плейлист.", "Songs for the long drive. Make a summer playlist.", 6);
        Add("Эскизы для новой обложки", "Sketches for the next cover", "Оставить больше воздуха над заголовком.", "Leave more space above the title.", 10);
        return (trip, clip);

        Guid Add(string title, string titleEn, string body, string bodyEn, int color, bool visible = false, bool favorite = false, bool loose = false)
        {
            var note = new Note { Title = english ? titleEn : title, Body = english ? bodyEn : body };
            store.Save(note);
            store.SavePlacement(new Placement
            {
                NoteId = note.Id, Color = PaperPalette.Colors[color].Color, Favorite = favorite, Visible = visible,
                StackId = visible && !loose ? project : null, Width = 360, Height = 396,
                X = loose ? 910 : 120, Y = loose ? 150 : 120
            });
            return note.Id;
        }
    }
}
