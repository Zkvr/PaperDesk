using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Data.Sqlite;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.ViewModels;
using PaperDesk.Desktop.Views;

static class UsabilityChecks
{
    public static int Run(string root)
    {
        var profile = Path.Combine(root, Guid.NewGuid().ToString("N"));
        using (var desk = new DeskController(profile))
        {
            var manager = new ManagerWindow(desk) { ShowActivated = false };
            manager.Show();
            try
            {
                var welcome = (FrameworkElement)manager.FindName("WelcomePanel");
                Require(welcome.IsVisible && desk.Store.All().Count == 0, "A fresh profile must show guidance before creating any notes.");
                Click((Button)manager.FindName("WelcomeExampleButton"));
                var example = desk.Store.All().Single().Note;
                Require(!welcome.IsVisible && !desk.Settings.WelcomePending && Checklist.Read(example.Body).Count == 3,
                    "The optional example must create one editable checklist and dismiss the welcome panel.");
                desk.ChangeState(example.Id, "trash", animateSticky: false);
                Require(desk.Store.Find(example.Id)?.Note.DeletedAt != null, "The sample must use the normal Trash flow.");
            }
            finally { manager.Close(); }
        }
        using (var reopened = new DeskController(profile))
            Require(!reopened.Settings.WelcomePending, "Reopening the profile must keep the welcome panel dismissed.");
        var legacy = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(legacy, "profiles"));
        using (var desk = new DeskController(legacy))
            Require(!desk.Settings.WelcomePending, "Existing profiles must skip first-run guidance.");
        Console.WriteLine("PASS first-run sample is opt-in, removable, and never reappears on the same profile");

        using (var desk = new DeskController(Path.Combine(root, Guid.NewGuid().ToString("N"))))
        {
            var ordinary = new Note { Title = "Alpha", Body = "first result text" };
            var favorite = new Note { Title = "Zulu", Body = "second result text" };
            desk.Store.Save(ordinary);
            desk.Store.Save(favorite);
            desk.Store.SavePlacement(new Placement { NoteId = favorite.Id, Favorite = true, StackId = null, FontSize = 24 });
            var manager = new ManagerWindow(desk) { ShowActivated = false };
            manager.Show();
            try
            {
                var cards = (ListBox)manager.FindName("Cards");
                var sort = (ComboBox)manager.FindName("SortBox");
                sort.SelectedIndex = 1;
                Require(((NoteCard)cards.Items[0]).Id == favorite.Id, "Favorites must stay on top when sorting by title.");
                var search = (TextBox)manager.FindName("SearchBox");
                search.Text = "second result text";
                search.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(search), 0, Key.Enter)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                Require(cards.SelectedItem is NoteCard result && result.Id == favorite.Id,
                    "Enter in search must open its first matching note.");
                var body = (NoteBodyEditor)manager.FindName("EditBody");
                Require(body.FontSize == 24 && body.Text == favorite.Body, "The manager must use the note's saved typography.");
                desk.Store.SaveText(favorite.Id, null, "Fresh text", favorite.Title, favorite.Body);
                search.Text = "Fresh text";
                Require(cards.Items.Count == 1 && ((NoteCard)cards.Items[0]).Id == favorite.Id,
                    "Search must include edits before the deferred refresh.");
                Click((Button)manager.FindName("NewNoteButton"));
                Require(search.Text == "" && cards.SelectedItem is NoteCard created &&
                    created.Id != favorite.Id && created.Id != ordinary.Id && desk.Store.Find(created.Id) != null,
                    "Creating a note while searching must clear the filter and select the new note.");

                var group = desk.CreateStack("Synthetic stack");
                desk.AssignStack([favorite.Id], group);
                desk.ExtractFromStack([ordinary.Id, favorite.Id]);
                Require(desk.Store.GetPlacement(favorite.Id) is { Visible: true, StackId: null } &&
                    !desk.Store.GetPlacement(ordinary.Id).Visible,
                    "Bulk extraction must remove stacked notes and leave already separate notes in place.");
            }
            finally { manager.Close(); }
        }
        Console.WriteLine("PASS keyboard search, pinned favorites, saved typography and bulk stack extraction");
        CheckWriteRecovery(root);
        CheckStackBackup(root);
        return 0;
    }

    private static void CheckStackBackup(string root)
    {
        using var desk = new DeskController(Path.Combine(root, Guid.NewGuid().ToString("N")));
        var id = desk.CreateStack("First");
        desk.Store.Save(new Note { Body = "Backup fixture" });
        var now = DateTimeOffset.UtcNow;
        desk.QueueBackup(now).GetAwaiter().GetResult();
        desk.RenameStack(id, "Second");
        desk.QueueBackup(now.AddMinutes(59)).GetAwaiter().GetResult();
        Require(Directory.GetFiles(desk.BackupFolder, "*.json").Length == 1, "Respect the hourly interval.");
        desk.QueueBackup(now.AddHours(1)).GetAwaiter().GetResult();
        desk.QueueBackup(now.AddHours(2)).GetAwaiter().GetResult();
        var files = Directory.GetFiles(desk.BackupFolder, "*.json").Order(StringComparer.Ordinal).ToArray();
        Require(files.Length == 2 && Json.Read<Backup>(File.ReadAllText(files[1])).Stacks!.Single(s => s.Id == id).Name == "Second",
            "A stack-only edit must reach the next automatic backup exactly once.");
        Console.WriteLine("PASS backup notices a stack-only edit and retries after the hourly limit");
    }

    private static void CheckWriteRecovery(string root)
    {
        var profile = Path.Combine(root, Guid.NewGuid().ToString("N"));
        using var desk = new DeskController(profile);
        var note = new Note { Title = "Title", Body = "Persisted" };
        desk.Store.Save(note);
        using var connection = new SqliteConnection("Data Source=" + Path.Combine(profile, "profiles", "local", "notes.db"));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TRIGGER test_write_failure BEFORE UPDATE ON notes BEGIN SELECT RAISE(ABORT, 'fixture'); END;";
        command.ExecuteNonQuery();
        desk.SaveEditorText(desk.Store, note.Id, null, "Unsaved", note.Title, note.Body);
        desk.SaveEditorText(desk.Store, note.Id, null, "Latest", note.Title, "Unsaved");
        Require(desk.HasUnsavedEdits && desk.UnsavedDraft(desk.Store, note.Id)?.Body == "Latest" &&
            desk.Store.Find(note.Id)?.Note.Body == "Persisted", "Keep the latest unsaved body after a failed transaction.");
        command.CommandText = "DROP TRIGGER test_write_failure";
        command.ExecuteNonQuery();
        var recovery = Application.Current.Windows.OfType<UnsavedNoteWindow>().Single();
        var panel = (DockPanel)recovery.Content;
        Click(panel.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().Last());
        Require(!desk.HasUnsavedEdits && desk.Store.Find(note.Id)?.Note.Body == "Latest", "Retry persists the draft and clears its warning.");
        Console.WriteLine("PASS SQLite write failure keeps a recoverable draft and retry persists the latest text");

        desk.Store.SavePlacement(new Placement { NoteId = note.Id, Visible = true });
        var warnings = 0;
        desk.ShowWarning = _ => warnings++;
        command.CommandText = """
            CREATE TRIGGER reject_text BEFORE UPDATE ON notes BEGIN SELECT RAISE(ABORT,'text'); END;
            CREATE TRIGGER reject_hide BEFORE INSERT ON placements BEGIN SELECT RAISE(ABORT,'placement'); END;
            """;
        command.ExecuteNonQuery();
        desk.SaveEditorText(desk.Store, note.Id, null, "Left", note.Title, "Latest");
        desk.SaveEditorText(desk.Store, note.Id, null, "Right", note.Title, "Latest");
        desk.SaveEditorText(desk.Store, note.Id, null, "Left 2", note.Title, "Left");
        desk.HideSticky(note.Id);
        desk.CloseStack(Guid.Empty);
        var drafts = Application.Current.Windows.OfType<UnsavedNoteWindow>().OrderBy(w => w.Draft.Body).ToArray();
        Require(!desk.TryEndSession() && warnings == 2 && desk.Store.GetPlacement(note.Id).Visible &&
            drafts.Select(w => w.Draft.Body).SequenceEqual(new[] { "Left 2", "Right" }),
            "Concurrent edits and visibility must survive failed hide and stack close");
        command.CommandText = "DROP TRIGGER reject_text; DROP TRIGGER reject_hide;";
        command.ExecuteNonQuery();
        foreach (var window in drafts)
            Click(((DockPanel)window.Content).Children.OfType<WrapPanel>().Single().Children.OfType<Button>().Last());
        Require(!desk.HasUnsavedEdits && desk.Store.Find(note.Id)?.Note.Body == "Right" &&
            Json.Read<Backup>(desk.Store.Export()).RecoveryVersions.Any(n => n.Id == note.Id && n.Body == "Left 2"),
            "Retry must retain both independently edited versions");
        desk.CloseStack(Guid.Empty);
        Require(!desk.Store.GetPlacement(note.Id).Visible && desk.TryEndSession(), "Stack close and session exit must succeed after storage recovers");
        Console.WriteLine("PASS concurrent drafts, failed hide and stack close, independent retries and recovery history");
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
