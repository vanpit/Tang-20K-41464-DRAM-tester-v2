namespace DramTester.Core;

public record SampleBudget(int Rac, int Cac, int Aa, int Oe, int Transit)
{
    public int Access => Math.Max(Math.Max(Rac, Cac), Math.Max(Aa, Oe));
    public int Minimum => Access + Transit;
    public string Limiter => string.Join(" + ", new[] { "tRAC", "tCAC", "tAA", "tOE" }.Where((_, i) => new[] { Rac, Cac, Aa, Oe }[i] == Access));
    public static string Explain(TimingProfile t, bool ddr)
    {
        var b = t.Budget(); var s = t.Schedule(); double period = 1000 / t.MHz;
        double path = t.FpgaOutputNs + t.BufferNs + t.ReturnNs + t.SetupNs;
        return $"Profil pamięci: {t.Speed} ns  •  PHY {t.MHz:g} MHz\nT = {period:F3} ns  •  krok DQ {period / (ddr ? 2 : 1):F3} ns\n" +
            $"Sample: {s[2] + s[7] * .5:g} T = {t.SampleNs:F3} ns od RAS↓\nOd CAS↓ / OE↓: {t.SampleNs - s[1] * period:F3} ns\nOd kolumny: {t.SampleNs - s[0] * period:F3} ns\n\n" +
            $"Limity od RAS↓ po zaokrągleniu ↑\ntRAC  {b.Rac} T   •   CAS + tCAC  {b.Cac} T\nCOL + tAA  {b.Aa} T   •   OE + tOE  {b.Oe} T\n" +
            $"Tor: {t.FpgaOutputNs:g} + {t.BufferNs:g} + {t.ReturnNs:g} + {t.SetupNs:g} = {path:g} ns\nRezerwa do minimum 42 ns: {Math.Max(0, 42 - path):g} ns → razem {b.Transit} T\n" +
            $"Minimum STANDARD: {b.Access} + {b.Transit} = {b.Minimum} T ({b.Minimum * period:F3} ns)\n" +
            (t.Experimental ? "EXP • limit dostępu niewymuszany. " : "") + (t.Calibrated ? "Kalibracja zadeklarowana." : "Założenia, nie pomiar toru.");
    }
}

public enum Procedure { Quick, Full, Speed, Retention, Damage, Burn }
public record Chip(string Maker = "", string Marking = "41464", string Class = "Nieznana", string DateCode = "", string Id = "", string Comment = "");
public record DiagnosticStep(TestConfig Config, string Kind = "Test")
{
    public string Name => Config.Algorithms.Single();
    public string Label => Kind switch
    {
        "Sample" => $"Sample {Config.Timing.SampleNs:F2} ns • CAS {Config.Timing.Schedule()[1]} T",
        "Retencja" => $"Retencja {Config.RetentionMs} ms • {Config.Pattern:X}",
        "Odniesienie" => "Odniesienie • " + Name,
        _ => Name
    };
    public double Seconds => .22 + Config.RetentionMs * .256 +
        Simulation.Plan(Config).Sum(p => (p.Length == 0 ? 65536L : p.Length) * p.Operations) * Config.Timing.Schedule()[5] / (Config.Timing.MHz * 1e6) * (Config.RetentionMs > 0 ? 2 : 1.05);
}

public record DiagnosticProcedure(Procedure Type, Chip Chip, double MHz = 189, bool Ddr = true, int Speed = 150,
    int Mode = 0, int Passes = 1, int MaxMs = 64, int Minutes = 0, string[]? Algorithms = null, bool StopOnError = false, int SaveEvery = 1)
{
    public static readonly string[] Names = ["Szybki test", "Pełna diagnostyka", "Szybkość pamięci", "Retencja danych", "Analiza uszkodzenia", "Test długotrwały"];
    public string Title => Names[(int)Type];
    public double Resolution => 1000 / MHz / (Ddr ? 2 : 1);
    public List<DiagnosticStep> Plan()
    {
        if (Passes < 0 || Minutes < 0 || SaveEvery < 1 || Mode is < 0 or > 2 || MaxMs is < 4 or > 1000 ||
           Type != Procedure.Burn && Passes == 0 || Type is (Procedure.Speed or Procedure.Retention) && Passes != 1 || Type == Procedure.Speed && Speed != 150) throw new ArgumentException("Sprawdź zakres procedury.");
        var t = TimingProfile.Create(Type == Procedure.Speed ? 150 : Speed, MHz);
        var c = new TestConfig
        {
            Timing = t,
            Suite = "CUSTOM",
            Manufacturer = Chip.Maker,
            Marking = Chip.Marking,
            Identifier = Chip.Id,
            DateCode = Chip.DateCode,
            Comment = Chip.Comment
        };
        List<DiagnosticStep> steps = [];
        string[] names = Type switch
        {
            Procedure.Quick => ["All zeros", "All ones", "Checkerboard", "Inverse checkerboard", "Address bus"],
            Procedure.Full => ["Address bus", "Data bus", "All zeros", "All ones", "Checkerboard", "Inverse checkerboard", "XOR", "MATS+", "MATS++", "March C-", "March X", "PRBS"],
            Procedure.Damage => ["Address bus", "Data bus", "Checkerboard", "Inverse checkerboard", "March C-", "PRBS"],
            Procedure.Burn => Algorithms ?? ["Checkerboard", "March C-", "PRBS"],
            _ => ["Checkerboard"]
        };
        if (names.Length == 0 || names.Contains("Retention")) throw new ArgumentException("Wybierz algorytm funkcjonalny.");
        foreach (string name in names) steps.Add(new(c with { Algorithms = [name] }, Type is Procedure.Speed or Procedure.Retention ? "Odniesienie" : "Test"));
        if (Type == Procedure.Full || Type == Procedure.Retention)
        {
            int[] delays = Type == Procedure.Full || Mode == 0 ? [4] : [1, 2, 4, 8, 16, 32, 64, 128, 256, 512, 1000, MaxMs];
            foreach (int ms in delays.Where(x => x <= MaxMs).Distinct().Order())
                steps.AddRange(Retention(c, ms, Type == Procedure.Retention && Mode == 2));
        }
        if (Type == Procedure.Speed)
        {
            var s = t.Schedule();
            // Keep CAS rise, RAS rise and end fixed across slices; only CAS fall and OE move.
            for (int y = 0; y <= (Mode == 2 ? 4 : 0); y += 2)
            {
                int scale = Ddr ? 2 : 1, top = s[2] * scale, bottom = (s[1] + y + 3) * scale;
                for (int pos = top; ; pos = Math.Max(bottom, pos - (Mode == 1 ? 4 * scale : 1)))
                {
                    steps.Add(Sample(c, pos, s[1] + y));
                    if (pos == bottom) break;
                }
            }
        }
        foreach (var step in steps) Payload.Validate(step.Config);
        return steps;
    }
    static IEnumerable<DiagnosticStep> Retention(TestConfig c, int ms, bool detailed)
    {
        foreach (int pattern in detailed ? new[] { 5, 10 } : new[] { 5 })
            for (int i = 0; i < (detailed ? 2 : 1); i++)
                yield return new(c with { Algorithms = ["Retention"], RetentionMs = ms, Pattern = pattern }, "Retencja");
    }
    DiagnosticStep Sample(TestConfig c, int pos, int cas)
    {
        var t = c.Timing;
        int tick = Ddr ? pos / 2 : pos;
        var values = new Dictionary<string, double>(t.Values)
        {
            ["Sample"] = tick * 1000 / MHz,
            ["tRCD"] = cas * 1000 / MHz,
            ["tCAS"] = (t.Schedule()[3] - cas) * 1000 / MHz
        };
        // Presence at deliberately early Sample would itself become the experiment.
        return new(c with
        {
            SkipPresence = true,
            Algorithms = ["Checkerboard"],
            Timing = t with { Values = values, Experimental = true, Falling = Ddr && pos % 2 == 1 }
        }, "Sample");
    }
    public List<DiagnosticStep> Refine(List<DiagnosticStep> plan, List<Observation> data)
    {
        List<DiagnosticStep> extra = [];
        if (Type == Procedure.Speed)
        {
            foreach (var row in data.Where(d => d.Kind == "Sample").GroupBy(d => d.Cas))
            {
                int Index(Observation o) => (int)Math.Round(o.Sample / Resolution);
                int high = row.Max(Index), low = row.Min(Index);
                int bad = row.Where(x => x.Errors > 0).Select(Index).DefaultIfEmpty(low).Max();
                int upper = Math.Min(high, bad + (Mode == 1 ? (Ddr ? 8 : 4) : 1));
                for (int p = upper; p >= Math.Max(low, bad - 1); p--)
                    for (int i = row.Count(x => Index(x) == p); i < (Mode == 1 ? 3 : 2); i++)
                        extra.Add(Sample(plan[0].Config, p, row.Key));
            }
        }
        if (Type == Procedure.Retention && Mode == 2)
        {
            int first = data.Where(d => d.Ms > 0 && d.Errors > 0).Select(d => d.Ms).DefaultIfEmpty(0).Min();
            int last = data.Where(d => d.Ms < first).Select(d => d.Ms).DefaultIfEmpty(0).Max();
            if (first - last > 1) extra.AddRange(Retention(plan[0].Config, (first + last) / 2, true));
        }
        return extra;
    }
    public string Estimate(List<DiagnosticStep> plan)
    {
        if (Type == Procedure.Burn && Passes == 0) return Minutes == 0 ? "Do ręcznego STOP" : $"{Minutes} min • limit PC";
        int extra = Type == Procedure.Retention && Mode == 2 ? 4 * (int)Math.Ceiling(Math.Log2(MaxMs)) :
            Type == Procedure.Speed ? (Mode == 1 ? 30 : Mode == 2 ? 9 : 3) : 0;
        double sec = plan.Sum(s => s.Seconds) * Passes;
        double upper = sec + extra * plan.Max(s => s.Seconds);
        return $"≈ {TimeSpan.FromSeconds(Math.Ceiling(sec)):g}" + (extra > 0 ? $" – {TimeSpan.FromSeconds(Math.Ceiling(upper)):g} z dogęszczeniem" : "") +
            " • bez transferu błędów (kilka sekund na mapę)";
    }
}
