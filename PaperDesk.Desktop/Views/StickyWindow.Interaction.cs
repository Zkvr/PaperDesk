using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Effects;
using PaperDesk.Desktop.Controls;
using PaperDesk.Desktop.Win32Interop;

namespace PaperDesk.Desktop.Views;

internal enum SheetInteraction { Edit, Read, Trace }

public partial class StickyWindow
{
    internal SheetInteraction Interaction { get; private set; }
    internal Window? ReturnTab { get; private set; }

    internal void RefreshLanguage()
    {
        CloseTools();
        HideReturnTab();
        BodyBox.QueueWebSync();
        ApplyLayer();
    }

    private void ConfigureInteraction()
    {
        LocationChanged += (_, _) => PositionReturnTab();
        SizeChanged += (_, _) => PositionReturnTab();
        Closed += (_, _) => HideReturnTab();
        BodyBox.PreviewMouseDown += (_, e) =>
        {
            if (Interaction != SheetInteraction.Edit && !BodyBox.IsWebActive) e.Handled = true;
        };
        BodyBox.PreviewKeyDown += (_, e) =>
        {
            if (Interaction != SheetInteraction.Edit && !BodyBox.IsWebActive && e.Key != Key.Tab) e.Handled = true;
        };
        BodyBox.PreviewTextInput += (_, e) =>
        {
            if (Interaction != SheetInteraction.Edit) e.Handled = true;
        };
    }

    private void FinishPointerDrag(Point? pointer, Rect origin)
    {
        var pin = pointer is Point point && desk.Settings.PinOverApps &&
            Native.SurfaceBehind(new WindowInteropHelper(this).Handle,
                new Native.CursorPoint { X = (int)point.X, Y = (int)point.Y }) == DropSurface.Application;
        DragFinished(pointer, origin);
        if (!pin || !IsVisible || controllerClose || (Math.Abs(Left - origin.Left) + Math.Abs(Top - origin.Top) < 1)) return;
        var placement = desk.Store.GetPlacement(NoteId);
        if (placement.Topmost) return;
        try
        {
            var next = placement with { Topmost = true };
            desk.Store.SavePlacement(next);
            ApplyStyle(next);
            ApplyLayer();
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException)
        {
            desk.ReportPositionError(ex);
        }
    }

    private void ModeClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Width = 260, Margin = new Thickness(13, 12, 13, 14) };
        var popup = StickyTools.CreatePopup(desk, ModeButton, panel, PlacementMode.Bottom);
        var original = desk.Store.GetPlacement(NoteId);
        var applied = false;
        var strength = new Slider
        {
            Style = (Style)FindResource("DensitySlider"), Minimum = 25, Maximum = 100,
            SmallChange = 5, LargeChange = 10, TickFrequency = 5, IsSnapToTickEnabled = true,
            Value = original.TracingOpacity * 100, Margin = new Thickness(6, 6, 6, 0)
        };
        AutomationProperties.SetName(strength, L.T("Плотность кальки"));
        Add(SheetInteraction.Edit, "Edit", L.T("Редактировать"), L.T("Писать и отмечать задачи"));
        Add(SheetInteraction.Read, "Eye", L.T("Читать"), L.T("Поверх окон, без случайных правок"));
        Add(SheetInteraction.Trace, "Trace", L.T("Калька"), L.T("Нажатия проходят в окно под листом"));
        var label = new TextBlock { FontSize = 12, Margin = new Thickness(6, 10, 4, 0) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        label.Text = L.F("Плотность кальки · {0}%", Math.Round(strength.Value));
        panel.Children.Add(label);
        panel.Children.Add(strength);
        strength.ValueChanged += (_, _) =>
        {
            label.Text = L.F("Плотность кальки · {0}%", Math.Round(strength.Value));
            ShowTracingInk(strength.Value / 100);
        };
        var hint = new TextBlock
        {
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 9, 6, 0),
            Text = L.T("Чтобы вернуться, нажмите ярлычок с карандашом.")
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        panel.Children.Add(hint);
        // WPF can delay Closed until the fade finishes. A mode change must read
        // the chosen value immediately and leave no delayed write for the next sheet.
        popup.Closed += (_, _) => ApplyDensity();
        void ApplyDensity()
        {
            if (applied || original.NoteId != NoteId || !IsLoaded) return;
            applied = true;
            var current = desk.Store.GetPlacement(NoteId);
            if (Math.Abs(strength.Value / 100 - original.TracingOpacity) > .001)
            {
                try
                {
                    current = current with { TracingOpacity = strength.Value / 100 };
                    desk.Store.SavePlacement(current);
                }
                catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException)
                {
                    desk.ReportPositionError(ex);
                    current = desk.Store.GetPlacement(NoteId);
                }
            }
            ApplyInteractionStyle(current);
        }
        panel.PreviewKeyDown += (_, key) =>
        {
            if (key.Key == Key.Escape) { popup.IsOpen = false; key.Handled = true; ModeButton.Focus(); }
        };
        ShowTools(popup);

        void Add(SheetInteraction mode, string icon, string title, string detail)
        {
            var row = new DockPanel();
            row.Children.Add(new InkIcon { Kind = icon, Width = 18, Height = 18, Margin = new Thickness(1, 0, 10, 0) });
            var description = new TextBlock { Text = detail, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            description.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
            row.Children.Add(new StackPanel { Children =
            {
                new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold }, description
            } });
            var button = new Button
            {
                Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 7, 8, 7), Margin = new Thickness(0, 1, 0, 1)
            };
            AutomationProperties.SetAutomationId(button, "SheetMode" + mode);
            AutomationProperties.SetName(button, title);
            if (mode == Interaction)
            {
                button.SetResourceReference(BackgroundProperty, "AccentTint");
                popup.Opened += (_, _) => button.Focus();
            }
            button.Click += (_, _) =>
            {
                ApplyDensity();
                popup.IsOpen = false;
                SetInteraction(mode);
            };
            panel.Children.Add(button);
        }
    }

    internal void SetInteraction(SheetInteraction mode)
    {
        if (Interaction == mode || dragging || IsCrumpling) return;
        CloseTools();
        BodyBox.EndEdit();
        Flush();
        if (mode != SheetInteraction.Edit) ModeButton.Focus();
        var handle = new WindowInteropHelper(this).Handle;
        if (Interaction == SheetInteraction.Trace || mode == SheetInteraction.Trace)
        {
            if (!Native.SetClickThrough(handle, mode == SheetInteraction.Trace))
            {
                desk.ShowWarning(L.T("Не удалось изменить режим нажатий. Попробуйте ещё раз."));
                return;
            }
        }
        Interaction = mode;
        if (mode != SheetInteraction.Trace) HideReturnTab();
        TitleBox.IsReadOnly = mode != SheetInteraction.Edit;
        BodyBox.Focusable = mode == SheetInteraction.Edit;
        ModeIcon.Kind = mode == SheetInteraction.Read ? "Eye" : "Trace";
        ModeButton.Background = mode == SheetInteraction.Read ? new SolidColorBrush(Color.FromArgb(32, 35, 29, 48)) : Brushes.Transparent;
        DragHandle.Visibility = mode == SheetInteraction.Trace ? Visibility.Hidden : Visibility.Visible;
        RefreshContent();
        ApplyLayer();
    }

    private void ApplyInteractionStyle(Placement placement)
    {
        if (Interaction == SheetInteraction.Trace) ShowTracingInk(placement.TracingOpacity);
        else
        {
            Paper.PaperOpacity = placement.Opacity;
            StackBack1.Opacity = StackBack2.Opacity = 1;
            TitleBox.Effect = BodyBox.Effect = null;
            ClipFace.Opacity = Pictures.Opacity = 1;
        }
    }

    private void ShowTracingInk(double density)
    {
        Paper.PaperOpacity = density;
        // The two lower sheets would otherwise make the tracing paper opaque.
        StackBack1.Opacity = StackBack2.Opacity = 0;
        ClipFace.Opacity = Pictures.Opacity = density;
        if (BodyBox.Effect == null)
        {
            var halo = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 4, Color = Colors.White, Opacity = 1 };
            halo.Freeze();
            TitleBox.Effect = BodyBox.Effect = halo;
        }
    }

    private void ShowReturnTab()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == 0) return;
        Native.SetClickThrough(handle, true);
        if (ReturnTab != null) { PositionReturnTab(); return; }
        // A separate, small tool window is the only target while the entire layered sheet passes clicks through.
        var button = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Children =
                {
                    new InkIcon { Kind = "Edit", Width = 15, Height = 15, Margin = new Thickness(0, 0, 5, 0) },
                    new TextBlock { Text = L.T("Править"), FontSize = 12, FontWeight = FontWeights.SemiBold }
                }
            },
            Style = (Style)FindResource("AccentButton"), Margin = new Thickness(0), Padding = new Thickness(5, 1, 5, 1),
            ToolTip = L.T("Вернуть редактирование")
        };
        AutomationProperties.SetName(button, L.T("Вернуть редактирование"));
        AutomationProperties.SetAutomationId(button, "EditTracingPaper");
        button.Click += (_, _) =>
        {
            SetInteraction(SheetInteraction.Edit);
            if (Interaction == SheetInteraction.Edit && IsVisible) { Activate(); FocusEditor(); }
        };
        var tab = new Window
        {
            Width = 94, Height = 34, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
            Content = button, Owner = this, ShowActivated = false, Topmost = true,
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            WindowStartupLocation = WindowStartupLocation.Manual, FontFamily = PaperType.Onest,
            Left = Left + 20, Top = Top + 4
        };
        WindowMaterial.SetEnabled(tab, false);
        ReturnTab = tab;
        tab.Show();
        PositionReturnTab();
    }

    private void PositionReturnTab()
    {
        if (ReturnTab is not { IsLoaded: true } tab || !IsVisible) return;
        var location = PointToScreen(new Point(18, 5));
        Native.MoveWithoutActivate(new WindowInteropHelper(tab).Handle, (int)location.X, (int)location.Y);
    }

    private void HideReturnTab()
    {
        var tab = ReturnTab;
        ReturnTab = null;
        tab?.Close();
    }
}
