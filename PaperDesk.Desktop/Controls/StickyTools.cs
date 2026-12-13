using System.Windows.Controls.Primitives;
using PaperDesk.Desktop.Services;

namespace PaperDesk.Desktop.Controls;

public static class StickyTools
{
    public static Popup CreateAppearance(DeskController desk, Guid id, FrameworkElement button, FrameworkElement anchor,
        PlacementMode side, Action<Placement> apply, Action<Size>? resize = null)
    {
        var store = desk.Store;
        var current = store.GetPlacement(id);
        var panel = new StackPanel { Width = 271, Margin = new Thickness(16) };
        var popup = CreatePopup(desk, anchor, new ScrollViewer
        {
            MaxHeight = Math.Min(530, SystemParameters.WorkArea.Height - 60), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel
        }, side);
        panel.Children.Add(new TextBlock { Text = L.T("Оформление листика"), FontSize = 17, FontWeight = FontWeights.SemiBold });
        var colors = new PaperColorPicker { SelectedColor = current.Color };
        var header = new DockPanel { Margin = new Thickness(0, 10, 0, 3) };
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (pastel, name) in new[] { (false, "Яркие"), (true, "Пастельные") })
        {
            var tab = new RadioButton
            {
                Content = L.T(name), Style = (Style)Application.Current.FindResource("NavItem"),
                FontSize = 12, Padding = new Thickness(8, 4, 8, 4), IsChecked = colors.IsPastel == pastel
            };
            tab.Checked += (_, _) => colors.ShowPalette(pastel);
            tabs.Children.Add(tab);
        }
        DockPanel.SetDock(tabs, Dock.Right);
        header.Children.Add(tabs);
        header.Children.Add(Caption("Цвет бумаги", 0));
        panel.Children.Add(header);
        colors.ColorSelected += color => Save(p => p with { Color = color });
        panel.Children.Add(colors);

        var options = new Grid { Margin = new Thickness(0, 11, 0, 0) };
        options.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        options.ColumnDefinitions.Add(new ColumnDefinition());
        panel.Children.Add(options);
        Choice("Фактура", current.Texture, [("fibres", "Волокна"), ("smooth", "Гладкая"), ("linen", "Лён")],
            value => Save(p => p with { Texture = value }), TextureSample);
        Choice("Углы", current.Corners, [("folded", "Загнутый уголок"), ("round", "Скруглённые"), ("square", "Прямые")],
            value => Save(p => p with { Corners = value }));
        Choice("Тень", current.Shadow, [("none", "Без тени"), ("soft", "Мягкая"), ("deep", "Глубокая")],
            value => Save(p => p with { Shadow = value }));
        var transparency = (int)Math.Round((1 - current.Opacity) * 100);
        var maxTransparency = (int)Math.Round((1 - Placement.MinimumOpacity) * 100);
        var percentages = new[] { 0, 4, 8, 12, maxTransparency, transparency }.Distinct().Order()
            .Select(percent => (percent, $"{percent}%")).ToArray();
        Choice("Прозрачность", transparency, percentages, value => Save(p => p with { Opacity = 1 - value / 100d }));
        Choice("Шрифт", current.Font, PaperType.Families.Select(name => (name, name)).ToArray(),
            value => Save(p => p with { Font = value }));

        if (resize != null)
        {
            panel.Children.Add(Caption("Размер листика", 11));
            var sizes = new NoteSizePicker();
            sizes.SizeSelected += resize;
            panel.Children.Add(sizes);
        }

        popup.Opened += (_, _) => colors.Children.OfType<Button>().FirstOrDefault(swatch =>
            string.Equals((string)swatch.Tag, PaperPalette.Normalize(current.Color), StringComparison.OrdinalIgnoreCase))?.Focus();
        panel.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Escape || options.Children.OfType<ComboBox>().Any(box => box.IsDropDownOpen)) return;
            popup.IsOpen = false;
            button.Focus();
            e.Handled = true;
        };
        return popup;

        void Save(Func<Placement, Placement> edit)
        {
            if (!ReferenceEquals(store, desk.Store) || store.Find(id) is not { Note.DeletedAt: null }) { popup.IsOpen = false; return; }
            var value = edit(store.GetPlacement(id));
            store.SavePlacement(value);
            apply(value);
        }

        TextBlock Caption(string label, double top)
        {
            var caption = new TextBlock { Text = L.T(label), Margin = new Thickness(0, top, 0, 4), VerticalAlignment = VerticalAlignment.Center };
            caption.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
            return caption;
        }

        object TextureSample(string texture, string label)
        {
            var sample = new Border { Width = 27, Height = 17, CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 7, 0), Child = new Border
                { Background = PaperSurface.TextureBrush(texture), CornerRadius = new CornerRadius(3) } };
            sample.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(colors.SelectedColor)) { Source = colors });
            return new StackPanel { Orientation = Orientation.Horizontal, Children =
                { sample, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } } };
        }

        void Choice<T>(string label, T value, (T Value, string Label)[] entries, Action<T> select,
            Func<T, string, object>? content = null) where T : notnull
        {
            var row = options.RowDefinitions.Count;
            options.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var caption = Caption(label, 0);
            Grid.SetRow(caption, row);
            options.Children.Add(caption);
            var combo = new ComboBox { Margin = new Thickness(0, 2, 0, 2), FontSize = 12 };
            foreach (var entry in entries)
            {
                var name = L.T(entry.Label);
                var item = new ComboBoxItem { Content = content?.Invoke(entry.Value, name) ?? name, Tag = entry.Value };
                System.Windows.Automation.AutomationProperties.SetName(item, name);
                combo.Items.Add(item);
            }
            combo.SelectedIndex = Array.FindIndex(entries, entry => EqualityComparer<T>.Default.Equals(entry.Value, value));
            System.Windows.Automation.AutomationProperties.SetLabeledBy(combo, caption);
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is ComboBoxItem { Tag: T selected }) select(selected);
            };
            Grid.SetRow(combo, row);
            Grid.SetColumn(combo, 1);
            options.Children.Add(combo);
        }
    }

    public static Popup CreateActions(DeskController desk, Guid id, FrameworkElement target, Action<Placement> apply)
    {
        var store = desk.Store;
        var current = store.GetPlacement(id);
        var panel = new StackPanel { Margin = new Thickness(10), Width = 235 };
        var popup = CreatePopup(desk, target, panel, PlacementMode.Bottom);
        void Save(Func<Placement, Placement> change)
        {
            if (!ReferenceEquals(store, desk.Store) || store.Find(id) is not { Note.DeletedAt: null })
            { popup.IsOpen = false; return; }
            var value = change(store.GetPlacement(id));
            store.SavePlacement(value);
            apply(value);
        }

        var font = new ComboBox
        {
            ItemsSource = PaperType.Families, SelectedItem = current.Font,
            FontSize = 13, Margin = new Thickness(3, 3, 3, 5)
        };
        System.Windows.Automation.AutomationProperties.SetName(font, L.T("Шрифт"));
        font.SelectionChanged += (_, _) =>
        {
            if (font.SelectedItem is string name) Save(p => p with { Font = name });
        };
        panel.Children.Add(font);

        var sizeRow = new DockPanel { Margin = new Thickness(8, 0, 3, 0) };
        var stepper = new StackPanel { Orientation = Orientation.Horizontal };
        var size = new TextBlock
        {
            Text = current.FontSize.ToString("0"), TextAlignment = TextAlignment.Center, Width = 30,
            VerticalAlignment = VerticalAlignment.Center, FontSize = 14, FontWeight = FontWeights.SemiBold
        };
        var decrease = Step("−", "Уменьшить текст");
        var increase = Step("+", "Увеличить текст");
        decrease.Click += (_, _) => ResizeText(-2);
        increase.Click += (_, _) => ResizeText(2);
        ShowSize(current.FontSize);
        stepper.Children.Add(decrease);
        stepper.Children.Add(size);
        stepper.Children.Add(increase);
        DockPanel.SetDock(stepper, Dock.Right);
        sizeRow.Children.Add(stepper);
        sizeRow.Children.Add(new TextBlock { Text = L.T("Размер текста"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(sizeRow);
        var line = new Border { Height = 1, Margin = new Thickness(6, 6, 6, 6) };
        line.SetResourceReference(Border.BackgroundProperty, "Hairline");
        panel.Children.Add(line);

        AddCommand("Star", current.Favorite ? "Убрать из избранного" : "В избранное",
            () => Save(p => p with { Favorite = !p.Favorite }), filled: current.Favorite);
        AddCommand("Notes", "Открыть менеджер", desk.ShowManager);
        if (desk.Settings.StackedNotes)
        {
            AddCommand("Stack", "В стопку…", () => StackMenu.Assign(desk, target, [id]));
            if (current.StackId is Guid project && DeskController.IsProject(store.GetStack(project)))
            {
                AddCommand("Folder", "Открыть проект", () => desk.ShowProjects(project));
                AddCommand(current.BesideStack ? "Stack" : "Extract", current.BesideStack ? "Вернуть в стопку" : "Положить рядом",
                    () => desk.PlaceBeside(id, !current.BesideStack));
                if (desk.FocusedProjectId == project) AddCommand("Undo", "Вернуть стол", desk.LeaveProject);
            }
            else if (desk.SurfaceStack(id).HasValue)
                AddCommand("Extract", "Извлечь из стопки", () => desk.ExtractFromStack([id]));
        }
        if (desk.SurfaceStack(id) is Guid group && (group != Guid.Empty || desk.StackNotes(group).Count > 1))
            AddCommand("Close", "Закрыть стопку", () => desk.CloseStack(group));
        AddCommand("Archive", "В архив", () => desk.ChangeState(id, "archive"));
        AddCommand("Trash", "В корзину", () => desk.ChangeState(id, "trash"), danger: true);

        panel.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Escape || font.IsDropDownOpen) return;
            popup.IsOpen = false;
            target.Focus();
            e.Handled = true;
        };
        return popup;

        void ShowSize(double value)
        {
            size.Text = value.ToString("0");
            decrease.IsEnabled = value > 12;
            increase.IsEnabled = value < 32;
        }

        void ResizeText(int delta)
        {
            Save(p => p with { FontSize = Math.Clamp(p.FontSize + delta, 12, 32) });
            if (popup.IsOpen) ShowSize(store.GetPlacement(id).FontSize);
        }

        static Button Step(string symbol, string label)
        {
            var control = new Button
            {
                Content = symbol, Width = 34, Height = 32, Padding = default, Margin = default,
                ToolTip = L.T(label), FontSize = 18
            };
            System.Windows.Automation.AutomationProperties.SetName(control, L.T(label));
            return control;
        }

        void AddCommand(string kind, string key, Action action, bool danger = false, bool filled = false)
        {
            var label = L.T(key);
            var line = new DockPanel();
            line.Children.Add(new InkIcon { Kind = kind, Filled = filled, Width = 17, Height = 17, Margin = new Thickness(0, 0, 11, 0) });
            line.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var control = new Button
            {
                Content = line, HorizontalContentAlignment = HorizontalAlignment.Stretch, FontSize = 13,
                Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(0, 1, 0, 1)
            };
            if (danger || filled) control.SetResourceReference(Control.ForegroundProperty, danger ? "WarningInk" : "Accent");
            System.Windows.Automation.AutomationProperties.SetName(control, label);
            control.Click += (_, _) =>
            {
                popup.IsOpen = false;
                if (ReferenceEquals(store, desk.Store) && store.Find(id) is { Note.DeletedAt: null }) action();
            };
            panel.Children.Add(control);
        }
    }

    public static Popup CreateStackPicker(DeskController desk, Guid active, FrameworkElement target)
    {
        var panel = new StackPanel { Margin = new Thickness(10), Width = 240 };
        var popup = CreatePopup(desk, target, panel, PlacementMode.Top);
        if (desk.SurfaceStack(active) is not Guid group) return popup;
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        if (group != Guid.Empty)
        {
            var rename = new Button
            {
                Content = new InkIcon { Kind = "Edit", Width = 16, Height = 16 },
                Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0),
                ToolTip = L.T("Переименовать стопку")
            };
            System.Windows.Automation.AutomationProperties.SetName(rename, L.T("Переименовать стопку"));
            DockPanel.SetDock(rename, Dock.Right);
            heading.Children.Add(rename);
            rename.Click += (_, _) => { popup.IsOpen = false; StackMenu.Rename(desk, group, target); };
        }
        heading.Children.Add(new TextBlock
        {
            Text = group == Guid.Empty ? L.T("Листики") : desk.StackName(group),
            TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, Foreground = (Brush)Application.Current.FindResource("MutedInk"),
            Margin = new Thickness(8, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
            ToolTip = group == Guid.Empty ? null : desk.StackName(group)
        });
        panel.Children.Add(heading);
        var rows = new StackPanel();
        panel.Children.Add(new ScrollViewer
        {
            Content = rows, MaxHeight = 285, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = true
        });

        Button? current = null;
        var notes = desk.StackNotes(group);
        for (var index = 0; index < notes.Count; index++)
        {
            var note = notes[index];
            var title = string.IsNullOrWhiteSpace(note.Title) ? L.T("Без названия") : note.Title;
            var selected = note.Id == active;
            var row = new DockPanel();
            var number = new TextBlock
            {
                Text = (index + 1).ToString(), Width = 25, FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)Application.Current.FindResource("MutedInk")
            };
            row.Children.Add(number);
            row.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 10, Height = 10, Fill = PaperPalette.Brush(desk.Store.GetPlacement(note.Id).Color),
                Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis });
            var button = new Button
            {
                Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = title,
                Padding = new Thickness(8, 7, 8, 7), Margin = new Thickness(0, 1, 0, 1)
            };
            if (selected)
            {
                current = button;
                button.SetResourceReference(Control.BackgroundProperty, "AccentTint");
            }
            System.Windows.Automation.AutomationProperties.SetName(button, $"{index + 1}. {title}" + (selected ? L.T(", текущий листик") : ""));
            button.Click += (_, _) => { popup.IsOpen = false; desk.SelectStackNote(note.Id); };
            rows.Children.Add(button);
        }
        var actions = new UniformGrid { Rows = 1, Columns = 2, Margin = new Thickness(0, 7, 0, 0) };
        var minimize = new Button { Content = L.T("Свернуть"), Padding = new Thickness(8, 8, 8, 8), ToolTip = L.T("Восстановить можно через трей или горячую клавишу") };
        minimize.Click += (_, _) => { popup.IsOpen = false; desk.MinimizeStack(group); };
        var close = new Button
        {
            Content = new TextBlock { Text = L.T("Закрыть стопку"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
            Padding = new Thickness(8, 8, 8, 8), ToolTip = L.T("Листики останутся в менеджере")
        };
        close.Click += (_, _) => { popup.IsOpen = false; desk.CloseStack(group); };
        actions.Children.Add(minimize);
        actions.Children.Add(close);
        panel.Children.Add(actions);
        popup.Opened += (_, _) => { current?.BringIntoView(); current?.Focus(); };
        panel.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Escape) return;
            popup.IsOpen = false;
            target.Focus();
            e.Handled = true;
        };
        return popup;
    }

    internal static Popup CreatePopup(DeskController desk, FrameworkElement target, FrameworkElement content, PlacementMode placement)
    {
        var frame = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Child = content, Margin = new Thickness(8),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 4, Opacity = .2 }
        };
        frame.SetResourceReference(Border.BackgroundProperty, "DeskPopup");
        frame.SetResourceReference(Border.BorderBrushProperty, "Edge");
        frame.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, PaperType.Onest);
        frame.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Ink");
        return new Popup
        {
            PlacementTarget = target, Placement = placement, StaysOpen = false, AllowsTransparency = true,
            PopupAnimation = desk.Settings.Animations && SystemParameters.ClientAreaAnimation ? PopupAnimation.Fade : PopupAnimation.None,
            VerticalOffset = placement switch { PlacementMode.Top => -3, PlacementMode.Bottom => 7, _ => 0 }, Child = frame
        };
    }
}
