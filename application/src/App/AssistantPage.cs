namespace DramTester.App;

internal sealed partial class Shell
{
    readonly Border assistantBody = new();
    readonly TextBox maker = Edit(), part = Edit("41464"), batchCode = Edit(), chipId = Edit(), notes = Edit();
    readonly ComboBox grade = Pick(["Nieznana", "80 ns", "100 ns", "120 ns", "150 ns", "Inna"]);
    readonly CheckBox series = Check("Zachowaj serię", true), number = Check("Numeruj ID");
    readonly List<Border> tiles = [];
    readonly List<Button> tileActions = [];
    readonly Button newChip = new() { Content = "Nowa kość", Classes = { "action" } };
    readonly MemoryMap assistantMap = new(false);
    readonly StackPanel tileRows = Stack(12);
    int tileColumns;
    Button? procedureStart, newFromReport;
    Task? assistantTask;
    Func<DiagnosticProcedure>? readPlan;
    Action? preview;
    DiagnosticReport? currentReport;
    bool Available => vm.Connected && !vm.Status.Active && !vm.Status.Power && vm.Sweep == null && vm.Status.Pll;
    Chip Identity() => new(maker.Text ?? "", part.Text ?? "", grade.SelectedItem?.ToString() ?? "Nieznana", batchCode.Text ?? "", chipId.Text ?? "", notes.Text ?? "");
    void NextChip()
    {
        if (!Available) return;
        if (series.IsChecked != true) { maker.Text = part.Text = ""; grade.SelectedIndex = 0; }
        int.TryParse(chipId.Text?.Replace("DRAM-", ""), out var id);
        chipId.Text = number.IsChecked == true ? $"DRAM-{(long)id + 1:000}" : "";
        notes.Text = batchCode.Text = "";
        Home(); chipId.Focus();
    }
    Control AssistantPage()
    {
        resources.Add(assistantMap);
        string[] paths = ["M14,1 L4,14 H11 L9,23 L21,9 H14 Z","M3,3 H21 V21 H3 Z M7,12 L11,16 L18,8",
            "M1,18 L6,18 L9,5 L14,21 L17,11 H23","M5,2 H19 M5,22 H19 M6,2 V6 L18,18 V22 M18,2 V6 L6,18 V22",
            "M18,10 A8,8 0 1 1 2,10 A8,8 0 1 1 18,10 M16,16 L23,23 M6,10 H14 M10,6 V14",
            "M22,12 A10,10 0 1 1 12,2 L17,3 M12,6 V12 L17,15 M17,0 V4 H13"];
        string[] questions = ["Czy pamięć odpowiada i nadaje się do dalszych testów?","Czy wszystkie słowa przechodzą testy danych i adresowania?",
            "Jak wcześnie można poprawnie odczytać dane?","Jak długo pamięć zachowuje dane bez odświeżania?",
            "Gdzie występują błędy i co może być ich przyczyną?","Czy pamięć zachowuje stabilność podczas wielokrotnej pracy?"];
        string[] scope = ["5 wzorców i testów • kilka sekund","12 algorytmów + 4 ms • kilkanaście sekund","Sample / tRCD • sekundy do minut",
            "256 wierszy • od 1 s do wielu minut","Mapy, DQ i powtórzenia • od kilku sekund","Burn-in • od 5 min lub wg przebiegów"];
        for (int i = 0; i < 6; i++)
        {
            var type = (Procedure)i;
            var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(paths[i]), Stroke = Mint, StrokeThickness = 1.8, Width = 24, Height = 24, Stretch = Stretch.Uniform };
            var go = Btn("Konfiguruj  →", () => Configure(type), i == 0 ? Mint : null);
            tileActions.Add(go);
            var card = Card(Row("28,44,32", Line(12, icon, T(DiagnosticProcedure.Names[i], 18, Ink, true)),
                Note(questions[i], Ink), Col("*,128", Note(scope[i]), go)));
            tiles.Add(card);
        }
        newChip.Click += (_, _) => NextChip();
        assistantBody.SizeChanged += (_, e) => LayoutTiles(e.NewSize.Width);
        Home();
        return assistantBody;
    }
    void LayoutTiles(double width)
    {
        int count = width >= 1320 ? 3 : 2;
        if (tileColumns == count) return;
        tileColumns = count;
        foreach (var row in tileRows.Children.OfType<Grid>()) row.Children.Clear();
        tileRows.Children.Clear();
        foreach (var group in tiles.Chunk(count)) { var row = Peers(group); row.ColumnSpacing = 12; tileRows.Children.Add(row); }
    }
    void Home()
    {
        lessonMode = null; lessonTimer.Stop(); procedureStart = null; preview = null; readPlan = null;
        if (homeView == null)
        {
            LayoutTiles(1400);
            var identity = Card(Stack(8, Col("*,168,152,144", T("Badana pamięć", 17, Ink, true), series, number, newChip),
                Peers(Pair("Producent", maker), Pair("Oznaczenie", part), Pair("Deklarowana klasa", grade),
                    Pair("Date code", batchCode), Pair("Identyfikator", chipId), Pair("Komentarz", notes))));
            var head = Col("*,208,208", T("Co chcesz sprawdzić?", 24, Ink, true), Btn("Jak działa DRAM?", Education), Btn("Porównaj pamięci", OpenReports));
            homeView = Scroll(Stack(16, identity, head, tileRows, repeatSlot, Note("Każdy test nadpisuje dane. Stan sterowania DUT nie jest pomiarem napięcia. Nie wymieniaj układu pod zasilaniem.", Amber)));
        }
        repeatSlot.IsVisible = lastPlan != null;
        if (lastPlan is { } prior) repeatSlot.Child = Btn("Powtórz procedurę dla kolejnej kości: " + prior.Title, () =>
        {
            if (prior.MHz != Device.MHz || prior.Ddr != Device.Ddr) { vm.Say("Niezgodny zegar lub DDR.", true); return; }
            Configure(prior.Type, prior);
        });
        assistantBody.Child = homeView;
        UpdateAssistant();
    }
    Control? homeView;
    DiagnosticProcedure? lastPlan;
    readonly Border repeatSlot = new();
    void UpdateAssistant()
    {
        newChip.IsEnabled = Available;
        if (newFromReport != null) newFromReport.IsEnabled = Available;
        if (procedureStart != null) procedureStart.IsEnabled = Available && readPlan != null;
    }
    void Configure(Procedure type, DiagnosticProcedure? restore = null)
    {
        if (assistantTask is { IsCompleted: false } || vm.Sweep != null) return;
        CloseHelp();
        bool burn = type == Procedure.Burn, speed = type == Procedure.Speed, ret = type == Procedure.Retention;
        var modes = Pick(speed ? ["Podstawowy", "Dokładny", "Rozszerzony • 2D"] : ["Szybki", "Standardowy", "Dokładny"], restore?.Mode ?? (ret ? 1 : 0));
        int defaultSpeed = restore?.Speed ?? (grade.SelectedIndex is >= 1 and <= 4 ? TimingProfile.Speeds[grade.SelectedIndex - 1] : 150);
        var timing = Pick(["80 ns", "100 ns", "120 ns", "150 ns"], speed ? 3 : Array.IndexOf(TimingProfile.Speeds, defaultSpeed));
        var demo = Pick(Tester.Scenarios, scenario.SelectedIndex);
        Explain(timing, "Profil"); Explain(modes, ret ? "Retencja" : "Charakterystyka"); Explain(demo, "FAQ");
        var max = Num(restore?.MaxMs ?? 64, 4, 1000);
        var count = Num(Math.Max(1, restore?.Passes ?? (type == Procedure.Damage ? 3 : 1)), 1, 65536);
        int[] presets = [5, 15, 30, 60, 240];
        var until = Pick(["5 minut", "15 minut", "30 minut", "1 godzina", "4 godziny", "Własny czas", "Liczba przebiegów", "Do STOP"],
            restore == null ? 0 : restore.Passes > 0 ? 6 : restore.Minutes == 0 ? 7 : 5);
        var minutes = Num(Math.Max(1, restore?.Minutes ?? 10), 1, 43200);
        var save = Num(restore?.SaveEvery ?? 1, 1, 10000);
        var stop = Check("Zakończ po wadliwym etapie", restore?.StopOnError ?? false);
        Explain(max, "Retencja"); Explain(until, "Burn-in"); Explain(minutes, "Burn-in"); Explain(save, "Burn-in"); Explain(stop, "Burn-in");
        Explain(count, burn ? "Burn-in" : "Wyniki");
        var choices = TestConfig.Available[..^1].Select(a => Check(a, (restore?.Algorithms ?? ["Checkerboard", "March C-", "PRBS"]).Contains(a))).ToArray();
        foreach (var choice in choices) Explain(choice, choice.Content!.ToString()!);
        var form = Stack(12, T("Parametry procedury", 18, Ink, true), Pair("Profil testera • niezależny od deklaracji", timing));
        timing.IsEnabled = !speed;
        if (speed || ret) form.Children.Add(Pair("Tryb", modes));
        if (ret) form.Children.Add(Pair("Górna granica • ms", max));
        if (burn) form.Children.Add(Pair("Zakończenie", until));
        var repeats = Stack(4, Label("Przebiegi"), Col("*,64,64,64", count, Btn("1", () => count.Value = 1), Btn("3", () => count.Value = 3), Btn("10", () => count.Value = 10)));
        if (type is Procedure.Full or Procedure.Damage or Procedure.Burn) form.Children.Add(repeats);
        var custom = Pair("Czas • min", minutes);
        if (burn)
        {
            form.Children.Add(custom); form.Children.Add(stop); form.Children.Add(Pair("Zapis serii co N przebiegów • każdy Run ID osobno", save));
            form.Children.Add(Expand("Zestaw algorytmów", Stack(4, choices)));
            form.Children.Add(Note("Czas kontroluje PC. Po utracie łączności bieżący etap FPGA może pracować dalej. Brak czujnika temperatury.", Amber));
        }
        if (Device.Demo) form.Children.Add(Pair("Scenariusz DEMO", demo));
        var planText = T("", 14, Ink, false, true); planText.LineHeight = 24; planText.VerticalAlignment = V.Top; var estimate = Note("", Mint); var info = Note("");
        DiagnosticProcedure Read() => new(type, Identity(), Clock, Device.Ddr, TimingProfile.Speeds[timing.SelectedIndex],
            speed || ret ? modes.SelectedIndex : 0, burn && until.SelectedIndex != 6 ? 0 : count.N(), max.N(),
            !burn ? 0 : until.SelectedIndex < 5 ? presets[until.SelectedIndex] : until.SelectedIndex == 5 ? minutes.N() : 0,
            burn ? choices.Where(c => c.IsChecked == true).Select(c => c.Content!.ToString()!).ToArray() : null, burn && stop.IsChecked == true, save.N());
        procedureStart = Btn("ROZPOCZNIJ DIAGNOSTYKĘ", () => { if (Device.Demo) scenario.SelectedIndex = demo.SelectedIndex; Launch(); }, Mint);
        procedureStart.Classes.Add("primary");
        void Preview()
        {
            custom.IsVisible = until.SelectedIndex == 5; repeats.IsVisible = !burn || until.SelectedIndex == 6;
            max.IsEnabled = modes.SelectedIndex != 0;
            try
            {
                var p = Read(); var steps = p.Plan();
                estimate.Text = p.Estimate(steps);
                info.Text = $"{p.MHz:g} MHz  •  {p.Resolution:F3} ns / krok DQ  •  pełny zakres 0000–FFFF\n" +
                    (speed ? "Odniesienie 150 ns z kontrolą DUT. Potem EXP bez ponawiania Presence; stałe CAS↑ i RAS↑. Weryfikacja granicy po serii." :
                    ret ? "Po odniesieniu: zapis, przerwa bez refresh i odczyt każdego wiersza. 1000 ms × 256 to ponad 4 min na próbę." :
                    "Kontrola DUT przed etapami. Refresh w testach funkcjonalnych. Data bus (jeśli wybrany) zawiera oba walking.");
                planText.Text = " NR    ETAP                                  CZAS BEZ MAPY\n" +
                    string.Join("\n", steps.Select((s, i) => $"{i + 1,3}    {s.Label,-36}  {s.Seconds,8:F2} s"));
                readPlan = Read;
            }
            catch (Exception e) { estimate.Text = e.Message; planText.Text = ""; readPlan = null; }
            UpdateAssistant();
        }
        preview = Preview;
        foreach (var c in new[] { timing, modes, until }) c.SelectionChanged += (_, _) => Preview();
        foreach (var n in new[] { max, count, minutes, save }) n.ValueChanged += (_, _) => Preview();
        foreach (var box in choices) box.IsCheckedChanged += (_, _) => Preview();
        assistantBody.Child = Row("Auto,*", Col("*,164", T(DiagnosticProcedure.Names[(int)type], 24, Ink, true), Btn("Wróć do wyboru", Home)),
            Col("440,*", Card(Row("*,Auto", Scroll(form), procedureStart)), Card(Row("Auto,Auto,Auto,*,Auto", T("Plan badania", 18, Ink, true),
                info, estimate, Scroll(planText), Note("Badanie destrukcyjne. Czasy orientacyjne dla PHY; DEMO działa w przyspieszeniu.", Amber)))));
        Preview();
    }
    void Launch()
    {
        if (!Available || readPlan == null || assistantTask is { IsCompleted: false }) return;
        if (vm.Busy) { vm.Say("Trwa odczyt stanu, spróbuj ponownie.", true); return; }
        assistantTask = RunAssistant(readPlan());
    }
    async Task RunAssistant(DiagnosticProcedure p)
    {
        if (assistantMap.Parent is Panel old) old.Children.Remove(assistantMap);
        using var cancel = new CancellationTokenSource();
        preview = null; readPlan = null; vm.Sweep = cancel; Refresh(); vm.Say("Procedura PC • " + p.Title);
        var step = T("", 18, Ink, true); step.TextTrimming = TextTrimming.CharacterEllipsis; var explanation = Note("", Mint); var clock = Note(""); var stats = Note("", Ink);
        var total = new ProgressBar(); var stage = new ProgressBar(); var queue = Note(""); var detail = Note("");
        detail.Height = 44; explanation.Height = 88;
        queue.VerticalAlignment = V.Top;
        var halt = Btn("ZATRZYMAJ", () => { cancel.Cancel(); vm.Say("STOP • oczekiwanie na zakończenie etapu"); }, Red); halt.Classes.Add("primary");
        var pauseStep = Btn("PAUZA", () => Run(vm.Status.State == DeviceState.Paused ? Device.ResumeAsync : Device.PauseAsync));
        pauseStep.Classes.Add("primary");
        assistantBody.Child = Col("384,*,316", Card(Row("Auto,Auto,Auto,Auto,*,Auto", T(p.Title, 20, Ink, true), clock, total, Divider(), Scroll(queue), Peers(pauseStep, halt))),
            Card(Row("Auto,Auto,*,Auto", step, stage, assistantMap, detail)), Card(Scroll(Stack(12, T("Co teraz robi tester?", 18, Ink, true), explanation, Divider(), stats))));
        DiagnosticProgress? update = null;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var pulse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        void Draw()
        {
            if (update is not { } u) return;
            var s = vm.Status; var r = u.Totals;
            Refresh();
            double seconds = watch.Elapsed.TotalSeconds;
            bool live = s.Active || Device.Downloading;
            var fraction = (u.Index + (live ? s.Progress / 100 : 0)) / u.Count;
            total.Value = p.Minutes > 0 ? 100 * seconds / (60 * p.Minutes) : 100 * (p.Passes == 0 ? fraction : (u.Pass - 1 + fraction) / p.Passes);
            double remain = p.Minutes > 0 ? 60 * p.Minutes - seconds : total.Value > 0 && p.Passes > 0 ? seconds * (100 / total.Value - 1) : 0;
            clock.Text = $"{watch.Elapsed:hh\\:mm\\:ss}   •   {(p.Passes == 0 && p.Minutes == 0 ? "do STOP" : remain <= 0 ? "szacowanie…" : $"≈ {remain:N0} s do końca")}\nPełne przebiegi: {r.FullPasses}    •    etap {u.Index + 1} / {u.Count}";
            stage.Value = live ? s.Progress : 0;
            pauseStep.IsEnabled = !Device.Downloading && s.State is (DeviceState.Running or DeviceState.Paused) && u.Step.Name != "Retention" && !cancel.IsCancellationRequested;
            pauseStep.Content = s.State == DeviceState.Paused ? "WZNÓW" : "PAUZA";
            detail.Text = $"FPGA • {s.State}   {s.Phase}   {s.Progress:F1}%   •   PC: {(Device.Downloading ? "pobieranie mapy" : live ? "monitorowanie" : "zapis / analiza etapu")}";
            stats.Text = $"Bieżący Run ID: {s.RunId}\nBłędy: {s.Errors:N0}   •   bity: {s.Bits:N0}\n\nZapisane etapy: {r.Count}\nOperacje: {r.Operations:N0}\nUnikalne adresy błędne: {r.Unique:N0}\nPowtarzane adresy: {r.Repeated:N0}\nPierwszy wadliwy etap do: {r.FirstError?.ToString("F2") ?? "—"} s\n\nCzas → błędy etapu\n" +
                string.Join("\n", r.Recent.Select(d => $"{d.Elapsed:F1} s    →    {d.Errors:N0}"));
            assistantMap.Update(s, u.Step.Name == "Retention");
        }
        pulse.Tick += (_, _) => Draw(); pulse.Start();
        try
        {
            var runner = new DiagnosticRunner(Device);
            var result = await Task.Run(() => runner.RunAsync(p, u => Dispatcher.UIThread.Post(() =>
            {
                update = u; step.Text = u.Step.Label;
                queue.Text = u.Queue;
                explanation.Text = u.Step.Kind switch
                {
                    "Retencja" => $"Pozostawiam każdy wiersz bez odświeżania przez {u.Step.Config.RetentionMs} ms.",
                    "Sample" => $"Sprawdzam szachownicę przy {u.Step.Config.Timing.SampleNs:F3} ns od RAS. Porównuję wszystkie cztery linie DQ.",
                    _ => HelpService.Get(u.Step.Name).Short
                };
                Draw();
            }), cancel.Token));
            ShowReport(result); vm.Say(result.End, !result.Complete);
        }
        catch (Exception e) { Home(); vm.Say(e.Message, true); }
        finally { pulse.Stop(); vm.Sweep = null; Refresh(); }
    }
}
