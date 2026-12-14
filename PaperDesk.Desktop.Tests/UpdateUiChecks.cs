using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;
using PaperDesk.Storage;

static partial class UiChecks
{
    private sealed class SyntheticFeed : IReleaseFeed
    {
        internal int Calls;
        internal string? FileName;
        internal Exception? Error;
        internal bool Pause, Current;
        internal static readonly byte[] Bytes = "Synthetic ZIP, never executed"u8.ToArray();
        public Task<ReleaseUpdate?> FindAsync(string currentVersion, bool installed, CancellationToken token)
        {
            Calls++;
            if (Error != null) return Task.FromException<ReleaseUpdate?>(Error);
            return Task.FromResult<ReleaseUpdate?>(Current ? null :
                new ReleaseUpdate("v1.0.1", installed, Bytes.Length, Convert.ToHexString(SHA256.HashData(Bytes)))
                { Notes = "This release only exists in a test.\n• Sample change to a project folder.\n• Sample change to a screen clip." });
        }

        public async Task<string> DownloadAsync(ReleaseUpdate update, string folder, IProgress<int>? progress, CancellationToken token)
        {
            FileName = Path.Combine(folder, update.AssetName);
            progress?.Report(42);
            if (Pause) await Task.Delay(TimeSpan.FromSeconds(15), token);
            await File.WriteAllBytesAsync(FileName, Bytes, token);
            progress?.Report(100);
            return FileName;
        }
    }

    private static int CheckUpdateUi(string output)
    {
        var root = Directory.CreateDirectory(Path.Combine(output, "profile-" + Guid.NewGuid().ToString("N"))).FullName;
        var settings = Path.Combine(root, "settings.json");
        File.WriteAllText(settings, Json.Write(new Settings { Theme = "notebook", Language = "en", Animations = false,
            Hotkey = "", SummonHotkey = "", ClipHotkey = "" }));
        var feed = new SyntheticFeed();
        using (var desk = new DeskController(root, feed, false))
        {
            var service = desk.Updates;
            var announcements = 0;
            service.Notification += _ => announcements++;
            desk.SetQuietArea(new(default, true));
            Wait(service.TickAsync(DateTimeOffset.UtcNow));
            Require(feed.Calls == 0, "Fullscreen sessions must postpone automatic requests.");
            desk.SetQuietArea(default);
            Wait(service.TickAsync(DateTimeOffset.UtcNow));
            Wait(service.TickAsync(DateTimeOffset.UtcNow.AddHours(1)));
            Require(feed.Calls == 1 && announcements == 1, "An unattended session should announce a version only once.");
            Wait(service.TickAsync(DateTimeOffset.UtcNow.AddDays(2)));
            Require(feed.Calls == 2 && announcements == 1, "A new day may recheck but cannot nag about the same version.");
            desk.ShowManager();
            var manager = Application.Current.Windows.OfType<ManagerWindow>().Single();
            manager.StopMotion();
            Require(manager.UpdateButton.IsVisible, "A release discovered in tray mode must be visible the next time the manager opens.");
            manager.UpdateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var panel = Application.Current.Windows.OfType<SettingsWindow>().Single();
            panel.UpdateLayout();
            void Capture(string name)
            {
                panel.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                panel.UpdateLayout();
                SaveSized(panel, Path.Combine(output, name + ".png"));
            }
            Capture("available");
            T Find<T>(string id) where T : FrameworkElement => Descendants(panel).OfType<T>().Single(c => AutomationProperties.GetAutomationId(c) == id);
            void Click(string id) => Find<Button>(id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var status = Find<TextBlock>("UpdateStatus");
            Require(Find<TextBlock>("CurrentVersion").Text.Contains(ReleaseUpdates.CurrentVersion) &&
                Find<TextBlock>("ReleaseNotes").Text.Contains("test") && status.Text.Contains("1.0.1"),
                "Both versions and signed notes should be visible before downloading.");
            Find<CheckBox>("AutoUpdates").IsChecked = false;
            Click("SaveSettings");
            Wait(service.TickAsync(DateTimeOffset.UtcNow.AddDays(3)));
            Require(feed.Calls == 2 && !Json.Read<Settings>(File.ReadAllText(settings)).CheckForUpdates,
                "Opting out stops scheduled checks and persists.");
            feed.Error = new HttpRequestException("offline");
            Click("CheckUpdates");
            Capture("offline");
            Require(service.Issue == UpdateIssue.Network && !manager.UpdateButton.IsVisible, "Offline manual checks are recoverable.");
            feed.Error = new InvalidDataException("wrong key");
            Click("CheckUpdates");
            Capture("invalid");
            Require(service.Issue == UpdateIssue.Verification && service.Available == null, "Rejected metadata cannot enable the download.");
            feed.Error = null;
            feed.Current = true;
            Click("CheckUpdates");
            Capture("current");
            Require(service.Phase == UpdatePhase.Current, "The latest version needs an unambiguous status.");
            Require(Find<TextBlock>("ChangesTitle").Text.Contains(ReleaseUpdates.CurrentVersion) &&
                Find<TextBlock>("ReleaseNotes").Text.Any(char.IsAsciiLetter) && !Find<TextBlock>("ReleaseNotes").Text.Contains("This release only exists in a test."),
                "Show the installed version's offline notes after a check returns current.");
            feed.Current = false;
            Click("CheckUpdates");
            feed.Pause = true;
            Click("UpdateAction");
            PumpUntil(() => service.Progress == 42, "Download progress must reach the settings panel.");
            Capture("progress");
            Click("CancelUpdate");
            PumpUntil(() => !service.Busy, "Cancellation should always leave the panel usable.");
            Require(service.Phase == UpdatePhase.Available && service.Issue == UpdateIssue.Canceled, "A canceled download can be retried.");
            feed.Pause = false;
            Click("UpdateAction");
            PumpUntil(() => service.Phase == UpdatePhase.Ready, "The user must see a distinct handoff step.");
            Capture("ready");
            Find<CheckBox>("AutoUpdates").IsChecked = true;
            Click("UpdateAction");
            Require(service.Phase == UpdatePhase.Ready, "Unsaved settings must block installation.");
            Find<CheckBox>("AutoUpdates").IsChecked = false;
            Require(File.Exists(feed.FileName), "The ready package remains available while the application is open.");
            panel.Close();
            desk.ShowUpdates();
            panel = Application.Current.Windows.OfType<SettingsWindow>().Single();
            Capture("reopened");
            Require(Find<Button>("UpdateAction").IsVisible && service.Phase == UpdatePhase.Ready, "Reopening settings must retain the ready download.");
            File.WriteAllBytes(feed.FileName!, new byte[SyntheticFeed.Bytes.Length]);
            Click("UpdateAction");
            PumpUntil(() => service.Phase == UpdatePhase.Idle, "A replaced package must be refused before handoff.");
            Require(service.Issue == UpdateIssue.Verification && !File.Exists(feed.FileName), "Discard the replaced package and stay running.");
            panel.Close();
            manager.Close();
            Console.WriteLine("PASS daily background check, quiet deferral, deduplication, manual check, local opt-out, errors, cancel, retry and refusal after tampering");

            var group = SeedFolders(desk, Landscape(600, 400));
            desk.Store.Save(desk.Store.Find(group.Trip)!.Note with { Body = "Last input ✓" });
            var point = ProfileBackups.BeforeUpdate(desk.Store, desk.DataRoot, desk.BackupFolder, desk.Settings);
            var file = Directory.GetFiles(point, "notes.db", SearchOption.AllDirectories).Single();
            using var restored = new NoteStore(file);
            Require(restored.Find(group.Trip)!.Note.Body == "Last input ✓" && restored.GetStack(group.Folder)!.Project &&
                restored.ImageIds(group.Clip).Count == 1 && !Json.Read<Settings>(File.ReadAllText(Path.Combine(point, "settings.json"))).CheckForUpdates,
                "A pre-update snapshot preserves the live WAL, settings, project and pixels.");
            Console.WriteLine("PASS independent SQLite snapshot including WAL, metadata, project, attachment and settings");
        }
        using (var again = new DeskController(root, feed, true))
        {
            Require(again.Updates.LastCheck != default && !again.Settings.CheckForUpdates && again.Updates.Available == null,
                "Only history may be trusted after a restart. Available bytes must be reauthenticated.");
            again.UpdateSettings(again.Settings with { Language = "ru", Theme = "ink" });
            Wait(again.Updates.CheckAsync());
            again.ShowUpdates();
            var panel = Application.Current.Windows.OfType<SettingsWindow>().Single();
            panel.UpdateLayout();
            SaveSized(panel, Path.Combine(output, "installer-ru.png"));
            var launch = UpdateCenter.BuildLaunch(again.Updates.Available!, "C:\\Fixture\\setup.exe", "C:\\App Folder", root);
            Require(launch.ArgumentList.SequenceEqual(new[] { "/DIR=C:\\App Folder", "/PaperDeskData=" + root }),
                "An installer must retain both destination and data without quoting ambiguities.");
            feed.Current = true;
            Wait(again.Updates.CheckAsync());
            panel.UpdateLayout();
            SaveSized(panel, Path.Combine(output, "current-ru.png"));
            Require(Descendants(panel).OfType<TextBlock>().Any(x => AutomationProperties.GetAutomationId(x) == "ReleaseNotes" && x.Text.Any(c => c is >= 'А' and <= 'я')) &&
                Descendants(panel).OfType<TextBlock>().Any(x => x.Text.Contains("Новое в PaperDesk")),
                "Use the Russian changelog with the Russian settings pane.");
            panel.Close();
        }
        Console.WriteLine("PASS history and setup handoff, installed and portable settings");
        return 0;

        static void Wait(Task task)
        {
            PumpUntil(() => task.IsCompleted, "Update operation timed out.");
            task.GetAwaiter().GetResult();
        }
    }
}
