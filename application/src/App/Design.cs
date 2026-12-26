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
        var b = new Button { Content = s };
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
    internal static TextBox Edit(string s = "", string? hint = null) => new() { Text = s, Watermark = hint };
    internal static ushort Hex(this TextBox t) => ushort.Parse(t.Text ?? "", NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    internal static StackPanel Stack(double gap, params Control[] widgets)
    {
        var p = new StackPanel { Spacing = gap }; foreach (var c in widgets) p.Children.Add(c); return p;
    }
    internal static StackPanel Line(double gap, params Control[] widgets)
    {
        var p = Stack(gap, widgets); p.Orientation = Orientation.Horizontal; return p;
    }
    internal static Grid Col(string sizes, params Control[] widgets)
    {
        var p = new Grid { ColumnDefinitions = new(sizes), ColumnSpacing = 9 };
        for (int i = 0; i < widgets.Length; i++) { Grid.SetColumn(widgets[i], i); p.Children.Add(widgets[i]); }
        return p;
    }
    internal static Grid Row(string sizes, params Control[] widgets)
    {
        var p = new Grid { RowDefinitions = new(sizes), RowSpacing = 10 };
        for (int i = 0; i < widgets.Length; i++) { Grid.SetRow(widgets[i], i); p.Children.Add(widgets[i]); }
        return p;
    }
    internal static Control Pair(string caption, Control widget) => Stack(5, Label(caption), widget);
    internal static Border Card(Control c, double pad = 16, IBrush? bg = null)
        => new() { Background = bg ?? Surface, BorderBrush = Rule, BorderThickness = new(1), CornerRadius = new(7), Padding = new(pad), Child = c };
    internal static ScrollViewer Scroll(Control c) => new() { Content = c, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    internal static Border Divider() => new() { Height = 1, Background = Rule };
    internal static void DrawText(DrawingContext dc, string label, double x, double y, IBrush? color = null, double size = 12)
        => dc.DrawText(new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(Mono), size, color ?? Muted), new Point(x, y));
}
