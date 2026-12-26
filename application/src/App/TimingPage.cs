using Avalonia.Platform.Storage;

namespace DramTester.App;

internal sealed partial class Shell
{
    TimingProfile profile = TimingProfile.Create(100);
    double Clock => Device.Connected ? Device.MHz : profile.MHz;
    readonly Waveform wave = new();
    readonly StackPanel rows = Stack(4);
    readonly TextBlock validity = Note(""), clockLegend = T("", 13, Muted, false, true);
    readonly ComboBox timingSpeed = Pick(["80 ns", "100 ns", "120 ns", "150 ns", "Własny"], 1);
    readonly CheckBox experiment = Check("Eksperymentalny");
    readonly NumericUpDown initCount = Num(8, 8, 255), refreshRows = Num(256, 1, 256), windowUs = Num(4000, 1, 4000),
        outputNs = Num(6, 0, 10000, .1m), bufferNs = Num(13, 0, 10000, .1m), returnNs = Num(12, 0, 10000, .1m), setupNs = Num(6, 0, 10000, .1m);
    readonly CheckBox calibrated = Check("Opóźnienia z kalibracji sprzętowej");
    readonly Dictionary<string, (NumericUpDown value, TextBlock ticks, TextBlock effective, TextBlock delta, TextBlock state)> timingFields = [];
    bool editing;
    Control TimingPage()
    {
        var mode = Pick(["READ", "WRITE", "REFRESH", "INITIALIZATION", "READ → WRITE", "WRITE → READ"]);
        mode.SelectionChanged += (_, _) => { wave.Mode = mode.SelectedIndex; wave.Reset(); };
        timingSpeed.SelectionChanged += (_, _) =>
        {
            if (!editing && timingSpeed.SelectedIndex is >= 0 and < 4) SetProfile(TimingProfile.Create(TimingProfile.Speeds[timingSpeed.SelectedIndex], Clock));
        };
        experiment.IsCheckedChanged += (_, _) => { if (!editing) { profile.Experimental = experiment.IsChecked == true; UpdateTiming(true); } };
        wave.Edit += (key, value) =>
        {
            editing = true;
            profile.Values[key] = value; timingFields[key].value.Value = (decimal)value;
            editing = false; UpdateTiming(true);
        };
        var title = Col("*,120,152,120,120,120", T("Harmonogram cyfrowy", 18, Ink, true), timingSpeed, experiment,
            Btn("Domyślne", () => SetProfile(TimingProfile.Create(profile.Speed, Clock))),
            Btn("Import JSON", () => Run(ImportProfile)), Btn("Zapisz profil", () => Run(SaveProfile)));
        Grid TimingRow(params Control[] fields)
        {
            var line = Col("88,116,68,88,68,*", fields);
            line.Classes.Add("timingRow");
            // Include the stationary header and the scrollable body in the same scope.
            for (int i = 0; i < 5; i++) line.ColumnDefinitions[i].SharedSizeGroup = $"Timing{i}";
            for (int i = 1; i < 5; i++) if (fields[i] is TextBlock value) Right(value);
            fields[5].Margin = new(8, 0, 0, 0);
            return line;
        }
        var header = TimingRow(Label("PARAMETR"), Label("ZADANE • ns"), Label("TAKTY"), Label("EFEKT • ns"), Label("Δ ns"), Label("STATUS"));
        header.Height = 32; header.Children[1].Margin = new(0, 0, 9, 0);
        foreach (var k in profile.Values.Keys)
        {
            var n = Num(0, 0, 65535000, 1); n.FormatString = "0.###"; n.FontSize = 13; n.FontFamily = Mono; n.TextAlignment = TextAlignment.Right; n.ShowButtonSpinner = false;
            var ticks = T("", 13, Ink, false, true); var effective = T("", 13, Mint, false, true);
            var delta = T("", 13, Muted, false, true); var st = T("", 12);
            timingFields.Add(k, (n, ticks, effective, delta, st));
            n.ValueChanged += (_, _) =>
            {
                if (editing || n.Value is not decimal d) return;
                profile.Values[k] = (double)d; UpdateTiming(true);
            };
            rows.Children.Add(TimingRow(T(k=="tRC"?"Koniec PHY":k=="tRP"?"RP min":k, 13, Ink, true), n, ticks, effective, delta, st));
        }
        void ChangeBudget()
        {
            if (editing) return;
            profile.InitCycles = (int)(initCount.Value ?? 0); profile.RowsToRefresh = (int)(refreshRows.Value ?? 0);
            profile.WindowUs = (int)(windowUs.Value ?? 0);
            profile.FpgaOutputNs = (double)(outputNs.Value ?? 0); profile.BufferNs = (double)(bufferNs.Value ?? 0);
            profile.ReturnNs = (double)(returnNs.Value ?? 0); profile.SetupNs = (double)(setupNs.Value ?? 0);
            profile.Calibrated = calibrated.IsChecked == true; UpdateTiming(true);
        }
        foreach (var n in new[] { initCount, refreshRows, windowUs, outputNs, bufferNs, returnNs, setupNs })
            n.ValueChanged += (_, _) => ChangeBudget();
        calibrated.IsCheckedChanged += (_, _) => ChangeBudget();
        rows.Children.Add(Divider());
        rows.Children.Add(Stack(8, T("Inicjalizacja i refresh", 16, Ink, true),
            Peers(Pair("Cykle RAS", initCount), Pair("Wiersze", refreshRows), Pair("Okno • µs", windowUs)),
            T("Budżet toru • ns", 16, Ink, true),
            Peers(Pair("FPGA → wyjście", outputNs), Pair("AHCT245", bufferNs)),
            Peers(Pair("Powrót • LVC8T245", returnNs), Pair("Setup FPGA", setupNs)),
            calibrated, Note("Wartości domyślne to założenia projektowe, nie pomiar. Korekty opóźnień są zapisywane z profilem JSON.", Amber)));
        var validation = Scroll(validity); validation.Height = 32;
        var editor = Card(Row("Auto,*,Auto", header, new RowViewport(Scroll(rows), 4), validation));
        Grid.SetIsSharedSizeScope(editor, true);
        var diagram = Card(Row("Auto,*,Auto,Auto,Auto", Col("*,176,64", clockLegend, mode, Btn("1:1", wave.Reset)), wave,
            Note("Plan cyfrowy, nie pomiar. Zieleń: szacowane okno danych. Fiolet: SAMPLE. Trigger: +3 takty. Koniec PHY ≠ odstęp RAS. Narzut handshake: krok 37,037 ns."),
            Note("Przeciągnij RAS↑, CAS↓, CAS↑ lub SAMPLE. Kółko: zoom. Przeciągnięcie tła: przesuwanie."),
            Peers(Btn("Odczytaj z urządzenia", () => Run(async () => SetProfile(await Device.ReadTimingAsync(), true))),
                Btn("Zastosuj do urządzenia", () => Run(() => Device.ApplyAsync(ReadConfig()), "Zastosowano konfigurację"), Mint))));
        return Row("Auto,*", Card(title, 16), Col("*,600", diagram, editor));
    }
    void SetProfile(TimingProfile p, bool custom = false)
    {
        editing = true;
        try
        {
            profile = p with { Values = new(p.Values) };
            initCount.Value = p.InitCycles; refreshRows.Value = p.RowsToRefresh; windowUs.Value = p.WindowUs;
            outputNs.Value = (decimal)p.FpgaOutputNs; bufferNs.Value = (decimal)p.BufferNs;
            returnNs.Value = (decimal)p.ReturnNs; setupNs.Value = (decimal)p.SetupNs; calibrated.IsChecked = p.Calibrated;
            foreach (var pair in timingFields) pair.Value.value.Value = (decimal)p.Values[pair.Key];
            experiment.IsChecked = p.Experimental;
        }
        finally { editing = false; }
        UpdateTiming(custom);
    }
    void UpdateTiming(bool custom)
    {
        editing = true;
        try
        {
            int idx = custom ? 4 : Array.IndexOf(TimingProfile.Speeds, profile.Speed); timingSpeed.SelectedIndex = idx;
            for (int i = 0; i < speedButtons.Count; i++)
            {
                var b = speedButtons[i]; b.Foreground = i == idx ? Black : Ink; b.Background = i == idx ? Mint : Elevated; b.BorderBrush = i == idx ? Mint : Rule;
            }
            var errors = profile.Validate();
            validity.Text = errors.Length == 0 ? "✓  Kolejność zboczy i ograniczenia PHY poprawne. Limit = parametr pamięci." : string.Join(" • ", errors);
            validity.Foreground = errors.Length == 0 ? Mint : Red;
            clockLegend.Text = $"{profile.MHz:g} MHz  /  {1000 / profile.MHz:F3} ns";
            foreach (var r in profile.Rows())
            {
                if (!timingFields.TryGetValue(r.Name, out var f)) continue;
                f.ticks.Text = r.Ticks.ToString(); f.effective.Text = r.Effective.ToString("0.##"); f.delta.Text = r.Delta.ToString("+0.##;-0.##;0");
                f.state.Text = r.Status; f.state.Foreground = r.Status switch { "OK" => Mint, "Limit" => Muted, "EXP" => Amber, _ => Red };
            }
            wave.Profile = profile; wave.InvalidateVisual();
        }
        finally { editing = false; }
    }
    async Task ImportProfile()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Wczytaj profil JSON",
            AllowMultiple = false,
            FileTypeFilter = [new("JSON") { Patterns = ["*.json"] }]
        });
        if (files.Count == 0) return;
        await using var stream = await files[0].OpenReadAsync();
        var p = await JsonSerializer.DeserializeAsync<TimingProfile>(stream) ?? throw new InvalidDataException("Brak profilu");
        if (p.Validate() is { Length: > 0 } errors) throw new InvalidDataException(string.Join(" • ", errors));
        SetProfile(p, true);
    }
    async Task SaveProfile()
    {
        if (await PathFor("profil-" + profile.Speed, "json") is string file)
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(profile, Json));
    }
}

internal sealed class Waveform : Control
{
    public TimingProfile Profile = TimingProfile.Create(100);
    public int Mode, Trigger = 7, WidthTicks = 2;
    public event Action<string, double>? Edit;
    double zoom = 1, pan, start, offset;
    string? handle;
    static readonly string[] Names = ["RAS", "CAS", "WE", "OE", "ADDR", "DQ", "DIR", "SAMPLE", "TRIGGER"];
    double RowSize => Math.Max(20, (Bounds.Height - 95) / 9);
    double Y(int row) => 48 + row * RowSize;
    double Unit
    {
        get
        {
            var t = Profile.Schedule();
            return Math.Max(1, Bounds.Width - 100) * zoom / Math.Max(1, (t[5] + t[6] + 1) * (Mode >= 3 ? 2 : 1));
        }
    }
    double X(double tick) => 78 + Unit * (tick - pan);
    public void Reset() { zoom = 1; pan = 0; InvalidateVisual(); }
    public override void Render(DrawingContext dc)
    {
        base.Render(dc); dc.FillRectangle(Black, new Rect(Bounds.Size));
        if (Bounds.Width < 150 || Bounds.Height < 210) return;
        for (int i = 0; i < Names.Length; i++) DrawText(dc, Names[i], 7, Y(i) + 2, i == 7 ? Lilac : Muted, 12);
        var s = Profile.Schedule(); int lead = s[6], end = s[5], period = lead + end + 1;
        double ns = 1000 / Profile.MHz;
        using (dc.PushClip(new Rect(76, 0, Bounds.Width - 76, Bounds.Height)))
        {
            int major = Math.Max(1, (int)Math.Ceiling(54 / Unit));
            for (int i = Math.Max(0, (int)pan); X(i) < Bounds.Width; i++)
            {
                var x = X(i); bool bold = i % major == 0;
                if (bold && x + 44 <= Bounds.Width) { DrawText(dc, (i * ns).ToString("0.#"), x, 3); DrawText(dc, "#" + i, x, 20, Mint, 10); }
                if (bold || Unit >= 5) dc.DrawLine(new Pen(bold ? Rule : Surface), new(x, 34), new(x, Bounds.Height - 28));
            }
            for (int cycle = 0; cycle < (Mode >= 3 ? 2 : 1); cycle++)
            {
                bool write = Mode == 1 || Mode == 4 && cycle == 1 || Mode == 5 && cycle == 0, read = !write && Mode is not 2 and not 3;
                int a = period * cycle, r = a + lead, c = r + s[1], sample = r + s[2], ch = r + s[3], rh = r + s[4], z = r + end;
                void Pulse(int row, int left, int right, bool low, IBrush color)
                {
                    var p = new Pen(color, 1.8);
                    double y = Y(row) + (low ? 0 : 19), opposite = Y(row) + (low ? 19 : 0);
                    if (left == right) { dc.DrawLine(p, new(X(a), y), new(X(z), y)); return; }
                    Point[] pts = [new(X(a), y), new(X(left), y), new(X(left), opposite), new(X(right), opposite), new(X(right), y), new(X(z), y)];
                    for (int i = 1; i < pts.Length; i++) dc.DrawLine(p, pts[i - 1], pts[i]);
                }
                void Bus(int row, int left, int right, string text, IBrush color)
                {
                    var p = new Pen(color, 1.3); var y = Y(row); double l = X(left), h = X(right);
                    dc.DrawRectangle(null, p, new Rect(l, y, Math.Max(0, h - l), 20), 3, 3);
                    if (h - l > text.Length * 7 + 6) DrawText(dc, text, l + 5, y + 2, color);
                }
                Pulse(0, r, rh, true, Mint); Pulse(1, read || write ? c : a, read || write ? ch : a, true, Mint);
                Pulse(2, write ? r - 2 : a, write ? z : a, true, Mint); Pulse(3, read ? c : a, read ? ch : a, true, Mint);
                Bus(4, a, read || write ? r + s[0] : z, "ROW", Amber); if (write || read) Bus(4, r + s[0], z, "COL", Amber);
                if (read)
                {
                    int valid = r + Math.Max(Profile.Ticks(Profile.Values["tRAC"]), Math.Max(s[0] + Profile.Ticks(Profile.Values["tAA"]),
                        s[1] + Profile.Ticks(Math.Max(Profile.Values["tCAC"], Profile.Values["tOE"])))) +
                        Profile.Ticks(Math.Max(42, Profile.FpgaOutputNs + Profile.BufferNs + Profile.ReturnNs + Profile.SetupNs));
                    if (valid < ch)
                    {
                        dc.FillRectangle(Brush.Parse("#2545DFA1"), new Rect(X(valid), 34, Unit * (ch - valid), Bounds.Height - 65));
                        Bus(5, valid, ch, "DOUT", Mint);
                    }
                    dc.DrawLine(new Pen(Lilac, 1.5), new(X(sample), 34), new(X(sample), Bounds.Height - 27));
                    Bus(5, a, c, "Hi-Z", Muted); Bus(5, ch, z, "Hi-Z", Muted);
                    if (valid > c) Bus(5, c, Math.Min(valid, ch), "?", Muted);
                }
                else Bus(5, a, z, write ? "DIN" : "Hi-Z", write ? Mint : Muted);
                dc.DrawLine(new Pen(Amber, 1.8), new(X(a), Y(6) + (write ? 0 : 19)), new(X(z), Y(6) + (write ? 0 : 19)));
                Pulse(7, read ? sample : a, read ? sample + 1 : a, false, Lilac);
                int fire = Trigger switch { 1 when read || write => a, 2 when read => a, 3 when write => a, 4 when !write && !read => a, 5 => r, 6 when write || read => c, 7 when read => sample, _ => -1 };
                Pulse(8, fire < 0 ? a : fire + 3, fire < 0 ? a : Math.Min(z, fire + 3 + WidthTicks), false, Amber);
                DrawText(dc, "tRAS", X(r) + 4, Y(0), Mint); if (read || write) DrawText(dc, "tCAS", X(c) + 4, Y(1), Mint);
                DrawText(dc, "RP min", X(rh) + 4, Y(0) + 4, Muted);
                if (read || write) DrawText(dc, "tRCD", X(r) + 2, Bounds.Height - 24, Muted);
            }
        }
        DrawText(dc, "ns  /  #", 6, 7);
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        double x = e.GetPosition(this).X - 78, at = pan + x / Unit;
        zoom = Math.Clamp(zoom * (e.Delta.Y > 0 ? 1.25 : .8), 1, 12);
        pan = Math.Max(0, at - x / Unit); InvalidateVisual(); e.Handled = true;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p = e.GetPosition(this); var s = Profile.Schedule(); start = p.X; offset = pan;
        handle = null;
        if (Math.Abs(p.X - X(s[6] + s[4])) < 8 && Math.Abs(p.Y - Y(0) - 10) < 20) handle = "tRAS";
        else if (Math.Abs(p.X - X(s[6] + s[1])) < 8 && Math.Abs(p.Y - Y(1) - 10) < 20) handle = "tRCD";
        else if (Math.Abs(p.X - X(s[6] + s[3])) < 8 && Math.Abs(p.Y - Y(1) - 10) < 20) handle = "tCAS";
        else if (Math.Abs(p.X - X(s[6] + s[2])) < 8 && Mode is 0 or 4) handle = "Sample";
        e.Pointer.Capture(this);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (e.Pointer.Captured != this) return;
        var p = e.GetPosition(this); var s = Profile.Schedule();
        if (handle == null) { pan = Math.Clamp(offset + (start - p.X) / Unit, 0, Math.Max(0, (s[5] + s[6] + 1) * (Mode >= 3 ? 2 : 1) * (1 - 1 / zoom))); InvalidateVisual(); return; }
        double ticks = Math.Round(pan + (p.X - 78) / Unit) - s[6] - (handle == "tCAS" ? s[1] : 0);
        Edit?.Invoke(handle, Math.Clamp(ticks, 0, 240) * 1000 / Profile.MHz);
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);
}
