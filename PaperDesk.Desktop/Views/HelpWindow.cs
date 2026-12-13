using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;

namespace PaperDesk.Desktop.Views;

internal sealed class HelpWindow : UtilityWindow
{
    internal HelpWindow(Window owner, DeskController desk) : base(L.T("Справка PaperDesk"), owner, 690, 490)
    {
        var projects = Section(L.T("Проекты"));
        Add(projects, L.T("Создайте проект"), L.T("Откройте «Проекты» и дайте новой папке имя. Можно взять готовую стопку и прикрепить к ней ссылку или документ."));
        Add(projects, L.T("За работу"), L.T("Оставьте на столе только этот проект. Сюда попадут новые листы и вырезки. Нажмите «Разложить», чтобы видеть несколько листов рядом."));
        Add(projects, L.T("Вернуть стол"), L.T("Нажмите крестик у имени проекта в менеджере или выберите «Вернуться к обычному столу» в трее. Раскладка проекта сохранится."));
        if (!desk.Settings.StackedNotes)
            projects.Children.Add(Secondary(L.T("Включите стопки в разделе «Параметры → Поведение».")));
        else AddExamples(projects, desk);

        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PaperDesk;component/Controls/NotebookArt.xaml")
        });
        var gestures = Section(L.T("Жесты"));
        Gesture(gestures, "FromGrid", L.T("Перенесите листик на стол"), L.T("Перетащите карточку на стол или поверх другого приложения."));
        Gesture(gestures, "OnStack", L.T("Соберите стопку"), L.T("Возьмитесь за верхнюю ручку и положите листик на другой."));
        Gesture(gestures, "FromStack", L.T("Снимите верхний листик"), L.T("Потяните за нижнюю ручку, чтобы отделить один листик от стопки."));

        Add(gestures, L.T("Загляните под лист"), L.T("Потяните правую стрелку стопки влево. Верните её на место, чтобы отменить перелистывание."));
        Add(gestures, L.T("Калька"), L.T("Выберите кальку в верхней части листа, чтобы работать в окне под ним. Нажмите на карандаш для возврата."));
        var keys = Section(L.T("Горячие клавиши"));
        Shortcut(keys, desk.Settings.Hotkey, L.T("Новый листик на рабочем столе"));
        Shortcut(keys, desk.Settings.SummonHotkey, L.T("Вызвать заметки поверх окон"));
        Shortcut(keys, desk.Settings.ClipHotkey, L.T("Вырезать фрагмент"));
        Shortcut(keys, "Ctrl+N", L.T("Новый листик в менеджере"));
        Shortcut(keys, "Ctrl+F / Enter", L.T("Поиск / открыть результат"));
        Shortcut(keys, "Delete", L.T("Отправить выбранное в корзину"));
        Shortcut(keys, "Ctrl+Page Up / Page Down", L.T("Сменить листик в стопке"));
        Shortcut(keys, "Ctrl+Shift+T", L.T("Калька"));
        Shortcut(keys, "Ctrl+Shift+F", L.T("Формат текста"));
        AddSections((L.T("Проекты"), projects), (L.T("Жесты"), gestures), (L.T("Горячие клавиши"), keys));
    }

    private void AddExamples(Panel projects, DeskController desk)
    {
        var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var status = Secondary("");
        projects.Children.Add(actions);
        projects.Children.Add(status);

        void ShowExamples()
        {
            actions.Children.Clear();
            foreach (var (id, name) in StackMenu.NonemptyStacks(desk.Store).Where(stack => DeskController.IsProjectExample(stack.Id)))
            {
                var open = new Button { Content = name, Padding = new Thickness(10, 7, 10, 7) };
                open.Click += (_, _) =>
                {
                    if (desk.ResumeProject(id) is { } source)
                        status.Text = ProjectSource.Open(source) ?? "";
                };
                actions.Children.Add(open);
            }
        }

        if (desk.HasProjectExamples)
        {
            ShowExamples();
            return;
        }
        var tryExamples = new Button { Content = L.T("Попробовать на примерах"), Style = (Style)FindResource("AccentButton"), Padding = new Thickness(12, 7, 12, 7) };
        actions.Children.Add(tryExamples);
        tryExamples.Click += (_, _) =>
        {
            try
            {
                if (desk.AddProjectExamples() is Guid id) desk.ResumeProject(id);
                status.Text = "";
                ShowExamples();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
            {
                status.Text = L.T("Не удалось создать примеры проектов.");
            }
        };
    }

    private void Gesture(Panel section, string drawing, string title, string text)
    {
        var line = new DockPanel { Margin = new Thickness(0, 4, 0, 9) };
        var illustration = new Viewbox
        {
            Width = 112, Stretch = Stretch.Uniform, Child = (UIElement)FindResource(drawing),
            Margin = new Thickness(0, 0, 18, 0), IsHitTestVisible = false
        };
        line.Children.Add(illustration);
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        var body = Secondary(text);
        body.Margin = new Thickness(0, 4, 0, 0);
        copy.Children.Add(body);
        line.Children.Add(copy);
        section.Children.Add(line);
    }

    private static void Add(Panel section, string title, string text)
    {
        section.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
        var line = Secondary(text);
        line.Margin = new Thickness(0, 3, 0, 14);
        section.Children.Add(line);
    }

    private static void Shortcut(Panel section, string keys, string description)
    {
        var line = new DockPanel { Margin = new Thickness(0, 2, 0, 6) };
        var shortcut = new Border
        {
            CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1, 1, 1, 2),
            Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = string.IsNullOrWhiteSpace(keys) ? L.T("Не назначено") : keys, FontSize = 12.5, FontWeight = FontWeights.Medium }
        };
        shortcut.SetResourceReference(Border.BackgroundProperty, "DeskField");
        shortcut.SetResourceReference(Border.BorderBrushProperty, "Edge");
        DockPanel.SetDock(shortcut, Dock.Right);
        line.Children.Add(shortcut);
        line.Children.Add(new TextBlock { Text = description, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        section.Children.Add(line);
    }
}
