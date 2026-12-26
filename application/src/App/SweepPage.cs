namespace DramTester.App;

internal sealed partial class Shell
{
    readonly List<(Button start, Button stop, Control form)> sweeps = [];
    readonly List<Func<Task>> sweepActions = [];
    ComboBox? sweepUnits;
    bool ddrUnits;
    void UpdateUnits()
    {
        if(sweepUnits==null || ddrUnits==Device.Ddr)return;
        ddrUnits=Device.Ddr;
        sweepUnits.ItemsSource=ddrUnits?new[]{"Nanosekundy","Takty PHY","Półtakty DDR • Sample 1D"}:new[]{"Nanosekundy","Takty PHY"};
        sweepUnits.SelectedIndex=0;
    }
    readonly CheckBox matrixMode = Check("Mapa 2D • druga oś");
    Control SweepPage(bool retention)
    {
        string[] axes = ["Sample", "tRCD", "tRAS", "tCAS", "tRP", "tRC"];
        var ticks = Pick(["Nanosekundy","Takty PHY"]);
        if(!retention) sweepUnits=ticks;
        string AxisName(string name)=>Device.Streaming?name:name=="tRC"?"Koniec PHY":name=="tRP"?"RP min":name;
        var x = Pick(axes); var y = Pick(axes, 1);
        CheckBox heat = retention ? Check("") : matrixMode, log = Check("Skala logarytmiczna"), recheck = Check("Sprawdź granicę ponownie", true);
        NumericUpDown a = Num(retention ? 1 : 100), b = Num(retention ? 128 : 215), step = Num(retention ? 2 : 5, 1);
        NumericUpDown ya = Num(45), yb = Num(55), ys = Num(5, 1);
        foreach (var n in new[] { a, b, step, ya, yb, ys }) n.ShowButtonSpinner = false;
        NumericUpDown repeats = Num(1, 1), threshold = Num(0, 0, int.MaxValue);
        TextBox lo = Edit("0000"), hi = Edit("FFFF"), pat = Edit("5");
        var graph = new SweepPlot { Retention = retention };
        Explain(graph,retention?"Retencja":"Charakterystyka");
        var map = new MemoryMap(false);Explain(map,"Mapa"); resources.Add(map);
        var table = new ListBox { Background = Black, FontFamily = Mono, FontSize = 13 };
        var summary = Note("Brak wyników", retention ? Lilac : Mint);
        var detail = Note("Wybierz punkt wykresu lub wiersz tabeli.");
        var weak = Check("Najsłabsze komórki");
        weak.IsVisible = retention;
        var weakInfo = Note("", Lilac);
        var pointInfo = T("", 13, Muted, false, true);
        var controls = Stack(8, T(retention ? "Retencja" : "Charakterystyka", 18, Ink, true),
            Note(retention ? "Pomiar wiersz po wierszu, bez refresh podczas przerwy. Krok logarytmiczny to mnożnik." : "Próba eksperymentalna. Wynik dotyczy toru testera, nie stanowi certyfikacji klasy szybkości.", retention ? Lilac : Amber));
        controls.Children.Add(Btn("Jak czytać ten wykres?",()=>ShowHelp(retention?"Retencja":"Charakterystyka")));
        if (!retention)
        {
            controls.Children.Add(Pair("PARAMETR X", x));
            controls.Children.Add(Pair("JEDNOSTKA",ticks));
            controls.Children.Add(Note("tRC i tRP: rzeczywisty plan RAS tylko dla ciągłego potoku. Retencja ma dodatkowe przerwy.", Amber));
        }
        controls.Children.Add(Peers(Pair("OD", a), Pair("DO", b), Pair("KROK", step)));
        if (retention)
        {
            log.IsChecked = true; controls.Children.Add(log); controls.Children.Add(Pair("WZORZEC • HEX 0–F", pat));
        }
        else
        {
            var second = Stack(8, Pair("PARAMETR Y", y), Peers(Pair("OD", ya), Pair("DO", yb), Pair("KROK", ys)));
            second.IsVisible = false; heat.IsCheckedChanged += (_, _) => second.IsVisible = heat.IsChecked == true;
            controls.Children.Add(heat); controls.Children.Add(second);
            threshold.ShowButtonSpinner = false;
            controls.Children.Add(Peers(Pair("PRÓG BŁĘDÓW", threshold), Pair("PRZEBIEGI", repeats)));
            controls.Children.Add(recheck);
        }
        controls.Children.Add(Peers(Pair("OD • HEX", lo), Pair("DO • HEX", hi)));
        if (retention) controls.Children.Add(Pair("PRZEBIEGI", repeats));
        controls.Children.Add(Note(retention ? "Jednostka: ms   •   1–1000" : "Od > Do odwraca kierunek przemiatania. Krok dodatni."));
        const string columns = "56,56,84,*,*,*,16";
        var lines = new System.Collections.ObjectModel.ObservableCollection<SweepPoint>();
        table.Classes.Add("sheet");
        table.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<SweepPoint>((p, _) =>
        {
            if (p is null) return null; // container recycled by ListBox
            var r = p.Result;
            return SheetRow(columns, [p.X.ToString("0.##"), p.Y?.ToString("0.##") ?? "",
                p.Verdict.ToString(),
                $"{r.Errors:N0}", $"{r.Unique:N0}", $"{r.Bits:N0}", p.Recheck ? "↻" : ""], false, 0, 1, 3, 4, 5);
        });
        table.ItemsSource = lines;
        table.SizeChanged += (_, _) =>
        {
            if (table.SelectedIndex >= 0) table.ScrollIntoView(table.SelectedIndex);
        };
        var headings = SheetRow(columns, [retention ? "X • ms" : "X • ns", retention ? "" : "Y • ns",
            "WYNIK", "BŁĘDY", "ADRESY", "BITY", ""], true, 0, 1, 3, 4, 5);
        var points = graph.Points;
        void Select(int i)
        {
            if (i < 0 || i >= points.Count) return;
            var p = points[i]; var r = p.Result;
            if (weak.IsChecked == true)
            {
                var earliest = points.Where(t => t.Result.Complete && t.Result.Errors > 0).MinBy(t => t.X);
                map.Update(earliest?.Result ?? new(), true);
                weakInfo.Text = earliest == null ? "Nie zaobserwowano utraty danych." : $"Komórki z pierwszym błędem przy {earliest.X:g} ms.";
            }
            else { map.Update(r, retention); weakInfo.Text = ""; }
            detail.Text = $"X {p.Requested:0.###} → {p.X:0.###} (Δ {p.Delta:0.###}) • #{p.Trial}/{p.Required}\n" +
               (p.Y != null ? $"Y {p.RequestedY:0.###} → {p.Y:0.###} • " : "") +
               $"{r.State}   •   {(r.Complete ? "pełny" : "niepełny")}\nAdresy {r.Unique:N0}   /   bity {r.Bits:N0}\nDQ0–3: {string.Join("  /  ", r.Dq)}";
            if(r.Monitor is {Count:>0} m)
                detail.Text += $"\nNajdłuższe RAS: {m.MaxStart} → {m.MaxEnd} ({m.Max * 1000.0 / p.MHz:0.###} ns), ponad plan: {m.Extra}";
        }
        table.SelectionChanged += (_, _) => Select(table.SelectedIndex);
        weak.IsCheckedChanged += (_, _) => Select(table.SelectedIndex);
        graph.Picked += i => { table.SelectedIndex = i; table.ScrollIntoView(i); };
        var progressReporter = new Progress<SweepPoint>(p =>
        {
            points.Add(p);
            lines.Add(p);
            table.SelectedIndex = points.Count - 1;
            var valid = points.Where(t => t.Result.Complete).ToList();
            double? first = valid.Where(t => t.Result.Errors != 0).Min(t => (double?)t.X);
            var prior=points.Select(q=>q.Verdict).ToArray();
            foreach(var group in points.GroupBy(q=>q.Key))
            {
                var grade=Tester.Classify(group);
                foreach(var sample in group)sample.Verdict=grade;
            }
            var boundaries=new List<string>();
            foreach(var row in points.DistinctBy(q=>q.Key).GroupBy(q=>q.Y))
            {
                var sorted=row.OrderBy(q=>q.X).ToArray();
                for(int j=1;j+1<sorted.Length;j++)
                    if(sorted[j].Verdict==Grade.PASS && sorted[j-1].Verdict==Grade.FAIL && sorted[j+1].Verdict==Grade.FAIL)
                        foreach(var sample in points.Where(q=>q.Key==sorted[j].Key))sample.Verdict=Grade.MARGINAL;
                double? low=sorted.Where(q=>q.Verdict==Grade.PASS).Min(q=>(double?)q.X);
                double? last=sorted.Where(q=>q.Verdict is Grade.FAIL or Grade.MARGINAL).Max(q=>(double?)q.X);
                boundaries.Add($"{(row.Key.HasValue?$"Y {row.Key:0.##} • ":"")}min PASS {low?.ToString("0.##")??"—"} • ostatni niestabilny {last?.ToString("0.##")??"—"} • krok {p.Resolution:F3} ns");
            }
            for(int j=0;j<lines.Count;j++)if(lines[j].Key==p.Key || prior[j]!=points[j].Verdict)lines[j]=points[j];
            summary.Text=retention?$"Pierwsza utrata danych: {first?.ToString("0")??"—"} ms":string.Join("\n",boundaries);
            pointInfo.Text = $"{points.Count} pkt"; graph.InvalidateVisual(); Refresh();
        });
        (TestConfig,SweepPlan) ReadPlan()
        {
            var config = ReadConfig() with { Start = lo.Hex(), End = hi.Hex(), MinColumn = 0, MaxColumn = 255, Column = -1, Pattern = pat.Hex(), Continuous = false, ErrorLimit = 0 };
            var plan = new SweepPlan(retention ? "Retention" : (string)x.SelectedItem!, a.N(), b.N(), step.N(), repeats.N(), log.IsChecked == true,
                heat.IsChecked == true ? (string)y.SelectedItem! : null, ya.N(), yb.N(), ys.N(), threshold.N(), !retention && recheck.IsChecked == true, !retention && ticks.SelectedIndex==1,!retention && ticks.SelectedIndex==2);
            if(plan.HalfTicks&&!Device.Ddr)throw new NotSupportedException("Wymagany IDDR");
            if (plan.X == plan.Y) throw new ArgumentException("Osie muszą być różne.");
            return (config,plan);
        }
        string DescribePlan(TestConfig config,SweepPlan plan)
        {
            var planned=Tester.Prepare(config,plan);
            int valid=planned.Count(q=>!q.Point.Invalid);
            return $"{valid} konfiguracji × {plan.Runs} = {valid*plan.Runs} prób • pominięte: {planned.Count-valid}" +
                   (plan.Recheck ? $"\nDodatkowo do {valid*plan.Runs} prób granicznych zależnie od wyników." : "");
        }
        controls.Children.Add(Btn("Sprawdź plan pomiarów", () =>
        {
            try { var (config,plan)=ReadPlan();summary.Text=DescribePlan(config,plan); }
            catch(Exception e){summary.Text=e.Message;}
        }));
        async Task Begin()
        {
            if (!vm.Connected || vm.Sweep != null || vm.Status.Active || vm.Busy) return;
            try
            {
                var (config,plan)=ReadPlan();
                vm.Sweep = new(); vm.Say("Trwa seria pomiarowa…"); Refresh();
                graph.XLabel = retention ? "Retencja [ms]" : AxisName(plan.X) + " [ns]"; graph.YLabel = plan.Y == null ? "Błędy" : AxisName(plan.Y) + " [ns]";
                lines.Clear(); points.Clear(); graph.InvalidateVisual(); map.Update(new());
                summary.Text=DescribePlan(config,plan);
                await Task.Yield(); detail.Text = "Oczekiwanie na wynik";
                await Device.SweepAsync(config, plan, progressReporter, vm.Sweep.Token);
                vm.Say("Seria zakończona.");
            }
            catch (OperationCanceledException) { vm.Say("Seria przerwana.", true); }
            catch (Exception e) { vm.Say(e.Message, true); summary.Text = e.Message; }
            finally { vm.Sweep?.Dispose(); vm.Sweep = null; Refresh(); }
        }
        var launch = Btn("", () => _ = Begin(), retention ? Lilac : Mint);
        launch.Content = CaptionedAction("M1,0 L11,6 L1,12 Z", "START");
        launch.Classes.Add("primary");
        sweepActions.Add(Begin);
        var stop = Btn("", () => vm.Sweep?.Cancel());
        stop.Content = CaptionedAction("M1,1 H11 V11 H1 Z", "STOP");
        stop.Classes.Add("primary");
        sweeps.Add((launch, stop, controls));
        async Task Save(string ext)
        {
            if (points.Count == 0) throw new InvalidOperationException("Brak punktów pomiarowych.");
            if (await PathFor(retention ? "retencja" : "charakterystyka", ext) is string path) await HistoryStore.ExportAsync(path, points);
        }
        var summaryArea = Scroll(summary); summaryArea.Height = 60;
        var detailArea = Scroll(detail); detailArea.Height = 116;
        weakInfo.Height = retention ? 20 : 0;
        weakInfo.IsVisible = retention;
        return Col("328,*,328",
            Card(Row("*,Auto", Scroll(controls), Peers(launch, stop))),
            Row("1.2*,*", Card(Row("Auto,*,Auto", Col("*,88", T(retention ? "Błędy względem czasu" : "Stabilność pracy", 18, Ink, true), Right(pointInfo)), graph, summaryArea)),
            Card(Row("Auto,*,Auto", headings, new RowViewport(table), Peers(Btn("Eksport CSV", () => Run(() => Save("csv"))), Btn("Eksport JSON", () => Run(() => Save("json"))))))),
            Card(Row("Auto,*,Auto", Stack(4, Col("*,96",T("Mapa pamięci", 18, Ink, true),Btn("Jak czytać?",()=>ShowHelp("Mapa"))), weak, weakInfo), map, detailArea)));
    }
}

internal sealed class SweepPlot : Control
{
    public readonly List<SweepPoint> Points = [];
    public bool Retention;
    public string XLabel = "", YLabel = "";
    public event Action<int>? Picked;
    readonly List<Point> positions = [];
    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width - 106, h = Bounds.Height - 78; if (w < 10 || h < 10) return;
        positions.Clear();
        dc.FillRectangle(Black, new Rect(Bounds.Size));
        if (Points.Count == 0) { DrawText(dc, "Uruchom serię, aby zobaczyć wykres.", 20, 24); return; }
        var matrix = Points[0].Y.HasValue;
        double min = Points.Min(p => p.X), max = Points.Max(p => p.X);
        double lo = matrix ? Points.Min(p => p.Y!.Value) : 0, hi = matrix ? Points.Max(p => p.Y!.Value) : Points.Max(p => p.Result.Errors);
        if (hi == lo) hi++; if (min == max) max++;
        DrawText(dc, YLabel, 8, 2); DrawText(dc, XLabel, 60 + w / 2, h + 48, align: TextAlignment.Center);
        if (matrix)
        {
            double[] xs = Points.Select(p => p.X).Distinct().Order().ToArray();
            double[] ys = Points.Select(p => p.Y!.Value).Distinct().OrderDescending().ToArray();
            double cellW = w / xs.Length, cellH = h / ys.Length;
            for (int i = 0; i < xs.Length; i += Math.Max(1, (int)Math.Ceiling(48 / cellW)))
                DrawText(dc, xs[i].ToString("G4"), 60 + (i + .5) * cellW, h + 28, align: TextAlignment.Center);
            for (int i = 0; i < ys.Length; i += Math.Max(1, (int)Math.Ceiling(20 / cellH)))
                DrawText(dc, ys[i].ToString("G4"), 52, 22 + (i + .5) * cellH - 8, align: TextAlignment.Right);
            foreach (var p in Points)
            {
                var pos = new Point(60 + cellW * Array.IndexOf(xs, p.X), 22 + cellH * Array.IndexOf(ys, p.Y!.Value));
                var color = p.Verdict switch {Grade.MARGINAL=>Amber,Grade.PASS=>Mint,Grade.FAIL=>Red,_=>Muted};
                dc.DrawRectangle(color, null, new Rect(pos.X, pos.Y, Math.Max(1, cellW - 2), Math.Max(1, cellH - 2)), 2, 2);
                positions.Add(new Point(pos.X + cellW / 2, pos.Y + cellH / 2));
            }
            return;
        }
        var pen = new Pen(Rule); var line = new Pen(Retention ? Lilac : Mint, 2);
        for (int i = 0; i <= 4; i++)
        {
            double px = 60 + i * w / 4, py = 22 + (4 - i) * h / 4;
            dc.DrawLine(pen, new(60, py), new(60 + w, py)); dc.DrawLine(pen, new(px, 22), new(px, h + 22));
            DrawText(dc, (lo + (hi - lo) * i / 4).ToString(hi > 1000000 ? "0.#E+0" : hi > 100 ? "0" : "0.#"), 52, py - 6, null, 10, TextAlignment.Right);
            DrawText(dc, (min + (max - min) * i / 4).ToString("G4"), px, h + 28, align: TextAlignment.Center);
        }
        foreach (var p in Points)
        {
            var pos = new Point(60 + w * (p.X - min) / (max - min), 22 + h * (1 - ((p.Y ?? p.Result.Errors) - lo) / (hi - lo)));
            var color = p.Verdict switch {Grade.MARGINAL=>Amber,Grade.PASS=>Mint,Grade.FAIL=>Red,_=>Muted};
            if (positions.Count > 0 && !p.Recheck) dc.DrawLine(line, positions[^1], pos);
            dc.DrawEllipse(color, null, pos, 5, 5);
            positions.Add(pos);
        }
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p = e.GetPosition(this);
        if (positions.Count > 0) Picked?.Invoke(Enumerable.Range(0, positions.Count).MinBy(i => Math.Pow(positions[i].X - p.X, 2) + Math.Pow(positions[i].Y - p.Y, 2)));
    }
}
