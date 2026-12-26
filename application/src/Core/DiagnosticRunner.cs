using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace DramTester.Core;

public record Observation(long SessionId, uint RunId, int Pass, string Name, string Kind, double Sample, int Cas, int Ms,
    int Pattern, string Schedule, DeviceState State, Presence Presence, bool Complete, long Errors, long Bits, int Unique,
    long Operations, long[] Dq, long Dropped, double Elapsed, ErrorRecord? First, ErrorRecord[] Records, DqTrace? Trace)
{
    public static Observation From(long id, int pass, DiagnosticStep step, Snapshot s, double elapsed)
    {
        var c = step.Config; var t = c.Timing;
        return new(id, s.RunId, pass, step.Name, step.Kind, t.SampleNs, t.Schedule()[1], c.RetentionMs, c.Pattern,
            Convert.ToHexString(t.Schedule()), s.State, s.Presence, s.Complete && s.MapComplete && s.Pll && !s.Interrupted && s.Missed == 0 && !s.Power,
            s.Errors, s.Bits, s.Unique, s.Reads + s.Writes, s.Dq, s.Dropped, elapsed, s.First, [.. s.Records], s.Trace);
    }
    public string Summary => $"#{RunId}  {Name}  {(Ms > 0 ? $"{Ms} ms / {Pattern:X}" : $"{Sample:F2} ns / CAS {Cas}T")}  {State}  •  {Errors:N0} bł.";
}

public record DiagnosticReport(DiagnosticProcedure Plan, bool Demo, string Firmware, string Build, int Scenario)
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTimeOffset Started { get; init; } = DateTimeOffset.Now;
    public string Version { get; init; } = "2.2.0";
    public List<Observation> Data { get; init; } = [];
    public byte[] Masks { get; init; } = new byte[65536];
    public byte[] Hits { get; init; } = new byte[65536];
    public int Unique { get; set; }
    public int FullPasses { get; set; }
    public bool Complete { get; set; }
    public string End { get; set; } = "Przerwana sesja • ostatni zapis";
    public List<DiagnosticFinding> Findings { get; set; } = [];
    public string Verdict { get; set; } = "TEST NIEKOMPLETNY";
    public long Errors => Data.Sum(d => d.Errors);
    public long Bits => Data.Sum(d => d.Bits);
    public long Operations => Data.Sum(d => d.Operations);
    public string Identity => $"{Plan.Chip.Maker} {Plan.Chip.Marking}  •  ID {Plan.Chip.Id}  •  {Plan.Chip.DateCode}  •  deklaracja: {Plan.Chip.Class}  •  {Plan.Chip.Comment}";
    public string Setup => $"{(Demo ? "DEMO • " + Tester.Scenarios[Scenario] : "DTP")}  •  FW {Firmware} / {Build}  •  {Plan.MHz:g} MHz  •  profil {Plan.Speed} ns  •  0000–FFFF  •  krok DQ {Plan.Resolution:F3} ns";
    public void Add(Observation d, Snapshot s)
    {
        Data.Add(d);
        if (s.Errors == 0) return;
        for (int i = 0; i < 65536; i++) if (s.Masks[i] != 0)
        {
            if (Masks[i] == 0) Unique++;
            Masks[i] |= s.Masks[i];
            Hits[i] = (byte)Math.Min(255, Hits[i] + 1);
        }
    }
}

public record ProgressTotals(int FullPasses, int Count, long Operations, int Unique, int Repeated, double? FirstError, Observation[] Recent);
public record DiagnosticProgress(ProgressTotals Totals, DiagnosticStep Step, int Pass, int Index, int Count, string Queue, double Elapsed);

public sealed class DiagnosticRunner(Tester device)
{
    int running;
    public async Task<DiagnosticReport> RunAsync(DiagnosticProcedure plan, Action<DiagnosticProgress>? progress, CancellationToken cancel)
    {
        if (Interlocked.Exchange(ref running, 1) != 0) throw new InvalidOperationException("Procedura już trwa");
        bool fast = device.Fast;
        try
        {
            if (!device.Connected || device.Status.Active || device.Status.Power || !device.Status.Pll ||
                plan.MHz != device.MHz || plan.Ddr != device.Ddr) throw new InvalidOperationException("Sprawdź połączenie, zegar, PLL i DUT.");
            var steps = plan.Plan();
            (DiagnosticStep Step, int Pass, Snapshot Live)? interrupted = null;
            long operations = 0;
            double? firstError = null;
            int saved = 0;
            var report = new DiagnosticReport(plan, device.Demo, device.Firmware, device.Build, device.Scenario);
            using var timeout = new CancellationTokenSource();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, timeout.Token);
            var token = linked.Token;
            var clock = Stopwatch.StartNew();
            if (plan.Type == Procedure.Burn && plan.Minutes > 0) timeout.CancelAfter(TimeSpan.FromMinutes(plan.Minutes));
            device.Fast = fast || plan.Type is Procedure.Speed or Procedure.Retention;
            device.DemoSeconds = .8;
            await device.History.SaveReport(report);
            try
            {
                for (int pass = 1; plan.Passes == 0 || pass <= plan.Passes; pass++)
                {
                    bool refined = false;
                    for (int i = 0; i < steps.Count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        var step = steps[i];
                        progress?.Invoke(new(new(report.FullPasses, report.Data.Count, operations, report.Unique,
                            report.Hits.Count(x => x > 1), firstError, [.. report.Data.TakeLast(8)]), step, pass, i, steps.Count, string.Join("\n", steps.Select((q, j) =>
                            $"{(j < i ? "✓" : j == i ? "→" : "·")}  {j + 1,2}   {q.Label}")), clock.Elapsed.TotalSeconds));
                        if (device.Demo && device.Fast) await Task.Delay(45, token);
                        token.ThrowIfCancellationRequested();
                        await device.StartAsync(step.Config, token);
                        uint run = device.Status.RunId;
                        interrupted = (step, pass, device.Status);
                        while (device.Status.Active && !token.IsCancellationRequested)
                        {
                            await Task.Delay(device.Demo && device.Fast ? 5 : 70);
                            if (!token.IsCancellationRequested) await device.PollAsync();
                            if (device.Status.RunId != run) throw new IOException("Zmieniono Run ID w trakcie procedury");
                            interrupted = (step, pass, device.Status);
                        }
                        if (device.Status.Active) await Stop();
                        var s = device.Status;
                        if (run != s.RunId || !device.Connected) throw new IOException("Utracono kontekst Run ID");
                        var d = Observation.From(device.LastSessionId, pass, step, s, clock.Elapsed.TotalSeconds);
                        report.Add(d, s); interrupted = null;
                        operations += d.Operations;
                        if (d.Errors > 0) firstError ??= d.Elapsed;
                        if (s.State == DeviceState.Fault || !s.Pll || s.Interrupted || s.Missed > 0 || s.Power)
                        { report.End = "FAULT • " + s.Message; return await Finish(); }
                        if (token.IsCancellationRequested && d.Complete && i == steps.Count - 1 && plan.Type == Procedure.Burn)
                            report.FullPasses++;
                        token.ThrowIfCancellationRequested();
                        if (!d.Complete || s.Presence == Presence.NoResponse || step.Kind == "Odniesienie" && s.State != DeviceState.Pass ||
                            plan.StopOnError && s.State == DeviceState.Fail)
                        { report.End = step.Kind == "Odniesienie" ? "Brak poprawnego odniesienia" : "Przerwano po błędzie lub niepełnych danych"; return await Finish(); }
                        if (i == steps.Count - 1 && (!refined || plan.Type == Procedure.Retention))
                        {
                            steps.AddRange(plan.Refine(steps, report.Data));
                            refined = true;
                        }
                    }
                    report.FullPasses++;
                    if (plan.Type == Procedure.Burn ? pass % plan.SaveEvery == 0 : pass < plan.Passes)
                    {
                        await device.History.SaveReport(report, saved);
                        saved = report.Data.Count;
                    }
                }
                report.Complete = true;
                report.End = "Ukończono";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                report.End = timeout.IsCancellationRequested ? "Limit czasu PC" : "STOP użytkownika";
                if (report.Data.LastOrDefault()?.Complete == false) report.End += " • ostatni etap niepełny";
            }
            catch (Exception e)
            {
                report.End = (device.Connected ? "Błąd procedury: " : "Utrata łączności • stan DUT nieznany: ") + e.Message;
                if (interrupted is { } part && part.Live.Active)
                {
                    var partial = part.Live with { Complete = false, MapComplete = false, Interrupted = true };
                    report.Add(Observation.From(0, part.Pass, part.Step, partial, clock.Elapsed.TotalSeconds), partial);
                }
                if (device.Connected && device.Status.Active && interrupted?.Live.RunId == device.Status.RunId)
                    try { await Stop(); } catch (Exception stop) { report.End += " • STOP: " + stop.Message; }
            }
            return await Finish();

            async Task Stop()
            {
                await device.StopAsync();
                for (int i = 0; i < 80 && device.Status.Active; i++) { await Task.Delay(50); await device.PollAsync(); }
                if (device.Status.Active) throw new TimeoutException("Brak potwierdzenia STOP");
            }
            async Task<DiagnosticReport> Finish()
            {
                DiagnosticEngine.Analyze(report);
                await device.History.SaveReport(report, saved);
                return report;
            }
        }
        finally { device.DemoSeconds = 11; device.Fast = fast; Volatile.Write(ref running, 0); }
    }
}

public sealed partial class HistoryStore
{
    public Task SaveReport(DiagnosticReport report, int saved = 0) => Task.Run(() =>
    {
        if (report.Demo != demo) throw new InvalidOperationException("Inna baza");
        static byte[] Pack<T>(T value)
        {
            using var buffer = new MemoryStream();
            using (var z = new BrotliStream(buffer, CompressionLevel.Fastest, true)) JsonSerializer.Serialize(z, value, Options);
            return buffer.ToArray();
        }
        using var db = Open(); using var tx = db.BeginTransaction(); using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT OR REPLACE INTO reports VALUES($id,$name,$data)";
        cmd.Parameters.AddWithValue("$id", report.Id.ToString());
        cmd.Parameters.AddWithValue("$name", $"{report.Started:yyyy-MM-dd HH:mm:ss}   {report.Plan.Title}   {report.Plan.Chip.Marking} {report.Plan.Chip.Id}   •   {report.Verdict}");
        cmd.Parameters.AddWithValue("$data", Pack(report with { Data = [] })); cmd.ExecuteNonQuery();
        if (saved == 0)
        {
            cmd.CommandText = "DELETE FROM report_parts WHERE id=$id";
            cmd.ExecuteNonQuery();
        }
        if (report.Data.Count > saved)
        {
            cmd.CommandText = "INSERT INTO report_parts VALUES($id,$start,$data)";
            cmd.Parameters.AddWithValue("$start", saved);
            cmd.Parameters["$data"].Value = Pack(report.Data.GetRange(saved, report.Data.Count - saved));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    });
    public Task<List<(Guid Id, string Title)>> Reports() => Task.Run(() =>
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id,title FROM reports ORDER BY rowid DESC";
        using var reader = cmd.ExecuteReader();
        List<(Guid, string)> rows = [];
        while (reader.Read()) rows.Add((Guid.Parse(reader.GetString(0)), reader.GetString(1)));
        return rows;
    });
    public Task<DiagnosticReport> Report(Guid id) => Task.Run(() =>
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT payload FROM reports WHERE id=$id"; cmd.Parameters.AddWithValue("$id", id.ToString());
        using var z = new BrotliStream(new MemoryStream((byte[])cmd.ExecuteScalar()!), CompressionMode.Decompress);
        var report = JsonSerializer.Deserialize<DiagnosticReport>(z, Options)!;
        cmd.CommandText = "SELECT payload FROM report_parts WHERE id=$id ORDER BY offset_no";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            using var part = new BrotliStream(reader.GetStream(0), CompressionMode.Decompress);
            report.Data.AddRange(JsonSerializer.Deserialize<List<Observation>>(part, Options)!);
        }
        if (!report.Complete) DiagnosticEngine.Analyze(report);
        return report;
    });
}
