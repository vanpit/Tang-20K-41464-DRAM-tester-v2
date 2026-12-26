using Avalonia.Platform.Storage;

namespace DramTester.App;

internal sealed partial class Shell
{
    TimingProfile profile = TimingProfile.Create(100);
    double Clock => Device.Connected ? Device.MHz : profile.MHz;
    readonly Waveform wave = new();
    readonly CheckBox falling=Check("DDR • próbka na zboczu opadającym (+½ T)");
    readonly TextBlock monitorInfo=Note("");
    CheckBox? analyzerControl;
    readonly ComboBox waveMode=Pick(["READ", "WRITE", "REFRESH", "INITIALIZATION", "READ → WRITE", "WRITE → READ", "READ → READ", "WRITE → WRITE", "R → REF → R"]);
    void RefreshMonitor(Snapshot s)
    {
        falling.IsEnabled=Device.Ddr;
        if(!Device.TraceAvailable && analyzerControl!=null)analyzerControl.IsChecked=false;
        if(analyzerControl!=null)analyzerControl.IsEnabled=Device.TraceAvailable;
        var t=profile.Schedule();
        double ns=1000/profile.MHz;
        string mode=wave.Mode!=3&&Device.Streaming&&!Device.Config.Delay4Ms&&!Device.Config.Algorithms.Contains("Retention")?$"RAS {t[5]*ns:F2} • RP {(t[5]-t[4])*ns:F2} ns • zmiana DIR +0": "Koniec PHY ≠ odstęp RAS";
        string text=$"Plan • {mode} • DQ {(Device.Ddr?"DDR ×2":"SDR")} {ns/(Device.Ddr?2:1):F3} ns";
        if(s.Monitor is {Count:>0} m)
        {
            double period=1000/Device.MHz;
            text+=$"\n{(Device.Demo?"Model":"RTL")} • RC min/śr./maks. {m.Min*period:F2} / {m.Mean*period:F2} / {m.Max*period:F2} ns • {m.Count:N0} • dłuższe {m.Extra:N0}";
        }
        monitorInfo.Text=text;
        string source=Device.Config.Algorithms.Contains("Retention")?"retencja":Device.Config.Delay4Ms?"przerwa XOR 4 ms":"potok / ewentualna pauza";
        ToolTip.SetTip(monitorInfo,$"Sekwencer 27 MHz • zapas do CAS↑ {(t[3]-t[2]-.5*t[7])*ns:F2} ns • RAS refresh: {s.Refreshes} • {source} • spóźnienia {s.Missed} • {(profile.Calibrated?"profil kalibrowany":"tor nieskalibrowany")}");
        if(wave.Trace!=s.Trace){wave.Trace=s.Trace;wave.InvalidateVisual();}
    }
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
        var mode = waveMode;
        var analyzer=Check("Analizator DQ");
        analyzer.IsEnabled=false;
        analyzer.IsCheckedChanged+=(_,_)=>{wave.Analyze=analyzer.IsChecked==true;wave.InvalidateVisual();};
        analyzerControl=analyzer;
        falling.IsCheckedChanged+=(_,_)=>{if(!editing){profile.Falling=falling.IsChecked==true;UpdateTiming(true);}};
        mode.SelectionChanged += (_, _) => { wave.Mode = mode.SelectedIndex; wave.Reset(); RefreshMonitor(vm.Status); };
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
            var caption=T(k=="tRC"?"tRC • plan":k=="tRP"?"tRP • min":k,13,Ink,true);
            var line=TimingRow(caption,n,ticks,effective,delta,st);
            timingLines[k]=line;
            Explain(caption,k);Explain(n,k);Explain(line,k);
            caption.TextDecorations=TextDecorations.Underline;
            caption.Cursor=new(StandardCursorType.Hand);
            caption.PointerPressed+=(_,_)=>ShowHelp(k);
            line.PointerEntered+=(_,_)=>Highlight(k);
            line.PointerExited+=(_,_)=>Highlight(activeHelp);
            n.GotFocus+=(_,_)=>Highlight(k);
            rows.Children.Add(line);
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
        rows.Children.Add(falling);
        rows.Children.Add(Divider());
        rows.Children.Add(Stack(8, T("Inicjalizacja i refresh", 16, Ink, true),
            Peers(Pair("Cykle RAS", initCount), Pair("Wiersze", refreshRows), Pair("Okno • µs", windowUs)),
            T("Budżet toru • ns", 16, Ink, true),
            Peers(Pair("FPGA → wyjście", outputNs), Pair("AHCT245", bufferNs)),
            Peers(Pair("Powrót • LVC8T245", returnNs), Pair("Setup FPGA", setupNs)),
            calibrated, Note("Wartości domyślne to założenia projektowe, nie pomiar. Korekty opóźnień są zapisywane z profilem JSON.", Amber)));
        var validation = Scroll(validity); validation.Height = 32;
        var editor = Card(Row("Auto,*,Auto,Auto", header, new RowViewport(Scroll(rows), 4), validation,timingDock));
        editor.SizeChanged+=(_,e)=>timingDock.Height=Math.Max(180,e.NewSize.Height*.5);
        Grid.SetIsSharedSizeScope(editor, true);
        monitorInfo.Height=40;
        var diagram = Card(Row("Auto,*,Auto,Auto,Auto", Col("*,150,160,64", clockLegend, analyzer, mode, Btn("1:1", wave.Reset)), wave,
            monitorInfo,
            Col("*,196",Note("Plan • zielony: okno przewidywane • fiolet: Sample • błękit: limit. Kliknij wymiar lub nazwę."),Btn("Jak czytać ten wykres?",()=>ShowHelp("Sygnały"))),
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
            experiment.IsChecked = p.Experimental;falling.IsChecked=p.Falling;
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
            UpdateExplanation();RefreshMonitor(vm.Status);wave.Profile = profile; wave.InvalidateVisual();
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
    public DqTrace? Trace;
    public bool Analyze;
    public string? Highlight;
    public double? CursorTick;
    public event Action<string>? Picked;
    readonly List<(Rect Area,string Id)> annotations=[];
    string? picked;
    public int Mode, Trigger = 7, WidthTicks = 2;
    public event Action<string, double>? Edit;
    double zoom = 1, pan, start, offset;
    string? handle;
    static readonly string[] Names = ["RAS", "CAS", "WE", "OE", "ADDR", "DQ", "DIR", "SAMPLE", "TRIGGER"];
    double RowSize => Math.Max(20, (Bounds.Height - 95) / 9);
    double Y(int row) => 48 + row * RowSize;
    int Cycles => Mode==8?3:Mode>=4?2:1;
    double Unit
    {
        get
        {
            var t = Profile.Schedule();
            return Math.Max(1, Bounds.Width - 100) * zoom / Math.Max(1, t[6] + t[5] * Cycles);
        }
    }
    double X(double tick) => 78 + Unit * (tick - pan);
    public void Reset() { zoom = 1; pan = 0; InvalidateVisual(); }
    public override void Render(DrawingContext dc)
    {
        annotations.Clear();base.Render(dc); dc.FillRectangle(Black, new Rect(Bounds.Size));
        if (Bounds.Width < 150 || Bounds.Height < 210) return;
        if(Analyze){DrawTrace(dc);return;}
        for (int i = 0; i < Names.Length; i++) DrawText(dc, Names[i], 7, Y(i) + 2, i == 7 ? Lilac : Muted, 12);
        var s = Profile.Schedule(); int lead = s[6], end = s[5], period = end;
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
            for (int cycle = 0; cycle < Cycles; cycle++)
            {
                bool write = Mode is 1 or 7 || Mode == 4 && cycle == 1 || Mode == 5 && cycle == 0, read = !write && Mode is not 2 and not 3 && !(Mode==8&&cycle==1);
                int a = period * cycle, r = a + lead, c = r + s[1], ch = r + s[3], rh = r + s[4], z = a + end;
                double sample=r+s[2]+s[7]*.5;
                void Pulse(int row, double left, double right, bool low, IBrush color)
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
                Pulse(2, write ? r - 3 : a, write ? z-1 : a, true, Mint); Pulse(3, read ? c : a, read ? ch : a, true, Mint);
                Bus(4, a, read || write ? r + s[0] : z, "ROW", Amber); if (write || read) Bus(4, r + s[0], z, "COL", Amber);
                if (read)
                {
                    int valid = r + Profile.MinimumSample();
                    if (valid < ch)
                    {
                        dc.FillRectangle(Brush.Parse("#2545DFA1"), new Rect(X(valid), 34, Unit * (ch - valid), Bounds.Height - 65));
                        Bus(5, valid, ch, "DOUT", Mint);
                    }
                    dc.DrawLine(new Pen(Lilac, 1.5), new(X(sample), 34), new(X(sample), Bounds.Height - 27));
                    Bus(5, a, c, "Hi-Z", Muted); Bus(5, ch, z, "Hi-Z", Muted);
                    if (valid > c) Bus(5, c, Math.Min(valid, ch), "?", Muted);
                }
                else if(write)
                {
                    Bus(5,a,z-1,"DIN",Mint);
                    Bus(5,z-1,z,"Hi-Z",Muted);
                }
                else Bus(5,a,z,"Hi-Z",Muted);
                if(cycle==1 && Mode is 4 or 5)
                    dc.DrawLine(new Pen(Amber, 1.8),new(X(a),Y(6)),new(X(a),Y(6)+19));
                dc.DrawLine(new Pen(Amber, 1.8), new(X(a), Y(6) + (write ? 0 : 19)), new(X(z), Y(6) + (write ? 0 : 19)));
                Pulse(7, read ? sample : a, read ? sample + 1 : a, false, Lilac);
                double fire = Trigger switch { 1 when read || write => a, 2 when read => a, 3 when write => a, 4 when !write && !read => a, 5 => r, 6 when write || read => c, 7 when read => Math.Floor(sample), _ => -1 };
                Pulse(8, fire < 0 ? a : fire + 3, fire < 0 ? a : Math.Min(z, fire + 3 + WidthTicks), false, Amber);
                DrawText(dc, "tRAS", X(r) + 4, Y(0), Mint); if (read || write) DrawText(dc, "tCAS", X(c) + 4, Y(1), Mint);
                DrawText(dc, "RP min", X(rh) + 4, Y(0) + 4, Muted);
                if (cycle==0 && CursorTick.HasValue)dc.DrawLine(new Pen(Amber,3),new(X(CursorTick.Value),32),new(X(CursorTick.Value),Bounds.Height-26));
                void Span(string key,double from,double to,int row,bool limit=false)
                {
                    double left=X(from),right=X(to),y=Y(row);
                    annotations.Add((new Rect(left-3,y-3,Math.Max(8,right-left+6),26),key));
                    if(Highlight!=key)return;
                    var color=limit?Brush.Parse("#75BFFF"):Amber;
                    var pen=new Pen(color,1.5);
                    dc.FillRectangle(Brush.Parse(limit?"#33559EFF":"#33FFAE47"),new Rect(left,34,Math.Max(3,right-left),Bounds.Height-64));
                    foreach(double x in new[]{left,right})dc.DrawLine(pen,new(x,34),new(x,Bounds.Height-28));
                    dc.DrawLine(pen,new(left,y+10),new(right,y+10));
                    foreach(int sign in new[]{1,-1})
                    {
                        double x=sign==1?left:right;
                        foreach(int dy in new[]{-4,4})dc.DrawLine(pen,new(x,y+10),new(x+6*sign,y+10+dy));
                    }
                    if(cycle==0)DrawText(dc,$"{key}  {(key=="Sample"?sample-r:to-from)*ns:F2} ns",84,Bounds.Height-24,color);
                }
                Span("tRAS",r,rh,0);Span("tRP",rh,r+end,0);Span("tRC",r,r+end,8);
                Span("tASR",a,r,4);
                if(read||write)
                {
                    Span("tRCD",r,c,1);Span("tCAS",c,ch,1);Span("tRAH",r,r+s[0],4);
                    Span("tASC",c-Profile.Values["tASC"]/ns,c,4,true);Span("tCAH",c,c+Profile.Values["tCAH"]/ns,4,true);
                    Span("Turnaround",rh,r+end-3,6);
                }
                if(read)
                {
                    Span("Sample",sample,sample,7);
                    Span("tRAC",r,r+Profile.Values["tRAC"]/ns,5,true);
                    Span("tCAC",c,c+Profile.Values["tCAC"]/ns,3,true);
                    if(Highlight=="tAA")Span("tAA",r+s[0],r+s[0]+Profile.Values["tAA"]/ns,5,true);
                    if(Highlight=="tOE")Span("tOE",c,c+Profile.Values["tOE"]/ns,3,true);
                    if(Highlight=="tOFF")Span("tOFF",ch,ch+Profile.Values["tOFF"]/ns,5,true);
                }
                if(write)
                {
                    Span("tWP",c,c+Profile.Values["tWP"]/ns,2,true);
                    Span("tWR",ch,ch+Profile.Values["tWR"]/ns,2,true);
                    Span("tDS",c-Profile.Values["tDS"]/ns,c,5,true);
                    Span("tDH",c,c+Profile.Values["tDH"]/ns,5,true);
                }
                if(cycle==0 && Highlight==null)DrawText(dc,CursorTick.HasValue?"Linia pomarańczowa: aktualny krok":"Kliknij sygnał  •  przeciągnij zbocze  •  kółko: zoom",82,Bounds.Height-24);
            }
        }
        DrawText(dc, "ns  /  #", 6, 7);
    }
    void DrawTrace(DrawingContext dc)
    {
        if(Trace is not {} t){DrawText(dc,"Brak śladu • zakończ test z odczytem.",18,22);return;}
        double width=(Bounds.Width-84)/16;
        double X(int i)=>60+i*width;
        double height=(Bounds.Height-130)/4;
        DrawText(dc,$"DQ   0x{t.Address:X4}   •   oczekiwano {t.Expected:X}   •   krok {t.StepNs:F3} ns",15,10,Ink,14);
        DrawText(dc,$"ns od RAS↓   •   CAS↓ {t.CasNs:F2} ns   •   fiolet: próbka nominalna",15,35,Muted);
        for(int i=0;i<16;i++)
        {
            double x=X(i);
            dc.DrawLine(new Pen(Rule),new(x,84),new(x,Bounds.Height-40));
            if(i%Math.Max(1,Math.Ceiling(58/width))==0)DrawText(dc,$"{t.OriginNs+i*t.StepNs:F1}",x,59,Muted,11);
            DrawText(dc,t.Samples[i].ToString("X"),x+width/2,Bounds.Height-36,Ink,12,TextAlignment.Center);
        }
        for(int lane=0;lane<4;lane++)
        {
            double y=88+lane*height;
            DrawText(dc,$"DQ{lane}",10,y+6,Ink);
            double Y(int i)=>y+(((t.Samples[i]>>lane)&1)==1?2:height*.45);
            for(int i=0;i<16;i++)
            {
                var pen=new Pen(((t.Samples[i]^t.Expected)&(1<<lane))==0?Mint:Red,2);
                dc.DrawLine(pen,new(X(i),Y(i)),new(X(i+1),Y(i)));
                if(i>0)dc.DrawLine(pen,new(X(i),Y(i-1)),new(X(i),Y(i)));
            }
            var m=t.Inspect(lane);
            DrawText(dc,$"pierwsza {m.First}   •   seria ≥3: {m.Stable}   •   zmian {m.Transitions}   •   zapas {m.Margin} próbek {(m.Ambiguous?" • ?":"")}",60,y+height*.56,m.Ambiguous?Amber:Muted,11);
        }
        double mark=X(t.Nominal);
        dc.DrawLine(new Pen(Lilac,2),new(mark,78),new(mark,Bounds.Height-40));
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        double x = e.GetPosition(this).X - 78, at = pan + x / Unit;
        zoom = Math.Clamp(zoom * (e.Delta.Y > 0 ? 1.25 : .8), 1, 12);
        pan = Math.Max(0, at - x / Unit); InvalidateVisual(); e.Handled = true;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if(Analyze)return;
        var p = e.GetPosition(this); var s = Profile.Schedule(); start = p.X; offset = pan;
        handle = null;
        if (Math.Abs(p.X - X(s[6] + s[4])) < 8 && Math.Abs(p.Y - Y(0) - 10) < 20) handle = "tRAS";
        else if (Math.Abs(p.X - X(s[6] + s[1])) < 8 && Math.Abs(p.Y - Y(1) - 10) < 20) handle = "tRCD";
        else if (Math.Abs(p.X - X(s[6] + s[3])) < 8 && Math.Abs(p.Y - Y(1) - 10) < 20) handle = "tCAS";
        else if (Math.Abs(p.X - X(s[6] + s[2] + s[7]*.5)) < 8 && Mode is 0 or 4 or 6 or 8) handle = "Sample";
        picked=handle??annotations.LastOrDefault(x=>x.Area.Contains(p)).Id;
        e.Pointer.Capture(this);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (e.Pointer.Captured != this || Math.Abs(e.GetPosition(this).X-start)<3) return;
        if(Analyze)return;
        var p = e.GetPosition(this); var s = Profile.Schedule();
        if (handle == null) { pan = Math.Clamp(offset + (start - p.X) / Unit, 0, Math.Max(0, (s[5] * Cycles + s[6]) * (1 - 1 / zoom))); InvalidateVisual(); return; }
        double ticks = Math.Round(pan + (p.X - 78) / Unit - (handle=="Sample"?s[7]*.5:0)) - s[6] - (handle == "tCAS" ? s[1] : 0);
        Edit?.Invoke(handle, Math.Clamp(ticks, 0, 240) * 1000 / Profile.MHz);
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);
        if(picked!=null&&Math.Abs(e.GetPosition(this).X-start)<3)Picked?.Invoke(picked);
        picked=null;
    }
}
