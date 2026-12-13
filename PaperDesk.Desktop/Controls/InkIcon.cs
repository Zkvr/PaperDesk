namespace PaperDesk.Desktop.Controls;

/// <summary>Consistent strokes at every screen scale, including Windows without the Fluent font.</summary>
public sealed class InkIcon : FrameworkElement
{
    private static readonly IReadOnlyDictionary<string, Geometry> Shapes = new Dictionary<string, string>
    {
        ["Notes"] = "M6 3H18Q21 3 21 6V14L14 21H6Q3 21 3 18V6Q3 3 6 3Z M14 21V16Q14 14 16 14H21 M7.5 8H16.5 M7.5 12H11",
        ["Monitor"] = "M4 4H20Q22 4 22 6V15Q22 17 20 17H4Q2 17 2 15V6Q2 4 4 4Z M12 17V21 M8 21H16",
        ["Hidden"] = "M2.5 2.5L21.5 21.5 M5.3 6.7Q3.4 8.3 1.5 12Q8 23.1 17 17.4 M8.7 5.2Q17 2.8 22.5 12Q21.3 14.2 19.7 15.7 M9.7 9.7A3.25 3.25 0 0 0 14.3 14.3",
        ["Star"] = "M12 2.25L15.1 8.4L22 9.4L17 14.25L18.2 21.25L12 18L5.8 21.25L7 14.25L2 9.4L8.9 8.4Z",
        ["Archive"] = "M3 3.5H21V8H3Z M4.5 8V18.8Q4.5 20.5 6.2 20.5H17.8Q19.5 20.5 19.5 18.8V8 M9 12H15",
        ["Trash"] = "M3 5.5H21 M8.5 5.5V3.8Q8.5 2.5 10 2.5H14Q15.5 2.5 15.5 3.8V5.5 M5.2 5.5L6 19Q6.1 21.5 8.5 21.5H15.5Q17.9 21.5 18 19L18.8 5.5 M10 10V17 M14 10V17",
        ["Warning"] = "M10 4Q12 .6 14 4L22 18Q23.5 21 20 21H4Q.5 21 2 18Z M12 9V13 M12 16.8V17",
        ["Folder"] = "M4.5 4H9L11.8 7H19.5Q22 7 22 9.5V17.5Q22 20 19.5 20H4.5Q2 20 2 17.5V6.5Q2 4 4.5 4Z M2 10H22",
        ["Stack"] = "M2 7.5L12 2.5L22 7.5L12 12.5Z M2 12L12 17L22 12 M2 16.5L12 21.5L22 16.5",
        ["Settings"] = "M9.6 2.2H14.4L15 4.8L17 6L19.6 5.3L22 9.3L20 11V13L22 14.7L19.6 18.7L17 18L15 19.2L14.4 21.8H9.6L9 19.2L7 18L4.4 18.7L2 14.7L4 13V11L2 9.3L4.4 5.3L7 6L9 4.8Z M15.5 12A3.5 3.5 0 1 1 8.5 12A3.5 3.5 0 1 1 15.5 12Z",
        ["File"] = "M5 11V4Q5 2.5 6.5 2.5H14L20 8.5V20Q20 21.5 18.5 21.5H6.5Q5 21.5 5 20V11 M14 2.5V9H20 M9 12.5H16 M9 16.5H14",
        ["Clip"] = "M3.3 6.3A3 3 0 1 1 9.3 6.3A3 3 0 1 1 3.3 6.3 M3.3 17.7A3 3 0 1 1 9.3 17.7A3 3 0 1 1 3.3 17.7 M8.55 8.55L20 20 M8.55 15.45L20 4",
        ["Add"] = "M12 4V20 M4 12H20",
        ["Down"] = "M5.5 9L12 15.5L18.5 9",
        ["Right"] = "M9 5.5L15.5 12L9 18.5",
        ["Search"] = "M18 10.5A7.5 7.5 0 1 1 3 10.5A7.5 7.5 0 1 1 18 10.5 M16 16L21 21",
        ["Help"] = "M22 12A10 10 0 1 1 2 12A10 10 0 1 1 22 12 M9.4 9Q9.7 6.8 12.2 6.8C15.5 6.8 15.9 10 13.6 11.6Q12 12.5 12 13.8 M12 17V17.15",
        ["Grid"] = "M3 3H10V10H3Z M14 3H21V10H14Z M3 14H10V21H3Z M14 14H21V21H14Z",
        ["List"] = "M3 5H5 M9 5H21 M3 12H5 M9 12H21 M3 19H5 M9 19H21",
        ["Select"] = "M5.5 3H18.5Q21 3 21 5.5V18.5Q21 21 18.5 21H5.5Q3 21 3 18.5V5.5Q3 3 5.5 3Z M7 12L10.5 15.5L17 8.5",
        ["Sort"] = "M3 6H14 M3 12H11 M3 18H8 M17 6V19L13.5 15.5 M17 19L20.5 15.5",
        ["Photo"] = "M5 3H19Q21.5 3 21.5 5.5V18.5Q21.5 21 19 21H5Q2.5 21 2.5 18.5V5.5Q2.5 3 5 3Z M3 17L8.5 11.5L14 17 M11.5 14.5L16 10L21.5 15.5 M10 7.5A1.5 1.5 0 1 1 7 7.5A1.5 1.5 0 1 1 10 7.5Z",
        ["Pin"] = "M13 3L21 11L18 12L14 15L13 19L5 11L9 10L12 6Z M9 15L3 21",
        ["Close"] = "M5 5L19 19 M19 5L5 19",
        ["Flip"] = "M3 12A9 9 0 0 1 19 6.5L21 9 M21 4V9H16 M21 12A9 9 0 0 1 5 17.5L3 15 M3 20V15H8",
        ["Link"] = "M10 14L14 10 M13 16L10 19A4.3 4.3 0 1 1 4 13L7 10Q9.5 7.5 12 9 M11 8L14 5A4.3 4.3 0 1 1 20 11L17 14Q14.5 16.5 12 15",
        ["Undo"] = "M9 4L3 10L9 16 M4 10H15Q21 10 21 15Q21 20 15 20H12",
        ["Check"] = "M4 12L10 18L20 6",
        ["Copy"] = "M 10,8 H19 Q21,8 21,10 V19 Q21,21 19,21 H10 Q8,21 8,19 V10 Q8,8 10,8 Z M15,4 Q15,3 13,3 H5 Q3,3 3,5 V14 Q3,16 5,16",
        ["Import"] = "M12,3 V15 M7,10 L12,15 L17,10 M3,15 V19 Q3,21 5,21 H19 Q21,21 21,19 V15",
        ["Export"] = "M12,15 V3 M7,8 L12,3 L17,8 M3,15 V19 Q3,21 5,21 H19 Q21,21 21,19 V15",
        ["Exit"] = "M10,4 H5 Q3,4 3,6 V18 Q3,20 5,20 H10 M8,12 H21 M16,7 L21,12 L16,17",
        ["Type"] = "M4,8 V5 H20 V8 M12,6 V19 M8,19 H16",
        ["Edit"] = "M 15.5,4.5 L19.5,8.5 M 4,16 L16.5,3.5 Q18,2 20,4 Q22,6 20.5,7.5 L8,20 L3,21 Z",
        ["Extract"] = "M4,10 V18 Q4,20 6,20 H16 Q18,20 18,18 V14 M10,14 L20,4 M12.5,4 H20 V11.5",
        ["Trace"] = "M 3 12V5Q3 3 5 3H12 M8 18H5Q3 18 3 16 M12 3H16Q18 3 18 5V8 M9 9H21V21H9Z M12 17L17 12 M15 19L19 15",
        ["Eye"] = "M2 12Q12 -3 22 12Q12 27 2 12Z M15.2 12A3.2 3.2 0 1 1 8.8 12A3.2 3.2 0 1 1 15.2 12",
        ["Grip"] = "M8 5V5.2M16 5V5.2M8 12V12.2M16 12V12.2M8 19V19.2M16 19V19.2"
    }.ToDictionary(pair => pair.Key, pair =>
    {
        var shape = Geometry.Parse(pair.Value);
        shape.Freeze();
        return shape;
    });

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string),
        typeof(InkIcon), new FrameworkPropertyMetadata("Notes", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = Control.ForegroundProperty.AddOwner(typeof(InkIcon),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FilledProperty = DependencyProperty.Register(nameof(Filled), typeof(bool),
        typeof(InkIcon), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public bool Filled { get => (bool)GetValue(FilledProperty); set => SetValue(FilledProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(18, 18);

    protected override void OnRender(DrawingContext dc)
    {
        var scale = Math.Min(ActualWidth, ActualHeight) / 24;
        if (scale <= 0 || !Shapes.TryGetValue(Kind, out var shape)) return;
        var pen = new Pen(Foreground, Kind == "Grip" ? 4.1 : 1.85)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
        };
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, (ActualWidth - scale * 24) / 2, (ActualHeight - scale * 24) / 2));
        dc.DrawGeometry(Filled ? Foreground : null, pen, shape);
        dc.Pop();
    }
}
