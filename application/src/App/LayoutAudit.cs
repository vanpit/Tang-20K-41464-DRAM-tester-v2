using Avalonia.VisualTree;

namespace DramTester.App;

internal sealed partial class Shell
{
    readonly Dictionary<Control,PixelRect> stableBounds = [];
    readonly List<string> layoutErrors = [];
    int assertions;

    void CheckLayout(string name, Action<string> log)
    {
        var before = assertions;
        Require(navigation.All(x=>Box(x).Right<=Box(host).Right),"navigation bounds");
        if(tab==6 && assistantBody.Child==homeView)
        {
            Require(tiles.Select(c=>Box(c).Width).Distinct().Count()==1,"tile widths");
            Require(tiles.Select(c=>Box(c).Height).Distinct().Count()==1,"tile heights");
            Require(tileActions.Select((c,i)=>Box(c).Y-Box(tiles[i]).Y).Distinct().Count()==1,"tile CTA baselines");
        }
        if(presenceMode.IsEffectivelyVisible && presenceMode.Bounds.Width>0)
            Require(Box(presenceMode).Height==Box(suite).Height,"DUT selector height");
        void Require(bool ok, string error)
        {
            assertions++;
            if (!ok) layoutErrors.Add($"{name}: {error}");
        }
        PixelRect Box(Control c)
        {
            var p = c.TranslatePoint(default, this)!.Value;
            int Px(double d) => (int)Math.Round(d * RenderScaling);
            return new(Px(p.X), Px(p.Y), Px(p.X + c.Bounds.Width) - Px(p.X), Px(p.Y + c.Bounds.Height) - Px(p.Y));
        }
        static bool Input(Control c) => c is Button or CheckBox or NumericUpDown or TextBox or ComboBox;
        static Control Field(Control c) => c is StackPanel p && p.Children.Count == 2 &&
            p.Children[0] is TextBlock && Input(p.Children[1]) ? p.Children[1] : c;

        foreach (var panel in this.GetVisualDescendants().OfType<StackPanel>().Where(p =>
                     p.IsEffectivelyVisible && p.Children.Count == 2 && p.Children[0] is TextBlock && Input(p.Children[1])))
        {
            var label = Box(panel.Children[0]);
            var field = Box(panel.Children[1]);
            Require(label.X == field.X && label.Right == field.Right && field.Y - label.Bottom == 4 * RenderScaling,
                $"label {label} vs {field}");
        }
        if(tab==6)
            foreach(var c in assistantBody.GetVisualDescendants().OfType<Control>().Where(c=>Input(c) && c.IsEffectivelyVisible))
                Require(!string.IsNullOrWhiteSpace(HelpService.Get(ContextFor(c)).Short),"missing help "+c);
        if(tab==1)
            foreach(var pair in timingFields)
                Require(ContextFor(pair.Value.value)==pair.Key,"timing help "+pair.Key);
        var grids = this.GetVisualDescendants().OfType<Grid>()
            .Where(g => g.IsEffectivelyVisible && g.Bounds.Width > 0 && g.Classes.Contains("columns")).ToArray();
        Require(Box(status).Bottom <= Math.Round(ClientSize.Height * RenderScaling), "footer clipped");
        foreach (var card in this.GetVisualDescendants().OfType<Border>().Where(b =>
                     b.IsEffectivelyVisible && b.Classes.Contains("card") && b.Child != null && b.Background == Surface))
        {
            var bounds = Box(card);
            var child = Box(card.Child!);
            Require(child.X - bounds.X == bounds.Right - child.Right + (card.Child is ScrollViewer ? 12 * RenderScaling : 0),
                $"card insets {bounds} vs {child}");
            Require(child.Y - bounds.Y == bounds.Bottom - child.Bottom, $"card vertical insets {bounds} vs {child}");
        }
        foreach (var grid in grids)
        {
            var fields = grid.Children.Where(c => c.IsEffectivelyVisible).Select(Field).Where(Input).ToArray();
            if (fields.Length < 2) continue;
            var first = Box(fields[0]);
            if (grid is PeerGrid)
            {
                var last = Box(fields[^1]);
                Require(Box(grid).X == first.X && Box(grid).Right == last.Right, $"outer edges {first} {last} {Box(grid)}");
                foreach (var field in fields.Skip(1))
                    Require(Box(field).Width == first.Width, $"peer width {first} vs {Box(field)}");
            }
            foreach (var item in fields.Skip(1))
            {
                var next = Box(item);
                Require(first.Y == next.Y && first.Height == next.Height,
                    $"row {fields[0].GetType().Name} {first} vs {item.GetType().Name} {next}");
            }
            foreach (var peers in grid.Children.Where(c => c is Button && c.IsEffectivelyVisible)
                         .GroupBy(c => grid.ColumnDefinitions[Grid.GetColumn(c)].Width))
            {
                var widths = peers.Select(c => Box(c).Width).ToArray();
                Require(widths.Max() == widths.Min(), $"widths {string.Join(",",widths)}");
            }
        }
        foreach (var list in this.GetVisualDescendants().OfType<ListBox>().Where(l => l.Classes.Contains("sheet")))
        {
            if (list.SelectedIndex < 0) continue;
            var selectedItem = list.ContainerFromIndex(list.SelectedIndex);
            Require(selectedItem != null && Box(list).Contains(Box(selectedItem)),
                $"selected row clipped {Box(list)} vs {(selectedItem == null ? "missing" : Box(selectedItem).ToString())}");
        }
        foreach (var kind in new[] { "timingRow", "sheetRow" })
        {
            var rows = grids.Where(g => g.Classes.Contains(kind)).ToArray();
            if (rows.Length == 0) continue;
            Require(rows.Length > 1, $"no {kind} body");
            var header = rows[0].Children.Select(Box).ToArray();
            foreach (var row in rows.Skip(1))
                for (int i = 0; i < header.Length; i++)
                {
                    if (kind == "timingRow" && i == 1)
                    {
                        var input = row.Children[i].GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();
                        var text = Box(input);
                        var ticks = Box(row.Children[2]);
                        Require(text.Right == header[i].Right, $"numeric edge {text} vs {header[i]}");
                        Require(Math.Abs(text.Y + text.Bottom - ticks.Y - ticks.Bottom) <= 1, $"numeric center {text} vs {ticks}");
                        continue;
                    }
                    var cell = Box(row.Children[i]);
                    Require(cell.X == header[i].X && cell.Width == header[i].Width, $"{kind} column {i}: {header[i]} vs {cell}");
                }
        }
        foreach (var button in this.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("action")))
        {
            var presenter = button.Presenter;
            if (presenter?.Child is not Control child || !child.IsEffectivelyVisible)
            {
                Require(false, $"no caption {button.Content}");
                continue;
            }
            var box = Box(button); var caption = Box(child);
            int dx = 2 * (caption.X - box.X) + caption.Width - box.Width;
            int dy = 2 * (caption.Y - box.Y) + caption.Height - box.Height;
            Require(Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1, $"button {button.Content}: {box} / {caption}");
            Require(caption.Width <= box.Width && caption.Height <= box.Height, $"overflow {button.Content}");
            if (child is StackPanel group)
                foreach (var part in group.Children)
                {
                    var r = Box(part);
                    Require(Math.Abs(r.Y + r.Bottom - caption.Y - caption.Bottom) <= 1, $"icon/label {r} vs {caption}");
                }
        }
        // Compare actual arranged rectangles across states and tab switches, not desired sizes.
        Control[] fixedControls = [..navigation, port, baud, connect, connection, status, notice, host];
        if (tab == 0) fixedControls = [..fixedControls, start, pause, liveMap, progress, percent, elapsed, eta, pass, ..totals, ..dq, ..bars, ..speedButtons, runs, continuous, marking, suite];
        if(tab==1 && analyzerControl!=null)
        {
            fixedControls=[..fixedControls,analyzerControl,wave,monitorInfo];
            Require(Box(wave).X==Box(monitorInfo).X && Box(wave).Right==Box(monitorInfo).Right,"monitor width");
            Require(Box(analyzerControl).Bottom<=Box(wave).Y && Box(wave).Bottom<=Box(monitorInfo).Y,"analyzer row");
        }
        if(tab==3 && sweepUnits!=null)
            Require(Box(sweepUnits).Height==Box(port).Height,"sweep units height");
        foreach (var c in fixedControls)
        {
            var rect = Box(c);
            if (stableBounds.TryGetValue(c, out var saved))
                Require(rect == saved, $"shift {c.GetType().Name} {(c as TextBlock)?.Text} {saved} -> {rect}");
            else stableBounds[c] = rect;
        }
        log($"Layout {name}: {ClientSize} @ {RenderScaling:F2}, {assertions-before} checks, {layoutErrors.Count} cumulative failures");
    }

    async Task AuditMatrix(Action<string> log)
    {
        foreach (var (w,h,dpi) in new[] { (1440,900,96), (1920,1080,96), (1280,800,120), (1440,900,144), (1280,700,192) })
        {
            stableBounds.Clear();
            WindowCapture.Resize(this, w,h,dpi);
            await Task.Delay(350);
            log($"DPI requested {dpi}, actual {96*RenderScaling}, size {ClientSize}");
            if (Math.Abs(RenderScaling * 96 - dpi) > .01 || Math.Abs(ClientSize.Width-w) > 1 || Math.Abs(ClientSize.Height-h) > 1)
                throw new InvalidOperationException("Nie uzyskano zadanej skali lub rozmiaru okna");
            for (int i = 0; i < pages.Length; i++)
            {
                OpenPage(i);
                while (vm.Busy) await Task.Delay(20);
                if (i == 4 && historyItems.Count > 0) history.SelectedIndex = 0;
                while (vm.Busy) await Task.Delay(20);
                await Task.Delay(200);
                string name = $"native-{w}x{h}-{dpi}dpi-{i}";
                CheckLayout(name,log);
                WindowCapture.Save(this, Path.Combine(CaptureFolder, name + ".png"));
                if(i==6 && currentReport is {} example)
                {
                    Configure(Procedure.Retention);await Task.Delay(100);CheckLayout(name+"-plan",log);
                    ShowReport(example);await Task.Delay(100);CheckLayout(name+"-report",log);
                    Education();await Task.Delay(100);CheckLayout(name+"-lesson",log);
                    Home();ShowHelp("Start",true);await Task.Delay(100);CheckLayout(name+"-manual",log);
                    CloseHelp();
                }
                if(i==1)
                {
                    ShowHelp("Sample");await Task.Delay(120);CheckLayout(name+"-help",log);CloseHelp();
                }
                if (i == 0)
                {
                    // Stress the layout with long counters, without running another test
                    // or persisting synthetic results in the history.
                    UpdateTest(vm.Status with { State = DeviceState.Running, Reads = 9_999_999_999,
                        Writes = 8_888_888_888, Dq = [1, 100, 1_000_000, 1_000_000_000],
                        RunId = uint.MaxValue, Pass = 65536, Progress = 100, Seconds = 123456 });
                    await Task.Delay(100);
                    CheckLayout(name + "-counters", log);
                    Refresh();
                    await Toggle(); Refresh(); await Task.Delay(100);
                    CheckLayout(name + "-offline", log);
                    await Toggle(); Refresh(); await Task.Delay(100);
                    CheckLayout(name + "-connected", log);
                }
            }
        }
        log($"Geometry: {assertions} checks, {layoutErrors.Count} failures");
        foreach (var error in layoutErrors.Distinct()) log(error);
        if (layoutErrors.Count != 0) throw new InvalidOperationException("Błędy geometrii: " + layoutErrors.Count);
    }
}
