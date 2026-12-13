using System.Windows.Automation;
using System.Windows.Input;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.ViewModels;

namespace PaperDesk.Desktop.Views;

public partial class ProjectDesk : UserControl
{
    private sealed record Cover(Guid Id, string Name, string Color, string SecondColor, string TopTitle, CardPicture? Picture)
    {
        public Brush? Texture => PaperSurface.TextureBrush("fibres");
        public bool HasPicture => Picture != null;
    }

    private DeskController desk = null!;
    private ManagerViewModel library = null!;
    private Action<Guid> edit = null!;
    private Action clearSearch = null!;
    private readonly Dictionary<Guid, (Note Note, Placement Position, NoteCard Card)> sheets = [];
    private readonly Dictionary<Guid, DesktopStack> projects = [];
    private readonly Dictionary<Guid, Guid[]> order = [];
    private DesktopStack[] convertible = [];
    private Guid? current, nextTask;
    private int limit = 12;
    private bool refreshing;
    private Window Owner => Window.GetWindow(this);

    public ProjectDesk()
    {
        InitializeComponent();
        Sheets.SizeChanged += (_, _) => ResizeCards();
        Folders.SizeChanged += (_, _) => UpdateArrows();
    }

    internal void Connect(DeskController controller, ManagerViewModel model, Action<Guid> open, Action clear)
    {
        desk = controller;
        library = model;
        edit = open;
        clearSearch = clear;
    }

    internal void Refresh()
    {
        refreshing = true;
        sheets.Clear();
        projects.Clear();
        order.Clear();
        foreach (var row in library.ProjectRows) sheets[row.Note.Id] = row;
        var grouped = sheets.Values.Where(row => row.Position.StackId is Guid).ToLookup(row => row.Position.StackId!.Value);
        var all = desk.Store.AllStacks().Where(stack => stack.Id != Guid.Empty)
            .OrderBy(stack => stack.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        convertible = all.Where(s => !DeskController.IsProject(s) && grouped.Contains(s.Id)).ToArray();
        FromStack.Visibility = Show(convertible.Length > 0);
        var query = library.Search.Trim();
        var covers = new List<Cover>();
        foreach (var project in all.Where(DeskController.IsProject))
        {
            var id = project.Id;
            var rows = grouped[id].ToArray();
            if (query.Length > 0 && !Matches(project.Name) && !rows.Any(row => Matches(row.Note.Title) || Matches(row.Note.Body))) continue;
            var rank = (project.SheetOrder ?? []).Distinct().Select((key, index) => (key, index)).ToDictionary(p => p.key, p => p.index);
            var ids = rows.OrderBy(r => rank.GetValueOrDefault(r.Note.Id, int.MaxValue))
                .ThenBy(r => r.Note.CreatedAt).ThenBy(r => r.Note.Id).Select(r => r.Note.Id).ToArray();
            order.Add(id, ids);
            projects.Add(id, project);
            var front = ids.Contains(project.ActiveNoteId) ? project.ActiveNoteId : ids.FirstOrDefault();
            var card = sheets.GetValueOrDefault(front).Card;
            var color = card?.Color ?? "#FFEB83";
            var second = rows.Select(r => r.Card.Color).FirstOrDefault(c => c != color) ?? "#BADBF8";
            covers.Add(new Cover(id, project.Name, color, second, card?.Title ?? "", rows.Select(row => row.Card.Picture).FirstOrDefault(p => p != null)));
        }
        var previous = current;
        current = current is Guid saved && projects.ContainsKey(saved) ? saved :
            desk.FocusedProjectId is Guid active && projects.ContainsKey(active) ? active : covers.FirstOrDefault()?.Id;
        if (previous != current) limit = 12;
        ProjectCount.Text = covers.Count.ToString();
        Folders.ItemsSource = covers;
        Folders.SelectedItem = covers.FirstOrDefault(p => p.Id == current);
        if (Folders.SelectedItem != null) Folders.ScrollIntoView(Folders.SelectedItem);
        Blank.Visibility = Show(current == null);
        Folders.Visibility = Details.Visibility = Show(current != null);
        if (current == null)
        {
            Sample.Content = new Cover(Guid.Empty, "PaperDesk", "#FFEB83", "#A9E3D0", L.T("Следующий шаг"), null);
            BlankTitle.Text = L.T(query.Length == 0 ? "Одна папка для всего дела" : "Ничего не найдено");
            BlankText.Text = L.T(query.Length == 0
                ? "Соберите листы и вырезки в проект. Разложите нужное рядом, а потом одним нажатием верните обычный стол."
                : "Попробуйте другое название проекта или слово из заметки.");
            Start.Visibility = Show(query.Length == 0);
            Sheets.ItemsSource = null;
        }
        else Display();
        refreshing = false;
        UpdateArrows();

        bool Matches(string text) => text.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void Display()
    {
        if (current is not Guid id || !projects.TryGetValue(id, out var project)) return;
        var focused = id == desk.FocusedProjectId;
        var ids = order[id];
        var beside = ids.Any(i => sheets[i].Position.BesideStack);
        var source = ProjectSource.Normalize(project.ProjectSource);
        ProjectTitle.Text = project.Name;
        ProjectTitle.ToolTip = project.Name;
        LinkText.Text = source == null ? L.T("Прикрепить документ или ссылку…") :
            source.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? new Uri(source).Host : Path.GetFileName(source);
        Link.ToolTip = source ?? LinkText.Text;
        AutomationProperties.SetName(Link, LinkText.Text);
        OpenDesk.Content = L.T(focused ? "Вернуть стол" : "За работу");
        OpenDesk.ToolTip = L.T(focused ? "Вернуться к обычному столу" : "Показать только этот проект. Новые листы и вырезки попадут сюда.");
        ArrangeSheets.Content = L.T(beside ? "Собрать" : "Разложить");
        ArrangeSheets.ToolTip = L.T(beside ? "Вернуть листы в стопку" : "Разложить рядом до шести листов");
        ArrangeSheets.IsEnabled = beside || ids.Length > 1;
        SheetCount.Text = ids.Length.ToString();
        EmptySheets.Visibility = Show(ids.Length == 0);
        var count = 0;
        var done = 0;
        nextTask = null;
        foreach (var key in ids)
        {
            var body = sheets[key].Note.Body;
            if (body.IndexOfAny(['[', '☐', '☑', '☒']) < 0) continue;
            foreach (var task in Checklist.Read(NoteSpoilers.Preview(body)))
            {
                count++;
                if (task.IsChecked) done++;
                else if (nextTask == null && !string.IsNullOrWhiteSpace(task.Label))
                {
                    nextTask = key;
                    TaskTitle.Text = task.Label;
                    NextTask.ToolTip = sheets[key].Card.Title;
                }
            }
        }
        Progress.Visibility = Show(count > 0);
        Score.Text = L.F("Готово {0} из {1}", done, count);
        Fill.Width = count == 0 ? 0 : 112d * done / count;
        NextTask.Visibility = Show(nextTask.HasValue);
        var visible = ids.Where(i => library.Search.Trim().Length == 0 ||
            project.Name.Contains(library.Search.Trim(), StringComparison.CurrentCultureIgnoreCase) ||
            sheets[i].Note.Title.Contains(library.Search.Trim(), StringComparison.CurrentCultureIgnoreCase) ||
            sheets[i].Note.Body.Contains(library.Search.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
        Sheets.ItemsSource = visible.Take(limit).Select(i => sheets[i].Card with
        {
            StackName = L.T(sheets[i].Position.BesideStack ? "Рядом" : "В стопке"), Date = ""
        }).ToArray();
        ShowMore.Visibility = Show(limit < visible.Length);
    }

    private void ResizeCards()
    {
        if (Sheets.ActualWidth <= 0) return;
        var width = Math.Floor(Sheets.ActualWidth / Math.Max(1, (int)(Sheets.ActualWidth / 206)));
        if (!Equals(Sheets.Tag, width)) Sheets.Tag = width;
    }

    private void UpdateArrows() => ShelfArrows.Visibility = Show(Folders.Items.Count > 1 && Folders.Items.Count * 220 > Folders.ActualWidth);
    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void FolderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (refreshing || Folders.SelectedItem is not Cover cover) return;
        current = cover.Id;
        limit = 12;
        Folders.ScrollIntoView(cover);
        Display();
    }

    internal void Select(Guid id)
    {
        if (Folders.Items.OfType<Cover>().FirstOrDefault(f => f.Id == id) is { } cover) Folders.SelectedItem = cover;
    }

    private void Step(int delta)
    {
        if (Folders.Items.Count == 0) return;
        Folders.SelectedIndex = (Folders.SelectedIndex + delta + Folders.Items.Count) % Folders.Items.Count;
    }

    internal void FocusFolder()
    {
        if (Folders.SelectedItem != null && Folders.ItemContainerGenerator.ContainerFromItem(Folders.SelectedItem) is ListBoxItem item) item.Focus();
        else MakeProject.Focus();
    }

    private void PrevClick(object sender, RoutedEventArgs e) => Step(-1);
    private void NextClick(object sender, RoutedEventArgs e) => Step(1);
    private void ShelfWheel(object sender, MouseWheelEventArgs e)
    {
        if (ShelfArrows.Visibility != Visibility.Visible || e.Delta == 0) return;
        Step(e.Delta < 0 ? 1 : -1);
        e.Handled = true;
    }

    private void ShowMoreClick(object sender, RoutedEventArgs e) { limit += 12; Display(); }

    private void NewProjectClick(object sender, RoutedEventArgs e)
    {
        if (ProjectSourceDialog.Show(Owner) is not { } input || desk.CreateProject(input.Name, input.Source) is not Guid id) return;
        desk.DismissWelcome();
        PickCreated(id);
    }

    private void FromStackClick(object sender, RoutedEventArgs e) =>
        ManagerWindow.OpenMenu(FromStack, convertible.Select(stack =>
            (stack.Name, (string?)"Stack", (RoutedEventHandler)((_, _) =>
            {
                desk.MarkAsProject(stack.Id, true);
                PickCreated(stack.Id);
            }))));

    private void PickCreated(Guid id)
    {
        current = id;
        clearSearch();
        library.Refresh();
        Refresh();
        Viewport.ScrollToTop();
    }

    private void FocusClick(object sender, RoutedEventArgs e)
    {
        if (current is not Guid id) return;
        if (desk.FocusedProjectId == id) desk.LeaveProject();
        else if (desk.FocusProject(id) && order.TryGetValue(id, out var ids))
        {
            if (ids.Length == 0) desk.CreateProjectSheet(id, true);
            Owner.WindowState = WindowState.Minimized;
        }
    }

    private void ArrangeClick(object sender, RoutedEventArgs e)
    {
        if (current is not Guid id) return;
        var gather = order[id].Any(i => sheets[i].Position.BesideStack);
        if (!desk.FocusProject(id, spread: !gather)) return;
        if (gather) desk.GatherProject(id);
        Owner.WindowState = WindowState.Minimized;
    }

    private void SourceClick(object sender, RoutedEventArgs e)
    {
        if (current is not Guid id) return;
        if (ProjectSource.Normalize(desk.Stack(id).ProjectSource) is not { } source)
            StackMenu.EditSource(desk, id, Owner);
        else if (ProjectSource.Open(source) is { } error)
            MessageBox.Show(Owner, error, "PaperDesk", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OptionsClick(object sender, RoutedEventArgs e)
    {
        if (current is not Guid id) return;
        ManagerWindow.OpenMenu(More,
        [
            (L.T("Переименовать проект…"), "Edit", (_, _) => StackMenu.Rename(desk, id, More, project: true)),
            (L.T("Файл или ссылка…"), "Link", (_, _) => StackMenu.EditSource(desk, id, Owner)),
            (L.T("Показать вместе с другими листами"), "Monitor", (_, _) => { desk.LeaveProject(); desk.ShowStack(id); }),
            (L.T("Превратить в обычную стопку…"), "Stack", (_, _) =>
            {
                if (MessageBox.Show(Owner, L.T("Все листы останутся в стопке. Связь с документом или сайтом будет удалена."),
                    L.T("Превратить в обычную стопку?"), MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
                    desk.MarkAsProject(id, false);
            })
        ]);
    }

    private void AddExistingClick(object sender, RoutedEventArgs e)
    {
        if (current is not Guid id) return;
        var names = desk.Store.AllStacks().ToDictionary(stack => stack.Id, stack => stack.Name);
        names[Guid.Empty] = L.T("Общая стопка");
        var candidates = sheets.Values.Where(row => row.Position.StackId != id).OrderByDescending(row => row.Note.UpdatedAt)
            .Select(row => row.Card with
            {
                StackName = row.Position.StackId is Guid stack ? names.GetValueOrDefault(stack) ?? "" : ""
            }).ToArray();
        if (ProjectPicker.Pick(Owner, candidates, projects[id].Name) is { Count: > 0 } selected)
        {
            clearSearch();
            desk.AssignStack(selected, id);
            PickCreated(id);
        }
    }

    internal bool AddToCurrent()
    {
        if (current is not Guid id) return false;
        desk.DismissWelcome();
        if (desk.CreateProjectSheet(id, true) != null) Owner.WindowState = WindowState.Minimized;
        return true;
    }

    private void NewSheetClick(object sender, RoutedEventArgs e) => AddToCurrent();
    private void ShowClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: NoteCard card }) OpenSheet(card.Id);
    }

    private void JumpClick(object sender, RoutedEventArgs e)
    {
        if (nextTask is Guid id) OpenSheet(id);
    }

    private void OpenSheet(Guid note)
    {
        if (current is not Guid id || (desk.FocusedProjectId != id && !desk.FocusProject(id))) return;
        Owner.WindowState = WindowState.Minimized;
        desk.ShowSticky(note);
    }

    private void SheetOptionsClick(object sender, RoutedEventArgs e)
    {
        if (current is not Guid id || sender is not Button { DataContext: NoteCard card } button) return;
        var key = card.Id;
        var beside = sheets[key].Position.BesideStack;
        var commands = new List<(string, string?, RoutedEventHandler)>
        {
            (L.T("Открыть в списке заметок"), "Edit", (_, _) => edit(key)),
            (L.T(beside ? "Вернуть в стопку" : "Положить рядом"), beside ? "Stack" : "Extract", (_, _) =>
            {
                desk.PlaceBeside(key, !beside);
                Owner.WindowState = WindowState.Minimized;
            })
        };
        var index = Array.IndexOf(order[id], key);
        if (index > 0) commands.Add((L.T("На один лист раньше"), "Undo", (_, _) => desk.MoveProjectSheet(id, key, -1)));
        if (index + 1 < order[id].Length) commands.Add((L.T("На один лист позже"), "Right", (_, _) => desk.MoveProjectSheet(id, key, 1)));
        commands.Add((L.T("Убрать из проекта, оставить в заметках"), "Notes", (_, _) => desk.RemoveFromProject(id, key)));
        ManagerWindow.OpenMenu(button, commands);
    }
}
