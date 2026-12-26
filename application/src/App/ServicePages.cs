namespace DramTester.App;

internal sealed partial class Shell
{
    readonly TextBox query = Edit("", "Oznaczenie, ID, producent, data…");
    readonly ComboBox sort = Pick(["Najnowsze", "Najstarsze", "Najwięcej błędów", "Oznaczenie"]), filter = Pick(["Wszystkie", "PASS", "FAIL", "ABORTED", "FAULT", "LAB", "STRESS", "RET", "EXP"]);
    readonly ListBox history = new() { Background = Black };
    readonly TextBlock details = Note("Wybierz sesję po lewej."), comparison = Note("", Mint), historyCount = T("", 13, Muted);
    readonly MemoryMap historical = new(false);
    Session? selected, baseline;
    List<HistoryItem> historyItems = [];
    const string HistoryColumns = "140,*,64,132,108";
    Control HistoryPage()
    {
        resources.Add(historical);
        var title = Col("Auto,*,184,152,96,164", T(Device.Demo ? "Historia  /  DEMO" : "Historia pomiarów", 19, Ink, true), query, sort, filter, Btn("Szukaj", () => Run(LoadHistory), Mint), Btn("Raporty asystenta", OpenReports));
        sort.SelectionChanged += (_, _) => Run(LoadHistory); filter.SelectionChanged += (_, _) => Run(LoadHistory);
        query.KeyDown += (_, e) => { if (e.Key == Key.Enter) Run(LoadHistory); };
        history.SelectionChanged += (_, _) =>
        {
            if (history.SelectedIndex >= 0 && history.SelectedIndex < historyItems.Count)
                Run(() => SelectSession(historyItems[history.SelectedIndex].Id));
        };
        var compare = Btn("Porównaj z następną", () =>
        {
            if (selected == null) return; baseline = selected; comparison.Text = $"Punkt odniesienia: {selected.Started.LocalDateTime:g}. Wybierz inną sesję.";
        });
        var restore = Btn("Przywróć ustawienia", () =>
        {
            if (selected == null) return;
            if (vm.Sweep != null || vm.Status.Active) { vm.Say("Nie można zmienić ustawień w trakcie testu.", true); return; }
            SetConfig(selected.Config); if (Device.Demo) scenario.SelectedIndex = selected.Scenario;
            OpenPage(0); vm.Say("Odtworzono konfigurację sesji.");
        }, Mint);
        var bar = Col("*,72,72", Peers(compare, restore), Btn("CSV", () => { if (selected != null) Run(() => Export(selected, "csv")); }), Btn("JSON", () => { if (selected != null) Run(() => Export(selected)); }));
        var meta = Scroll(Stack(8, details, comparison)); meta.Height = 128;
        history.Classes.Add("sheet");
        history.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<HistoryItem>((i, _) =>
            i is null ? null : SheetRow(HistoryColumns, [i.Started.ToString("yyyy-MM-dd HH:mm"), (i.Marking + " " + i.Identifier).Trim(),
                $"{i.Speed} ns", i.Result, $"{i.Errors:N0}"], false, 2, 4));
        var headings = SheetRow(HistoryColumns, ["DATA", "UKŁAD", "PROFIL", "WYNIK", "BŁĘDY"], true, 2, 4);
        return Row("Auto,*", Card(title, 16), Col("1.12*,*", Card(Row("Auto,*,Auto",
            headings, new RowViewport(history), historyCount)),
            Card(Row("Auto,Auto,*,Auto", T("Szczegóły sesji", 18, Ink, true), meta, historical, bar))));
    }
    async Task LoadHistory()
    {
        IEnumerable<HistoryItem> all = await Device.History.ListAsync(query.Text ?? "");
        if (filter.SelectedIndex > 0) all = all.Where(i => filter.SelectedItem is string key &&
            (i.Result==key || i.Result.StartsWith(key+" / ") || i.Result.EndsWith(" / "+key)));
        historyItems = (sort.SelectedIndex switch { 1 => all.OrderBy(i => i.Started), 2 => all.OrderByDescending(i => i.Errors), 3 => all.OrderBy(i => i.Marking), _ => all }).ToList();
        history.ItemsSource = historyItems;
        historyCount.Text = historyItems.Count == 0 ? "Brak sesji spełniających kryteria." : $"Znaleziono: {historyItems.Count}";
    }
    async Task SelectSession(long id)
    {
        selected = await Device.History.GetAsync(id);
        var s = selected.Result; var c = selected.Config;
        details.Text = $"{selected.Started.LocalDateTime:g}   •   {c.Manufacturer} {c.Marking}   •   ID {c.Identifier}   •   {c.DateCode}\n" +
        $"{c.ResultLabel(s)}   •   {c.Suite}   •   {s.Seconds:F2} s   •   {(s.Complete ? "pełny" : "niepełny")}   •   {c.Timing.Speed} ns\n" +
        $"Błędy: {s.Errors:N0}   /   bity: {s.Bits:N0}   /   adresy: {s.Unique:N0}   /   utracone: {s.Dropped:N0}\n" +
        $"DQ0–3: {string.Join(" / ", s.Dq)}   •   {selected.Firmware}   •   {selected.Build}\n{c.Comment}";
        details.Foreground = s.State == DeviceState.Fail ? Red : Ink;
        historical.Update(s, c.Algorithms.Contains("Retention"));
        if (baseline is Session b)
        {
            var differences=DiagnosticEngine.Differences(b,selected);
            comparison.Foreground=differences.Length>0?Amber:Mint;
            comparison.Text=(differences.Length>0?"Nieporównywalne: "+string.Join(", ",differences)+"\n":"")+$"Względem {b.Config.Marking} ({b.Started.LocalDateTime:g}):  Δ błędów {s.Errors - b.Result.Errors:+#;-#;0},  Δ adresów {s.Unique - b.Result.Unique:+#;-#;0},  Δ czasu {s.Seconds - b.Result.Seconds:+0.00;-0.00;0} s";
        }
    }

    readonly ComboBox trigger = Pick(Tester.Triggers, 7);
    readonly NumericUpDown triggerWidth = Num(2, 1, 255);
    readonly TextBox triggerAddress = Edit("0000"), cell = Edit("0000"), data = Edit("A");
    readonly TextBlock cellResult = T("—", 22, Mint, true, true), deviceState = T("", 21, Mint, true, true);
    readonly string[] labels = ["Model FPGA", "Płytka", "Firmware", "Protokół", "Build ID", "Referencja", "PLL", "Rozdzielczość", "LOCK", "DUT • sterowanie", "TX / RX", "CRC / framing", "FIFO • odrzucone", "Refresh / spóźnienia"];
    readonly TextBlock[] values = Enumerable.Range(0, 14).Select(_ => T("", 14, Ink, true, true)).ToArray();
    readonly CheckBox ledReady = Check("READY"), ledPass = Check("PASS"), ledFail = Check("FAIL");
    readonly TextBlock supervisor=Note("");
    readonly TextBlock capabilities = T("", 13, Muted, false, true);
    Task ManualLeds() => Device.LedAsync(true, ledReady.IsChecked == true, ledPass.IsChecked == true, ledFail.IsChecked == true);
    Task AutoLeds() => Device.LedAsync(false, false, false, false);
    Control DevicePage()
    {
        var info = Stack(12, T("Tang Primer 20K", 18, Ink, true), deviceState, Divider());
        for (int i = 0; i < values.Length; i++) info.Children.Add(Col("136,*", T(labels[i], 14, Muted), Right(values[i])));
        info.Children.Add(Btn("PING   ↔   sprawdź komunikację", () => Run(Device.PingAsync, "PING: odebrano odpowiedź"), Mint));
        var trig = Stack(12, T("Wyzwalanie oscyloskopu", 18, Ink, true), Pair("TRYB", trigger), Peers(Pair("SZEROKOŚĆ • TAKTY", triggerWidth), Pair("ADRES • HEX", triggerAddress)),
            Btn("Ustaw trigger", () => Run(ApplyTrigger, "Ustawiono wyzwalanie"), Mint),
            Note("Impuls ERROR pojawia się dopiero po porównaniu próbki. W trybie MATCH_ADDRESS porównywany jest pełny adres."));
        var auto = Stack(12, T("Praca autonomiczna", 18, Ink, true),
            Note("Użyj konfiguracji z zakładki Test dla przycisku START na płytce. Ustawienia są ulotne; zatwierdzenie nie rozpoczyna testu."),
            Btn("Zastosuj ustawienia dla START", () => Run(() => Device.ApplyAsync(ReadConfig()), "Zapisano konfigurację roboczą")),
            Divider(), T("Sygnalizacja LED", 16, Ink, true),
            Note("W trybie ręcznym diody nie sygnalizują wyniku testu.", Amber),
            Peers(ledReady, ledPass, ledFail),
            Peers(Btn("Ustaw ręcznie", () => Run(ManualLeds, "LED • sterowanie ręczne")),
                Btn("Automatycznie", () => Run(AutoLeds, "LED • automatycznie"))));
        var io = Stack(12, T("Operacje ręczne", 18, Ink, true), Note("Włączenie zasilania dotyczy linii sterującej DUT. Układ nie mierzy napięcia. Sesja ma ograniczony czas.", Amber),
            Peers(Btn("Włącz DUT", () => Run(() => Device.PowerAsync(true))), Btn("Wyłącz DUT", () => Run(() => Device.PowerAsync(false)))),
            Divider(), Peers(Pair("ADRES • HEX", cell), Pair("DANE • HEX 0–F", data)),
            Peers(Btn("Odczytaj", () => Run(async () => cellResult.Text = $"0x{cell.Hex():X4}   →   {(await Device.ReadAsync(cell.Hex())):X}")), Btn("Zapisz", () => Run(() => Device.WriteAsync(cell.Hex(), data.Hex()), "Wykonano zapis"))),
            cellResult, Btn("Testuj ten adres w pętli", () => RunLoop()), Divider(),
            T("Możliwości", 16, Ink, true), capabilities, supervisor, Note("DTP v1   •   RAS-only   •   65 536 × 4 b\nMapa DQ   •   Retencja   •   Sweep\nUART 115200   •   8N1"),
            Note(Device.Demo ? "DEMO • dane generuje symulator. Ustaw scenariusz i seed w zakładce Test. Nie otwieramy portów COM." : "Port otwierany wyłącznie po kliknięciu Połącz. Nie odłączaj DUT podczas operacji.", Device.Demo ? Lilac : Amber));
        return Col("*,*,*", Card(Scroll(info)),
            Row("Auto,*", Card(trig), Card(Scroll(auto))), Card(Scroll(io)));
    }
    void RunLoop()
    {
        try { int a = cell.Hex(); OpenPage(0); MapAction("Testuj w pętli", a, a); }
        catch (Exception ex) { vm.Say(ex.Message, true); }
    }
    async Task ApplyTrigger()
    {
        await Device.TriggerAsync(trigger.SelectedIndex, triggerWidth.N(), triggerAddress.Hex());
        wave.Trigger = trigger.SelectedIndex; wave.WidthTicks = triggerWidth.N(); wave.InvalidateVisual();
    }
    void UpdateDevice()
    {
        if (tab != 5) return;
        var s = vm.Status;
        deviceState.Text = vm.Connected ? Device.Config.ResultLabel(s) : "OFFLINE";
        deviceState.Foreground = state.Foreground;
        supervisor.Text=!vm.Connected?"—":$"DUT: {s.Presence} • {(s.PllLosses>0?"PLL_LOCK_LOST":"cold boot")} • przerwanie: {(s.Interrupted?"tak":"nie")}\nDQ {1000/Clock/(Device.Ddr?2:1):F3} ns • {(Device.TraceAvailable?"16 próbek":"bez śladu")}";
        capabilities.Text = vm.Connected ? $"0x{Device.Capabilities:X8} • {(Device.Ddr?"IDDR":"SDR")} • {(Device.Streaming?"potok":"slot")}" : "—";
        string[] v = ["GW2A-LV18PG256C8/I7","Lite Dock • PCB 1.1",Device.Firmware,Device.Streaming?"DTP 1.2":"DTP 1.1",Device.Build,"27 MHz • sekwencer",
            $"{Clock:g} MHz",$"{1000/Clock:F3} ns",s.Pll?$"TAK • utraty {s.PllLosses}":"NIE",s.Power?"ON":"OFF",$"{Device.Tx} / {Device.Rx}",
            $"{Device.CrcErrors} / {Device.FramingErrors}",s.Dropped.ToString(),$"{s.Refreshes} / {s.Missed}"];
        for (int i = 0; i < values.Length; i++) values[i].Text = !vm.Connected && i >= 2 ? "—" : v[i];
    }
}
