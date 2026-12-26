namespace DramTester.App;

internal sealed partial class Shell
{
    readonly TextBox marking = Edit("41464"), manufacturer = Edit(), code = Edit(), identifier = Edit(), comment = Edit(),
        from = Edit("0000"), to = Edit("FFFF"), mask = Edit("F"), seed = Edit("4146");
    readonly ComboBox presenceMode = Pick(["DUT: przerwij po błędzie","DUT: kontynuuj diagnostykę","LAB: pomiń kontrolę DUT"], 1);
    readonly ComboBox suite = Pick(TestConfig.Suites, 2), scenario = Pick(Tester.Scenarios, 5),
        errorMode = Pick(["Kontynuuj", "Zatrzymaj po pierwszym", "Limit błędów"]);
    readonly CheckBox delay = Check("Przerwa 4 ms"), refresh = Check("Refresh", true),
        continuous = Check("Bez końca"), reverse = Check("Malejąco");
    readonly NumericUpDown runs = Num(1, 1), limit = Num(10, 1, int.MaxValue),
        minCol = Num(0, 0, 255), maxCol = Num(255, 0, 255), retMs = Num(4, 1, 1000), pattern = Num(5, 0, 15);
    readonly StackPanel options = Stack(8), algorithms = Stack(4);
    readonly Dictionary<string, CheckBox> enabled = [];
    readonly List<string> order = [];
    readonly List<Button> speedButtons = [];
    readonly Button start = new() { Classes = { "action", "primary" } }, pause = new() { Classes = { "action", "primary" } };
    readonly Control runCaption = CaptionedAction("M1,0 L11,6 L1,12 Z", "START"),
        stopCaption = CaptionedAction("M1,1 H11 V11 H1 Z", "ZATRZYMAJ");
    readonly TextBlock phase = T("", 14, Muted), algorithm = T("", 20, Ink, true), state = T("", 19, Mint, true, true),
        pass = T("", 14, Ink, false, true), percent = T("", 16, Mint, true, true), elapsed = T("", 14, Ink, false, true), eta = T("", 13, Muted, false, true),
        firstError = T("", 24, Red, true, true), lastError = T("", 18, Ink, true, true),
        rowCol = T("", 13, Muted, false, true), errorInfo = T("", 13, Muted), hover = T("Kółko: zoom   •   Shift: obszar   •   PPM: akcje", 12, Muted, false, true),
        warning = Note("Poza wymaganiami katalogowymi: refresh wyłączony.", Amber);
    readonly TextBlock[] totals = Enumerable.Range(0, 6).Select(_ => T("0", 15, Ink, true, true)).ToArray();
    readonly TextBlock[,] bits = new TextBlock[3, 4];
    readonly TextBlock[] dq = Enumerable.Range(0, 4).Select(_ => T("0", 13, Ink, false, true)).ToArray();
    readonly ProgressBar[] bars = Enumerable.Range(0, 4).Select(_ => new ProgressBar { Foreground = Red }).ToArray();
    readonly ProgressBar progress = new();
    readonly MemoryMap liveMap = new();
    bool setting;
    static Control Expand(string title, Control content) => new Expander
    {
        Header = title,
        Content = content,
        HorizontalAlignment = H.Stretch,
        HorizontalContentAlignment = H.Stretch,
        Padding = new(4),
        Background = Black
    };
    Control TestPage()
    {
        resources.Add(liveMap);
        foreach (var value in new[] { "80", "100", "120", "150", "Własny" })
        {
            var b = Btn(value, () => { if (value == "Własny") OpenPage(1); else SetProfile(TimingProfile.Create(int.Parse(value), Clock)); });
            b.Padding = new(0); b.FontSize = 12;
            speedButtons.Add(b);
        }
        var speeds = Peers(speedButtons.ToArray());
        speeds.ColumnSpacing = 4;
        foreach (var a in TestConfig.Available)
        {
            var box = Check(a); box.Classes.Add("reorder"); enabled[a] = box;
            box.IsCheckedChanged += (_, _) => { if (!setting) { MarkCustom(); } };
        }
        suite.SelectionChanged += (_, _) =>
        {
            if (setting || suite.SelectedItem is not string s || s == "CUSTOM") return;
            var c = new TestConfig(); c.SelectSuite(s); SetSuite(c);
        };
        continuous.IsCheckedChanged += (_, _) => runs.IsEnabled = continuous.IsChecked != true;
        refresh.IsCheckedChanged += (_, _) => warning.IsVisible = refresh.IsChecked != true;
        warning.IsVisible = false;
        errorMode.SelectionChanged += (_, _) => limit.IsVisible = errorMode.SelectedIndex == 2; limit.IsVisible = false;
        var advanced = Stack(8, presenceMode, Peers(Pair("Od • HEX", from), Pair("Do • HEX", to)),
            Peers(Pair("Kol. min", minCol), Pair("Kol. maks.", maxCol)),
            Peers(Pair("DQ • HEX", mask), Pair("Seed • HEX", seed)), reverse,
            Peers(Pair("Retencja • ms", retMs), Pair("Wzorzec", pattern)));
        var identity = Stack(8, Pair("Producent", manufacturer), Pair("Date code", code), Pair("Identyfikator", identifier), Pair("Komentarz", comment));
        options.Children.Add(Pair("OZNACZENIE PAMIĘCI", marking));
        options.Children.Add(Pair("PROFIL  /  ns", speeds));
        options.Children.Add(sampleInfo);
        options.Children.Add(Btn("Dlaczego te wartości się różnią?",()=>ShowHelp("Sample")));
        options.Children.Add(Pair("ZESTAW TESTÓW", suite));
        var list = Scroll(algorithms); list.Height = 92;
        minCol.ShowButtonSpinner = maxCol.ShowButtonSpinner = retMs.ShowButtonSpinner = pattern.ShowButtonSpinner = false;
        continuous.VerticalAlignment = V.Bottom;
        options.Children.Add(Pair("ALGORYTMY  /  KOLEJNOŚĆ", list));
        options.Children.Add(Col("*,104", delay, refresh)); options.Children.Add(warning);
        options.Children.Add(Col("*,104", Pair("PRZEBIEGI", runs), continuous));
        options.Children.Add(Pair("PO BŁĘDZIE", errorMode)); options.Children.Add(limit);
        options.Children.Add(Expand("Zakres i parametry", advanced));
        options.Children.Add(Expand("Metryka układu", identity));
        if (Device.Demo) options.Children.Add(Pair("SCENARIUSZ DEMO", scenario));
        scenario.SelectionChanged += (_, _) => Device.Scenario = scenario.SelectedIndex;
        Device.Scenario = scenario.SelectedIndex;
        start.Click += (_, _) => { if (vm.Status.Active || vm.Sweep != null) vm.StopCommand.Execute(null); else Start(); };
        pause.Command = vm.PauseCommand;
        var left = Card(Row("Auto,*,Auto", T("Konfiguracja", 18, Ink, true), Scroll(options), Peers(start, pause)));
        pass.TextTrimming = algorithm.TextTrimming = TextTrimming.CharacterEllipsis;
        var summary = Card(Stack(8, Col("*,160", algorithm, Right(state)), Col("*,96", phase, Right(percent)),
            progress, Col("*,144,112", pass, Right(eta), Right(elapsed))));
        var filters = Pick(["DQ0–3", "DQ0", "DQ1", "DQ2", "DQ3"]);
        var kind = Pick(["Wszystkie", "Pojedyncze", "Powtarzalne", "Retencja", "Nieznane"]);
        filters.SelectionChanged += (_, _) => { liveMap.Channel = filters.SelectedIndex - 1; liveMap.Repaint(); };
        kind.SelectionChanged += (_, _) => { liveMap.Filter = kind.SelectedIndex; liveMap.Repaint(); };
        liveMap.Hover += s => hover.Text = s; liveMap.ActionRequested += MapAction;
        var mapBar = Col("*,104,144,64", T("Mapa  256 × 256", 16, Ink, true), filters, kind, Btn("1:1", liveMap.Reset));
        var legend = Line(12, T("■  Brak", 12, Muted), T("■  OK", 12, Brush.Parse("#27A79B")), T("■  Teraz", 12, Mint), T("■  Błąd", 12, Amber), T("■  Powtórny", 12, Red), T("■  Retencja", 12, Lilac), T("■  ≥1", 12, Brush.Parse("#FF91C4")));
        legend.HorizontalAlignment = H.Center; hover.HorizontalAlignment = H.Center;
        var map = Card(Row("Auto,*,Auto,Auto,Auto", mapBar, liveMap, legend, hover,Btn("Jak czytać ten wykres?",()=>ShowHelp("Mapa"))), 16);
        errorInfo.TextTrimming = TextTrimming.CharacterEllipsis;
        var right = Stack(8, T("Diagnostyka", 18, Ink, true), Divider(), Col("*,112", Label("PIERWSZY BŁĄD"), Right(firstError)),
            rowCol);
        for (int i = 0; i < 3; i++)
        {
            var line = Line(12);
            for (int j = 0; j < 4; j++) { bits[i, j] = T("·", 18, Ink, true, true); bits[i, j].Width = 12; bits[i, j].TextAlignment = TextAlignment.Center; line.Children.Add(bits[i, j]); }
            right.Children.Add(Col("*,Auto", T(new[] { "Oczekiwano", "Odczytano", "Maska XOR" }[i], 14, Muted), line));
        }
        right.Children.Add(errorInfo); right.Children.Add(Col("*,112", Label("OSTATNI BŁĄD"), Right(lastError)));
        right.Children.Add(Divider()); right.Children.Add(Label("BŁĘDY LINII DANYCH  /  LICZBA"));
        for (int i = 0; i < 4; i++)
        {
            Right(dq[i]);
            bars[i].MinWidth = 0;
            right.Children.Add(Col("32,*,112", T("DQ" + i, 13, Muted, true, true), bars[i], dq[i]));
        }
        right.Children.Add(Btn("Jak czytać ten wykres?",()=>ShowHelp("DQ")));
        right.Children.Add(Divider());
        string[] labels = ["Błędne odczyty", "Uszkodzone bity", "Unikalne adresy", "Utracone rekordy", "Odczyty", "Zapisy"];
        for (int i = 0; i < 6; i++) right.Children.Add(Col("120,*", T(labels[i], 14, Muted), Right(totals[i])));
        return Col("308,*,308", left, Row("Auto,*", summary, map), Card(Scroll(right)));
    }
    void MarkCustom() => suite.SelectedIndex = Array.IndexOf(TestConfig.Suites, "CUSTOM");
    void Reorder()
    {
        foreach (var old in algorithms.Children.OfType<Grid>()) old.Children.Clear();
        algorithms.Children.Clear();
        foreach (var s in order)
        {
            var b = Btn("↑", () =>
            {
                int i = order.IndexOf(s); if (i == 0) return;
                order.RemoveAt(i); order.Insert(i - 1, s); MarkCustom(); Reorder();
            });
            b.Classes.Add("icon"); b.Classes.Add("reorder"); b.FontSize = 14; b.IsEnabled = s != order[0];
            algorithms.Children.Add(Col("*,28", enabled[s], b));
        }
    }
    void SetSuite(TestConfig c)
    {
        setting = true;
        try
        {
            suite.SelectedItem = c.Suite; continuous.IsChecked = c.Continuous; refresh.IsChecked = c.Refresh;
            foreach (var pair in enabled) pair.Value.IsChecked = c.Algorithms.Contains(pair.Key);
            order.Clear(); order.AddRange(c.Algorithms.Union(TestConfig.Available)); Reorder();
        }
        finally { setting = false; }
    }
    void SetConfig(TestConfig c)
    {
        SetSuite(c); SetProfile(c.Timing, c.Suite == "CUSTOM");
        marking.Text = c.Marking; manufacturer.Text = c.Manufacturer; identifier.Text = c.Identifier;
        comment.Text = c.Comment; code.Text = c.DateCode;
        presenceMode.SelectedIndex=c.SkipPresence?2:c.ContinueSuspect?1:0;
        delay.IsChecked = c.Delay4Ms; runs.Value = c.Runs; reverse.IsChecked = c.Reverse;
        errorMode.SelectedIndex = c.ErrorLimit > 1 ? 2 : c.ErrorLimit; limit.Value = Math.Max(1, c.ErrorLimit);
        from.Text = c.Start.ToString("X4"); to.Text = c.End.ToString("X4"); mask.Text = c.DqMask.ToString("X");
        seed.Text = c.Seed.ToString("X4"); pattern.Value = c.Pattern; retMs.Value = c.RetentionMs == 0 ? 4 : c.RetentionMs;
        minCol.Value = c.Column >= 0 ? c.Column : c.MinColumn; maxCol.Value = c.Column >= 0 ? c.Column : c.MaxColumn;
    }
    TestConfig ReadConfig() => new()
    {
        Marking = marking.Text ?? "",
        Manufacturer = manufacturer.Text ?? "",
        Identifier = identifier.Text ?? "",
        DateCode = code.Text ?? "",
        Comment = comment.Text ?? "",
        Timing = profile with { Values = new(profile.Values) },
        Suite = (string)suite.SelectedItem!,
        Algorithms = order.Where(s => enabled[s].IsChecked == true).ToArray(),
        Refresh = refresh.IsChecked == true,
        SkipPresence=presenceMode.SelectedIndex==2, ContinueSuspect=presenceMode.SelectedIndex==1,
        Delay4Ms = delay.IsChecked == true,
        Runs = runs.N(),
        Continuous = continuous.IsChecked == true,
        ErrorLimit = errorMode.SelectedIndex == 2 ? limit.N() : errorMode.SelectedIndex,
        Start = from.Hex(),
        End = to.Hex(),
        Reverse = reverse.IsChecked == true,
        DqMask = mask.Hex(),
        Seed = seed.Hex(),
        Pattern = pattern.N(),
        RetentionMs = enabled["Retention"].IsChecked == true ? retMs.N() : 0,
        Column = minCol.N() == maxCol.N() ? minCol.N() : -1,
        MinColumn = minCol.N(),
        MaxColumn = maxCol.N()
    };
    void Start() => Run(async () => { vm.Say(""); await Device.StartAsync(ReadConfig()); });
    void MapAction(string action, int a, int b)
    {
        if (action == "Kopiuj adres") { Run(async () => { if (Clipboard != null) await Clipboard.SetTextAsync($"0x{b:X4}"); }); return; }
        if (action == "Szczegóły")
        {
            var records = vm.Status.Records.Where(x => x.Address == b).Select(x => $"{x.Seconds:F3} s   {x.Algorithm}   {x.Phase}   {x.Expected:X} → {x.Actual:X}");
            new Window { Title = $"0x{b:X4} • szczegóły", Width = 470, Height = 330, Content = Card(Scroll(Stack(8, T($"0x{b:X4}   •   XOR {vm.Status.Masks[b]:X}", 20, Mint), Note(string.Join("\n", records.DefaultIfEmpty("Brak rekordu szczegółowego.")))))) }.Show(this); return;
        }
        if (vm.Status.Active || vm.Sweep != null) { vm.Say("Najpierw zatrzymaj bieżący test.", true); return; }
        if (action == "Trigger dla adresu") { triggerAddress.Text = b.ToString("X4"); trigger.SelectedIndex = 10; Run(ApplyTrigger); return; }
        int min = b, max = b; minCol.Value = 0; maxCol.Value = 255;
        if (action == "Przetestuj wiersz") { min = b & 0xff00; max = min + 255; }
        if (action == "Przetestuj kolumnę") { min = b & 255; max = min + 0xff00; minCol.Value = maxCol.Value = min; }
        if (action == "Przetestuj obszar")
        {
            int l = Math.Min(a & 255, b & 255), r = Math.Max(a & 255, b & 255);
            min = (Math.Min(a, b) & 0xff00) + l; max = (Math.Max(a, b) & 0xff00) + r; minCol.Value = l; maxCol.Value = r;
        }
        from.Text = min.ToString("X4"); to.Text = max.ToString("X4"); continuous.IsChecked = action == "Testuj w pętli"; Start();
    }
    void UpdateTest(Snapshot s)
    {
        bool active = s.Active || vm.Sweep != null;
        options.IsEnabled = !active; start.IsEnabled = vm.Connected || vm.Sweep != null;
        start.Content = active ? stopCaption : runCaption; Fill(start, active ? Red : Mint);
        pause.Content = s.State == DeviceState.Paused ? "WZNÓW" : "PAUZA";
        pause.IsEnabled = vm.Connected && vm.Sweep == null && !Device.Config.Delay4Ms && !Device.Config.Algorithms.Contains("Retention")
            && s.State is DeviceState.Running or DeviceState.Paused;
        state.Text = vm.Connected ? Device.Config.ResultLabel(s) : "OFFLINE";
        state.Foreground = !vm.Connected ? Muted : s.State switch { DeviceState.Fail or DeviceState.Fault => Red, DeviceState.Pass when s.Presence!=Presence.Responding => Amber, DeviceState.Aborted or DeviceState.Paused => Amber, _ => Mint };
        algorithm.Text = string.IsNullOrEmpty(s.Algorithm) ? "Przebieg testu" : s.Algorithm;
        phase.Text = s.State == DeviceState.Fault ? s.Message : s.Phase.Length == 0 ? "Oczekiwanie na test" : $"{(s.Reverse ? "↓" : "↑")}   {s.Phase}   •   0x{s.Address:X4}";
        phase.TextTrimming = TextTrimming.CharacterEllipsis; if(s.RunId!=0) phase.Text=$"{s.Presence} • {phase.Text}";
        ToolTip.SetTip(phase, $"{phase.Text} • sub {s.Suboperation} • operacja {s.Reads+s.Writes} • utraty PLL {s.PllLosses} • przerwany: {s.Interrupted}");
        pass.Text = s.RunId == 0 ? "Przebieg —   •   Run —" : $"Przebieg {s.Pass} / {(Device.Config.Continuous ? "∞" : Device.Config.Runs)}   •   Run {s.RunId}";
        progress.Value = s.Progress; percent.Text = $"{s.Progress:F1} %";
        elapsed.Text = TimeSpan.FromSeconds(s.Seconds).ToString(s.Seconds >= 86400 ? @"d\.hh\:mm\:ss\.f" : @"hh\:mm\:ss\.f");
        eta.Text = "";
        if (s.State == DeviceState.Running && !Device.Config.Continuous && s.Progress is >= 5 and < 100 && s.Seconds >= 1)
            eta.Text = $"≈ {Math.Ceiling(s.Seconds * (100 - s.Progress) / s.Progress):N0} s do końca";
        var f = s.First; firstError.Text = f == null ? "—" : $"0x{f.Address:X4}"; lastError.Text = s.Last == null ? "—" : $"0x{s.Last.Address:X4}";
        rowCol.Text = f == null ? "Wiersz  —   •   Kolumna  —" : $"Wiersz {f.Row:X2}   •   Kolumna {f.Column:X2}";
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 4; j++)
            {
                int v = 1 << (3 - j); int? n = i == 0 ? f?.Expected : i == 1 ? f?.Actual : f?.Mask;
                bits[i, j].Text = n == null ? "·" : (n & v) != 0 ? "1" : "0";
                bits[i, j].Foreground = f != null && (f.Mask & v) != 0 ? Red : Ink;
            }
        errorInfo.Text = f == null ? "Faza —" : $"{f.Algorithm}   •   {f.Phase}   •   #{f.Pass}";
        for (int i = 0; i < 4; i++)
        { bars[i].Maximum = Math.Max(1, s.Dq.Max()); bars[i].Value = s.Dq[i]; dq[i].Text = $"{s.Dq[i]:N0}"; }
        long[] counts = [s.Errors, s.Bits, s.Unique, s.Dropped, s.Reads, s.Writes];
        for (int i = 0; i < 6; i++) { totals[i].Text = $"{counts[i]:N0}"; totals[i].Foreground = i < 4 && counts[i] > 0 ? Red : Ink; }
        if (tab == 0 && (s.Active || s.RunId != paintedId || s.State != paintedState || s.Errors != paintedErrors))
        {
            liveMap.Update(s, s.Algorithm == "Retention");
            paintedId = s.RunId; paintedState = s.State; paintedErrors = s.Errors;
        }
    }
    uint paintedId;
    DeviceState paintedState;
    long paintedErrors;
}
