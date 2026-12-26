namespace DramTester.Core;

public record TimingProfile
{
    public int Speed { get; set; }
    public double MHz { get; set; } = 189;
    public bool Falling { get; set; }
    public bool Experimental { get; set; }
    public Dictionary<string,double> Values { get; set; } = [];
    public int RowsToRefresh { get; set; } = 256;
    public int InitCycles { get; set; } = 8;
    public int WindowUs { get; set; } = 4000;
    public double FpgaOutputNs { get; set; } = 6;
    public double BufferNs { get; set; } = 13;
    public double ReturnNs { get; set; } = 12;
    public double SetupNs { get; set; } = 6;
    public bool Calibrated { get; set; }
    public static readonly int[] Speeds = [80,100,120,150];
    public static TimingProfile Create(int speed, double mhz = 189)
    {
        int i = Array.IndexOf(Speeds,speed);
        if (i < 0) throw new ArgumentOutOfRangeException(nameof(speed));
        var p = new TimingProfile { Speed = speed, MHz = mhz };
        int cac = new[] {40,50,60,80}[i], aa = new[] {55,65,75,95}[i];
        double tick = 1000 / mhz;
        p.Values = new()
        {
            ["tRAC"] = speed, ["tCAC"] = cac, ["tAA"] = aa, ["tOE"] = 35,
            ["tRCD"] = Math.Max(9*tick,47), ["tASR"] = Math.Max(8*tick,40), ["tRAH"] = Math.Max(5*tick,25),
            ["tASC"] = 12, ["tCAH"] = 25, ["tWP"] = 40, ["tDS"] = 15, ["tDH"] = 20,
            ["tOFF"] = 40, ["tWR"] = 15, ["Turnaround"] = Math.Max(22*tick,115),
            ["Stabilization"] = 250000, ["Startup"] = 200000, ["Refresh"] = 13230
        };
        double sample = p.MinimumSample() * tick;
        p.Values["Sample"] = sample;
        p.Values["tCAS"] = (p.Ticks(sample) + 3 - p.Ticks(p.Values["tRCD"])) * tick;
        p.Values["tRAS"] = sample + (3+Math.Max(3,p.Ticks(15)))*tick;
        p.Values["tRP"] = Math.Max(22*tick,115);
        p.Values["tRC"] = p.Values["tRAS"] + p.Values["tRP"];
        return p;
    }
    public int Ticks(double ns, bool maximum = false) => checked((int)(maximum ?
        Math.Floor(ns*MHz/1000 + 1e-9) : Math.Ceiling(ns*MHz/1000 - 1e-9)));
    int T(string key) => Ticks(Values[key]);
    public SampleBudget Budget()
    {
        int index = Array.IndexOf(Speeds,Speed);
        int transit = Math.Max(Ticks(42),Ticks(FpgaOutputNs+BufferNs+ReturnNs+SetupNs));
        return new(Math.Max(T("tRAC"),Ticks(Speed)),
            T("tRCD")+Math.Max(T("tCAC"),Ticks(new[] {40,50,60,80}[index])),
            T("tRAH")+Math.Max(T("tAA"),Ticks(new[] {55,65,75,95}[index])),
            T("tRCD")+T("tOE"),transit);
    }
    public int MinimumSample() => Budget().Minimum;
    public double SampleNs => (T("Sample")+(Falling?.5:0))*1000/MHz;
    public byte[] Schedule()
    {
        int col = T("tRAH"), cas = T("tRCD"), sample = T("Sample");
        int casRise = cas + T("tCAS");
        int rasRise = T("tRAS");
        int end = Math.Max(T("tRC"),rasRise + Math.Max(T("tRP"),T("Turnaround")));
        return [Clamp(col),Clamp(cas),Clamp(sample),Clamp(casRise),Clamp(rasRise),Clamp(end),Clamp(T("tASR")),(byte)(Falling?1:0)];
        static byte Clamp(int v) => (byte)Math.Clamp(v,0,255);
    }
    public string[] Validate()
    {
        if (!Speeds.Contains(Speed) || !double.IsFinite(MHz) || MHz is < 1 or > 400 ||
            Values is null || Create(Speed,MHz).Values.Keys.Except(Values.Keys).Any() ||
            Values.Values.Any(v => !double.IsFinite(v) || v is < 0 or > 65535000) ||
            new[] {FpgaOutputNs,BufferNs,ReturnNs,SetupNs}.Any(n => !double.IsFinite(n) || n is < 0 or > 10000))
            return ["Niekompletny profil lub nieprawidłowa wartość"];
        List<string> errors = [];
        var s = Schedule();
        if (s[6]<Ticks(40) || s[6]>32 || s[0]<Ticks(25) || s[0]>32 || s[1] < s[0]+Math.Max(Ticks(15),T("tASC")) ||
            s[2] < s[1]+3 || s[3] < s[2]+3+s[7] || s[4] < s[3]+3 || s[5] < s[4]+Math.Max(Ticks(115),s[6]+Ticks(40)+1) || s.Any(v=>v>240))
            errors.Add("Kolejność zboczy lub minimalne odstępy PHY");
        if (s[5]-s[4] < T("tOFF") || s[3]-s[1] < Math.Max(Math.Max(T("tCAH"),T("tWP")),T("tDH")) ||
            s[4]-s[3] < T("tWR") || s[6]+s[1] < T("tDS")) errors.Add("Setup / hold / recovery");
        if (!Experimental && s[2] < MinimumSample()) errors.Add("Sample przed gwarantowanym oknem danych");
        if (Ticks(Values["Refresh"],true) is < 500 or > 65535 || WindowUs is <= 0 or > 4000 ||
            RowsToRefresh is < 1 or > 256 || !Experimental && RowsToRefresh!=256 ||
            Ticks(Values["Refresh"],true)*RowsToRefresh+Math.Max(320,2*s[5]+40) > WindowUs*MHz) errors.Add("Refresh przekracza okno");
        if (InitCycles is < 8 or > 255 || Values["Stabilization"]<250000 || Values["Startup"]<200000)
            errors.Add("Zbyt krótka inicjalizacja");
        return errors.ToArray();
    }
    public List<TimingRow> Rows()
    {
        var issues = Validate();
        var s = Schedule();
        return Values.Select(pair =>
        {
            int ticks = pair.Key switch
            {
                "tRC" => s[5], "tRP" => s[5]-s[4], "Refresh" => Ticks(pair.Value,true),
                "Stabilization" or "Startup" => Ticks(Math.Ceiling(pair.Value/1000)*1000),
                _ => Ticks(pair.Value)
            };
            var effective = (ticks+(pair.Key=="Sample"&&Falling?.5:0))*1000/MHz;
            bool constraint = pair.Key is "tRAC" or "tCAC" or "tAA" or "tOE" or "tASC" or "tCAH" or "tWP" or "tDS" or "tDH" or "tOFF" or "tWR";
            return new TimingRow(pair.Key,pair.Value,ticks,effective,effective-pair.Value,
                issues.Length>0 ? "Sprawdź" : constraint ? "Limit" : Experimental ? "EXP" : "OK");
        }).ToList();
    }
    internal void LoadSchedule(byte[] s)
    {
        if (s.Length != 8) throw new InvalidDataException("Długość harmonogramu");
        double t = 1000/MHz;
        Falling=s[7]==1;Values["tRAH"]=s[0]*t; Values["tRCD"]=s[1]*t; Values["Sample"]=s[2]*t;
        Values["tCAS"]=(s[3]-s[1])*t; Values["tRAS"]=s[4]*t; Values["tRC"]=s[5]*t;
        Values["tRP"]=Values["Turnaround"]=(s[5]-s[4])*t; Values["tASR"]=s[6]*t;
    }
}
