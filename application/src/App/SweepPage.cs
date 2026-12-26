namespace DramTester.App;

internal sealed partial class Shell
{
    readonly List<(Button start, Button stop, Control form)> sweeps = [];
    readonly List<Func<Task>> sweepActions = [];
    readonly CheckBox matrixMode = Check("Mapa 2D • druga oś");
    Control SweepPage(bool retention)
    {
        string[] axes = ["Sample", "tRCD", "tRAS", "tCAS", "tRP", "tRC"];
        var x = Pick(axes); var y = Pick(axes, 1);
        CheckBox heat = retention ? Check("") : matrixMode, log = Check("Skala logarytmiczna"), recheck = Check("Sprawdź granicę ponownie", true);
        NumericUpDown a = Num(retention ? 1 : 100), b = Num(retention ? 128 : 215), step = Num(retention ? 2 : 5, 1);
        NumericUpDown ya = Num(45), yb = Num(55), ys = Num(5, 1);
        foreach (var n in new[] { a, b, step, ya, yb, ys }) n.ShowButtonSpinner = false;
        NumericUpDown repeats = Num(1, 1), threshold = Num(0, 0, int.MaxValue);
        TextBox lo = Edit("0000"), hi = Edit("FFFF"), pat = Edit("5");
        var graph = new SweepPlot { Retention = retention };
        var map = new MemoryMap(false); resources.Add(map);
        var table = new ListBox { Background = Black, FontFamily = Mono, FontSize = 13 };
        var summary = Note("Brak wyników", retention ? Lilac : Mint);
        var detail = Note("Wybierz punkt wykresu lub wiersz tabeli.");
        var weak = Check("Najsłabsze komórki");
        weak.IsVisible = retention;
        var weakInfo = Note("", Lilac);
        var pointInfo = T("", 13, Muted, false, true);
        var controls = Stack(11, T(retention ? "Retencja" : "Charakterystyka", 19, Ink, true),
            Note(retention ? "Pomiar wiersz po wierszu, bez refresh podczas przerwy. Krok logarytmiczny to mnożnik." : "Próba eksperymentalna. Wynik dotyczy toru testera, nie stanowi certyfikacji klasy szybkości.", retention ? Lilac : Amber));
        if (!retention) controls.Children.Add(Pair("PARAMETR X • ns", x));
        controls.Children.Add(Col("*,*,*", Pair("OD", a), Pair("DO", b), Pair("KROK", step)));
        if (retention)
        {
            log.IsChecked = true; controls.Children.Add(log); controls.Children.Add(Pair("WZORZEC • HEX 0–F", pat));
        }
        else
        {
            var second = Stack(8, Pair("PARAMETR Y • ns", y), Col("*,*,*", Pair("OD", ya), Pair("DO", yb), Pair("KROK", ys)));
            second.IsVisible = false; heat.IsCheckedChanged += (_, _) => second.IsVisible = heat.IsChecked == true;
            controls.Children.Add(heat); controls.Children.Add(second);
            controls.Children.Add(Pair("PRÓG BŁĘDÓW", threshold)); controls.Children.Add(recheck);
        }
        controls.Children.Add(Col("*,*", Pair("OD • HEX", lo), Pair("DO • HEX", hi)));
        controls.Children.Add(Pair("PRZEBIEGI", repeats));
        controls.Children.Add(Note(retention ? "Jednostka: ms   •   1–1000" : "Od > Do odwraca kierunek przemiatania. Krok dodatni."));
        var lines = new System.Collections.ObjectModel.ObservableCollection<string>(); table.ItemsSource = lines;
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
            detail.Text = $"{graph.XLabel}: {p.X:g}   " + (p.Y != null ? $"{graph.YLabel}: {p.Y:g}   " : "") +
               $"{r.State}   •   {(r.Complete ? "pełny" : "niepełny")}\nAdresy {r.Unique:N0}   /   bity {r.Bits:N0}\nDQ0–3: {string.Join("  /  ", r.Dq)}";
        }
        table.SelectionChanged += (_, _) => Select(table.SelectedIndex);
        weak.IsCheckedChanged += (_, _) => Select(table.SelectedIndex);
        graph.Picked += i => { table.SelectedIndex = i; table.ScrollIntoView(i); };
        var progressReporter = new Progress<SweepPoint>(p =>
        {
            points.Add(p);
            var r = p.Result;
            lines.Add($"{p.X,7:g} {p.Y,7:g}   {(r.Complete ? p.Accepted ? "PASS" : "FAIL" : "NIEPEŁNY"),-8} {r.Errors,9:N0} {r.Unique,8:N0} {r.Bits,9:N0} {(p.Recheck ? "↻" : "")}");
            table.SelectedIndex = points.Count - 1;
            var valid = points.Where(t => t.Result.Complete).ToList();
            double? first = valid.Where(t => t.Result.Errors != 0).Min(t => (double?)t.X);
            double? low = valid.Where(t => t.Accepted).Min(t => (double?)t.X);
            double? boundary = valid.Where(t => !t.Accepted).Max(t => (double?)t.X);
            summary.Text = retention ? $"Pierwsza utrata danych: {first?.ToString("g") ?? "—"} ms   •   próby: {points.Count}" :
                $"Min. PASS: {low?.ToString("g") ?? "—"} ns   •   Maks. FAIL: {boundary?.ToString("g") ?? "—"} ns   •   Δ {(low - boundary)?.ToString("g") ?? "—"} ns   •   próby: {points.Count}";
            pointInfo.Text = $"{points.Count} pkt"; graph.InvalidateVisual(); Refresh();
        });
        async Task Begin()
        {
            if (!vm.Connected || vm.Sweep != null || vm.Status.Active || vm.Busy) return;
            try
            {
                var config = ReadConfig() with { Start = lo.Hex(), End = hi.Hex(), MinColumn = 0, MaxColumn = 255, Column = -1, Pattern = pat.Hex(), Continuous = false, ErrorLimit = 0 };
                var plan = new SweepPlan(retention ? "Retention" : (string)x.SelectedItem!, a.N(), b.N(), step.N(), repeats.N(), log.IsChecked == true,
                    heat.IsChecked == true ? (string)y.SelectedItem! : null, ya.N(), yb.N(), ys.N(), threshold.N(), !retention && recheck.IsChecked == true);
                if (plan.X == plan.Y) throw new ArgumentException("Osie muszą być różne.");
                vm.Sweep = new(); vm.Say("Trwa seria pomiarowa…"); Refresh();
                graph.XLabel = retention ? "Retencja [ms]" : plan.X + " [ns]"; graph.YLabel = plan.Y == null ? "Błędy" : plan.Y + " [ns]";
                lines.Clear(); points.Clear(); graph.InvalidateVisual(); map.Update(new());
                summary.Text = "Pomiar…"; detail.Text = "Oczekiwanie na wynik";
                await Device.SweepAsync(config, plan, progressReporter, vm.Sweep.Token);
                vm.Say("Seria zakończona.");
            }
            catch (OperationCanceledException) { vm.Say("Seria przerwana.", true); }
            catch (Exception e) { vm.Say(e.Message, true); summary.Text = e.Message; }
            finally { vm.Sweep?.Dispose(); vm.Sweep = null; Refresh(); }
        }
        var launch = Btn("▶   START", () => _ = Begin(), retention ? Lilac : Mint); launch.Height = 42;
        sweepActions.Add(Begin);
        var stop = Btn("■   STOP", () => vm.Sweep?.Cancel()); sweeps.Add((launch, stop, controls));
        async Task Save(string ext)
        {
            if (points.Count == 0) throw new InvalidOperationException("Brak punktów pomiarowych.");
            if (await PathFor(retention ? "retencja" : "charakterystyka", ext) is string path) await HistoryStore.ExportAsync(path, points);
        }
        return Col("331,*,325",
            Card(Row("*,Auto", Scroll(controls), Col("*,*", launch, stop))),
            Row("1.2*,*", Card(Row("Auto,*,Auto", Col("*,Auto", T(retention ? "Błędy względem czasu" : "Stabilność pracy", 17, Ink, true), pointInfo), graph, summary)),
            Card(Row("Auto,*,Auto", T("      X       Y    WYNIK       BŁĘDY    ADRESY      BITY", 12, Muted, true, true), table, Col("*,*", Btn("Eksport CSV", () => Run(() => Save("csv"))), Btn("Eksport JSON", () => Run(() => Save("json"))))))),
            Card(Row("Auto,*,Auto", Stack(6, T("Mapa pamięci", 17, Ink, true), weak, weakInfo), map, detail)));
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
        DrawText(dc, YLabel, 8, 2); DrawText(dc, XLabel, 58 + w / 2 - 24, h + 43);
        if (matrix)
        {
            double[] xs = Points.Select(p => p.X).Distinct().Order().ToArray();
            double[] ys = Points.Select(p => p.Y!.Value).Distinct().OrderDescending().ToArray();
            double cellW = w / xs.Length, cellH = h / ys.Length;
            for (int i = 0; i < xs.Length; i += Math.Max(1, (int)Math.Ceiling(48 / cellW)))
                DrawText(dc, xs[i].ToString("G4"), 60 + (i + .5) * cellW - 8, h + 25);
            for (int i = 0; i < ys.Length; i += Math.Max(1, (int)Math.Ceiling(20 / cellH)))
                DrawText(dc, ys[i].ToString("G4"), 6, 22 + (i + .5) * cellH - 7);
            foreach (var p in Points)
            {
                var pos = new Point(60 + cellW * Array.IndexOf(xs, p.X), 22 + cellH * Array.IndexOf(ys, p.Y!.Value));
                var color = !p.Result.Complete ? Muted : p.Accepted ? Mint : Red;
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
            DrawText(dc, (lo + (hi - lo) * i / 4).ToString(hi > 1000000 ? "0.#E+0" : hi > 100 ? "0" : "0.#"), 4, py - 6, null, 10); DrawText(dc, (min + (max - min) * i / 4).ToString("G4"), px - 8, h + 25);
        }
        foreach (var p in Points)
        {
            var pos = new Point(60 + w * (p.X - min) / (max - min), 22 + h * (1 - ((p.Y ?? p.Result.Errors) - lo) / (hi - lo)));
            var color = !p.Result.Complete ? Muted : p.Accepted ? Mint : Red;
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
