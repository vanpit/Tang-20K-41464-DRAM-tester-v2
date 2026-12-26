using System.Numerics;
using System.Text.Json;

namespace DramTester.Core;

public record DiagnosticFinding(string Category, string Title, string Description, string Confidence, string Severity,
    string Evidence, string Alternative, string Next);
public record Boundary(int Cas, double? Good, double? Bad, bool Mixed, bool Broken, string Text);

public static class DiagnosticEngine
{
    const string Fact = "Potwierdzona obserwacja", Strong = "Silna przesłanka", Maybe = "Możliwa przyczyna", Unknown = "Niewystarczające dane";
    public static IEnumerable<Boundary> Boundaries(DiagnosticReport r)
    {
        foreach (var row in r.Data.Where(d => d.Kind is "Sample" or "Retencja").GroupBy(d => d.Cas))
        {
            bool ret = row.First().Ms > 0;
            var points = row.GroupBy(x => ret ? x.Ms : x.Sample).OrderBy(g => ret ? -g.Key : g.Key)
                .Select(g => (X: g.Key, Pass: g.All(x => x.Complete && x.Errors == 0), Fail: g.All(x => x.Complete && x.Errors > 0),
                    Count: g.Count())).ToArray();
            var good = points.FirstOrDefault(x => x.Pass);
            var bad = points.LastOrDefault(x => x.Fail);
            bool mixed = points.Any(x => !x.Pass && !x.Fail);
            bool broken = points.SkipWhile(x => !x.Pass).Any(x => x.Fail);
            string unit = ret ? "ms" : "ns";
            string text = ret ? "Retencja" : "Sample • tRCD " + (row.Key * 1000 / r.Plan.MHz).ToString("F2") + " ns";
            text += ": " + (good.Count == 0 ? "brak PASS" : $"{(ret ? "ostatni" : "najwcześniejszy")} PASS {good.X:F2} {unit} (×{good.Count})");
            if (bad.Count > 0) text += $" • {(ret ? "pierwszy" : "ostatni")} FAIL {bad.X:F2} {unit}";
            text += !r.Complete ? " • seria niepełna" : broken ? " • niemonotoniczna" : mixed ? " • MARGINAL / niejednoznaczna" :
                good.Count == 0 ? " • brak granicy" : bad.Count == 0 ? (ret ? " • granica nieosiągnięta" : " • granica poniżej badanego zakresu") :
                $" • przedział {Math.Min(good.X, bad.X):F2}–{Math.Max(good.X, bad.X):F2} {unit}";
            yield return new(row.Key, good.Count > 0 ? good.X : null, bad.Count > 0 ? bad.X : null, mixed, broken, text);
        }
    }

    public static string[] Differences(Session a, Session b)
    {
        var c = a.Config; var d = b.Config;
        List<string> diff = [];
        if (a.MHz != b.MHz) diff.Add("PHY");
        if (a.Firmware != b.Firmware || a.Build != b.Build) diff.Add("firmware/build");
        if (c.Timing.Speed != d.Timing.Speed) diff.Add("profil");
        if (c.Timing.Calibrated != d.Timing.Calibrated) diff.Add("kalibracja");
        if (JsonSerializer.Serialize(c.Timing) != JsonSerializer.Serialize(d.Timing)) diff.Add("timingi / tor");
        if (!c.Algorithms.SequenceEqual(d.Algorithms)) diff.Add("algorytmy");
        if ((c.Pattern, c.Seed, c.DqMask, c.Reverse) != (d.Pattern, d.Seed, d.DqMask, d.Reverse)) diff.Add("wzorzec / maska / kierunek");
        if ((c.Start, c.End, c.Column, c.MinColumn, c.MaxColumn) != (d.Start, d.End, d.Column, d.MinColumn, d.MaxColumn)) diff.Add("zakres");
        if ((c.Runs, c.Continuous, c.ErrorLimit) != (d.Runs, d.Continuous, d.ErrorLimit)) diff.Add("przebiegi / limit");
        if ((c.Refresh, c.Delay4Ms, c.RetentionMs, c.SkipPresence) != (d.Refresh, d.Delay4Ms, d.RetentionMs, d.SkipPresence)) diff.Add("refresh / retencja / DUT");
        if (!a.Result.Complete || !b.Result.Complete || !a.Result.MapComplete || !b.Result.MapComplete) diff.Add("niepełne dane");
        return [.. diff];
    }

    public static string[] Differences(DiagnosticReport a, DiagnosticReport b)
    {
        var p = a.Plan; var q = b.Plan;
        List<string> diff = [];
        if (a.Demo != b.Demo) diff.Add("źródło");
        if (a.Firmware != b.Firmware || a.Build != b.Build) diff.Add("firmware/build");
        if (p.MHz != q.MHz || p.Ddr != q.Ddr) diff.Add("PHY/DDR");
        if (p.Speed != q.Speed) diff.Add("profil");
        if (JsonSerializer.Serialize(p with { Chip = new() }) != JsonSerializer.Serialize(q with { Chip = new() })) diff.Add("plan / powtórzenia");
        if (!a.Data.Select(Key).SequenceEqual(b.Data.Select(Key))) diff.Add("algorytm / wzorzec / harmonogram / liczba prób");
        if (!a.Complete || !b.Complete) diff.Add("niepełna sesja");
        return [.. diff];
        static object Key(Observation d) => (d.Name, d.Schedule, d.Pattern, d.Ms);
    }

    public static void Analyze(DiagnosticReport r)
    {
        r.Findings.Clear();
        var data = r.Data;
        void Add(string group, string title, string desc, string evidence, string alt, string next, string confidence = Maybe, string severity = "Uwaga")
            => r.Findings.Add(new(group, title, desc, confidence, severity, evidence, alt, next));
        var test = data.Where(x => x.Kind is "Test" or "Odniesienie").ToArray();
        bool absent = test.Any(d => d.Presence == Presence.NoResponse);
        bool suspect = test.Any(d => d.Presence != Presence.Responding);
        bool fault = r.End.StartsWith("FAULT") || data.Any(d => d.State == DeviceState.Fault);
        bool partial = !r.Complete || data.Count == 0 || data.Any(d => !d.Complete);
        bool failed = test.Any(d => d.Errors > 0) || data.Any(d => d.Ms is > 0 and <= 4 && d.Errors > 0);
        bool unstable = Boundaries(r).Any(b => b.Mixed || b.Broken);
        bool damage = false;
        bool noBoundary = Boundaries(r).Any(b => b.Good == null);
        foreach (var group in test.GroupBy(d => d.Name))
        {
            var g = group.Where(x => x.Complete).ToArray();
            if (g.Length < 2 || g.All(x => x.Errors == 0)) continue;
            int affected = g.Count(x => x.Errors > 0);
            bool same = affected == g.Length && g.Select(x => x.First?.Address).Distinct().Count() == 1 && g[0].First != null;
            unstable |= affected < g.Length; damage |= same;
            Add("Serie", same ? "Błędy powtarzalne" : "Błędy sporadyczne lub zmienne", group.Key,
                $"{affected}/{g.Length} prób z błędami; pierwszy adres {g[0].First?.Address:X4}.", "Zmienny kontakt lub zasilanie.", "Powtórz Analizę uszkodzenia.", Fact);
        }
        r.Verdict = fault ? "BŁĄD TESTERA" : absent ? "BRAK ODPOWIEDZI" : partial ? "TEST NIEKOMPLETNY" :
            unstable ? "NIESTABILNA" : suspect || noBoundary ? "WYNIK NIEJEDNOZNACZNY" : failed ? (damage ? "WYKRYTO USZKODZENIA" : "WYNIK NIEJEDNOZNACZNY") :
            "SPRAWNA W BADANYM ZAKRESIE";
        if (!partial && !failed && r.Errors > 0 && !unstable && !suspect && !noBoundary)
            r.Verdict = "SPRAWNA W BADANYM ZAKRESIE • ODNIESIENIE";
        if (partial || data.Any(x => x.Dropped > 0))
            Add("Dane", "Ograniczona kompletność", r.End, $"Niepełne etapy: {data.Count(x => !x.Complete)} • odrzucone rekordy: {data.Sum(x => x.Dropped)}",
                "Bitmapa OR nie liczy wystąpień.", "Powtórz na mniejszym zakresie.", Unknown);
        if (absent) Add("DUT", "Brak odpowiedzi", "Nie uzyskano wiarygodnej zmiany danych.", "Presence = NoResponse", "Brak kontaktu lub układu.", "Sprawdź orientację i podstawkę bez zasilania.", Fact);
        if (absent || test.Any(d => d.Presence == Presence.BusStuck))
            Add("DUT", "Stały stan magistrali lub jej części", "Nie wszystkie DQ zmieniły stan w próbie DUT.",
                string.Join(", ", test.Select(x => x.Presence).Distinct()), "Pozostałość ładunku, uszkodzony bit.", "Porównaj z innym egzemplarzem.", Strong);
        if (suspect || test.Any(d => d.Unique > 32768))
            Add("Tor", "Podstawka lub tor testera", "Nie przypisuj wyniku automatycznie kości.",
                $"Presence: {string.Join("/", test.Select(x => x.Presence).Distinct())}, maks. adresów: {test.Max(x => x.Unique)}", "Uszkodzenie DRAM lub zbyt szybki profil.", "Sprawdź znaną dobrą pamięć na 150 ns.");
        if (test.Length > 0 && test.All(x => x.Complete && x.Errors == 0 && x.Presence == Presence.Responding))
        {
            Add("Test", "Poprawna odpowiedź", "Brak błędów w wykonanych próbach odniesienia lub funkcjonalnych.",
                $"{test.Length} etapów • 65 536 słów × 4 bity • DQ0–3", "Inne wzorce mogą ujawnić problemy.", "Pełna diagnostyka lub Burn-in.", Fact, "Informacja");
            if (data.Any(x => x.Kind == "Sample" && x.Errors > 0) && data.Where(x => x.Errors > 0).All(x => x.Kind == "Sample" && x.Sample < test[0].Sample))
                Add("Czas", "Błędy tylko przy skróconym Sample", "Próbka może wyprzedzać stabilizację DQ.",
                    $"Odniesienie {test[0].Sample:F3} ns PASS; {data.Count(x => x.Errors > 0)} prób z błędami.", "Opóźnienia translatorów, ustawienie CAS.", "Powtórz z późniejszym Sample.", Strong);
        }
        if (data.Any(x => x.Ms == 4))
        {
            var standard = data.Where(x => x.Ms == 4).ToArray();
            bool ok = standard.All(x => x.Errors == 0 && x.Complete);
            Add("Retencja", ok ? "4 ms • zachowano dane" : "4 ms • nie potwierdzono poprawności", "To nominalna przerwa na wiersz.",
                $"{standard.Length} prób, {standard.Sum(x => x.Errors)} błędów.", "Rzeczywisty odstęp RAS jest dłuższy.", "Porównaj odwrotny wzorzec.", Fact, ok ? "Informacja" : "Uwaga");
            if (ok && r.Errors > 0 && data.All(x => x.Complete && (x.Errors == 0 || x.Ms > 4)))
                Add("Retencja", "Błędy tylko przy wydłużonej retencji", "Poza oknem profilu nie dowodzą usterki.",
                    $"Pierwsze błędy: {data.Where(x => x.Errors > 0).Min(x => x.Ms)} ms.", "Temperatura i wzorzec.", "Powtórz okolice granicy.", Fact);
        }
        foreach (var b in Boundaries(r))
        {
            var row = data.Where(x => x.Kind == "Sample" && x.Cas == b.Cas && x.Complete).ToArray();
            if (row.Length == 0) continue;
            var lanes = Enumerable.Range(0, 4).Select(i => row.GroupBy(x => x.Sample).Where(g => g.All(x => x.Dq[i] == 0)).Min(g => (double?)g.Key));
            var trace = row.FirstOrDefault(x => x.Errors > 0 && x.Trace != null)?.Trace ?? row.Last().Trace;
            var trials = row.GroupBy(x => x.Sample).Where(g => g.Count() > 1).ToArray();
            var spread = trials.Select(g => g.Max(x => x.Errors) - g.Min(x => x.Errors)).DefaultIfEmpty().Max();
            Add("DQ", b.Text, "Najwcześniejsze punkty bez błędów DQ0–3 [ns]: " + string.Join(" / ", lanes.Select(x => x?.ToString("F2") ?? "—")),
                $"Maks. rozrzut błędów w punkcie: {spread}. Powtórzone punkty: {trials.Length}; różne wyniki: {trials.Count(g => g.Any(x => x.Errors > 0) && g.Any(x => x.Errors == 0))}. " +
                (trace == null ? "Bez śladu." : $"Ślad 0x{trace.Address:X4} • początek serii ≥3 (indeks, ? niejednoznaczny): " +
                string.Join(" / ", Enumerable.Range(0, 4).Select(i => trace.Inspect(i)).Select(l => $"{l.Stable}{(l.Ambiguous ? "?" : "")}"))),
                "Ślad jednego odczytu nie opisuje całej pamięci.", "Porównaj przekroje tRCD i inne wzorce.", Fact, "Informacja");
        }
        foreach (var d in data.Where(x => x.Name is "Checkerboard" or "Inverse checkerboard" && x.Errors > 0 && x.Bits == 4 * x.Errors && x.Unique == x.Errors))
        {
            // One ascending full-range read; count only transitions with a known predecessor.
            int changes = Enumerable.Range(1, 65535).Count(i => Checker(i) != Checker(i - 1));
            if (d.Errors != changes) continue;
            int match = d.Records.Count(x => x.Address > 0 && x.Actual == Checker(x.Address - 1) && x.Expected == Checker(x.Address));
            Add("Dane", "Możliwy odczyt poprzednich danych", "Szachownica zmienia wszystkie bity poza przejściem między wierszami.",
                $"Run {d.RunId} • {changes} zmian, {d.Unique} adresów, {d.Bits} = 4 × {d.Errors} bitów. Zgodne rekordy: {match}/{d.Records.Length}.",
                "Zbyt wczesny Sample lub odwrócenie danych. Liczniki nie dowodzą przyczyny.",
                "Sprawdź poprawne adresy, poprzedni wzorzec, późniejszy Sample, inny algorytm i kolejne próbki DQ.");
            break;
            int Checker(int a) => ((a ^ (a >> 8) ^ (d.Name == "Checkerboard" ? 0 : 1)) & 1) == 0 ? 5 : 10;
        }
        if (r.Plan.Type == Procedure.Speed && Boundaries(r).Count() > 1)
        {
            var slices = Boundaries(r).Where(x => x.Good != null && !x.Mixed && !x.Broken).OrderBy(x => x.Cas).ToArray();
            if (slices.Length >= 2)
                Add("CAS", "Wpływ położenia CAS i OE", "CAS↑ i RAS↑ pozostały stałe.",
                    $"Dla CAS {slices[0].Cas} → {slices[^1].Cas} T zmiana min. PASS: {slices[^1].Good - slices[0].Good:F3} ns.",
                    "Zmienia się także szerokość CAS. Nie jest to izolowany pomiar tCAC.", "Powtórz przekroje.", Fact, "Informacja");
        }
        if (r.Plan.Type == Procedure.Burn && data.FirstOrDefault(x => x.Errors > 0) is { } first)
            Add("Czas", "Pojawienie się błędów", "Rozgrzewanie to hipoteza, brak czujnika temperatury.",
                $"Pierwszy wadliwy etap do {first.Elapsed:F1} s, przebieg {first.Pass}, błędy {first.Errors}.", "Zmiana kontaktu lub napięcia.", "Powtórz po ostygnięciu.");
        if (r.Plan.Type == Procedure.Burn && r.FullPasses >= 2)
        {
            var perPass = data.Where(d => d.Pass <= r.FullPasses).GroupBy(d => d.Pass).Select(g => g.Sum(d => d.Errors)).ToArray();
            if (perPass.Length >= 2)
            {
                double before = perPass.Take(perPass.Length / 2).Average(), after = perPass.Skip(perPass.Length / 2).Average();
                Add("Trend", after > before ? "Wzrost liczby błędów" : "Brak wzrostu średniej liczby błędów", "Tylko pełne przebiegi.",
                    $"Średnio na przebieg: pierwsza część {before:F2}, druga {after:F2}.", "Zmiana temperatury lub kontaktu.", "Powtórz serię po ostygnięciu.", Fact);
            }
        }
        if (!test.Any(d => d.Errors > 0)) return;
        int[] addresses = Enumerable.Range(0, 65536).Where(i => r.Masks[i] != 0).ToArray();
        int n = addresses.Length;
        const string altMap = "Mapa logiczna nie odtwarza topologii krzemu.", nextMap = "Powtórz na tych adresach i sąsiadach.";
        if (n == 1) Add("Mapa", "Pojedynczy adres", "Jedno słowo, niekoniecznie jeden bit.", $"0x{addresses[0]:X4} • OR {r.Masks[addresses[0]]:X}", altMap, nextMap, Fact);
        if (n >= 2)
        {
            var row = addresses.GroupBy(a => a >> 8).MaxBy(g => g.Count())!;
            var col = addresses.GroupBy(a => a & 255).MaxBy(g => g.Count())!;
            if (row.Count() >= .8 * n) Add("Mapa", "Koncentracja w wierszu", "≥80% adresów.", $"Y {row.Key:X2}: {row.Count()}/{n}", altMap, nextMap, Fact);
            if (col.Count() >= .8 * n) Add("Mapa", "Koncentracja w kolumnie", "≥80% adresów.", $"X {col.Key:X2}: {col.Count()}/{n}", altMap, nextMap, Fact);
            if (n <= 16 && row.Count() < .8 * n && col.Count() < .8 * n) Add("Mapa", "Rozproszone błędy", "2–16 słów bez dominującej osi.", $"{n} adresów", altMap, nextMap, Fact);
            int gap = addresses[1] - addresses[0];
            bool periodic = n >= 4 && gap > 1 && BitOperations.IsPow2(gap) && addresses.Skip(1).Select((a, i) => a - addresses[i]).All(x => x == gap);
            if (periodic) Add("Mapa", "Odstęp potęgi dwóch", "Stały krok adresów.", $"Δ {gap} × {n - 1}", altMap, nextMap, Fact);
            var bus = test.Any(x => x.Name == "Data bus" && x.Errors > 0) ? null : test.FirstOrDefault(x => x.Name == "Address bus" && x.Unique >= 4 && x.Records.Length >= 4 &&
                x.Records.Select(e => e.Mask).Distinct().Count() == 1 && BitOperations.IsPow2(x.Records[0].Mask));
            if (bus != null) Add("Adres", "Podejrzenie aliasowania", "W fazie półbajtu odczyt różni się o jeden stały bit.",
                $"{bus.Unique} adresów • {bus.First?.Phase} • maska {bus.Records[0].Mask:X} × {bus.Records.Length}", "Stały bit DQ.", "Porównaj Data bus oraz pary adresów różniące się jednym bitem.");
            if (periodic || bus != null) Add("Adres", "Możliwy problem dekodera", "Regularność lub sygnatura Address bus.", $"{n} słów; krok stały: {periodic}; sygnatura: {bus != null}", altMap, "Porównaj test liniowy z XOR.");
        }
        for (int i = 0; i < 4; i++)
        {
            int mask = 1 << i;
            long hits = test.Sum(x => x.Dq[i]);
            if (hits == 0) continue;
            if (hits == test.Sum(x => x.Bits) && n >= 4) Add("DQ", $"Podejrzenie DQ{i}", "Wszystkie błędne bity funkcjonalne na jednej linii.", $"{hits} bitów / {n} adresów", "Translator lub kontakt.", "Powtórz Data bus.", Strong);
            var records = test.SelectMany(x => x.Records).Where(e => (e.Mask & mask) != 0).ToArray();
            if (records.Length < 2) continue;
            foreach (int bit in new[] { 0, 1 })
            {
                if (records.All(e => ((e.Actual >> i) & 1) == bit))
                    Add("DQ", $"DQ{i} • stuck-at-{bit}", "Jednakowy stan w dostępnych błędnych odczytach.",
                        $"{records.Length} rekordów • odczyt {bit}", "FIFO może ukryć drugi kierunek.", "Sprawdź oba walking.");
                var march = records.Where(e => e.Algorithm.StartsWith("MATS") || e.Algorithm.StartsWith("March")).Where(e => ((e.Actual >> i) & 1) == bit).ToArray();
                if (march.Length >= 2) Add("March", $"DQ{i} • przejście {bit}→{1 - bit}", "Odczyt po zapisie przeciwnego stanu jest błędny.",
                    $"{march.Length} rekordów • {march[0].Algorithm} / {march[0].Phase}", "Stuck-at lub zakłócenie sąsiada.", "Powtórz MATS++ i March C-.");
            }
        }
    }
}
