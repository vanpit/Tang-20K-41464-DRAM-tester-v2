namespace DramTester.App;

internal sealed partial class Shell
{
    readonly MemoryMap reportMap = new(false);
    void ShowReport(DiagnosticReport r)
    {
        if (reportMap.Parent is Panel old) old.Children.Remove(reportMap);
        currentReport = r;
        var p = r.Plan;
        var target = p.Type switch
        {
            Procedure.Quick when r.Errors == 0 => Procedure.Full,
            Procedure.Damage => Procedure.Full,
            Procedure.Speed => Procedure.Full,
            _ => r.Errors > 0 ? Procedure.Damage : Procedure.Burn
        };
        var facts = Stack(12);
        var chart = new ReportPlot([r]) { Height = 216 };
        Explain(chart, "Wyniki");
        if (p.Type == Procedure.Speed && p.Mode == 2)
        {
            var heat = new SweepPlot { Height = 168, XLabel = "Sample [ns]", YLabel = "tRCD [ns]" };
            foreach (var group in r.Data.Where(d => d.Kind == "Sample").GroupBy(d => (d.Sample, d.Cas)))
            {
                var grade = group.Any(d => !d.Complete) ? Grade.INCOMPLETE : group.All(d => d.Errors == 0) ? Grade.PASS :
                    group.All(d => d.Errors > 0) ? Grade.FAIL : Grade.MARGINAL;
                heat.Points.Add(new(group.Key.Sample, group.Key.Cas * 1000 / p.MHz, new() { Masks = [], Hits = [], Verified = [], Written = [], Completed = [] }, grade == Grade.PASS) { Verdict = grade });
            }
            Explain(heat, "Charakterystyka");
            facts.Children.Add(heat);
        }
        if (p.Type is Procedure.Speed or Procedure.Retention or Procedure.Burn)
        {
            facts.Children.Add(chart);
            facts.Children.Add(Btn("Jak czytać ten wykres?", () => ShowHelp("Wyniki")));
        }
        var observations = r.Data.Select(d => $"P{d.Pass}  {d.Summary}").ToArray();
        var rows = new ListBox { ItemsSource = observations, Height = 240 };
        var detail = Note("Wybierz etap, aby zobaczyć jego mapę i liczniki.");
        rows.SelectionChanged += async (_, _) =>
        {
            if (rows.SelectedIndex < 0) return;
            var d = r.Data[rows.SelectedIndex];
            detail.Text = $"{d.Kind} • Presence: {d.Presence} • {d.Operations:N0} operacji • {d.Unique:N0} adresów • {d.Bits:N0} bitów • DQ: {string.Join("/", d.Dq)} • drops {d.Dropped} • plan {d.Schedule}";
            try
            {
                if (d.SessionId == 0) { detail.Text += " • brak kompletnej sesji i mapy"; reportMap.Update(new()); return; }
                var session = await Device.History.GetAsync(d.SessionId);
                if (currentReport == r && rows.SelectedIndex >= 0 && r.Data[rows.SelectedIndex] == d) reportMap.Update(session.Result, d.Ms > 0);
            }
            catch (Exception e) { vm.Say(e.Message, true); }
        };
        var tech = (Expander)Expand("Pokaż szczegóły • " + r.Data.Count + " etapów", Stack(8, rows, detail));
        facts.Children.Add(tech);
        foreach (var f in r.Findings.OrderBy(f => f.Category == "Dane" ? 2 : f.Category == "Serie" ? 1 : 0))
        {
            var color = f.Severity == "Informacja" ? Mint : Amber;
            facts.Children.Add(Card(Stack(8, T(f.Category.ToUpperInvariant() + "   /   " + f.Confidence, 12, color, true),
                Note(f.Title, Ink), Note(f.Description), Expand("Dlaczego taki wniosek?", Note(f.Evidence + "\nInna interpretacja: " + f.Alternative, Ink)),
                Note("Dalej: " + f.Next, color)), 12, Elevated));
        }
        void Map()
        {
            rows.SelectedIndex = -1;
            var s = new Snapshot { Masks = r.Masks, Hits = r.Hits, MapComplete = r.Complete };
            if (r.Data.Any(d => d.Complete)) { Array.Fill(s.Verified, (byte)1); if (r.Complete) Array.Fill(s.Completed, (byte)1); }
            reportMap.Update(s);
        }
        Map();
        async Task Save(string format)
        {
            if (await PathFor("41464-" + r.Id, format) is string path)
            { await DiagnosticReportExporter.Save(path, r); vm.Say("Zapisano " + path); }
        }
        void LoadChip()
        {
            maker.Text = p.Chip.Maker; part.Text = p.Chip.Marking; grade.SelectedItem = p.Chip.Class;
            chipId.Text = p.Chip.Id; batchCode.Text = p.Chip.DateCode; notes.Text = p.Chip.Comment;
        }
        void Repeat()
        {
            if (p.MHz != Device.MHz || p.Ddr != Device.Ddr) { vm.Say("Inny zegar lub DDR • nie można powtórzyć identycznego planu.", true); return; }
            if (Device.Demo) scenario.SelectedIndex = r.Scenario;
            LoadChip(); Configure(p.Type, p);
        }
        var format = Pick(["HTML", "JSON", "CSV"]);
        var actions = Peers(Btn("Powtórz test", Repeat), Btn("Zalecane: " + DiagnosticProcedure.Names[(int)target], () => { LoadChip(); Configure(target); }, Mint),
            Btn("Porównaj pamięci", OpenReports), newFromReport = Btn("Nowa kość", () => { LoadChip(); lastPlan = p; NextChip(); }));
        var heading = T(r.Verdict, 22, r.Verdict.StartsWith("SPRAWNA") ? Mint : r.Errors > 0 ? Red : Amber, true);
        var summary = Stack(8, Col("*,Auto", heading, Label($"{p.Title}   /   {r.Started:g}")), Note(r.Identity + "\n" + r.Setup),
            Note(DiagnosticReportExporter.Summary(r), Ink),
            Note($"{r.End}   •   pełne przebiegi {r.FullPasses}   •   operacje {r.Operations:N0}   •   błędne adresy {r.Unique:N0}   •   odczyty błędne {r.Errors:N0}   •   błędne bity {r.Bits:N0}"));
        assistantBody.Child = Row("Auto,*,Auto", Card(new Border { Child = new ScrollViewer { Content = summary, MaxHeight = 192 } }), Col("*,424", Card(Row("Auto,*",
            Col("*,172", T("Wyniki i interpretacja", 18, Ink, true), Btn("Wyjaśnij wynik", () => ShowHelp("Wyniki"))), Scroll(facts))),
            Card(Row("Auto,*,Auto,Auto", Col("*,196", T("Mapa błędów", 17, Ink, true), Btn("Pokaż mapę błędów • OR", Map)),
                reportMap, Note(DiagnosticReportExporter.Limits), Col("96,*", format, Btn("Zapisz raport", () => Run(() => Save(format.SelectedItem!.ToString()!.ToLowerInvariant()))))))),
            Col("144,*", Btn("Wróć do wyboru", Home), actions));
        UpdateAssistant();
    }
    void OpenReports()
    {
        if (vm.Sweep != null) { vm.Say("Najpierw zakończ serię.", true); return; }
        OpenPage(6); lessonMode = null;
        Run(async () =>
        {
            var items = await Device.History.Reports();
            var list = new ListBox { ItemsSource = items.Select(i => i.Title).ToArray(), SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle };
            var output = new Border { Child = Note("Wybierz dwa lub więcej raportów z listy, aby nałożyć charakterystyki. Porównanie różnych procedur jest orientacyjne.") };
            async Task Selected(bool compare)
            {
                var ids = list.Selection.SelectedIndexes.ToArray();
                if (ids.Length == 0) { vm.Say("Wybierz raport.", true); return; }
                var results = await Task.WhenAll(ids.Select(i => Device.History.Report(items[i].Id)));
                if (!compare) { ShowReport(results[0]); return; }
                output.Child = Comparison(results);
            }
            assistantBody.Child = Row("Auto,196,*", Col("*,164", T("Porównaj pamięci   /   historia procedur", 22, Ink, true), Btn("Wróć do wyboru", Home)),
                Card(Col("*,244", list, Stack(8, Note(items.Count == 0 ? "Brak zapisanych raportów. Wykonaj procedurę asystenta." : "Zaznacz raporty. Ponowne kliknięcie usuwa zaznaczenie."),
                    Btn("Otwórz pierwszy", () => Run(() => Selected(false))), Btn("Porównaj zaznaczone", () => Run(() => Selected(true)), Mint)))), output);
            if (items.Count > 0) list.SelectedIndex = 0;
        });
    }
    Control Comparison(DiagnosticReport[] reports)
    {
        var baseline = reports[0];
        var diff = reports.Skip(1).SelectMany(r => DiagnosticEngine.Differences(baseline, r)).Distinct().ToArray();
        var table = Stack(8);
        const string cols = "1.25*,1.2*,*,*,*,*,*";
        string[] labels = ["Producent / układ / ID", "Deklaracja / profil", "Funkcja", "Sample / krok", "Retencja", "Adresy / bity", "FW / PHY"];
        table.Children.Add(Col(cols, labels.Select(Label).ToArray()));
        for (int i = 0; i < reports.Length; i++)
        {
            var r = reports[i]; var p = r.Plan; var c = p.Chip;
            var b = DiagnosticEngine.Boundaries(r).FirstOrDefault();
            var functional = r.Data.Where(x => x.Kind == "Test").ToArray();
            string test = functional.Length == 0 ? "—" : functional.Any(x => x.State == DeviceState.Fail) ? "FAIL" : functional.All(x => x.Complete) ? "PASS" : "?";
            string sample = p.Type == Procedure.Speed && r.Complete && b is { Mixed: false, Broken: false, Good: not null } &&
                r.Data.Count(x => x.Kind == "Sample" && x.Sample == b.Good && x.Cas == b.Cas) > 1 ? $"{b.Good:F2} ns" : "—";
            table.Children.Add(Col(cols, Note($"{i + 1}  {c.Maker} {c.Marking} {c.Id}", ReportPlot.ColorAt(i)), Note($"{c.Class} / {p.Speed} ns"),
                Note(test + (r.Complete ? " • pełna" : " • częściowa")), Note($"{sample} / {p.Resolution:F3} ns"),
                Note(r.Data.Any(x => x.Ms > 0) ? b!.Text : "—"), Note($"{r.Unique} / {r.Bits}"), Note($"{r.Firmware} / {p.MHz:g} MHz")));
            table.Children.Add(Note($"{p.Title} • {r.Setup} • {r.Verdict}"));
            table.Children.Add(Divider());
        }
        foreach (var g in reports.GroupBy(r => r.Plan.Type))
        {
            table.Children.Add(Label(g.First().Plan.Title + " • " + string.Join(" / ", g.Select(x => x.Plan.Chip.Id))));
            table.Children.Add(new ReportPlot(g.ToArray()) { Height = 232 });
        }
        table.Children.Add(Btn("Jak czytać ten wykres?", () => ShowHelp("Wyniki")));
        return Card(Row("Auto,*", Note(diff.Length > 0 ? "Nieporównywalne bezpośrednio: " + string.Join(", ", diff) : "Wspólny plan • brak kalibracji • Sample dla pierwszego przekroju", diff.Length > 0 ? Amber : Mint), Scroll(table)));
    }
}

internal sealed class ReportPlot(DiagnosticReport[] reports) : Control
{
    public static IBrush ColorAt(int i) => new[] { Mint, Lilac, Amber, Red, Ink }[i % 5];
    public override void Render(DrawingContext dc)
    {
        var type = reports[0].Plan.Type;
        bool speed = type == Procedure.Speed, ret = type == Procedure.Retention;
        var lines = reports.SelectMany((r, i) => r.Data.Where(d => d.Complete && (!speed || d.Kind == "Sample") && (!ret || d.Ms > 0) &&
            r.Plan.Type == type).GroupBy(d => speed ? d.Cas : 0).Select(g => (Id: i, Cas: g.Key, Points: g.OrderBy(X).ToArray()))).ToArray();
        double X(Observation d) => speed ? d.Sample : ret ? d.Ms : d.Elapsed;
        var all = lines.SelectMany(l => l.Points).ToArray();
        if (all.Length == 0) return;
        double min = all.Min(X), max = all.Max(X), peak = Math.Max(1, all.Max(x => x.Errors));
        double w = Bounds.Width - 104, h = Bounds.Height - 76;
        if (w <= 0 || h <= 0) return;
        dc.FillRectangle(Black, new Rect(Bounds.Size));
        DrawText(dc, speed ? "Sample [ns]" : ret ? "Przerwa [ms]" : "Czas [s]", 80 + w * .5, h + 50, Mint, 12, TextAlignment.Center);
        DrawText(dc, "Błędy", 8, 5);
        for (int k = 0; k <= 4; k++)
        {
            double y = 28 + h * k / 4;
            dc.DrawLine(new Pen(Rule), new(72, y), new(72 + w, y));
            DrawText(dc, (peak * (4 - k) / 4).ToString("G4"), 66, y - 8, align: TextAlignment.Right);
            DrawText(dc, (min + (max - min) * k / 4).ToString("G4"), 72 + w * k / 4, h + 32, align: TextAlignment.Center);
        }
        int j = 0;
        foreach (var l in lines)
        {
            var brush = ColorAt(lines.Length == reports.Length ? l.Id : j);
            DrawText(dc, $"#{l.Id + 1} " + (speed ? $"CAS {l.Cas}T" : ""), 80 + j * 106, 5, brush);
            Point? previous = null;
            foreach (var d in l.Points)
            {
                var pt = new Point(72 + w * (X(d) - min) / Math.Max(.0001, max - min), 28 + h * (1 - d.Errors / peak));
                if (previous.HasValue) dc.DrawLine(new Pen(brush, 1.5), previous.Value, pt);
                dc.DrawEllipse(brush, null, pt, 2.5, 2.5); previous = pt;
            }
            j++;
        }
    }
}
