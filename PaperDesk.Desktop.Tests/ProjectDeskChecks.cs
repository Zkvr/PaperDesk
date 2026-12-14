using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;
using PaperDesk.Storage;

static partial class UiChecks
{
    internal static (Guid Folder, Guid Trip, Guid Clip) SeedFolders(DeskController desk, byte[] png, bool english = true)
    {
        var (trip, clip) = SeedNotebook(desk.Store, english, png);
        var project = desk.Store.GetPlacement(trip).StackId!.Value;
        var road = desk.Store.All().Single(row => row.Note.Title == (english ? "On the road" : "По дороге")).Note.Id;
        desk.Store.SavePlacements([desk.Store.GetPlacement(clip) with { StackId = project }],
            desk.Stack(project) with { Project = true, SheetOrder = [trip, clip, road] });
        (string, string)[] folders = english
            ? [("Album cover", "Sketches for the next cover"), ("Kitchen", "Pancakes"), ("Studio", "Saturday in town")]
            : [("Обложка", "Эскизы для новой обложки"), ("Кухня", "Рецепт"), ("Мастерская", "Суббота в городе")];
        foreach (var (name, title) in folders)
        {
            var id = desk.CreateStack(name);
            var sheet = desk.Store.All().Single(row => row.Note.Title == title).Note.Id;
            desk.Store.SavePlacements([desk.Store.GetPlacement(sheet) with { StackId = id }],
                desk.Stack(id) with { Project = true, ActiveNoteId = sheet });
        }
        return (project, trip, clip);
    }

    private static int CheckProjectDesk(string output)
    {
        var profile = Directory.CreateDirectory(Path.Combine(output, "profile-" + Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(profile, "settings.json"), Json.Write(new Settings
        {
            Animations = false, Theme = "notebook", Language = "en", NativeEditor = true,
            Hotkey = "", SummonHotkey = "", ClipHotkey = ""
        }));
        Guid project, fresh, captured, loose;
        var image = Landscape(960, 600);
        using (var desk = new DeskController(profile))
        {
            desk.Start();
            var manager = new ManagerWindow(desk) { Width = 1220, Height = 800, ShowActivated = false };
            try
            {
                manager.Show();
                // Keyboard and UI Automation change the selected radio button
                // without necessarily raising a mouse click.
                manager.ProjectSection.IsChecked = true;
                Require(manager.ProjectRoom.IsVisible && !manager.Board.IsVisible && manager.FileButton.IsVisible,
                    "Selection must open Projects and keep File available.");
                manager.AllNotesSection.IsChecked = true;
                Require(!manager.ProjectRoom.IsVisible && manager.Board.IsVisible, "Selection must restore All notes.");
                manager.OpenProjects();
                var room = manager.ProjectRoom;
                void Capture(string name)
                {
                    manager.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    manager.UpdateLayout();
                    if (name is "shelf" or "russian" or "working")
                        PumpUntil(() => Descendants(room).OfType<Image>().Any(i => i.Name == "Thumbnail" && i.Source != null) &&
                            Descendants(room).OfType<Image>().Any(i => i.Name == "Print" && i.Source != null), "The clip and its cover must load real images.");
                    SaveSized(manager.RootFrame, Path.Combine(output, name + ".png"));
                }
                Capture("empty");
                Require(room.Blank.IsVisible && room.Start.IsVisible && !room.Details.IsVisible, "A fresh desk needs a project invitation.");
                var data = SeedFolders(desk, image);
                project = data.Folder;
                desk.ShowStack(project);
                manager.OpenProjects(project);
                Capture("shelf");
                Require(room.Folders.Items.Count == 4 && room.Sheets.Items.Count == 3 && room.Score.Text == "1 of 3 done" &&
                    room.TaskTitle.Text == "Pack the camera", "Folders, progress and next task should be based on the actual sheets.");
                manager.SearchBox.Text = "pancakes";
                Require(room.Folders.Items.Count == 1 && room.ProjectTitle.Text == "Kitchen", "Project search also finds sheet contents.");
                manager.SearchBox.Clear();
                room.Select(project);
                desk.UpdateSettings(desk.Settings with { Language = "ru", Theme = "ink" });
                Capture("russian");
                Require(room.Score.Text == "Готово 1 из 3", "Project strings change with the rest of the UI.");
                manager.Width = 800; manager.Height = 460;
                Capture("small");
                manager.Width = 1220; manager.Height = 800;
                desk.UpdateSettings(desk.Settings with { Language = "en", Theme = "notebook" });
                Console.WriteLine("PASS empty state, real covers, project search, checklist progress, themes, languages and narrow layout");
                var unrelated = Live().Single(w => w.StackId == null);
                loose = unrelated.NoteId;
                unrelated.SetInteraction(SheetInteraction.Read);
                var baseline = desk.Store.AllPlacements().ToDictionary(p => p.Key, p => p.Value.Visible);
                var initial = desk.ProjectSheets(project).Select(n => n.Id).ToArray();
                room.ArrangeSheets.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(desk.FocusedProjectId == project && manager.WindowState == WindowState.Minimized,
                    "Spread out must enter the project directly.");
                Require(!unrelated.IsVisible && Live().Length == 3 && Live().Count(w => w.StackId == project) == 1 &&
                    desk.Store.GetPlacement(data.Clip).BesideStack, "A spread must retain the anchor and preserve membership.");
                Require(baseline.All(kv => desk.Store.GetPlacement(kv.Key).Visible == kv.Value), "Focus cannot modify ordinary visibility.");
                desk.GatherProject(project);
                Require(Live().Length == 1 && desk.StackNotes(project).Select(n => n.Id).SequenceEqual(initial), "Gather must restore order.");
                desk.PlaceBeside(data.Clip, true);
                Require(Live().Length == 2 && desk.Store.GetPlacement(data.Clip).BesideStack, "A single clip can sit alongside its notes.");
                desk.PlaceBeside(data.Clip, false);
                Require(Live().Single().NoteId == data.Clip, "Returning a sheet brings it to the front.");
                desk.MoveProjectSheet(project, data.Clip, -1);
                Require(desk.ProjectSheets(project)[0].Id == data.Clip, "Reordering changes reading order.");
                desk.NewNote();
                fresh = Live().Single().NoteId;
                captured = desk.PlaceClip(image, new Rect(610, 120, 326, 310));
                Require(desk.Store.GetPlacement(fresh).StackId == project && desk.Store.GetPlacement(captured).StackId == project &&
                    desk.Store.GetPlacement(captured).BesideStack && Live().Length == 2, "New sheets and captures belong to the active project.");
                manager.WindowState = WindowState.Normal;
                Capture("working");
                manager.ReturnDesk.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(desk.FocusedProjectId == null && unrelated.IsVisible && unrelated.Interaction == SheetInteraction.Read &&
                    Live().Length == 2 && !desk.Store.GetPlacement(fresh).Visible && !desk.Store.GetPlacement(captured).Visible,
                    "Returning restores normal visibility and interaction modes, leaving new material in the folder.");
                Console.WriteLine("PASS spread, gather, place beside, reorder, capture, create and restore the previous desk");
                Dispatcher.CurrentDispatcher.BeginInvoke(() =>
                {
                    var dialog = Application.Current.Windows.OfType<ProjectSourceDialog>().Single(w => w.IsVisible);
                    var name = Descendants(dialog).OfType<TextBox>().First();
                    name.Text = "Source optional";
                    var button = Descendants(dialog).OfType<Button>().Single(b => b.IsDefault);
                    Require(button.IsEnabled, "An empty source should be accepted.");
                    button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }, DispatcherPriority.ContextIdle);
                room.MakeProject.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var other = desk.Store.AllStacks().Single(s => s.Name == "Source optional").Id;
                Require(room.ProjectTitle.Text == "Source optional", "A new project is immediately selected.");
                Dispatcher.CurrentDispatcher.BeginInvoke(() =>
                {
                    var dialog = Application.Current.Windows.OfType<ProjectPicker>().Single(w => w.IsVisible);
                    var search = Descendants(dialog).OfType<TextBox>().Single();
                    search.Text = "To listen to";
                    dialog.UpdateLayout();
                    var check = Descendants(dialog).OfType<CheckBox>().Single();
                    check.IsChecked = true;
                    search.Clear();
                    dialog.UpdateLayout();
                    SaveSized((FrameworkElement)dialog.Content, Path.Combine(output, "picker.png"));
                    var button = Descendants(dialog).OfType<Button>().Single(b => b.IsDefault);
                    Require(button.IsEnabled, "Thumbnails and desktop notes can be brought into a folder.");
                    button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }, DispatcherPriority.ContextIdle);
                room.Bring.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(desk.ProjectSheets(other).Count == 2, "The picker must keep selected rows through filtering.");
                desk.RemoveFromProject(other, desk.ProjectSheets(other).Single(n => n.Title == "To listen to").Id);
                Console.WriteLine("PASS create without document, picker filter and single assignment");

                desk.FocusProject(other);
                Require(Live().Single().StackId == other, "A source is optional.");
                desk.FocusProject(project);
                Require(Live().Length == 2 && Live().Any(w => w.NoteId == captured), "Reopening a project restores its saved arrangement.");
                desk.HideSticky(captured);
                Require(Live().All(w => w.NoteId != captured), "Manual close must not be undone by the focus view.");
                desk.ShowSticky(captured);
                Live().Single(w => w.NoteId == captured).Close();
                desk.SummonNotes();
                Require(Live().All(w => w.NoteId != captured), "Closing the window itself must leave a project clip closed.");
                desk.LeaveProject();
                desk.RemoveFromProject(project, fresh);
                Require(desk.Store.GetPlacement(fresh).StackId == null && desk.Store.Find(fresh)?.Note.DeletedAt == null,
                    "Removing from a project must keep the original note.");
                desk.MarkAsProject(other, false);
                Require(!DeskController.IsProject(desk.Stack(other)) && desk.ProjectSheets(other).Count == 1, "A project can return to a plain stack.");
                using var restored = new NoteStore(Path.Combine(profile, "restored.db"));
                restored.Import(desk.Store.Export());
                Require(restored.GetStack(project)?.Project == true && restored.GetPlacement(captured).BesideStack &&
                    restored.ImageIds(captured).Count == 1, "Backup preserves the folder, arrangement and clip.");
                restored.Import(desk.Store.Export());
                var copies = restored.AllStacks().Where(s => s.Name == "Dolomites").ToArray();
                Require(copies.Length == 2 && copies.All(s => restored.AllPlacements().Values.Any(p => p.StackId == s.Id && p.BesideStack)),
                    "Backup collisions must reconnect each copy to its own project.");
                Console.WriteLine("PASS optional source, switching projects, closing, conversion and repeated backup restore");
            }
            finally { manager.Close(); }
        }
        using var again = new DeskController(profile);
        again.Start();
        Require(again.FocusedProjectId == null && again.Store.GetPlacement(captured).BesideStack && Live().Any(w => w.NoteId == loose),
            "The layout must persist without silently entering focus on restart.");
        Console.WriteLine("PASS persisted arrangement after restart");
        return 0;

        static StickyWindow[] Live() => Application.Current.Windows.OfType<StickyWindow>().Where(w => w.IsVisible).ToArray();
    }
}
