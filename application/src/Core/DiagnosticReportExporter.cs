using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace DramTester.Core;

public static class DiagnosticReportExporter
{
    public const string Limits = "Mapa logiczna OR, nie topologia krzemu. Sample obejmuje tor testera. Brak kalibracji, pomiaru temperatury i certyfikacji klasy. DEMO to model, nie pomiar.";
    public static string Summary(DiagnosticReport r)
    {
        if (r.Plan.Type == Procedure.Quick) return r.Verdict switch
        {
            "BRAK ODPOWIEDZI" => "Brak wiarygodnej odpowiedzi pamięci.",
            "SPRAWNA W BADANYM ZAKRESIE" => "Pamięć odpowiada prawidłowo. Wykonaj pełną diagnostykę.",
            _ when !r.Complete => "Test nie został ukończony.",
            _ when r.Errors > 0 => "Wykryto błędy danych.",
            _ => "Brak wiarygodnej odpowiedzi pamięci."
        };
        return string.Join("\n", DiagnosticEngine.Boundaries(r).Select(b => b.Text).DefaultIfEmpty(r.End));
    }
    public static Task Save(string path, DiagnosticReport r) => Task.Run(async () =>
    {
        await using var file = File.Create(path);
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".json")
        {
            await JsonSerializer.SerializeAsync(file, r, new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } });
            return;
        }
        await using var w = new StreamWriter(file, new UTF8Encoding(true));
        if (ext == ".csv")
        {
            w.WriteLine("demo;session;run;pass;algorithm;kind;sample_ns;cas_ticks;ms;pattern;state;complete;errors;bits;addresses;operations;elapsed_s;dq0;dq1;dq2;dq3;drops;schedule");
            foreach (var d in r.Data) w.WriteLine(FormattableString.Invariant($"{r.Demo};{d.SessionId};{d.RunId};{d.Pass};{d.Name};{d.Kind};{d.Sample};{d.Cas};{d.Ms};{d.Pattern};{d.State};{d.Complete};{d.Errors};{d.Bits};{d.Unique};{d.Operations};{d.Elapsed};{string.Join(';', d.Dq)};{d.Dropped};{d.Schedule}"));
            return;
        }
        static string E(string s) => WebUtility.HtmlEncode(s);
        w.WriteLine("""
        <!doctype html><html lang="pl"><meta charset="utf-8"><title>41464 • Raport diagnostyczny</title>
        <style>@page{size:A4;margin:15mm}body{max-width:900px;margin:auto;color:#142c40;font:10pt/1.45 Segoe UI,sans-serif;overflow-wrap:anywhere}
        h1,h2{color:#006958}section,svg,tr{break-inside:avoid}h2{break-after:avoid}table{width:100%;border-collapse:collapse;font:9pt monospace}td,th{border-bottom:1px solid #aac;padding:4px;text-align:right}svg{vertical-align:middle}p{white-space:pre-line}</style>
        """);
        w.WriteLine($"<h2>41464 / {r.Version} • {r.Plan.Title} • {r.Started:g}</h2><h1>{r.Verdict}</h1><p>{E(r.Identity)}\n{E(r.Setup)}\n{E(r.End)}\n{E(Summary(r))}</p>");
        w.WriteLine($"<h2>Zakres i wynik</h2>{r.FullPasses} pełnych przebiegów • {r.Operations} operacji • {r.Unique} adresów błędnych • {r.Errors} odczytów błędnych • {r.Bits} bitów<p>{Limits}</p>");
        if (r.Data.Count > 0)
        {
            w.WriteLine("<section>Mapa błędów (X kolumna, Y wiersz; czerwony ≥1) • błędy według etapu<br><svg width='34%' viewBox='0 0 256 256'><rect width='256' height='256' fill='#dde7eb'/><path fill='#b72a40' d='");
            for (int i = 0; i < 65536; i++) if (r.Masks[i] != 0) w.Write($"M{i % 256} {i / 256}h1v1h-1Z");
            w.WriteLine("'/></svg> <svg width='62%' viewBox='0 0 420 220'><path d='M15 5V200H415' stroke='black' fill='none'/><polyline fill='none' stroke='#007563' points='");
            double max = Math.Max(1, r.Data.Max(d => d.Errors));
            for (int i = 0; i < r.Data.Count; i++) w.Write(FormattableString.Invariant($"{16 + 395.0 * i / Math.Max(1, r.Data.Count - 1):F2},{199 - 190 * r.Data[i].Errors / max:F2} "));
            w.WriteLine($"'/><text x='20' y='16'>max osi {max:g}</text><text x='20' y='218'>1 → {r.Data.Count}</text></svg></section>");
        }
        foreach (var f in r.Findings) w.WriteLine($"<section><h2>{E(f.Title)}</h2>{f.Category} • {f.Confidence} • {f.Severity}<p>{E(f.Description)} {E(f.Evidence)}<br>Alternatywa: {E(f.Alternative)}<br>Dalej: {E(f.Next)}</p></section>");
        w.WriteLine("<h2>Etapy</h2><table><thead><tr><th>Run<th>Test<th>ns / ms<th>CAS T<th>Stan<th>Błędy<th>Bity<th>Drops</thead>");
        foreach (var d in r.Data) w.WriteLine($"<tr><td>{d.RunId}<td>{E(d.Name)}<td>{(d.Ms > 0 ? d.Ms + " ms" : d.Sample.ToString("F2"))}<td>{d.Cas}<td>{d.State}{(d.Complete ? "" : " *")}<td>{d.Errors}<td>{d.Bits}<td>{d.Dropped}</tr>");
        w.WriteLine("</table>* niepełny etap</html>");
    });
}
