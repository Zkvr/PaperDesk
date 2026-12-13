using System.Windows.Automation;
using System.Windows.Data;
using PaperDesk.Desktop.ViewModels;

namespace PaperDesk.Desktop.Views;

internal sealed class ProjectPicker : UtilityWindow
{
    private ProjectPicker(Window owner) : base(L.T("Добавить из заметок"), owner, 540, 550) { }

    internal static IReadOnlyList<Guid> Pick(Window owner, NoteCard[] cards, string name)
    {
        var window = new ProjectPicker(owner);
        var panel = window.Body;
        panel.Margin = new Thickness(22, 6, 22, 16);
        var heading = Section(name);
        heading.Children.Add(Secondary(L.T("Выбранные листы перейдут в эту папку из прежних стопок.")));
        var search = new TextBox { Margin = new Thickness(0, 10, 0, 10) };
        AutomationProperties.SetName(search, L.T("Поиск заметок"));
        heading.Children.Add(search);
        DockPanel.SetDock(heading, Dock.Top);
        panel.Children.Add(heading);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0) };
        var add = new Button { Style = (Style)window.FindResource("AccentButton"), IsDefault = true, IsEnabled = false };
        buttons.Children.Add(new Button { IsCancel = true, Content = L.T("Отмена") });
        buttons.Children.Add(add);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        var selected = new HashSet<Guid>();
        var source = cards.Select(card => new Pickable(card, (key, value) =>
        {
            if (value) selected.Add(key);
            else selected.Remove(key);
            Label();
        })).ToArray();
        var rows = new ListBox
        {
            ItemsSource = source, Background = Brushes.Transparent, BorderThickness = default,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, ItemTemplate = (DataTemplate)owner.FindResource("PickSheet")
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(rows, ScrollBarVisibility.Disabled);
        var view = CollectionViewSource.GetDefaultView(rows.ItemsSource);
        view.Filter = item => item is Pickable entry && (entry.Card.Title.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase)
            || entry.Card.Preview.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase)
            || entry.Card.StackName.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase));
        search.TextChanged += (_, _) => view.Refresh();
        void Label()
        {
            add.IsEnabled = selected.Count != 0;
            add.Content = L.F("Переместить ({0})", selected.Count);
        }
        panel.Children.Add(cards.Length == 0 ? Secondary(L.T("Других активных листов пока нет.")) : rows);
        Label();
        add.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) => search.Focus();
        return window.ShowDialog() == true ? source.Where(row => row.Selected).Select(row => row.Card.Id).ToArray() : [];
    }

    private sealed class Pickable(NoteCard card, Action<Guid, bool> changed)
    {
        public NoteCard Card => card;
        public bool Selected
        {
            get;
            set
            {
                if (field == value) return;
                field = value;
                changed(card.Id, value);
            }
        }
    }
}
