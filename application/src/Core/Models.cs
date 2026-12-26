using System.Text.Json.Serialization;

namespace DramTester.Core;

public enum DeviceState { Off, Initializing, Ready, Running, Pausing, Paused, Stopping, Pass, Fail, Aborted, Fault }
public enum Presence { Unverified, Responding, NoResponse, BusStuck, Suspect }
public record TestConfig
{
    public string Manufacturer { get; set; } = "";
    public string Marking { get; set; } = "41464";
    public string DateCode { get; set; } = "";
    public string Identifier { get; set; } = "";
    public string Comment { get; set; } = "";
    public string Suite { get; set; } = "STANDARD";
    public string[] Algorithms { get; set; } = ["XOR", "MATS+", "March C-"];
    public TimingProfile Timing { get; set; } = TimingProfile.Create(100);
    public bool SkipPresence { get; set; }
    public bool ContinueSuspect { get; set; } = true;
    public bool Delay4Ms { get; set; }
    public bool Refresh { get; set; } = true;
    public int Runs { get; set; } = 1;
    public bool Continuous { get; set; }
    public int ErrorLimit { get; set; }
    public int Start { get; set; }
    public int End { get; set; } = 65535;
    public int Column { get; set; } = -1;
    public int MinColumn { get; set; }
    public int MaxColumn { get; set; } = 255;
    public bool Reverse { get; set; }
    public int DqMask { get; set; } = 15;
    public int Seed { get; set; } = 0x4146;
    public int RetentionMs { get; set; }
    public int Pattern { get; set; } = 5;
    public static readonly string[] Available = ["XOR","MATS+","All zeros","All ones","Checkerboard","Inverse checkerboard","Walking ones","Walking zeros","Address bus","Data bus","March C-","March X","MATS++","PRBS","Retention"];
    public static readonly string[] Suites = ["QUICK","CLASSIC_V1","STANDARD","EXTENDED","BURN_IN","CHARACTERIZATION","CUSTOM","LEGACY_STRESS"];
    public string ResultLabel(Snapshot result)
    {
        if(result.State!=DeviceState.Pass)return result.State.ToString().ToUpperInvariant();
        if(SkipPresence || result.Presence!=Presence.Responding)return "LAB / UNVERIFIED";
        if(Algorithms.Contains("Retention"))return "PASS / RET";
        if(!Refresh || Delay4Ms)return "PASS / STRESS";
        return Timing.Experimental?"PASS / EXP":"PASS";
    }
    public void SelectSuite(string name)
    {
        Suite = name;
        Refresh = name != "LEGACY_STRESS";
        Continuous = name == "BURN_IN";
        Algorithms = name switch
        {
            "QUICK" => ["Checkerboard"],
            "CLASSIC_V1" or "LEGACY_STRESS" => ["XOR","MATS+"],
            "EXTENDED" or "BURN_IN" => Available[..^1],
            "CHARACTERIZATION" => ["Checkerboard"],
            "CUSTOM" => Algorithms,
            _ => ["XOR","MATS+","March C-"]
        };
    }
}

public record ErrorRecord(uint RunId, int Pass, string Algorithm, string Phase, int Address, int Expected, int Actual, int Mask, double Seconds, int Speed, int SampleTicks)
{
    public int Row => Address >> 8;
    public int Column => Address & 255;
}

public record Snapshot
{
    public RasMonitor? Monitor { get; set; }
    public DqTrace? Trace { get; set; }
    public Presence Presence { get; set; }
    public uint PllLosses { get; set; }
    public bool Interrupted { get; set; }
    public int Suboperation { get; set; }
    public bool Finished { get; set; }
    public byte[] Written { get; set; } = new byte[65536];
    public byte[] Completed { get; set; } = new byte[65536];
    public bool MapComplete { get; set; }
    public DeviceState State { get; set; }
    public string Message { get; set; } = "";
    public uint RunId { get; set; }
    public int Pass { get; set; }
    public string Algorithm { get; set; } = "";
    public string Phase { get; set; } = "";
    public bool Reverse { get; set; }
    public int Address { get; set; }
    public double Seconds { get; set; }
    public double Progress { get; set; } // 0..100
    public long Reads { get; set; }
    public long Writes { get; set; }
    public long Errors { get; set; }
    public long Bits { get; set; }
    public int Unique { get; set; }
    public long Dropped { get; set; }
    public long Refreshes { get; set; }
    public long Missed { get; set; }
    public long[] Dq { get; set; } = new long[4];
    public ErrorRecord? First { get; set; }
    public ErrorRecord? Last { get; set; }
    public List<ErrorRecord> Records { get; set; } = [];
    public byte[] Masks { get; set; } = new byte[65536];
    public byte[] Hits { get; set; } = new byte[65536]; // saturated error count
    public byte[] Verified { get; set; } = new byte[65536]; // 1 after compare
    public bool Power { get; set; }
    public bool Pll { get; set; }
    public bool Complete { get; set; }
    [JsonIgnore] public bool Active => State is DeviceState.Initializing or DeviceState.Running or DeviceState.Pausing or DeviceState.Paused or DeviceState.Stopping;
}

public record Session(DateTimeOffset Started, bool Demo, TestConfig Config, Snapshot Result, string Firmware, string Build, double MHz, string Version, int Scenario);
public record HistoryItem(long Id, DateTimeOffset Started, string Marking, string Identifier, string Result, long Errors, int Speed, double Seconds);
public record SweepPlan(string X, double From, double To, double Step, int Runs = 1, bool Log = false,
    string? Y = null, double YFrom = 0, double YTo = 0, double YStep = 1, int Threshold = 0, bool Recheck = false, bool Ticks = false, bool HalfTicks = false);
public enum Grade { UNTESTED, INVALID, INCOMPLETE, FAIL, MARGINAL, PASS }
public record SweepPoint(double X, double? Y, Snapshot Result, bool Accepted, bool Recheck = false,
    double Requested=0,double? RequestedY=null,double MHz=0,string Key="",int Trial=1,int Required=1,
    bool Invalid=false, int Ticks=0,int? TicksY=null,string Schedule="",double Resolution=1)
{
    public double Delta=>X-Requested;
    public double? DeltaY=>Y-RequestedY;
    public Grade Verdict { get; set; }
}
public record TimingRow(string Name, double Requested, int Ticks, double Effective, double Delta, string Status);
