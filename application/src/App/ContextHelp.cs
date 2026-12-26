using Avalonia.VisualTree;
using Avalonia.Interactivity;
namespace DramTester.App;

internal sealed partial class Shell
{
    readonly Border helpDock = new() { HorizontalAlignment = H.Right, Width = 440, IsVisible = false };
    readonly Border timingDock = new() { IsVisible = false };
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, HelpTopic> contexts = new();
    readonly Dictionary<string, Grid> timingLines = [];
    readonly TextBlock sampleInfo = Note("", Mint);
    string? activeHelp;
    string DefaultHelp => new[] { "Profil", "Sygnały", "Retencja", "Charakterystyka", "Historia", "DTP", "Start" }[tab];
    void Explain(Control control, string key)
    {
        contexts.AddOrUpdate(control, HelpService.Get(key));
        ToolTip.SetTip(control, HelpService.Get(key).Short + "  •  F1");
    }
    string Context()
    {
        if (FocusManager?.GetFocusedElement() is Control c) return ContextFor(c);
        return DefaultHelp;
    }
    void InitHelp()
    {
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F1) { ShowHelp(Context()); e.Handled = true; }
            if (e.Key == Key.Escape && activeHelp != null) { CloseHelp(); e.Handled = true; }
        }, RoutingStrategies.Tunnel);
        foreach (var pair in enabled) Explain(pair.Value, pair.Key);
        foreach (var c in speedButtons) Explain(c, "Profil");
        foreach (var c in new Control[] { port, baud, connect, firmware }) Explain(c, "DTP");
        foreach (var c in new Control[] { outputNs, bufferNs, returnNs, setupNs }) Explain(c, "Path");
        foreach (var c in new Control[] { liveMap, historical, reportMap, assistantMap }) Explain(c, "Mapa");
        foreach (var c in new Control[] { trigger, triggerWidth, triggerAddress }) Explain(c, "Trigger");
        foreach (var c in new Control[] { mask }.Concat(bars)) Explain(c, "DQ");
        Explain(falling, "DDR"); Explain(analyzerControl!, "FPGA"); Explain(refreshRows, "Rows"); Explain(windowUs, "Window"); Explain(refresh, "Refresh");
        Explain(calibrated, "Kalibracja"); Explain(initCount, "Init"); Explain(presenceMode, "Presence"); Explain(grade, "Profil");
        Explain(timingSpeed, "Profil"); Explain(retMs, "Retention"); Explain(pattern, "Retention"); Explain(continuous, "Burn-in");
        Explain(wave, "Sygnały"); Explain(matrixMode, "Charakterystyka");
        string[] ids = ["Start", "Data bus", "Charakterystyka", "Retencja", "Mapa", "Burn-in"];
        for (int i = 0; i < 6; i++) Explain(tileActions[i], ids[i]);
        foreach (var c in new Control[] { maker, part, chipId, batchCode, notes, newChip, series, number, manufacturer, marking, code, identifier, comment }) Explain(c, "Metryka");
        foreach (var c in new Control[] { from, to, minCol, maxCol, reverse }) Explain(c, "Adresowanie");
        Explain(seed, "PRBS"); Explain(suite, "Zestawy"); Explain(delay, "Retention"); Explain(scenario, "FAQ");
        Explain(experiment, "Charakterystyka"); Explain(clockLegend, "PLL"); Explain(monitorInfo, "FPGA");
        foreach (var c in new Control[] { runs, limit, errorMode, start, pause }) Explain(c, "Sterowanie");
        foreach (var c in new Control[] { history, query, sort, filter }) Explain(c, "Historia");
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (e.Source is not Visual v) return;
            var input = v.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => c is Button or TextBox or NumericUpDown or CheckBox or ComboBox);
            if (input != null && ToolTip.GetTip(input) == null) Explain(input, ContextFor(input));
        }, RoutingStrategies.Tunnel);
        wave.Picked += id => { ShowHelp(id); if (timingLines.TryGetValue(id, out var line)) Dispatcher.UIThread.Post(() => line.BringIntoView()); };
    }
    string ContextFor(Control c)
    {
        foreach (var item in c.GetSelfAndVisualAncestors().OfType<Control>())
            if (contexts.TryGetValue(item, out var topic)) return topic.Id;
        if (c is Button { Content: string text })
        {
            if (text.Contains("raport", StringComparison.OrdinalIgnoreCase) || text.Contains("Porównaj")) return "Historia";
            if (text.Contains("ZATRZYMAJ") || text.Contains("PAUZA") || text.Contains("ROZPOCZNIJ") || text.Contains("WZNÓW")) return "Sterowanie";
            if (text.Contains("krok") || text.Contains("Odtwórz") || text.Contains("DRAM")) return "DRAM";
            if (text.Contains("wniosek") || text.Contains("wynik")) return "Wyniki";
            if (text.Contains("kość")) return "Metryka";
        }
        return DefaultHelp;
    }
    void Highlight(string? key)
    {
        wave.Highlight = key; wave.InvalidateVisual();
        foreach (var pair in timingLines) pair.Value.Background = pair.Key == key ? Brush.Parse("#244958") : Brushes.Transparent;
    }
    void CloseHelp()
    {
        activeHelp = null; updateHelp = null; helpDock.IsVisible = timingDock.IsVisible = false;
        helpDock.Child = timingDock.Child = null; Highlight(null);
    }
    void ShowHelp(string id, bool manual = false)
    {
        var topic = HelpService.Get(id); activeHelp = id;
        var dock = tab == 1 ? timingDock : helpDock;
        dock.IsVisible = true;
        if (tab == 1)
        {
            Highlight(id);
            if (timingLines.TryGetValue(id, out var selectedRow)) Dispatcher.UIThread.Post(() => selectedRow.BringIntoView(), DispatcherPriority.Loaded);
        }
        var body = Stack(8);
        var title = Col("*,124,80", T(manual ? "Podręcznik" : "Pomoc", 16, Mint, true),
            Btn(manual ? "Wróć" : "Podręcznik", () => ShowHelp(id, !manual)), Btn("Zamknij", CloseHelp));
        if (manual)
        {
            var search = Edit("", "Szukaj • np. wiersz, szybkość, odświeżanie");
            var list = new ListBox();
            HelpTopic[] results = [];
            void Filter()
            {
                results = HelpService.Search(search.Text ?? "").OrderBy(t => t.Category).ToArray();
                list.ItemsSource = results.Select(t => t.Category == t.Title ? t.Title : t.Category + "  /  " + t.Title).ToArray();
            }
            search.TextChanged += (_, _) => Filter(); Filter();
            list.SelectionChanged += (_, _) => { if (list.SelectedIndex >= 0) ShowHelp(results[list.SelectedIndex].Id); };
            dock.Child = Card(Row("Auto,Auto,*", title, search, list), 12, Elevated);
            search.Focus(); return;
        }
        var heading = Note(topic.Title, Ink); heading.FontSize = 17; heading.FontWeight = FontWeight.SemiBold;
        body.Children.Add(heading); body.Children.Add(Note(topic.Short, Ink));
        if (topic.Category == "Parametry czasowe" || id == "Profil")
        {
            var live = Note("", Mint); var limiter = Note("", Amber);
            body.Children.Add(limiter); body.Children.Add(live);
            void Update()
            {
                var current = profile.Rows().FirstOrDefault(x => x.Name == id);
                limiter.Text = "Ogranicza: " + profile.Budget().Limiter + "  •  + tor";
                live.Text = (current == null ? "" : $"{id}: {current.Requested:F3} → {current.Effective:F3} ns  •  Δ {current.Delta:F3}\n") +
                    SampleBudget.Explain(profile, Device.Ddr);
            }
            updateHelp = Update; Update();
        }
        else updateHelp = null;
        if (topic.Category == "Parametry czasowe")
        {
            var sections = topic.Details.Split("INTERPRETACJA");
            body.Children.Add(Note(sections[0].Trim(), Ink));
            body.Children.Add(Expand("Interpretacja i źródła", Note(sections[^1].Trim(), Ink)));
        }
        else body.Children.Add(Note(topic.Details, Ink));
        if (topic.Tab != tab) body.Children.Add(Btn("Przejdź do: " + navigation[topic.Tab].Content, () => OpenPage(topic.Tab)));
        body.Children.Add(Btn("Jak działa DRAM?  /  lekcja", Education));
        body.Children.Add(Label("ZOBACZ TAKŻE"));
        foreach (var link in topic.Links) body.Children.Add(Btn(HelpService.Get(link).Title, () => ShowHelp(link)));
        dock.Child = Card(Row("Auto,*", title, Scroll(body)), 12, Elevated);
    }
    Action? updateHelp;
    void UpdateExplanation()
    {
        sampleInfo.Text = $"Profil pamięci: {profile.Speed} ns\nPróbkowanie FPGA: {profile.SampleNs:F2} ns od RAS\nKrok DQ: {1000 / profile.MHz / (Device.Ddr ? 2 : 1):F3} ns • tor {profile.Budget().Transit} T";
        if (activeHelp != null) updateHelp?.Invoke();
    }
}
