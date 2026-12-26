using static System.Buffers.Binary.BinaryPrimitives;
namespace DramTester.Core;

public record RasMonitor(uint Min,uint Max,uint Count,ulong Sum,uint Extra,uint LastTick,uint MaxStart,uint MaxEnd)
{
    public double Mean=>Count==0?0:Sum/(double)Count;
}
public record DqTrace(int Address,int Expected,byte[] Samples,int Nominal,double StepNs,double OriginNs,double CasNs)
{
    public record Lane(int First,int Stable,int Transitions,int Margin,bool Ambiguous);
    public Lane Inspect(int lane)
    {
        bool Match(int i)=>((Samples[i]^Expected)&(1<<lane))==0;
        int first=-1,stable=-1,changes=0,streak=0;
        for(int i=0;i<Samples.Length;i++)
        {
            if(i>0&&Match(i)!=Match(i-1))changes++;
            if(first<0&&Match(i))first=i;
            streak=Match(i)?streak+1:0;
            if(stable<0&&streak>=3)stable=i-2;
        }
        // A matching prefix cannot distinguish a driven value from residue.
        int margin=0;
        while(margin<=Nominal&&Match(Nominal-margin))margin++;
        return new(first,stable,changes,margin-1,first<=0||changes!=1||margin<3||streak<3);
    }
}
public sealed partial class Tester
{
    internal const int MetricsBytes=52;
    public bool Streaming=>Connected&&(Capabilities&0x80000)!=0;
    public bool Ddr=>Streaming&&(Capabilities&0x100000)!=0;
    public bool TraceAvailable=>Ddr&&(Capabilities&0x200000)!=0;
    internal static void DecodeMetrics(Snapshot s,byte[] b,TimingProfile profile,bool trace)
    {
        uint Word(int offset)=>ReadUInt32LittleEndian(b.AsSpan(offset));
        if(b.Length!=MetricsBytes||Word(24)!=s.RunId)throw new InvalidDataException("Run ID monitora RAS");
        s.Monitor=new(Word(0),Word(4),Word(8),ReadUInt64LittleEndian(b.AsSpan(12)),Word(20),Word(28),Word(44),Word(48));
        if(!trace || (b[42]&16)==0 || s.Reads==0)return;
        byte[] samples=new byte[16];
        Payload.UnpackBitmap(b.AsSpan(32,8),samples);
        var t=profile.Schedule();
        double period=1000/profile.MHz;
        s.Trace=new((int)((Word(40)>>4)&65535),b[40]&15,samples,10+t[7],period/2,(t[2]-5)*period,t[1]*period);
    }
}