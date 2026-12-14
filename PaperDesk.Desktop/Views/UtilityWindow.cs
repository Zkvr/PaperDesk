using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Shell;
using PaperDesk.Desktop.Controls;

namespace PaperDesk.Desktop.Views;

internal class UtilityWindow : Window
{
    private readonly TextBlock heading;
    private readonly Button close;
    private SizeChangedEventHandler? navigationHandler;
    private readonly List<RadioButton> tabs = [];
    protected void SelectSection(int index)
    {
        if (index >= 0 && index < tabs.Count) tabs[index].IsChecked = true;
    }
    protected void RefreshHeading(string title)
    {
        Title = heading.Text = title;
        close.ToolTip = L.T("Закрыть");
        AutomationProperties.SetName(close, L.T("Закрыть"));
    }

    protected UtilityWindow(string title, Window? owner, double width, double height)
    {
        Title = title;
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Owner = owner;
        Width = width;
        Height = height;
        MinWidth = 450;
        MinHeight = 315;
        WindowMaterial.FitToScreen(this);
        WindowStyle = WindowStyle.None;
        ShowInTaskbar = owner == null;
        WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "DeskFrame");
        SetResourceReference(ForegroundProperty, "Ink");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0)
        });

        var layout = new DockPanel();
        var titleBar = new DockPanel { Background = Brushes.Transparent, LastChildFill = true, Margin = new Thickness(14, 7, 7, 4) };
        close = new Button { Content = "\uE8BB", Style = (Style)FindResource("WindowButton") };
        AutomationProperties.SetName(close, L.T("Закрыть"));
        close.ToolTip = L.T("Закрыть");
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        titleBar.Children.Add(close);
        heading = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(9, 0, 0, 0) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        titleBar.Children.Add(new Image
        {
            Width = 27, Height = 27, Margin = new Thickness(6, 0, 0, 0),
            Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/PaperDesk;component/Assets/mark.png"))
        });
        titleBar.MouseLeftButtonDown += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); };
        titleBar.Children.Add(heading);
        DockPanel.SetDock(titleBar, Dock.Top);
        layout.Children.Add(titleBar);
        Body = new DockPanel();
        layout.Children.Add(Body);
        var frame = new Border { BorderThickness = new Thickness(1), Child = layout };
        frame.SetResourceReference(Border.BorderBrushProperty, "Edge");
        Content = frame;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && Keyboard.FocusedElement is not ComboBox { IsDropDownOpen: true }) { e.Handled = true; Close(); } };
    }

    protected DockPanel Body { get; }

    protected void AddSections(params (string Label, Panel Page)[] pages)
    {
        tabs.Clear();
        var rail = new WrapPanel();
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = pages[0].Page };
        var surface = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(18, 16, 12, 16), Child = scroll };
        surface.SetResourceReference(Border.BackgroundProperty, "DeskPanel");
        surface.SetResourceReference(Border.BorderBrushProperty, "Hairline");
        var pane = new DockPanel { Margin = new Thickness(14, 10, 16, 16) };
        DockPanel.SetDock(rail, Dock.Left);
        pane.Children.Add(rail);
        pane.Children.Add(surface);
        Body.Children.Add(pane);
        foreach (var (label, page) in pages)
        {
            var tab = new RadioButton { Content = label, Style = (Style)FindResource("NavItem"), IsChecked = page == pages[0].Page };
            tab.Checked += (_, _) =>
            {
                scroll.Content = page;
                scroll.ScrollToTop();
            };
            tabs.Add(tab);
            rail.Children.Add(tab);
        }
        AdaptNavigation(Width);
        if (navigationHandler != null) SizeChanged -= navigationHandler;
        navigationHandler = (_, e) => { if (e.WidthChanged) AdaptNavigation(e.NewSize.Width); };
        SizeChanged += navigationHandler;

        void AdaptNavigation(double width)
        {
            var compact = width < 660;
            DockPanel.SetDock(rail, compact ? Dock.Top : Dock.Left);
            rail.Orientation = Orientation.Horizontal;
            rail.Width = compact ? double.NaN : 172;
            rail.Margin = compact ? new Thickness(0, 0, 0, 7) : new Thickness(0, 1, 14, 0);
            foreach (RadioButton tab in rail.Children)
            {
                tab.Width = compact ? double.NaN : 171;
                tab.FontSize = compact ? 12 : 14;
                tab.Padding = compact ? new Thickness(10, 7, 10, 7) : new Thickness(12, 10, 12, 10);
            }
        }
    }

    protected static StackPanel Section(string title)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        panel.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        return panel;
    }

    protected static TextBlock Secondary(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        return block;
    }
}
