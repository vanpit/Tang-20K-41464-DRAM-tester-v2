using static System.Buffers.Binary.BinaryPrimitives;
using System.Text.Json;

namespace DramTester.Core;

public static class Payload
{
    internal static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value))!;
    public static string Name(int code) => code switch
    {
        0 => "CLASSIC_V1", 16 => "STANDARD", 17 => "EXTENDED",
        >=1 and <=15 => TestConfig.Available[code-1], _ => "?"
    };
    public static byte Algorithm(string[] algorithms)
    {
        if (algorithms.SequenceEqual(["XOR","MATS+"])) return 0;
        if (algorithms.SequenceEqual(["XOR","MATS+","March C-"])) return 16;
        if (algorithms.SequenceEqual(TestConfig.Available[..^1])) return 17;
        if (algorithms.Length!=1 || !TestConfig.Available.Contains(algorithms[0])) throw new NotSupportedException("Lista wymaga sekwencji testów");
        return (byte)(Array.IndexOf(TestConfig.Available,algorithms[0])+1);
    }
    public static void Validate(TestConfig c)
    {
        if (c.Runs is < 1 or > 65536 || c.Start < 0 || c.End > 65535 || c.End < c.Start ||
            c.Column is < -1 or > 255 || c.MinColumn<0 || c.MaxColumn>255 || c.MinColumn>c.MaxColumn ||
            c.DqMask is < 1 or > 15 || c.Seed is < 1 or > 65535 || c.ErrorLimit < 0 ||
            c.Algorithms.Length == 0 || c.Algorithms.Any(a=>!TestConfig.Available.Contains(a)) ||
            c.Pattern is < 0 or > 15 || c.RetentionMs is < 0 or > 1000 ||
            c.Algorithms.Contains("Retention") && (c.RetentionMs == 0 || c.Reverse))
            throw new ArgumentException("Sprawdź zakres adresów, liczbę przebiegów, maskę, seed, retencję i algorytmy");
        var issues = c.Timing.Validate();
        if (issues.Length>0) throw new ArgumentException(string.Join("; ", issues));
    }
    public static byte[] Config(TestConfig c)
    {
        Validate(c);
        var t = c.Timing;
        int first = c.Start, last = c.End;
        if (c.Column>=0)
        {
            first = (first & 0xFF00) | c.Column;
            last = (last & 0xFF00) | c.Column;
        }
        byte[] b = new byte[32];
        b[0] = Algorithm(c.Algorithms);
        b[1] = (byte)((c.Continuous?1:0) | (c.Delay4Ms?2:0) | (!c.Refresh?4:0) |
            (c.Reverse?8:0) | (c.Column>=0?16:0) | (t.Experimental?32:0) | (c.SkipPresence?64:0) | (c.ContinueSuspect?128:0));
        b[2]=(byte)c.DqMask;
        b[3]=(byte)Array.IndexOf(TimingProfile.Speeds,t.Speed);
        Put(4,first); Put(6,last); Put(8,c.Runs-1); Put(10,c.Seed);
        WriteUInt32LittleEndian(b.AsSpan(12),(uint)c.ErrorLimit);
        Put(16,Math.Max(1,c.RetentionMs)); Put(18,t.Ticks(t.Values["Refresh"],true));
        b[20] = (byte)(t.RowsToRefresh-1); b[21]=(byte)t.InitCycles;
        Put(22,(int)Math.Ceiling(t.Values["Stabilization"]/1000)); Put(24,(int)Math.Ceiling(t.Values["Startup"]/1000));
        Put(26,t.WindowUs); b[28]=(byte)c.Pattern;
        return b;
        void Put(int at, int value) => WriteUInt16LittleEndian(b.AsSpan(at),checked((ushort)value));
    }
    public static TestConfig ReadConfig(byte[] b,double mhz)
    {
        if (b.Length!=32 || b[0]>17 || b[3]>3) throw new InvalidDataException("Konfiguracja DTP");
        var timing = TimingProfile.Create(TimingProfile.Speeds[b[3]],mhz);
        timing.Experimental=(b[1]&32)!=0;
        timing.RowsToRefresh=b[20]+1; timing.InitCycles=b[21]; timing.WindowUs=Word(26);
        timing.Values["Refresh"]=Word(18)*1000.0/mhz;
        timing.Values["Stabilization"]=Word(22)*1000; timing.Values["Startup"]=Word(24)*1000;
        var c = new TestConfig
        {
            Start=Word(4), End=Word(6), Runs=Word(8)+1, Seed=Word(10), ErrorLimit=checked((int)ReadUInt32LittleEndian(b.AsSpan(12))),
            DqMask=b[2], Pattern=b[28], RetentionMs=Word(16), Timing=timing
        };
        c.SelectSuite(b[0] is 0 or 16 or 17 ? Name(b[0]) : "CUSTOM");
        if (b[0] is >=1 and <=15) c.Algorithms=[Name(b[0])];
        c.SkipPresence=(b[1]&64)!=0; c.ContinueSuspect=(b[1]&128)!=0;
        c.Continuous=(b[1]&1)!=0; c.Delay4Ms=(b[1]&2)!=0; c.Refresh=(b[1]&4)==0;
        c.Reverse=(b[1]&8)!=0; c.Column=(b[1]&16)==0 ? -1 : b[4];
        return c;
        int Word(int i) => ReadUInt16LittleEndian(b.AsSpan(i));
    }
    internal static byte[] Word(int n) => [(byte)n,(byte)(n>>8)];
    internal static long Count(ReadOnlySpan<byte> b) => (long)Math.Min(long.MaxValue,ReadUInt64LittleEndian(b));
    public static void UnpackBitmap(ReadOnlySpan<byte> packed, Span<byte> dest)
    {
        if (dest.Length<packed.Length*2) throw new ArgumentException("Mapa");
        for (int i=0;i<packed.Length;i++) { dest[2*i]=(byte)(packed[i]&15); dest[2*i+1]=(byte)(packed[i]>>4); }
    }
    internal static void Status(byte[] b,Snapshot s)
    {
        if (b.Length!=64 || b[0]>10) throw new InvalidDataException("Status DTP");
        s.State=(DeviceState)b[0]; s.Algorithm=Name(b[1]); s.Phase=$"Faza {b[2]}";
        s.Power=b[3]!=0; s.RunId=ReadUInt32LittleEndian(b.AsSpan(4));
        s.Pass=(int)Math.Min(int.MaxValue,ReadUInt32LittleEndian(b.AsSpan(8))); s.Address=ReadUInt16LittleEndian(b.AsSpan(12));
        s.Presence=(Presence)((b[15]>>1)&7);
        s.Suboperation=(b[14]>>4)&3;s.Reverse=(b[14]&64)!=0;s.Finished=(b[14]&128)!=0;
        s.Pll=(b[15]&1)!=0; s.Reads=Count(b.AsSpan(16)); s.Writes=Count(b.AsSpan(24)); s.Errors=Count(b.AsSpan(32)); s.Bits=Count(b.AsSpan(40));
        s.Unique=checked((int)ReadUInt32LittleEndian(b.AsSpan(48))); s.Dropped=ReadUInt32LittleEndian(b.AsSpan(52));
        s.Refreshes=ReadUInt32LittleEndian(b.AsSpan(56)); s.Missed=ReadUInt32LittleEndian(b.AsSpan(60));
    }
    internal static ErrorRecord Error(byte[] b,int speed,double mhz)
    {
        if (b.Length!=24) throw new InvalidDataException("Rekord DTP");
        return new(ReadUInt32LittleEndian(b), (int)Math.Min(int.MaxValue,ReadUInt32LittleEndian(b.AsSpan(4))),
            Name(b[8]),$"Faza {b[9]}",ReadUInt16LittleEndian(b.AsSpan(10)),b[12],b[13],b[14],
            Count(b.AsSpan(16))/(1e6*mhz),speed,b[15]);
    }
}
