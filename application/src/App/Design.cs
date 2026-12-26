namespace DramTester.App;

internal static class Design
{
    internal static readonly IBrush Ink = Brush.Parse("#EAF3FA"), Muted = Brush.Parse("#9CB3C6"),
        Mint = Brush.Parse("#59EBC4"), Red = Brush.Parse("#FF6969"), Amber = Brush.Parse("#FFB454"),
        Lilac = Brush.Parse("#B18BFF"), Rule = Brush.Parse("#284053"), Surface = Brush.Parse("#101E2B"),
        Black = Brush.Parse("#09141E"), Elevated = Brush.Parse("#162838");
    internal static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    internal static TextBlock T(string s = "", double size = 14, IBrush? color = null, bool bold = false, bool mono = false)
        => new()
        {
            Text = s,
            FontSize = size,
            Foreground = color ?? Ink,
            VerticalAlignment = V.Center,
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            FontFamily = mono ? Mono : new("Segoe UI")
        };
    internal static TextBlock Label(string s) => T(s, 12, Muted, true);
    internal static TextBlock Note(string s, IBrush? color = null)
    {
        var t = T(s, 13, color ?? Muted); t.TextWrapping = TextWrapping.Wrap; return t;
    }
    internal static Button Btn(string s, Action action, IBrush? color = null)
    {
        var b = new Button { Content = s, Classes = { "action" } };
        if (color != null) Fill(b, color);
        b.Click += (_, _) => action(); return b;
    }
    internal static void Fill(Button b, IBrush color)
    {
        b.Background = color; b.BorderBrush = color; b.Foreground = Black;
    }
    internal static ComboBox Pick(string[] options, int index = 0)
        => new() { ItemsSource = options, SelectedIndex = index };
    internal static CheckBox Check(string s, bool value = false) => new() { Content = s, IsChecked = value };
    internal static NumericUpDown Num(decimal value, decimal lo = 0, decimal hi = 65536, decimal step = 1)
        => new() { Minimum = lo, Maximum = hi, Value = value, Increment = step, ClipValueToMinMax = true };
    internal static int N(this NumericUpDown n) => checked((int)(n.Value ?? throw new InvalidOperationException("Brak wartości liczbowej.")));
    internal static TextBox Edit(string s = "", string? hint = null) => new() { Text = s, Watermark = hint, Classes = { "field" } };
    internal static ushort Hex(this TextBox t) => ushort.Parse(t.Text ?? "", NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    internal static StackPanel Stack(double gap, params Control[] widgets)
    {
        var p = new StackPanel { Spacing = gap }; foreach (var c in widgets) p.Children.Add(c); return p;
    }
    internal static StackPanel Line(double gap, params Control[] widgets)
    {
        var p = Stack(gap, widgets); p.Orientation = Orientation.Horizontal; return p;
    }
    internal static Grid Col(string sizes, params Control[] widgets) => Columns(new Grid(), sizes, widgets);
    internal static Grid Peers(params Control[] widgets) =>
        Columns(new PeerGrid(), string.Join(",", Enumerable.Repeat("*", widgets.Length)), widgets);
    static Grid Columns(Grid p, string sizes, Control[] widgets)
    {
        p.Classes.Add("columns");
        p.ColumnDefinitions = new(sizes);
        p.ColumnSpacing = 8;
        for (int i = 0; i < widgets.Length; i++) { Grid.SetColumn(widgets[i], i); p.Children.Add(widgets[i]); }
        return p;
    }
    internal static Grid Row(string sizes, params Control[] widgets)
    {
        var p = new Grid { RowDefinitions = new(sizes), RowSpacing = 8 };
        for (int i = 0; i < widgets.Length; i++) { Grid.SetRow(widgets[i], i); p.Children.Add(widgets[i]); }
        return p;
    }
    internal static Control Pair(string caption, Control widget) => Stack(4, Label(caption), widget);
    internal static Border Card(Control c, double pad = 16, IBrush? bg = null)
        => new() { Classes = { "card" }, Background = bg ?? Surface, BorderBrush = Rule, BorderThickness = new(1), CornerRadius = new(8), Padding = new(pad), Child = c };
    // Keep the overlay scrollbar in the card gutter rather than on the rightmost field.
    internal static ScrollViewer Scroll(Control c) => new()
    {
        Margin = new(0, 0, -12, 0), Content = new Border { Child = c, Padding = new(0, 0, 12, 0) },
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    internal static TextBlock Right(TextBlock value)
    {
        value.TextAlignment = TextAlignment.Right;
        value.TextTrimming = TextTrimming.CharacterEllipsis;
        return value;
    }
    internal static Control CaptionedAction(string glyph, string caption)
    {
        var icon = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(glyph), Width = 12, Height = 12, Stretch = Stretch.Uniform,
            VerticalAlignment = V.Center
        };
        icon.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, icon.GetObservable(TextBlock.ForegroundProperty));
        var text = new TextBlock { Text = caption, VerticalAlignment = V.Center };
        return Line(8, icon, text);
    }
    internal static Grid SheetRow(string columns, string[] cells, bool header, params int[] numbers)
    {
        var row = Col(columns);
        row.Classes.Add("sheetRow");
        row.Margin = new(12, 0, 16, 0);
        row.ColumnSpacing = 12;
        for (int i = 0; i < cells.Length; i++)
        {
            var t = T(cells[i], header ? 12 : 13, header ? Muted : Ink, header, true);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            if (numbers.Contains(i)) Right(t);
            if (!header) ToolTip.SetTip(t, cells[i]);
            Grid.SetColumn(t, i); row.Children.Add(t);
        }
        return row;
    }
    internal static Border Divider() => new() { Height = 1, Background = Rule };
    internal static void DrawText(DrawingContext dc, string label, double x, double y, IBrush? color = null, double size = 12,
        TextAlignment align = TextAlignment.Left)
    {
        var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(Mono), size, color ?? Muted);
        double offset = align switch { TextAlignment.Center => text.Width / 2, TextAlignment.Right => text.Width, _ => 0 };
        dc.DrawText(text, new Point(x - offset, y));
    }
}

// Grid's ordinary star rounding gives a spare pixel to one of the buttons.
// For equally weighted peers, put that remainder in the gutters instead.
// The first and last controls stay flush with the enclosing card.
internal sealed class PeerGrid : Grid
{
    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = Children.Count;
        if (count < 2) return base.ArrangeOverride(finalSize);
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        double available = Math.Round(finalSize.Width * scale);
        double width = Math.Max(0, Math.Round((available - ColumnSpacing * scale * (count - 1)) / count));
        for (int i = 0; i < count; i++)
        {
            double x = Math.Round(i * (available - width) / (count - 1));
            Children[i].Arrange(new Rect(x / scale, 0, width / scale, finalSize.Height));
        }
        return finalSize;
    }
}

// Keep header and command bars stationary; give the scrolling body an
// integral number of rows. The timing grid has no gap after the last row.
internal sealed class RowViewport : Decorator
{
    readonly int trailingGap;
    public RowViewport(Control content, int gap = 0)
    {
        Child = content;
        trailingGap = gap;
    }

    Size Viewport(Size size)
    {
        const double pitch = 36;
        double height = Math.Floor((size.Height + trailingGap) / pitch) * pitch - trailingGap;
        return new(size.Width, height > 0 ? height : size.Height);
    }

    protected override Size MeasureOverride(Size availableSize) => base.MeasureOverride(Viewport(availableSize));

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child!.Arrange(new Rect(Viewport(finalSize)));
        return finalSize;
    }
}
