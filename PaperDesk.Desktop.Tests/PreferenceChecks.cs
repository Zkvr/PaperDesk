using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using PaperDesk.Core;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Views;
using PaperDesk.Desktop.Win32Interop;

static partial class UiChecks
{
    private static int CheckPreferences(string folder)
    {
        Directory.CreateDirectory(folder);
        var profile = Path.Combine(folder, "synthetic-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(profile, "settings.json");
        using (var desk = new DeskController(profile))
        {
            Require(desk.Settings.Theme == "system" && ThemePalette.Current == ThemePalette.ForWindows(WindowsTheme.IsDark),
                "A new profile must follow the Windows app palette.");
            Require(ThemePalette.ForWindows(true).Id == "ink" && ThemePalette.ForWindows(false).Id == "notebook", "Day and night.");
            desk.ShowManager();
            var manager = Application.Current.Windows.OfType<ManagerWindow>().Single();
            manager.StopMotion();
            var note = new Note { Title = "Тетрадь  /  A field journal", Body = "One ✓  Два" };
            desk.Store.Save(note);
            desk.Store.SavePlacement(new Placement { NoteId = note.Id, StackId = null, Visible = true });
            desk.ShowSticky(note.Id);
            var sheet = Application.Current.Windows.OfType<StickyWindow>().Single();
            desk.ShowSettings();
            var panel = Application.Current.Windows.OfType<SettingsWindow>().Single();
            void Settle()
            {
                panel.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                panel.UpdateLayout();
            }
            T Element<T>(string id) where T : FrameworkElement => Descendants(panel).OfType<T>()
                .Single(c => AutomationProperties.GetAutomationId(c) == id);
            void SelectLanguage(string language)
            {
                Settle();
                var languageBox = Element<ComboBox>("InterfaceLanguage");
                languageBox.SelectedItem = languageBox.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, language));
                Element<Button>("SaveSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle();
                Require(desk.Settings.Language == language && Json.Read<Settings>(File.ReadAllText(file)).Language == language,
                    "Language must persist through the settings UI.");
                Require(sheet.TitleBox.Text == note.Title && sheet.BodyBox.Text == note.Body,
                    "A language change must not touch the user's note.");
            }
            SelectLanguage("en");
            Require(manager.Title == "PaperDesk — notes" && sheet.Title == PaperDesk.Core.L.T("Листик PaperDesk") &&
                panel.Title == PaperDesk.Core.L.T("Параметры") && !PaperDesk.Core.L.IsRussian && AutomationProperties.GetName(manager.NewNoteButton) == "New note",
                "Switch manager, sticky, accessibility and settings text live.");
            SaveSized(panel, Path.Combine(folder, "settings-en.png"));
            var over = Descendants(panel).OfType<RadioButton>().Single(b => Equals(b.Content, "Over other apps"));
            over.IsChecked = true;
            Settle();
            var hide = Element<TextBox>("HideForApps");
            var keep = Element<TextBox>("KeepVisibleApps");
            hide.Text = "render.exe, game.EXE";
            keep.Text = "game";
            Element<Button>("SaveSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(desk.Settings.HideForApps.Length == 0, "Contradictory rules must not be written.");
            keep.Text = "reader";
            Element<Button>("SaveSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(desk.Settings.HideForApps.SequenceEqual(["render", "game"]) && desk.Settings.KeepVisibleApps.Single() == "reader",
                "Normalized app rules must be saved.");
            Settle();
            SaveSized(panel, Path.Combine(folder, "workspace-en.png"));
            Descendants(panel).OfType<RadioButton>().Single(b => Equals(b.Content, PaperDesk.Core.L.T("Оформление"))).IsChecked = true;
            SelectLanguage("ru");
            Require(PaperDesk.Core.L.IsRussian && manager.Title == "PaperDesk — заметки" && panel.Title == "Параметры" && sheet.Title == "Листик PaperDesk",
                "English to Russian without an application restart.");
            SaveSized(panel, Path.Combine(folder, "settings-ru.png"));
            SelectLanguage("system");
            Require(PaperDesk.Core.L.IsRussian, "The fixture uses the Russian Windows locale.");
            SelectLanguage("en");
            desk.SetTheme("ocean");
            panel.Close();
            manager.Close();
        }
        using (var reopened = new DeskController(profile))
        {
            Require(!PaperDesk.Core.L.IsRussian && reopened.Settings.Theme == "ocean" && ThemePalette.Current.Id == "ocean" &&
                reopened.Settings.KeepVisibleApps.Single() == "reader", "Language, explicit theme and rules after reopening.");
            reopened.SetTheme("system");
            Require(ThemePalette.Current == ThemePalette.ForWindows(WindowsTheme.IsDark), "Return to Windows theme.");
            Console.WriteLine("PASS first-run Windows theme, live RU/EN/system, note contents, labels, rule conflicts, saved preferences");
        }
        return 0;
    }
}
