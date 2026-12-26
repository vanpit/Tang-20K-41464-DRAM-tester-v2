using System.Diagnostics;

namespace DramTester.App;

internal sealed partial class Shell
{
    static string CaptureFolder => Path.Combine(AppContext.BaseDirectory, "verification");
    // Opt-in check against the actual Windows window; no native port can be selected in this mode.
    async Task VerifyAsync()
    {
        if (!Device.Demo || !verify) return;
        bool audit = Environment.GetCommandLineArgs().Contains("--audit-layout");
        timer.Stop();
        Directory.CreateDirectory(CaptureFolder);
        var proc = Process.GetCurrentProcess();
        var wall = Stopwatch.StartNew();
        var cpu = proc.TotalProcessorTime;
        var log = Path.Combine(CaptureFolder, "check.log");
        File.WriteAllText(log, "DEMO UI verification\n");
        void Log(string text) => File.AppendAllText(log, text + "\n");
        async Task Capture(string name, double scale = 1)
        {
            Refresh();
            await Task.Delay(150);
            if (audit && ClientSize == new Size(1440,900))
            {
                CheckLayout(name, Log);
                if (tab == 0) WindowCapture.Save(this, Path.Combine(CaptureFolder, $"state-{name}.png"));
            }
            var view = (Control)Content!;
            using var capture = new RenderTargetBitmap(new PixelSize((int)(view.Bounds.Width * scale), (int)(view.Bounds.Height * scale)), new Vector(96 * scale, 96 * scale));
            capture.Render(view);
            capture.Save(Path.Combine(CaptureFolder, name + ".png"));
            proc.Refresh();
            Log($"{name}: {view.Bounds.Size} @ {scale:F2}, state={vm.Status.State}, progress={vm.Status.Progress:F1}, errors={vm.Status.Errors}, bytes={proc.WorkingSet64}");
        }
        async Task Until(DeviceState state, int max = 190)
        {
            for (int i = 0; i < max && vm.Status.State != state; i++) { await Task.Delay(90); await vm.PollAsync(); }
            if (vm.Status.State != state) throw new Exception($"Oczekiwano {state}, jest {vm.Status.State}. {vm.Notice}");
        }
        try
        {
            await Device.PollAsync();
            foreach (int mhz in new[] { 162, 189 })
                foreach (int ns in TimingProfile.Speeds)
                {
                    var timing = TimingProfile.Create(ns, mhz);
                    if (timing.Validate().Length != 0) throw new Exception($"Profil {mhz} MHz {ns} ns");
                    SetProfile(timing);
                }
            SetConfig(new());
            OpenPage(0); await Capture("01-ready");
            if (!vm.Connected) throw new Exception("DEMO nie połączono: " + vm.Notice);
            await Toggle(); await Capture("02-offline");
            VerifyPortSelection();
            Log("Port preferences: legacy settings, save/restore, missing port and refresh OK; no connection");
            await Toggle();
            scenario.SelectedIndex = 5;
            await Device.StartAsync(ReadConfig());
            await Task.Delay(1450); await Device.PollAsync(); await Capture("03-running");
            await Device.PauseAsync(); await Until(DeviceState.Paused); await Capture("04-paused");
            await Device.ResumeAsync(); await Until(DeviceState.Running);
            await Device.StopAsync(); await Until(DeviceState.Aborted); await Capture("05-aborted");
            MapAction("Przetestuj obszar", 0x0123, 0x0542);
            while (vm.Busy) await Task.Delay(20);
            if (Device.Config.Start != 0x0123 || Device.Config.End != 0x0542 || Device.Config.MinColumn != 0x23 || Device.Config.MaxColumn != 0x42)
                throw new Exception("Niepoprawne granice zaznaczenia mapy");
            await Device.StopAsync(); SetConfig(new());
            for (int i = 1; i < 6; i++)
            {
                OpenPage(i); await Task.Delay(200);
                if (i == 2 || i == 3)
                {
                    scenario.SelectedIndex = i == 2 ? 8 : 7;
                    await sweepActions[i - 2]();
                    if (vm.Warning) throw new InvalidOperationException(vm.Notice);
                }
                if (i == 4 && historyItems.Count > 0) history.SelectedIndex = 0;
                if (i == 5)
                {
                    await Device.PingAsync();
                    ledReady.IsChecked = true;
                    await ManualLeds();
                    await AutoLeds();
                    await ApplyTrigger();
                    await Device.PowerAsync(true);
                    await Device.WriteAsync(0x4132, 10);
                    if (await Device.ReadAsync(0x4132) != 10) throw new Exception("DEMO: zapis / odczyt");
                    await Device.PowerAsync(false);
                }
                await Capture($"page-{i}");
                if (i == 3)
                {
                    matrixMode.IsChecked = true;
                    await sweepActions[1]();
                    if (vm.Warning) throw new InvalidOperationException(vm.Notice);
                    await Capture("heatmap");
                }
            }
            OpenPage(1);
            Width = 1920; Height = 1080; await Task.Delay(250);
            await Capture("fullhd");
            await Capture("4k",2);
            Width = 2560; Height = 1440; await Task.Delay(250);
            await Capture("wide");
            OpenPage(0);
            Width = 1280; Height = 800; await Task.Delay(250);
            await Capture("small", 1.25);
            Width = 1440; Height = 900; await Task.Delay(250);
            Device.Fast = true;
            foreach (var pair in new[] { (0, DeviceState.Pass), (5, DeviceState.Fail), (13, DeviceState.Fault) })
            {
                scenario.SelectedIndex = pair.Item1;
                await Device.StartAsync(ReadConfig()); await Until(pair.Item2);
                await Capture(pair.Item2.ToString());
            }
            OpenPage(1); await Capture("timing-2x", 2);
            scenario.SelectedIndex=0;
            await Device.StartAsync(ReadConfig()); await Until(DeviceState.Pass);
            for(int mode=4;mode<=8;mode++)
            {
                waveMode.SelectedIndex=mode;
                await Capture($"cycles-{mode}");
            }
            waveMode.SelectedIndex=0;
            analyzerControl!.IsChecked=true;
            await Capture("analyzer");
            analyzerControl.IsChecked=false;
            OpenPage(4); await Task.Delay(250); history.SelectedIndex = 0;
            await Capture("history-1.5x", 1.5);
            Device.Fast=false;OpenPage(6);Home();await Capture("assistant");
            async Task<DiagnosticReport> Exercise(Procedure type,int scenarioId,string name,int mode=0)
            {
                scenario.SelectedIndex=scenarioId;
                chipId.Text="DRAM-"+(scenarioId+1).ToString("000");
                Configure(type,new(type,Identity(),Device.MHz,Device.Ddr,Mode:mode,Passes:type==Procedure.Damage?2:1,MaxMs:8));
                if(type==Procedure.Full)await Capture("configuration");
                var old=currentReport;
                Launch();
                if(type==Procedure.Full){await Task.Delay(1150);await Capture("diagnosis");}
                await assistantTask!;
                if(currentReport==null||old==currentReport||!currentReport.Complete)throw new Exception(type+" • "+vm.Notice);
                await Capture(name);
                return currentReport;
            }
            await Exercise(Procedure.Full,0,"healthy");
            Device.Fast=true;await Exercise(Procedure.Quick,0,"quick");
            await Exercise(Procedure.Damage,1,"damage");
            await Exercise(Procedure.Retention,8,"retention-report",2);
            await Exercise(Procedure.Burn,0,"burn");
            var good=await Exercise(Procedure.Speed,0,"speed-good",1);
            var slow=await Exercise(Procedure.Speed,7,"speed",1);
            await Exercise(Procedure.Speed,7,"speed-2d",2);
            var restored=await Device.History.Report(slow.Id);
            if(!restored.Data.Select(d=>d.SessionId).SequenceEqual(slow.Data.Select(d=>d.SessionId)))throw new Exception("Powiązania Run ID");
            foreach(string format in new[]{"html","csv","json"})
                await DiagnosticReportExporter.Save(Path.Combine(CaptureFolder,"diagnostic-demo."+format),restored);
            Log("SQLite and three report exports OK");
            assistantBody.Child=Comparison([good,slow]);await Capture("comparison");
            OpenReports();while(vm.Busy)await Task.Delay(20);await Capture("reports");Home();Education();for(int k=0;k<7;k++)lessonNext!();
            await Capture("lesson");
            lessonMode!.SelectedIndex=1;lessonNext!();await Capture("lesson-write");
            lessonMode.SelectedIndex=2;lessonNext!();await Capture("lesson-refresh");
            Home();ShowHelp("Start",true);await Capture("manual");CloseHelp();
            OpenPage(0);ShowHelp("Sample");await Capture("profile-budget");CloseHelp();
            OpenPage(1);SetProfile(TimingProfile.Create(80,Device.MHz));
            ShowHelp("Sample");await Task.Delay(150);timingLines["Sample"].BringIntoView();await Capture("help-sample");
            ShowHelp("tRCD");timingLines["tRCD"].BringIntoView();await Capture("help-trcd");
            CloseHelp();Highlight("tRCD");await Capture("highlight");Highlight(null);
            if (audit) await AuditMatrix(Log);
            Log($"OK {wall.Elapsed.TotalSeconds:F2}s CPU {(proc.TotalProcessorTime - cpu).TotalSeconds:F2}s peak {proc.PeakWorkingSet64}");
        }
        catch (Exception ex) { Log("ERROR " + ex); App.VerificationFailed = true; }
        finally { Close(); }
    }

    void VerifyPortSelection()
    {
        SetPorts(["COM3", "COM9"], null);
        if (port.SelectedItem != null) throw new Exception("Bez preferencji zaznaczono port.");

        port.SelectedItem = "COM9";
        var saved = new Preferences(0, 0, 1440, 900, ReadConfig(), 0, preferredPort);
        var restored = JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(saved, Json))!;
        if (restored.Port != "COM9") throw new Exception("Nie zapisano wyboru portu.");
        if (JsonSerializer.Deserialize<Preferences>("{}")!.Port != null)
            throw new Exception("Stare ustawienia nie powinny zawierać preferencji portu.");

        SetPorts(["COM3"], restored.Port);
        if (port.SelectedItem != null || preferredPort != "COM9")
            throw new Exception("Brakujący port powinien pozostać zapamiętany, ale niezaznaczony.");
        SetPorts(["COM3", "COM9"], preferredPort);
        if (port.SelectedItem is not "COM9" || vm.Connected)
            throw new Exception("Odtworzenie wyboru portu powinno pozostawić aplikację rozłączoną.");
        RefreshPorts();
    }
}
