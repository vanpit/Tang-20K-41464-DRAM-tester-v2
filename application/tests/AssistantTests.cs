using DramTester.Core;
using Xunit;
namespace DramTester.Tests;

public sealed class AssistantTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("assistant-").FullName;
    public void Dispose() => Directory.Delete(folder, true);
    static DiagnosticProcedure Plan(Procedure type = Procedure.Quick, int mode = 0) => new(type, new("Test", "<chip>", "80 ns"), Mode: mode);
    [Fact]
    public void Plans()
    {
        foreach (var type in Enum.GetValues<Procedure>())
            foreach (int mhz in new[] { 162, 189, 216, 243 })
                foreach (bool ddr in new[] { true, false })
                {
                    var steps = (Plan(type, 2) with { MHz = mhz, Ddr = ddr }).Plan();
                    Assert.NotEmpty(steps);
                    Assert.All(steps, s => { Payload.Validate(s.Config); Assert.True(s.Config.Refresh); Assert.True(ddr || !s.Config.Timing.Falling); });
                    if (type == Procedure.Speed)
                    {
                        Assert.Equal("Odniesienie", steps[0].Kind);
                        Assert.Equal(3, steps.Skip(1).Select(s => s.Config.Timing.Schedule()[1]).Distinct().Count());
                        Assert.Single(steps.Select(s => s.Config.Timing.Schedule()[3]).Distinct());
                    }
                }
        var full = Plan(Procedure.Full).Plan();
        Assert.Equal("Address bus", full.First().Name);
        Assert.Equal("Data bus", full[1].Name);
        Assert.Equal(4, full.Last().Config.RetentionMs);
    }
    [Theory, InlineData(0, "Poprawna odpowiedź"), InlineData(1, "Pojedynczy adres"), InlineData(2, "DQ2"),
     InlineData(3, "wierszu"), InlineData(4, "kolumnie"), InlineData(6, "aliasowania"), InlineData(14, "Brak odpowiedzi")]
    public async Task Interpret(int scenario, string title)
    {
        await using var t = new Tester(true, folder) { Scenario = scenario, Fast = true }; await t.ConnectAsync();
        var report = await new DiagnosticRunner(t).RunAsync(Plan(Procedure.Damage) with { Passes = 2 }, null, default);
        Assert.Contains(report.Findings, f => f.Title.Contains(title));
        Assert.Equal(scenario != 14, report.Complete);
        var saved = await new HistoryStore(true, folder).Report(report.Id);
        Assert.Equal(report.Verdict, saved.Verdict); Assert.Equal(report.Masks, saved.Masks);
        Assert.Equal(report.Data.Count, saved.Data.Select(x => x.SessionId).Distinct().Count());
        foreach (var ext in new[] { "csv", "json", "html" })
        {
            string path = Path.Combine(folder, "test." + ext);
            await DiagnosticReportExporter.Save(path, saved);
            Assert.True(new FileInfo(path).Length > 100);
            if (ext == "html") Assert.Contains("&lt;chip&gt;", File.ReadAllText(path));
        }
    }
    [Theory, InlineData(10), InlineData(13), InlineData(0)]
    public async Task Interrupted(int scenario)
    {
        await using var t = new Tester(true, folder) { Scenario = scenario, Fast = true }; await t.ConnectAsync();
        using var cts = new CancellationTokenSource();
        var result = await new DiagnosticRunner(t).RunAsync(Plan(), u => { if (scenario == 0 && u.Index == 1) cts.Cancel(); }, cts.Token);
        Assert.False(result.Complete); Assert.False(t.Status.Active);
        Assert.True(result.Data.Count <= 1);
        Assert.False((await t.History.Report(result.Id)).Complete);
        if (scenario == 0) Assert.Single(result.Data);
        if (scenario == 13) Assert.Equal("BŁĄD TESTERA", result.Verdict);
        if (scenario == 10) Assert.False(t.Connected);
    }
    [Theory, InlineData(Procedure.Speed, 7), InlineData(Procedure.Retention, 8)]
    public async Task Adaptive(Procedure type, int scenario)
    {
        await using var t = new Tester(true, folder) { Scenario = scenario, Fast = true }; await t.ConnectAsync();
        var p = Plan(type, type == Procedure.Speed ? 1 : 2) with { MaxMs = 8 };
        var r = await new DiagnosticRunner(t).RunAsync(p, null, default);
        Assert.True(r.Complete, r.End); Assert.True(r.Data.Count > p.Plan().Count);
        var b = Assert.Single(DiagnosticEngine.Boundaries(r)); Assert.NotNull(b.Bad); Assert.NotNull(b.Good);
        Assert.False(b.Broken);
        Assert.NotEmpty(DiagnosticEngine.Differences(r, r with { Plan = p with { MHz = 216 } }));
    }
    [Fact]
    public void ManualCoverage()
    {
        foreach (string key in TimingProfile.Create(100).Values.Keys.Concat(TestConfig.Available).Concat(
            ["Presence", "Burn-in", "DDR", "SDR", "Offset", "Half", "PLL", "Phase", "Margin", "Path", "Quantization", "Resolution", "Kalibracja", "Window", "Rows", "Init"]))
            Assert.Equal(key, HelpService.Get(key).Id);
        foreach (var t in HelpService.Topics)
        {
            Assert.NotEmpty(t.Links);
            Assert.All(t.Links, key => Assert.NotNull(HelpService.Get(key)));
            Assert.All(new[] { t.Title, t.Short, t.Details, t.Category }, s => Assert.False(string.IsNullOrWhiteSpace(s)));
        }
        Assert.Contains(HelpService.Search("wiersz"), x => x.Id == "tRAS");
        Assert.Contains(HelpService.Search("szybkość"), x => x.Id == "Sample");
        Assert.Contains(HelpService.Search("odświeżanie"), x => x.Id == "Retention");
    }
    [Fact]
    public async Task CheckpointAndStop()
    {
        await using var t = new Tester(true, folder) { Scenario = 0, Fast = true }; await t.ConnectAsync();
        var runner = new DiagnosticRunner(t);
        using var cts = new CancellationTokenSource();
        var running = runner.RunAsync(Plan(Procedure.Burn) with { Passes = 0, Algorithms = ["PRBS"] }, u => { if (u.Pass == 4) cts.Cancel(); }, cts.Token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync(Plan(), null, default));
        var report = await running;
        var saved = await t.History.Report(report.Id);
        Assert.Equal(3, saved.FullPasses); Assert.False(saved.Complete);
        Assert.Equal(report.Data.Select(x => x.SessionId), saved.Data.Select(x => x.SessionId));
    }
    [Fact]
    public void OneSided()
    {
        var p = Plan(Procedure.Speed);
        var r = new DiagnosticReport(p, true, "demo", "", 0) { Complete = true };
        var d = Observation.From(0, 1, p.Plan()[1], new() { Complete = true, MapComplete = true, Pll = true, State = DeviceState.Pass }, 1);
        r.Data.Add(d); Assert.Null(DiagnosticEngine.Boundaries(r).Single().Bad);
        r.Data[0] = d with { Errors = 1 }; Assert.Null(DiagnosticEngine.Boundaries(r).Single().Good);
        r.Data[0] = d with { Complete = false }; DiagnosticEngine.Analyze(r); Assert.Equal("TEST NIEKOMPLETNY", r.Verdict);
    }
    [Fact]
    public async Task StopDuringActiveRun()
    {
        await using var t = new Tester(true, folder) { Scenario = 0 }; await t.ConnectAsync();
        using var cts = new CancellationTokenSource();
        var job = new DiagnosticRunner(t).RunAsync(Plan(), null, cts.Token);
        for (int i = 0; i < 100 && !t.Status.Active; i++) await Task.Delay(10);
        Assert.True(t.Status.Active);
        await t.PauseAsync(); Assert.Equal(DeviceState.Paused, t.Status.State);
        cts.Cancel();
        var r = await job;
        Assert.False(r.Complete); Assert.Equal(DeviceState.Aborted, Assert.Single(r.Data).State);
        Assert.False(t.Status.Power); Assert.Single(await t.History.ListAsync());
    }
    [Fact]
    public async Task PreviousData()
    {
        await using var t = new Tester(true, folder) { Scenario = 17 }; await t.ConnectAsync();
        var report = await new DiagnosticRunner(t).RunAsync(Plan(Procedure.Speed), null, default);
        Assert.Contains(report.Findings, f => f.Title.Contains("poprzednich"));
        Assert.Contains(report.Data, d => d.Unique == 65280 && d.Bits == 261120);
    }
    [Fact]
    public void ConfoundingVariables()
    {
        var c = new TestConfig();
        var a = new Session(DateTimeOffset.Now, true, c, new() { Complete = true, MapComplete = true }, "fw", "1", 189, "2.2.0", 0);
        var b = a with { Config = c with { Start = 2, Seed = 5, Timing = c.Timing with { Calibrated = true } } };
        Assert.Contains("kalibracja", DiagnosticEngine.Differences(a, b));
        Assert.Contains("zakres", DiagnosticEngine.Differences(a, b));
    }
    [Fact]
    public async Task DiagnosticWirePath()
    {
        var board = new DemoBoard { Scenario = 1, Fast = true };
        await using var tester = new Tester(new DemoLink(board), folder);
        await tester.ConnectAsync("Loopback");
        var report = await new DiagnosticRunner(tester).RunAsync(Plan(), null, default);
        Assert.True(report.Complete, report.End);
        Assert.Equal(5, report.Data.Count);
        Assert.Equal(1, report.Unique);
        Assert.Equal(5, report.Hits[0x41b7]);
        Assert.True(tester.Tx > 5 * 512);
        Assert.Equal(5, (await tester.History.Report(report.Id)).Data.Count);
    }
    [Fact]
    public void Regression()
    {
        var t = TimingProfile.Create(80, 216);
        Assert.Equal(138.889, t.SampleNs, 3); Assert.Equal(30, t.MinimumSample());
        Assert.Contains(t.SampleNs.ToString("F3"), SampleBudget.Explain(t, true));
        var r = new DiagnosticReport(Plan(Procedure.Speed) with { MHz = 216 }, false, "v2.1.0", "", 0) { Complete = true };
        void Point(int tick, bool fail)
        {
            var s = new Snapshot
            {
                State = fail ? DeviceState.Fail : DeviceState.Pass,
                Errors = fail ? 65280 : 0,
                Bits = fail ? 261120 : 0,
                Unique = fail ? 65280 : 0,
                Complete = true,
                MapComplete = true,
                Pll = true,
                Presence = Presence.Responding
            };
            r.Data.Add(Observation.From(0, 1, new(new() { Timing = t, Algorithms = ["Checkerboard"] }, "Sample"), s, 1) with { Sample = tick * 1000.0 / 216 });
        }
        Point(18, true); for (int i = 19; i <= 47; i++) Point(i, false);
        DiagnosticEngine.Analyze(r);
        Assert.Contains(r.Findings, f => f.Title.Contains("poprzednich") && f.Confidence == "Możliwa przyczyna");
        var b = Assert.Single(DiagnosticEngine.Boundaries(r));
        Assert.Equal(83.333, b.Bad!.Value, 3); Assert.Equal(87.963, b.Good!.Value, 3);
        Point(19, true); Assert.True(DiagnosticEngine.Boundaries(r).Single().Mixed);
        Point(49, true); Assert.True(DiagnosticEngine.Boundaries(r).Single().Broken);
    }
}
