using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace DramTester.Core;

public sealed partial class HistoryStore(bool demo, string? folder = null)
{
    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"41464 DRAM Tester v2");
    readonly string directory = folder ?? Home;
    static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };
    SqliteConnection Open()
    {
        Directory.CreateDirectory(directory);
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource=Path.Combine(directory,demo ? "demo.db" : "measurements.db"), Pooling=false
        }.ToString());
        try
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS report_parts(id TEXT,offset_no INTEGER,payload BLOB NOT NULL,PRIMARY KEY(id,offset_no));
                CREATE TABLE IF NOT EXISTS reports(id TEXT PRIMARY KEY,title TEXT NOT NULL,payload BLOB NOT NULL);
                CREATE TABLE IF NOT EXISTS sessions(
                id INTEGER PRIMARY KEY, started TEXT NOT NULL, marking TEXT, identifier TEXT,
                result TEXT, errors INTEGER, speed INTEGER, seconds REAL, search_text TEXT, payload BLOB NOT NULL);
                """;
            cmd.ExecuteNonQuery();
            return db;
        }
        catch { db.Dispose(); throw; }
    }
    public Task<long> SaveAsync(Session session) => Task.Run(() =>
    {
        if (session.Demo!=demo) throw new InvalidOperationException("Nie można mieszać wyników DEMO i pomiarów");
        using var buffer = new MemoryStream();
        using (var zip = new BrotliStream(buffer,CompressionLevel.Fastest,true)) JsonSerializer.Serialize(zip,session,Options);
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO sessions(started,marking,identifier,result,errors,speed,seconds,search_text,payload)
            VALUES($time,$name,$id,$result,$errors,$speed,$seconds,$text,$data);
            SELECT last_insert_rowid();
            """;
        var config=session.Config;
        cmd.Parameters.AddWithValue("$time",session.Started.ToUniversalTime().ToString("O"));
        cmd.Parameters.AddWithValue("$name",config.Marking);
        cmd.Parameters.AddWithValue("$id",config.Identifier);
        cmd.Parameters.AddWithValue("$result",session.Config.ResultLabel(session.Result));
        cmd.Parameters.AddWithValue("$errors",session.Result.Errors);
        cmd.Parameters.AddWithValue("$speed",config.Timing.Speed);
        cmd.Parameters.AddWithValue("$seconds",session.Result.Seconds);
        cmd.Parameters.AddWithValue("$text",string.Join(" ",config.Marking,config.Identifier,config.Manufacturer,
            config.DateCode,config.Comment,config.Suite,session.Config.ResultLabel(session.Result),config.Timing.Speed,session.Started.ToString("yyyy-MM-dd")).ToUpperInvariant());
        cmd.Parameters.AddWithValue("$data",buffer.ToArray());
        return (long)cmd.ExecuteScalar()!;
    });
    public Task<List<HistoryItem>> ListAsync(string query = "") => Task.Run(() =>
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText="SELECT id,started,marking,identifier,result,errors,speed,seconds FROM sessions WHERE instr(search_text,$query)>0 ORDER BY started DESC";
        cmd.Parameters.AddWithValue("$query",query.Trim().ToUpperInvariant());
        using var reader=cmd.ExecuteReader();
        var rows=new List<HistoryItem>();
        while (reader.Read()) rows.Add(new(reader.GetInt64(0),DateTimeOffset.Parse(reader.GetString(1),CultureInfo.InvariantCulture).ToLocalTime(),
            reader.GetString(2),reader.GetString(3),reader.GetString(4),reader.GetInt64(5),reader.GetInt32(6),reader.GetDouble(7)));
        return rows;
    });
    public Task<Session> GetAsync(long id) => Task.Run(() =>
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT payload FROM sessions WHERE id=$id";
        cmd.Parameters.AddWithValue("$id",id);
        var bytes=cmd.ExecuteScalar() as byte[] ?? throw new KeyNotFoundException("Sesja");
        using var zip=new BrotliStream(new MemoryStream(bytes),CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Session>(zip,Options)!;
    });
    static string Csv(params object?[] fields) => string.Join(";",fields.Select(field =>
    {
        var value=Convert.ToString(field,CultureInfo.InvariantCulture)??"";
        if (field is string && value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') value="'"+value;
        return "\"" + value.Replace("\"","\"\"") + "\"";
    }));
    public static Task ExportAsync(string path,Session session) => Task.Run(() =>
    {
        using var file=File.Create(path);
        if (!path.EndsWith(".csv",StringComparison.OrdinalIgnoreCase)) { JsonSerializer.Serialize(file,session,Options); return; }
        using var writer=new StreamWriter(file,new UTF8Encoding(true));
        var s=session.Result; var c=session.Config;
        writer.WriteLine("demo;started;manufacturer;marking;date_code;id;comment;suite;ns;run_id;result;seconds;reads;writes;errors;bits;unique;dq0;dq1;dq2;dq3;dropped;complete;firmware;build;MHz;seed;scenario;presence;pll_losses;map_complete");
        writer.WriteLine(Csv(session.Demo,session.Started.ToString("O"),c.Manufacturer,c.Marking,c.DateCode,c.Identifier,c.Comment,c.Suite,c.Timing.Speed,
            s.RunId,c.ResultLabel(s),s.Seconds,s.Reads,s.Writes,s.Errors,s.Bits,s.Unique,s.Dq[0],s.Dq[1],s.Dq[2],s.Dq[3],s.Dropped,s.Complete,
            session.Firmware,session.Build,session.MHz,c.Seed,session.Scenario,s.Presence,s.PllLosses,s.MapComplete));
        writer.WriteLine("address;row;column;mask;hits_min");
        for (int i=0;i<s.Masks.Length;i++) if (s.Masks[i]!=0) writer.WriteLine(Csv(i,i>>8,i&255,s.Masks[i],s.Hits[i]));
        writer.WriteLine("run_id;pass;algorithm;phase;address;expected;actual;mask;seconds;sample_ticks");
        foreach(var e in s.Records) writer.WriteLine(Csv(e.RunId,e.Pass,e.Algorithm,e.Phase,e.Address,e.Expected,e.Actual,e.Mask,e.Seconds,e.SampleTicks));
    });
    public static Task ExportAsync(string path,IEnumerable<SweepPoint> points)
    {
        var copy=points.ToArray();
        return Task.Run(() =>
        {
            using var file=File.Create(path);
            if (!path.EndsWith(".csv",StringComparison.OrdinalIgnoreCase)) { JsonSerializer.Serialize(file,copy,Options); return; }
            using var writer=new StreamWriter(file,new UTF8Encoding(true));
            writer.WriteLine("x;y;requested_x;requested_y;delta_x;delta_y;ticks_x;ticks_y;MHz;schedule;key;trial;required;verdict;pass;recheck;run_id;state;complete;errors;bits;unique;dq0;dq1;dq2;dq3;resolution;ras_max_start;ras_max_end;ras_max_ticks;ras_extra");
            foreach(var p in copy)
            {
                var s=p.Result;
                writer.WriteLine(Csv(p.X,p.Y,p.Requested,p.RequestedY,p.Delta,p.DeltaY,p.Ticks,p.TicksY,p.MHz,p.Schedule,p.Key,p.Trial,p.Required,p.Verdict,p.Accepted,p.Recheck,s.RunId,s.State,s.Complete,s.Errors,s.Bits,s.Unique,s.Dq[0],s.Dq[1],s.Dq[2],s.Dq[3],p.Resolution,s.Monitor?.MaxStart,s.Monitor?.MaxEnd,s.Monitor?.Max,s.Monitor?.Extra));
            }
        });
    }
}
