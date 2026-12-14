using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.Win32Interop;

namespace PaperDesk.Desktop.Views;

internal sealed class SettingsWindow : UtilityWindow
{
    private readonly DeskController desk;
    private TextBlock message = Secondary("");

    internal SettingsWindow(DeskController controller) : base(L.T("Параметры"), null, 824, 594)
    {
        desk = controller;
        Build();
    }

    internal void ShowUpdates() => SelectSection(4);

    private void Build()
    {
        Body.Children.Clear();
        RefreshHeading(L.T("Параметры"));
        message = Secondary("");
        var settings = desk.Settings;
        var appearance = Section(L.T("Оформление"));
        var languageBar = new DockPanel { Margin = new Thickness(0, 0, 2, 8) };
        var language = new ComboBox { Width = 173, HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetAutomationId(language, "InterfaceLanguage");
        AutomationProperties.SetName(language, L.T("Язык интерфейса"));
        foreach (var (id, label) in new[] { ("system", L.T("Как в Windows")), ("ru", "Русский"), ("en", "English") })
        {
            var item = new ComboBoxItem { Content = label, Tag = id };
            language.Items.Add(item);
            if (settings.Language == id) language.SelectedItem = item;
        }
        if (language.SelectedItem == null) language.SelectedIndex = 0;
        DockPanel.SetDock(language, Dock.Right);
        languageBar.Children.Add(language);
        languageBar.Children.Add(new TextBlock
        {
            Text = L.T("Язык интерфейса"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 9, 0)
        });
        appearance.Children.Add(languageBar);
        appearance.Children.Add(ThemeChoices());
        Group(appearance, L.T("Листики на рабочем столе"));
        var animations = Option(appearance, L.T("Анимации листиков"), settings.Animations);
        var snap = Option(appearance, L.T("Привязывать листики к соседним краям"), settings.SnapNotes);

        var behavior = Section(L.T("Поведение"));
        var stacks = Option(behavior, L.T("Показывать листики стопками"), settings.StackedNotes);
        var desktop = Option(behavior, L.T("Слой рабочего стола (экспериментальный)"), settings.DesktopLayer);
        desktop.ToolTip = L.T("Если Explorer не поддерживает слой рабочего стола, используются обычные окна.");
        var editor = Option(behavior, L.T("Лёгкий редактор (после перезапуска)"), settings.NativeEditor);
        editor.ToolTip = L.T("Открывать заметки во встроенном редакторе Windows без WebView2.");
        Group(behavior, L.T("Запуск Windows"));
        var startup = Option(behavior, L.T("Запускать при входе в Windows"), settings.AutoStart);
        var tray = Option(behavior, L.T("При автозапуске открывать только трей"), settings.StartInTray);
        tray.Margin = new Thickness(20, 5, 0, 6);
        tray.IsEnabled = settings.AutoStart;
        startup.Checked += (_, _) => tray.IsEnabled = true;
        startup.Unchecked += (_, _) => tray.IsEnabled = false;
        var notes = Option(behavior, L.T("При запуске показывать открытые листики"), settings.ShowNotesAtStartup);

        var workspace = Section(L.T("Поверх окон"));
        var pin = Option(workspace, L.T("Закреплять лист при переносе на другое приложение"), settings.PinOverApps);
        var fullscreen = Option(workspace, L.T("Скрывать листики в полноэкранном режиме"), settings.HideInFullScreen);
        AutomationProperties.SetAutomationId(fullscreen, "QuietFullScreen");
        workspace.Children.Add(Secondary(L.T("Листики вернутся, когда вы выйдете из игры, видео или презентации.")));
        Group(workspace, L.T("Исключения"));
        workspace.Children.Add(Secondary(L.T("Укажите имена программ через запятую, например game.exe, player.exe. Исключения действуют и при выключенной автоматике.")));
        var hide = Field(workspace, L.T("Всегда скрывать"), string.Join(", ", (settings.HideForApps ?? []).Select(name => name + ".exe")));
        var show = Field(workspace, L.T("Всегда показывать"), string.Join(", ", (settings.KeepVisibleApps ?? []).Select(name => name + ".exe")));
        AutomationProperties.SetAutomationId(hide, "HideForApps");
        AutomationProperties.SetAutomationId(show, "KeepVisibleApps");

        var keys = Section(L.T("Горячие клавиши"));
        var shortcut = Field(keys, L.T("Новый листик"), settings.Hotkey);
        var summon = Field(keys, L.T("Вызвать заметки поверх окон"), settings.SummonHotkey);
        var clip = Field(keys, L.T("Вырезать фрагмент"), settings.ClipHotkey);
        keys.Children.Add(Secondary(L.T("Введите сочетание, например Ctrl+Alt+N.")));

        keys.Children.Add(Secondary(L.T("Оставьте поле пустым, чтобы отключить сочетание. Вызов заметок возвращает редактирование всех листиков.")));
        keys.Children.Add(Secondary(L.T("Ctrl+Shift+T включает кальку в активном листике.")));

        var save = new Button { Content = L.T("Сохранить параметры"), Padding = new Thickness(14, 7, 14, 7), VerticalAlignment = VerticalAlignment.Center, Style = (Style)FindResource("AccentButton") };
        AutomationProperties.SetAutomationId(save, "SaveSettings");
        var footer = new DockPanel { Margin = new Thickness(20, 0, 18, 14) };
        message.VerticalAlignment = VerticalAlignment.Center;
        message.Margin = new Thickness(0, 0, 9, 0);
        var folder = Secondary(L.T("Данные: ") + desk.DataRoot);
        folder.TextTrimming = TextTrimming.CharacterEllipsis;
        folder.TextWrapping = TextWrapping.NoWrap;
        folder.ToolTip = desk.DataRoot;
        folder.FontSize = 11;
        message.MaxHeight = 58;
        message.TextTrimming = TextTrimming.CharacterEllipsis;
        if (desk.HotkeyWarning.Length > 0)
        {
            message.Text = L.T("Проверьте горячие клавиши");
            message.ToolTip = desk.HotkeyWarning;
            var warning = Secondary(desk.HotkeyWarning);
            warning.SetResourceReference(TextBlock.ForegroundProperty, "WarningInk");
            keys.Children.Add(warning);
        }
        DockPanel.SetDock(save, Dock.Right);
        footer.Children.Add(save);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(message);
        info.Children.Add(folder);
        footer.Children.Add(info);
        DockPanel.SetDock(footer, Dock.Bottom);
        Body.Children.Add(footer);
        var updates = Section(L.T("Обновления"));
        var pane = new UpdatePane(desk.Updates, settings.CheckForUpdates);
        updates.Children.Add(pane);
        AddSections((L.T("Оформление"), appearance), (L.T("Поведение"), behavior), (L.T("Поверх окон"), workspace),
            (L.T("Горячие клавиши"), keys), (L.T("Обновления"), updates));

        object Draft() => (language.SelectedIndex, pane.Automatic, pin.IsChecked, fullscreen.IsChecked, hide.Text, show.Text,
            shortcut.Text, summon.Text, clip.Text, desktop.IsChecked, animations.IsChecked, editor.IsChecked, snap.IsChecked,
            startup.IsChecked, tray.IsChecked, notes.IsChecked, stacks.IsChecked);
        var savedChoices = Draft();
        pane.CanInstall = () =>
        {
            if (savedChoices.Equals(Draft())) return true;
            message.Text = L.T("Сохраните изменения параметров перед обновлением.");
            save.Focus();
            return false;
        };

        save.Click += (_, _) =>
        {
            try
            {
                var chosenLanguage = (language.SelectedItem as ComboBoxItem)?.Tag as string ?? "system";
                var translate = chosenLanguage != desk.Settings.Language;
                desk.UpdateSettings(desk.Settings with
                {
                    CheckForUpdates = pane.Automatic, Language = chosenLanguage, PinOverApps = pin.IsChecked == true, HideInFullScreen = fullscreen.IsChecked == true,
                    HideForApps = ReadApps(hide.Text), KeepVisibleApps = ReadApps(show.Text),
                    Hotkey = shortcut.Text.Trim(), SummonHotkey = summon.Text.Trim(), ClipHotkey = clip.Text.Trim(), DesktopLayer = desktop.IsChecked == true,
                    Animations = animations.IsChecked == true, NativeEditor = editor.IsChecked == true,
                    SnapNotes = snap.IsChecked == true, AutoStart = startup.IsChecked == true,
                    StartInTray = tray.IsChecked == true, ShowNotesAtStartup = notes.IsChecked == true, StackedNotes = stacks.IsChecked == true
                });
                savedChoices = Draft();
                if (translate || settings.Hotkey != desk.Settings.Hotkey || settings.SummonHotkey != desk.Settings.SummonHotkey ||
                    settings.ClipHotkey != desk.Settings.ClipHotkey) Build();
                message.Text = L.T("Параметры сохранены.");
            }
            catch (Exception ex) { message.Text = ex.Message; message.ToolTip = ex.Message; }
        };
    }

    private static string[] ReadApps(string text)
    {
        var names = WorkspacePolicy.Names(text);
        if (names.Any(name => name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new ArgumentException(L.T("Укажите имя программы без пути, например player.exe."));
        return names;
    }

    private static void Group(Panel panel, string title) => panel.Children.Add(new TextBlock
    {
        Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 20, 0, 7)
    });

    private CheckBox Option(Panel panel, string title, bool selected)
    {
        var option = new CheckBox { IsChecked = selected, Content = title, Style = (Style)FindResource("SettingsToggle"), Margin = new Thickness(0, 2, 0, 2) };
        panel.Children.Add(option);
        return option;
    }

    private static TextBox Field(Panel panel, string title, string value)
    {
        panel.Children.Add(new TextBlock { Text = title, Margin = new Thickness(0, 3, 0, 6) });
        var input = new TextBox { Text = value, Margin = new Thickness(0, 0, 0, 13) };
        AutomationProperties.SetName(input, title);
        panel.Children.Add(input);
        return input;
    }

    private FrameworkElement ThemeChoices()
    {
        var content = new StackPanel();
        var system = new RadioButton
        {
            GroupName = "DeskTheme", IsChecked = desk.Settings.Theme == "system",
            Content = L.T("Следовать теме Windows"), Style = (Style)FindResource("NavItem"),
            Margin = new Thickness(0, 5, 0, 3), HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetAutomationId(system, "SystemTheme");
        var themes = new WrapPanel { Margin = new Thickness(-4, 4, -4, 0), ItemWidth = 105 };
        system.Checked += (_, _) =>
        {
            try { desk.SetTheme("system"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { message.Text = ex.Message; RestoreChoice(); }
        };
        content.Children.Add(system);
        content.Children.Add(themes);
        var selected = desk.Settings.Theme == "system" ? null : ThemePalette.Find(desk.Settings.Theme);
        foreach (var theme in ThemePalette.Choices)
        {
            var sample = new Grid { Height = 64, Margin = new Thickness(7, 7, 7, 0) };
            sample.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sample.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            var rail = new Border { Background = ThemePalette.Brush(theme.Panel), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 5, 0) };
            rail.Child = new Border { Background = ThemePalette.Brush(theme.Accent), CornerRadius = new CornerRadius(2), Height = 5, Margin = new Thickness(4, 8, 4, 0), VerticalAlignment = VerticalAlignment.Top };
            sample.Children.Add(rail);
            var sheet = new PaperSurface { Fill = PaperPalette.Brush(PaperPalette.Colors[0].Color) };
            sheet.Child = new TextBlock { Text = "Aa", FontSize = 24, FontFamily = PaperType.Caveat, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("PaperInk"), Margin = new Thickness(7, 5, 4, 4) };
            Grid.SetColumn(sheet, 1);
            sample.Children.Add(sheet);
            var preview = new Border { Background = ThemePalette.Brush(theme.Shell), CornerRadius = new CornerRadius(5), Padding = new Thickness(0, 0, 0, 7), Child = sample };
            var body = new StackPanel();
            body.Children.Add(preview);
            body.Children.Add(new TextBlock { Text = L.T(theme.Label), Margin = new Thickness(2, 7, 2, 1), FontSize = 13, FontWeight = FontWeights.SemiBold });
            var choice = new RadioButton { Content = body, GroupName = "DeskTheme", IsChecked = theme == selected, Style = (Style)FindResource("ThemeChoice") };
            System.Windows.Automation.AutomationProperties.SetName(choice, L.T(theme.Label));
            choice.Checked += (_, _) =>
            {
                try { desk.SetTheme(theme.Id); }
                catch (IOException ex) { message.Text = ex.Message; RestoreChoice(); }
                catch (UnauthorizedAccessException ex) { message.Text = ex.Message; RestoreChoice(); }
            };
            themes.Children.Add(choice);
        }
        void RestoreChoice()
        {
            if (desk.Settings.Theme == "system") { system.IsChecked = true; return; }
            var current = Array.IndexOf(ThemePalette.Choices, ThemePalette.Find(desk.Settings.Theme));
            ((RadioButton)themes.Children[current]).IsChecked = true;
        }
        return content;
    }

}
