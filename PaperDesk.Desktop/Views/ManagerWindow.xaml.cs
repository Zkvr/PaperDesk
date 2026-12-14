using System.Text.Json;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Microsoft.Data.Sqlite;
using PaperDesk.Desktop.Services;
using PaperDesk.Desktop.ViewModels;
using PaperDesk.Desktop.Controls;

namespace PaperDesk.Desktop.Views;

public partial class ManagerWindow : Window
{
    public static readonly DependencyProperty CardSizeProperty = DependencyProperty.Register(nameof(CardSize),
        typeof(Size), typeof(ManagerWindow), new PropertyMetadata(new Size(206, 218)));
    public Size CardSize { get => (Size)GetValue(CardSizeProperty); private set => SetValue(CardSizeProperty, value); }

    private readonly DeskController desk;
    private readonly ManagerViewModel vm;
    private readonly DesktopCardDrag cardDrag;
    internal WelcomeDrag SampleDrag { get; }
    private Guid? selected;
    private bool loading;
    private bool selecting, purging;
    private string shownTitle = "", shownBody = "";
    private Popup? appearance;
    private readonly System.Windows.Media.Effects.DropShadowEffect editorShadow = new() { Color = Colors.Black };
    public ManagerWindow(DeskController controller)
    {
        desk = controller; vm = new(desk); InitializeComponent(); DataContext = vm;
        WindowMaterial.FitToScreen(this);
        cardDrag = new DesktopCardDrag(this, Cards, desk, () => selecting);
        SampleDrag = new WelcomeDrag(this, SampleSheet, WelcomePanel, desk, OpenNote);
        EditBody.ConnectTitle(EditTitle);
        EditBody.ConnectFormatMenu(FormatButton, EditorPaper);
        EditorPictures.ConnectDrop(EditorPaper, EditBody);
        if (Application.Current is App) EditBody.EnableWebEditor(desk, CreateNote, FocusSearch);
        ProjectRoom.Connect(desk, vm, OpenNote, () => SearchBox.Clear());
        ConfigureUpdates();
        desk.Changed += Refresh;
        Closed += (_, _) => { if (appearance != null) appearance.IsOpen = false; EditorCrumple.Cancel(); desk.Changed -= Refresh; };
        UpdateGrouping();
        Refresh();
        Loaded += (_, _) => WindowMaterial.Reveal(Workspace, desk.Settings.Animations);
        IsVisibleChanged += (_, _) => { if (!IsVisible) StopMotion(); };
        StateChanged += (_, _) =>
        {
            var maximized = WindowState == WindowState.Maximized;
            RootFrame.CornerRadius = new CornerRadius(maximized ? 0 : 14);
            MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
        };
        BoardHeader.SizeChanged += (_, _) =>
        {
            // Keep the search and navigation fixed while the preview narrows the board.
            var compact = BoardHeader.ActualWidth < 515;
            SelectButton.Tag = BoardHeader.ActualWidth is < 346 or >= 515 and < 590 ? "icon" : "full";
            Grid.SetRow(BoardTools, compact ? 1 : 0);
            BoardTools.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            BoardTools.Margin = compact ? new Thickness(-5, 10, 0, 0) : default;
        };
        Cards.SizeChanged += (_, _) => CardSize = new Size(Cards.ActualWidth < 430 ? 160 : 206, 218);
        SizeChanged += (_, _) =>
        {
            var narrow = ActualWidth < 950;
            DragHint.Visibility = ActualHeight < 560 ? Visibility.Collapsed : Visibility.Visible;
            RailColumn.Width = new GridLength(narrow ? 82 : 218);
            Rail.Tag = narrow ? "compact" : "normal";
            ProjectsButton.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            DockPanel.SetDock(UpdateButton, narrow ? Dock.Top : Dock.Right);
            UpdateEditorWidth();
            var mini = ActualHeight < 568;
            NavSections.Tag = mini ? "mini" : ActualHeight < 676 ? "short" : "normal";
            BrandRow.Height = new GridLength(mini ? 63 : 76);
            CreationTools.Margin = mini ? new Thickness(14, 0, 14, 4) : new Thickness(14, 4, 14, 14);
            NewNoteButton.Height = mini ? 42 : 50;
            CaptureButton.Height = mini ? 31 : 39;
            RailFoot.Margin = mini ? new Thickness(12, 3, 12, 5) : new Thickness(12, 10, 12, 13);
            UpdateArtwork();
        };
        PreviewKeyDown += ManagerKeyDown;
    }
    private void Refresh() => Refresh(filterOnly: false);
    private void Refresh(bool filterOnly)
    {
        var previous = SelectedIds().ToHashSet();
        loading = true;
        vm.Refresh(desk.RefreshingEdits, filterOnly);
        if ((vm.Filter == "conflict" && !vm.HasConflicts) || (vm.Filter == "projects" && !desk.Settings.StackedNotes))
        {
            SetSection("all");
            AllNotesSection.IsChecked = true;
            previous.Clear();
            vm.Refresh();
        }
        foreach (var card in vm.Notes)
            if (previous.Contains(card.Id) && !Cards.SelectedItems.Contains(card)) Cards.SelectedItems.Add(card);
        UndoButton.IsEnabled = desk.CanUndo;
        ProjectNavigation.Visibility = desk.Settings.StackedNotes ? Visibility.Visible : Visibility.Collapsed;
        ReturnDesk.Visibility = desk.FocusedProjectId.HasValue ? Visibility.Visible : Visibility.Collapsed;
        FocusLabel.Text = desk.FocusedProjectId is Guid active ? desk.StackName(active) : "";
        var projects = vm.Filter == "projects";
        Board.Visibility = projects ? Visibility.Collapsed : Visibility.Visible;
        ProjectRoom.Visibility = projects ? Visibility.Visible : Visibility.Collapsed;
        SearchHint.Text = L.T(projects ? "Поиск по проектам и листам…" : "Поиск по заметкам…");
        if (projects) ProjectRoom.Refresh();
        DesktopStacksButton.Visibility = vm.HasDesktopStacks ? Visibility.Visible : Visibility.Collapsed;
        ConflictsSection.Visibility = vm.HasConflicts ? Visibility.Visible : Visibility.Collapsed;
        var welcome = desk.Settings.WelcomePending && vm.Filter == "all" && string.IsNullOrWhiteSpace(vm.Search) &&
            vm.AllCount + vm.ArchiveCount + vm.TrashCount == 0;
        EmptyState.Visibility = !welcome && vm.Notes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        WelcomePanel.Visibility = welcome ? Visibility.Visible : Visibility.Collapsed;
        BoardHeader.Visibility = welcome || projects ? Visibility.Collapsed : Visibility.Visible;
        UpdateArtwork();
        BoardTools.Visibility = vm.Notes.Count == 0 && !selecting ? Visibility.Collapsed : Visibility.Visible;
        Cards.Visibility = vm.Notes.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        CaptureButton.ToolTip = string.IsNullOrWhiteSpace(desk.Settings.ClipHotkey) ? L.T("Вырезать часть экрана")
            : L.T("Вырезать часть экрана") + " · " + desk.Settings.ClipHotkey;
        EmptyTitle.Text = !string.IsNullOrWhiteSpace(vm.Search) ? L.T("Ничего не найдено") : vm.Filter == "all" ? L.T("Пока нет заметок") : L.T("Здесь пока пусто");
        EmptyHint.Text = !string.IsNullOrWhiteSpace(vm.Search) ? L.T("Измените запрос или выберите другой раздел.")
            : vm.Filter switch
            {
                "all" => L.T("Нажмите «Новый листик», чтобы начать."),
                "visible" => L.T("Перетащите карточку из менеджера на рабочий стол."),
                "hidden" => L.T("Закройте листик крестиком. Он останется здесь."),
                "favorite" => L.T("Откройте заметку и нажмите на звезду рядом с её заголовком."),
                "archive" => L.T("Выберите «В архив» в меню листика, чтобы отложить его на потом."),
                "trash" => L.T("Сюда попадают удалённые заметки. Их можно восстановить."),
                _ => L.T("Заметки появятся здесь, когда вы добавите их в этот раздел.")
            };
        loading = false;
        UpdateSelection();
    }
    private void LoadEditor()
    {
        if (EditorCrumple?.IsPlaying == true) return;
        var row = selected.HasValue ? desk.Store.Find(selected.Value) : null; loading = true;
        UpdateEditorWidth(row != null);
        var draft = row == null ? null : desk.UnsavedDraft(desk.Store, row.Note.Id);
        var title = draft?.Title ?? row?.Note.Title ?? "";
        var body = draft?.Body ?? row?.Note.Body ?? "";
        if (EditTitle.Text != title) EditTitle.Text = title;
        if (EditBody.Text != body) { var pos = EditBody.CaretIndex; EditBody.Text = body; EditBody.CaretIndex = Math.Min(pos, EditBody.Text.Length); }
        shownTitle = EditTitle.Text;
        shownBody = EditBody.Text;
        FormatButton.IsEnabled = EditTitle.IsEnabled = EditBody.IsEnabled = row != null;
        var canAttach = row?.Note is { ArchivedAt: null, DeletedAt: null };
        AddImagesButton.Visibility = canAttach ? Visibility.Visible : Visibility.Collapsed;
        EditorPictures.Bind(desk.Store, row?.Note.Id, canAttach);
        if (row != null)
        {
            var placement = desk.Store.GetPlacement(row.Note.Id);
            EditorPaper.ApplyAppearance(placement);
            EditorPaper.ApplyShadow(editorShadow, placement.Shadow);
            EditorColorDot.Fill = EditorPaper.Fill;
            AppearanceButton.Visibility = row.Note.DeletedAt == null ? Visibility.Visible : Visibility.Collapsed;
            EditBody.FontFamily = PaperType.Face(placement.Font);
            EditBody.FontSize = Math.Clamp(placement.FontSize, 12, 32);
            EditBody.QueueWebSync();
            var active = row.Note.ArchivedAt == null && row.Note.DeletedAt == null;
            var onDesktop = active && desk.IsOnDesktop(placement);
            PreviewState.Text = row.Note.DeletedAt != null ? L.T("В корзине") : row.Note.ArchivedAt != null ? L.T("В архиве") :
                onDesktop ? L.T("На столе") : L.T("Не на столе");
            if (onDesktop && desk.Settings.StackedNotes && placement.StackId is Guid group)
                PreviewState.Text = desk.StackName(group);
            PreviewState.ToolTip = PreviewState.Text;
            FavoriteGlyph.Filled = placement.Favorite;
            FavoriteButton.ToolTip = placement.Favorite ? L.T("Убрать из избранного") : L.T("В избранное");
            System.Windows.Automation.AutomationProperties.SetName(FavoriteButton, (string)FavoriteButton.ToolTip);
            ShowButton.Content = onDesktop ? L.T("Перейти к листику") : L.T("Показать на столе");
            ShowButton.Visibility = FavoriteButton.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            MoreButton.Visibility = Visibility.Visible;
            RestoreButton.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        }
        var project = canAttach && row != null ? ProjectStack(row.Note.Id) : null;
        ProjectSourceButton.Visibility = project == null ? Visibility.Collapsed : Visibility.Visible;
        ProjectSourceButton.Content = L.T(project?.ProjectSource == null ? "Прикрепить файл или ссылку…" : "Источник проекта…");
        ProjectSourceButton.ToolTip = project?.ProjectSource ?? L.T("Файл или ссылка для всей стопки");
        EditorHint.Visibility = row?.Conflict != null ? Visibility.Visible : Visibility.Collapsed;
        EditorHint.Text = L.T("Две версии сохранены. Выберите вариант ниже.");
        ConflictButton.Visibility = row?.Conflict != null ? Visibility.Visible : Visibility.Collapsed; loading = false;
    }
    private void CardSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!loading) UpdateSelection();
    }
    private Guid[] SelectedIds() => Cards.SelectedItems.OfType<NoteCard>().Select(card => card.Id).ToArray();

    private void UpdateSelection()
    {
        var ids = SelectedIds();
        Guid? next = !selecting && ids.Length == 1 ? ids[0] : null;
        var changed = next != selected;
        selected = next;
        LoadEditor();
        if (changed) EditBody.ResetNavigation();
        var all = ids.Select(id => desk.Store.Find(id)?.Note).OfType<Note>().ToArray();
        BulkBar.Visibility = selecting || ids.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        SelectionCount.Text = L.F("Выбрано: {0}", ids.Length);
        BulkStack.Visibility = desk.Settings.StackedNotes && all.Any(n => n.ArchivedAt == null && n.DeletedAt == null)
            ? Visibility.Visible : Visibility.Collapsed;
        BulkUnstack.Visibility = BulkStack.Visibility == Visibility.Visible &&
            all.Any(note => note is { ArchivedAt: null, DeletedAt: null } && desk.Store.GetPlacement(note.Id).StackId.HasValue)
            ? Visibility.Visible : Visibility.Collapsed;
        BulkArchive.Visibility = all.Any(n => n.ArchivedAt == null && n.DeletedAt == null) ? Visibility.Visible : Visibility.Collapsed;
        BulkTrash.Visibility = all.Any(n => n.DeletedAt == null) ? Visibility.Visible : Visibility.Collapsed;
        BulkRestore.Visibility = all.Any(n => n.ArchivedAt != null || n.DeletedAt != null) ? Visibility.Visible : Visibility.Collapsed;
        BulkPurge.Visibility = all.Length > 0 && all.All(n => n.DeletedAt != null) ? Visibility.Visible : Visibility.Collapsed;
        BulkPurge.IsEnabled = !purging;
    }
    private void SelectModeClick(object sender, RoutedEventArgs e)
    {
        SetSelecting(!selecting);
        UpdateSelection();
    }

    private void SetSelecting(bool enabled)
    {
        selecting = enabled;
        Cards.SelectionMode = selecting ? SelectionMode.Multiple : SelectionMode.Extended;
        if (!selecting) Cards.UnselectAll();
        SelectButton.Content = selecting ? L.T("Готово") : L.T("Выбрать");
    }
    private void SelectAllClick(object sender, RoutedEventArgs e) => Cards.SelectAll();
    private void AssignStackClick(object sender, RoutedEventArgs e) => StackMenu.Assign(desk, (FrameworkElement)sender, SelectedIds());
    private void ExtractStackClick(object sender, RoutedEventArgs e) => desk.ExtractFromStack(SelectedIds());
    private void DesktopStacksClick(object sender, RoutedEventArgs e) => StackMenu.Show(desk, (FrameworkElement)sender);
    private void ProjectsClick(object sender, RoutedEventArgs e) => StackMenu.Projects(desk, (FrameworkElement)sender);
    private void BulkArchiveClick(object sender, RoutedEventArgs e) => ApplyBulk("archive");
    private void BulkTrashClick(object sender, RoutedEventArgs e) => ApplyBulk("trash");
    private void BulkRestoreClick(object sender, RoutedEventArgs e) => ApplyBulk("restore");
    private void ApplyBulk(string action)
    {
        desk.ChangeStates(SelectedIds(), action);
        Cards.UnselectAll();
        Refresh();
    }
    private async void PurgeClick(object sender, RoutedEventArgs e)
    {
        var ids = SelectedIds();
        if (purging || ids.Length == 0) return;
        var store = desk.Store;
        if (MessageBox.Show(this, L.F("Удалить выбранные заметки навсегда ({0})? Более ранние резервные копии могут содержать эти заметки.", ids.Length),
            L.T("Окончательное удаление"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes ||
            !ReferenceEquals(store, desk.Store)) return;
        purging = true;
        BulkPurge.IsEnabled = false;
        try
        {
            await desk.PurgeTrash(ids);
            Cards.UnselectAll();
            Refresh();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "PaperDesk"); }
        finally { purging = false; BulkPurge.IsEnabled = true; }
    }
    private void FormatClick(object sender, RoutedEventArgs e) => EditBody.OpenFormatMenu();
    private void UpdateEditorWidth() => UpdateEditorWidth(selected.HasValue);
    private void UpdateArtwork() => SidebarArt.Visibility =
        WelcomePanel.Visibility == Visibility.Visible || ActualHeight < 700 || ActualWidth < 950
            ? Visibility.Collapsed : Visibility.Visible;
    private void UpdateEditorWidth(bool open)
    {
        EditorPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        EditorColumn.Width = new GridLength(open ? Math.Clamp((ActualWidth - RailColumn.Width.Value) * .42, 334, 570) : 0);
    }

    private void ManagerKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            if (e.Key == Key.F1) { ShowHelp(); e.Handled = true; return; }
            if (!Cards.IsKeyboardFocusWithin) return;
            if (e.Key == Key.Enter && Cards.SelectedItem is NoteCard && !selecting && Cards.SelectedItems.Count == 1)
            {
                EditTitle.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Delete && vm.Filter != "trash" && Cards.SelectedItems.Count != 0)
            {
                ApplyBulk("trash");
                e.Handled = true;
            }
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.N) { CreateNote(); e.Handled = true; return; }
        if (e.Key == Key.F) { FocusSearch(); e.Handled = true; return; }
        if (e.Key != Key.V || AddImagesButton.Visibility != Visibility.Visible ||
            !(EditorPaper.IsKeyboardFocusWithin || Cards.IsKeyboardFocusWithin)) return;
        e.Handled = EditorPictures.Paste();
    }

    private void AddImagesClick(object sender, RoutedEventArgs e) => EditorPictures.Browse();

    private void EditorChanged(object sender, TextChangedEventArgs e)
    {
        if (loading || selected is not Guid id) return;
        desk.SaveEditorText(desk.Store, id, sender == EditTitle && EditTitle.Text != shownTitle ? EditTitle.Text : null,
            sender == EditBody && EditBody.Text != shownBody ? EditBody.Text : null, shownTitle, shownBody);
        shownTitle = EditTitle.Text;
        shownBody = EditBody.Text;
    }
    private void ReturnClick(object sender, RoutedEventArgs e) => desk.LeaveProject();

    internal void OpenProjects(Guid? project = null)
    {
        if (!desk.Settings.StackedNotes) return;
        SetSection("projects");
        ProjectSection.IsChecked = true;
        SearchBox.Clear();
        Refresh();
        if (project.HasValue) ProjectRoom.Select(project.Value);
    }

    private void SectionChecked(object sender, RoutedEventArgs e)
    {
        var filter = (string)((FrameworkElement)sender).Tag;
        if (filter == vm.Filter) return;
        var switchingSearch = filter == "projects" || vm.Filter == "projects";
        SetSection(filter);
        if (switchingSearch && SearchBox.Text.Length > 0) SearchBox.Clear();
        else Refresh();
    }

    private void SetSection(string filter)
    {
        cardDrag.Cancel();
        SetSelecting(false);
        vm.Filter = filter;
        RefreshSectionTitle();
        UpdateGrouping();
    }

    internal void RefreshLanguage()
    {
        RefreshSectionTitle();
        ShowUpdate(availableUpdate);
        EditBody.QueueWebSync();
    }

    private void RefreshSectionTitle()
    {
        FilterTitle.Text = vm.Filter switch
        {
            "visible" => L.T("На столе"), "hidden" => L.T("Не на столе"), "favorite" => L.T("Избранное"),
            "archive" => L.T("Архив"), "trash" => L.T("Корзина"), "conflict" => L.T("Конфликты"),
            _ => L.T("Все заметки")
        };
    }
    private void CollapsePreviewClick(object sender, RoutedEventArgs e)
    {
        selected = null;
        Cards.SelectedItem = null;
        EditorCrumple.Cancel();
        FinishCrumple();
    }
    private void GridViewClick(object sender, RoutedEventArgs e) => SetView(false);
    private void ListViewClick(object sender, RoutedEventArgs e) => SetView(true);
    private void SetView(bool list)
    {
        Cards.Tag = list ? "list" : "grid";
        Cards.ItemTemplate = (DataTemplate)Resources[list ? "ListCard" : "SheetCard"];
        Cards.ItemsPanel = (ItemsPanelTemplate)Resources[list ? "ListPanel" : "GridPanel"];
        // Existing group presenters otherwise keep their old panel until the next filter change.
        if (Cards.GroupStyle.Count != 0) Cards.Items.Refresh();
        GridViewButton.SetResourceReference(ForegroundProperty, list ? "MutedInk" : "Accent");
        ListViewButton.SetResourceReference(ForegroundProperty, list ? "Accent" : "MutedInk");
        var current = list ? ListViewButton : GridViewButton;
        current.SetResourceReference(BackgroundProperty, "AccentTint");
        (list ? GridViewButton : ListViewButton).ClearValue(BackgroundProperty);
    }

    private void UpdateGrouping()
    {
        var groups = CollectionViewSource.GetDefaultView(vm.Notes).GroupDescriptions;
        if (vm.Filter == "all")
        {
            if (groups.Count != 0) return;
            Cards.GroupStyle.Add((GroupStyle)Resources["DeskGroupStyle"]);
            groups.Add(new PropertyGroupDescription(nameof(NoteCard.Section)));
        }
        else if (groups.Count != 0)
        {
            // An empty grouped view can retain its group panel when the next filter fills it.
            Cards.GroupStyle.Clear();
            groups.Clear();
        }
    }
    private void MinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void MaximizeClick(object sender, RoutedEventArgs e) { if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); }
    private void CloseClick(object sender, RoutedEventArgs e) => Close();
    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (vm == null || Cards == null) return;
        vm.Search = SearchBox.Text;
        SearchKey.Visibility = SearchHint.Visibility = vm.Search.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearSearchButton.Visibility = vm.Search.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Refresh(filterOnly: true);
    }
    private void ClearSearchClick(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }
    private void CaptureClick(object sender, RoutedEventArgs e) => desk.CaptureScreenClip();
    internal void FocusSearch() { SearchBox.Focus(); SearchBox.SelectAll(); }
    private void SearchKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Escape && SearchBox.Text.Length != 0) { SearchBox.Clear(); e.Handled = true; return; }
        if (vm.Filter == "projects" && e.Key is Key.Enter or Key.Down)
        {
            ProjectRoom.FocusFolder();
            e.Handled = true;
            return;
        }
        if (e.Key is not (Key.Enter or Key.Down) || Cards.Items.Count == 0 ||
            Cards.Items[0] is not NoteCard result) return;
        SetSelecting(false);
        Cards.SelectedItem = result;
        Cards.ScrollIntoView(result);
        if (e.Key == Key.Enter) EditTitle.Focus();
        else
        {
            Cards.UpdateLayout();
            if (Cards.ItemContainerGenerator.ContainerFromItem(result) is ListBoxItem container) container.Focus();
            else Cards.Focus();
        }
        e.Handled = true;
    }
    private void SortChanged(object sender, SelectionChangedEventArgs e) { if (vm != null && Cards != null) { vm.Sort = SortBox.SelectedIndex; Refresh(filterOnly: true); } }
    private void NewClick(object sender, RoutedEventArgs e) => CreateNote();
    private void CreateNote()
    {
        if (vm.Filter == "projects" && ProjectRoom.AddToCurrent()) return;
        var id = desk.CreateNote();
        desk.DismissWelcome();
        OpenNote(id);
    }
    private void OpenNote(Guid id)
    {
        SetSection("all");
        AllNotesSection.IsChecked = true;
        if (SearchBox.Text.Length > 0) SearchBox.Clear();
        else Refresh();
        if (vm.Notes.FirstOrDefault(card => card.Id == id) is not { } note) return;
        Cards.SelectedItem = note;
        Cards.ScrollIntoView(note);
        EditTitle.Focus();
    }
    private void ExampleClick(object sender, RoutedEventArgs e)
    {
        if (SampleDrag.CreateExample() is Guid id) OpenNote(id);
    }
    private void DismissWelcomeClick(object sender, RoutedEventArgs e)
    {
        desk.DismissWelcome();
        Refresh();
    }
    private void HelpClick(object sender, RoutedEventArgs e) => ShowHelp();
    private void ShowHelp() => new HelpWindow(this, desk).ShowDialog();
    private void ProjectSourceClick(object sender, RoutedEventArgs e)
    {
        if (selected is Guid note && ProjectStack(note) is { } stack) StackMenu.EditSource(desk, stack.Id, this);
    }
    private DesktopStack? ProjectStack(Guid id) => desk.Settings.StackedNotes &&
        desk.Store.GetPlacement(id).StackId is Guid stack && stack != Guid.Empty ? desk.Store.GetStack(stack) : null;
    private void SettingsClick(object sender, RoutedEventArgs e) => desk.ShowSettings();
    private void ShowClick(object sender, RoutedEventArgs e) { if (selected.HasValue) desk.ShowSticky(selected.Value); }
    private void HideClick(object sender, RoutedEventArgs e) { if (selected.HasValue) desk.HideSticky(selected.Value); }
    private void ArchiveClick(object sender, RoutedEventArgs e) { if (selected.HasValue) desk.ChangeState(selected.Value, "archive"); }
    private void TrashClick(object sender, RoutedEventArgs e)
    {
        if (selected is not Guid id || EditorCrumple.IsPlaying || desk.Store.Find(id)?.Note is not { DeletedAt: null }) return;
        EditBody.EndEdit();
        desk.ChangeState(id, "trash", animateSticky: false);
        if (desk.Settings.Animations && SystemParameters.ClientAreaAnimation && EditorCrumple.TryPlay(EditorPaper, FinishCrumple))
        {
            EditorPaper.IsEnabled = false;
            EditorPaper.Opacity = 0;
            EditorActions.IsEnabled = false;
        }
        if (vm.Filter != "trash") Cards.UnselectAll();
        Refresh();
    }

    private void FinishCrumple()
    {
        EditorPaper.Opacity = 1;
        EditorPaper.IsEnabled = true;
        EditorActions.IsEnabled = true;
        LoadEditor();
    }

    internal void StopMotion()
    {
        SampleDrag.Cancel();
        Workspace.BeginAnimation(OpacityProperty, null);
        EditorCrumple.FinishNow();
    }
    private void RestoreClick(object sender, RoutedEventArgs e) { if (selected.HasValue) desk.ChangeState(selected.Value, "restore"); }
    private void FileMenuClick(object sender, RoutedEventArgs e)
    {
        var actions = new List<(string, string?, RoutedEventHandler)>
        {
            (L.T("Вырезать фрагмент…"), "Clip", (_, _) => desk.CaptureScreenClip()),
            (L.T("Импортировать заметки…"), "Import", ImportClick), (L.T("Экспортировать копию…"), "Export", ExportClick),
            (L.T("Восстановить резервную копию…"), "Undo", RestoreBackupClick),
            (L.T("Выйти из PaperDesk"), "Exit", (_, _) => desk.Exit())
        };
        OpenMenu((Button)sender, actions);
    }
    private void NoteMenuClick(object sender, RoutedEventArgs e)
    {
        var store = desk.Store;
        if (selected is not Guid id || store.Find(id)?.Note is not { } note) return;
        var button = (Button)sender;
        var actions = new List<(string, string?, RoutedEventHandler)>();
        if (note.DeletedAt != null)
        {
            actions.Add((L.T("Удалить навсегда"), "Trash", PurgeClick));
            OpenMenu(button, actions);
            return;
        }
        actions.Add((L.T("Дублировать заметку"), "Copy", (_, _) =>
        {
            if (!ReferenceEquals(store, desk.Store)) return;
            desk.FlushWindows();
            if (store.Duplicate(id) is Guid copy) OpenNote(copy);
        }));
        actions.Add((L.T("Размер текста…"), "Type", (_, _) =>
        {
            if (ReferenceEquals(store, desk.Store)) OpenTextSize(button, id);
        }));
        if (note.ArchivedAt == null)
        {
            var placement = desk.Store.GetPlacement(id);
            if (desk.Settings.StackedNotes)
            {
                actions.Add((L.T("В стопку…"), "Stack", (_, _) =>
                {
                    if (ReferenceEquals(store, desk.Store)) StackMenu.Assign(desk, button, [id]);
                }));
                if (placement.StackId.HasValue)
                    actions.Add((L.T("Извлечь из стопки"), "Extract", (_, _) =>
                    {
                        if (ReferenceEquals(store, desk.Store)) desk.ExtractFromStack([id]);
                    }));
            }
            if (desk.IsOnDesktop(placement)) actions.Add((L.T("Скрыть со стола"), "Hidden", HideClick));
            actions.Add((L.T("В архив"), "Archive", ArchiveClick));
        }
        actions.Add((L.T("В корзину"), "Trash", TrashClick));
        OpenMenu(button, actions);
    }

    private void AppearanceClick(object sender, RoutedEventArgs e)
    {
        if (selected is not Guid id) return;
        if (appearance != null) appearance.IsOpen = false;
        var popup = StickyTools.CreateAppearance(desk, id, (Button)sender, EditorPaper, PlacementMode.Left, _ => LoadEditor());
        appearance = popup;
        popup.Closed += (_, _) => { if (appearance == popup) appearance = null; };
        popup.IsOpen = true;
    }
    private void OpenTextSize(Button button, Guid id)
    {
        var store = desk.Store;
        var current = store.GetPlacement(id).FontSize;
        var sizes = new double[] { 12, 14, 17, 20, 24, 28, 32 }.Append(current).Distinct().Order();
        OpenMenu(button, sizes.Select(size =>
            ((current == size ? "✓  " : "") + size.ToString("0.#"), (string?)null, (RoutedEventHandler)((_, _) =>
            {
                if (!ReferenceEquals(store, desk.Store) || store.Find(id) == null) return;
                store.SavePlacement(store.GetPlacement(id) with { FontSize = size });
                LoadEditor();
            }))));
    }
    internal static void OpenMenu(Button button, IEnumerable<(string Label, string? Icon, RoutedEventHandler Handler)> actions)
    {
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        foreach (var (label, icon, handler) in actions)
        {
            if (icon is "Exit" or "Trash" && menu.Items.Count > 0) menu.Items.Add(new Separator());
            var item = new MenuItem { Header = label };
            if (icon != null) item.Icon = new InkIcon { Kind = icon, Width = 16, Height = 16 };
            if (icon == "Trash") item.SetResourceReference(ForegroundProperty, "WarningInk");
            if (icon == "Exit") System.Windows.Automation.AutomationProperties.SetAutomationId(item, "ExitPaperDesk");
            item.Click += handler;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
    private void UndoClick(object sender, RoutedEventArgs e) => desk.Undo();
    private void FavoriteClick(object sender, RoutedEventArgs e) { if (selected.HasValue) { var p = desk.Store.GetPlacement(selected.Value); desk.Store.SavePlacement(p with { Favorite = !p.Favorite }); } }
    private void ConflictClick(object sender, RoutedEventArgs e)
    {
        if (selected is Guid id && desk.Store.Find(id) is { Conflict: not null })
            new ConflictWindow(desk, id) { Owner = this }.ShowDialog();
    }
    private async void RestoreBackupClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Восстановить резервную копию…"),
            Filter = L.T("Резервная копия JSON|*.json"),
            InitialDirectory = Directory.Exists(desk.BackupFolder) ? desk.BackupFolder : desk.DataRoot,
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var file = dialog.FileName;
            var root = desk.DataRoot;
            string restored;
            try { restored = await Task.Run(() => ProfileBackups.Restore(file, root)); }
            catch (LargeBackupException ex)
            {
                if (MessageBox.Show(this, ex.Message + "\n\n" +
                    L.T("Для больших копий потребуется больше памяти. Импортировать выбранные файлы?"),
                    dialog.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                restored = await Task.Run(() => ProfileBackups.Restore(file, root, allowLargeBackup: true));
            }
            if (MessageBox.Show(this, L.T("Копия восстановлена в отдельный профиль. Открыть его?") + "\n\n" + restored,
                    "PaperDesk", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            start.ArgumentList.Add("--data"); start.ArgumentList.Add(restored);
            using var process = System.Diagnostics.Process.Start(start);
        }
        catch (Exception error) when (IsFileOperationError(error) || error is System.ComponentModel.Win32Exception)
        {
            ErrorLog.Write(desk.DataRoot, ErrorLog.Area.Import, error);
            MessageBox.Show(this, L.T("Не удалось восстановить или открыть копию.") + "\n\n" + error.Message, "PaperDesk",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportClick(object sender, RoutedEventArgs e)
    {
        var store = desk.Store;
        desk.FlushWindows();
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "PaperDesk-" + DateTime.Now.ToString("yyyy-MM-dd"), Filter = L.T("Резервная копия JSON|*.json|Markdown|*.md") };
        if (dialog.ShowDialog(this) != true || !CheckFileProfile(store)) return;
        try { store.ExportFile(dialog.FileName, markdown: dialog.FilterIndex != 1); }
        catch (Exception ex) when (IsFileOperationError(ex))
        {
            ErrorLog.Write(desk.DataRoot, ErrorLog.Area.Export, ex);
            MessageBox.Show(this, ex.Message, L.T("Экспорт"));
        }
    }
    private void ImportClick(object sender, RoutedEventArgs e)
    {
        var store = desk.Store;
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Заметки|*.txt;*.md;*.json"), Multiselect = true };
        if (dialog.ShowDialog(this) != true || !CheckFileProfile(store)) return;
        try
        {
            try { store.ImportFiles(dialog.FileNames); }
            catch (LargeBackupException ex)
            {
                if (MessageBox.Show(this, ex.Message + "\n\n" +
                    L.T("Для больших копий потребуется больше памяти. Импортировать выбранные файлы?"),
                    L.T("Импорт"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes ||
                    !CheckFileProfile(store)) return;
                store.ImportFiles(dialog.FileNames, allowLargeBackup: true);
            }
        }
        catch (Exception ex) when (IsFileOperationError(ex))
        {
            ErrorLog.Write(desk.DataRoot, ErrorLog.Area.Import, ex);
            MessageBox.Show(this, ex.Message, L.T("Импорт"));
            return;
        }
        Refresh();
    }

    private static bool IsFileOperationError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or SqliteException or JsonException;

    private bool CheckFileProfile(NoteStore store)
    {
        if (ReferenceEquals(desk.Store, store)) return true;
        MessageBox.Show(this, L.T("Профиль сменился. Повторите действие в нужном аккаунте."), "PaperDesk");
        return false;
    }
}
