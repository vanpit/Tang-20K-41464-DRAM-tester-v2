using System.Diagnostics;
using System.Numerics;

namespace DramTester.Core;

// One phase = one direction and one or more sub-operations at each address.
// No view or serial-specific state here. Advances in batches, never creates a control per cell.
internal sealed class Simulation
{
    internal record Phase(int Algorithm,int Index,string Caption,bool Descending,int Pattern,int Operations,
        int First = 0,int Length = 0);
    static readonly byte[] XorMasks=[5,10,3,12,6,9,15,0];
    internal static IEnumerable<Phase> Plan(TestConfig c)
    {
        foreach (var name in c.Algorithms)
        {
            int a=Array.IndexOf(TestConfig.Available,name)+1;
            if (a is 2 or 11 or 12 or 13)
            {
                yield return new(a,0,"W0",false,0,1);
                yield return new(a,1,"R0 W1",false,0,2);
                if (a==11)
                {
                    yield return new(a,2,"R1 W0",false,15,2);
                    yield return new(a,3,"R0 W1",true,0,2);
                    yield return new(a,4,"R1 W0",true,15,2);
                    yield return new(a,5,"R0",false,0,1);
                }
                else
                {
                    yield return new(a,2,a==13?"R1 W0 R0":"R1 W0",true,15,a==13?3:2);
                    if (a==12) yield return new(a,3,"R0",false,0,1);
                }
            }
            else if (a==15)
            {
                int index=0;
                for (int row=c.Start>>8;row<=c.End>>8;row++)
                {
                    int first=Math.Max(c.Start,row<<8), last=Math.Min(c.End,row*256+255);
                    if (c.Column>=0) first=last=row*256+c.Column;
                    else {first=Math.Max(first,row*256+c.MinColumn);last=Math.Min(last,row*256+c.MaxColumn);}
                    if (last<first) continue;
                    yield return new(15,0,$"W · wiersz {row:X2}",false,c.Pattern,1,index,last-first+1);
                    yield return new(15,1,$"R · {c.RetentionMs} ms",false,c.Pattern,1,index,last-first+1);
                    index+=last-first+1;
                }
            }
            else
            {
                int n=a switch { 1 or 10=>8,7 or 8 or 9=>4,_=>1 };
                for(int i=0;i<n;i++)
                {
                    int pattern=a switch
                    {
                        1=>XorMasks[i],4=>15,7 or 8 or 10=>(1<<(i&3)) ^ (a==8||i>=4 ? 15:0),_=>0
                    };
                    string suffix=n>1 ? $" · {i+1}/{n}" : "";
                    yield return new(a,i*2,"Zapis"+suffix,false,pattern,1);
                    yield return new(a,i*2+1,"Odczyt"+suffix,false,pattern,1);
                }
            }
        }
    }
    readonly TestConfig config;
    readonly int scenario;
    readonly int[] addresses;
    readonly Phase[] plan;
    readonly byte[] memory=new byte[65536];
    readonly byte[] prbs;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly long perPass;
    readonly double rate;
    readonly int sample;
    readonly double slowMargin;
    readonly Random random;
    int phaseIndex,position,residue;
    long steps;
    double previous;
    public Snapshot State { get; }
    public Simulation(TestConfig c,int scenario,uint id,bool fast,double demoSeconds=11)
    {
        config=c; this.scenario=scenario;
        addresses=Enumerable.Range(0,65536).Where(a=>c.Column>=0 ?
            (a&255)==c.Column && a>>8>=c.Start>>8 && a>>8<=c.End>>8 :
            a>=c.Start && a<=c.End && (a&255)>=c.MinColumn && (a&255)<=c.MaxColumn).ToArray();
        if (addresses.Length==0) throw new ArgumentException("Pusty zakres");
        random=new(c.Seed);
        prbs=new byte[addresses.Length];
        int seed=c.Seed;
        for(int i=0;i<prbs.Length;i++)
        {
            prbs[i]=(byte)(seed&15);
            seed=((seed<<1)&65535)|(((seed>>15)^(seed>>13)^(seed>>12)^(seed>>10))&1);
        }
        plan=Plan(c).ToArray();
        perPass=plan.Sum(p=>(long)(p.Length==0?addresses.Length:p.Length)*p.Operations);
        rate=fast?double.PositiveInfinity:Math.Clamp(perPass/demoSeconds,12,demoSeconds<11?5000000:750000);
        var s=c.Timing.Schedule();
        sample=s[2];
        double instant=sample+s[7]*.5;
        double tick=1000/c.Timing.MHz;
        // An explicitly synthetic, seed-reproducible part. No calibration is implied.
        slowMargin=new[] {instant*tick-165,(instant-s[1])*tick-111,(instant-s[0])*tick-132,
            (s[1]*tick-39)*4,(s[4]*tick-165)*2,((s[3]-s[1])*tick-118)*2,
            ((s[5]-s[4])*tick-104)*3,s[5]*tick-275}.Min();
        State=new() { Presence=c.SkipPresence?Presence.Unverified:scenario==2&&(c.DqMask&4)!=0?Presence.BusStuck:scenario is 14 or 15 or 16?Presence.NoResponse:scenario==9?Presence.Suspect:Presence.Responding, RunId=id, State=DeviceState.Running,Power=true,Pll=true,Pass=1,Algorithm=c.Algorithms[0] };
        if(!c.ContinueSuspect && State.Presence>Presence.Responding)Finish(DeviceState.Fail);
    }
    public void Pause(bool pause)
    {
        if (config.Delay4Ms || config.Algorithms.Contains("Retention") || State.State!=(pause?DeviceState.Running:DeviceState.Paused))
            throw new DeviceException(2);
        if (pause) clock.Stop(); else clock.Start();
        State.State=pause?DeviceState.Paused:DeviceState.Running;
    }
    public void Finish(DeviceState state,string message="")
    {
        clock.Stop();
        State.State=state; State.Power=false; State.Message=message;
        State.Complete=state is DeviceState.Pass or DeviceState.Fail;
        if (state==DeviceState.Fault){State.Pll=false;State.PllLosses=1;State.Interrupted=true;}
    }
    internal Action<int,int,int,int,int,bool,int,bool>? ObserveOperation { get; init; }
    public void Advance()
    {
        var s=State;
        if (s.State!=DeviceState.Running) return;
        s.Seconds=clock.Elapsed.TotalSeconds;
        int budget=double.IsInfinity(rate)?2000000:(int)Math.Min(1500000,(s.Seconds-previous)*rate);
        if (!double.IsInfinity(rate)) previous+=budget/rate;
        while (budget>0)
        {
            var p=plan[phaseIndex];
            s.Phase=p.Caption; s.Algorithm=Payload.Name(p.Algorithm); s.Reverse=p.Descending^config.Reverse;
            int n=p.Length==0?addresses.Length:p.Length;
            int end=Math.Min(n,position+Math.Max(1,budget/p.Operations));
            while(position<end)
            {
                int address=p.Algorithm==1 && n==65536 ?
                    (s.Reverse ? (65535-position*0x9E37)&65535 : position*0x9E37&65535) :
                    addresses[p.First+(s.Reverse?n-1-position:position)];
                s.Address=address;
                int value=p.Algorithm switch
                {
                    1=>(address^(address>>4)^(address>>8)^(address>>12)^p.Pattern)&15,
                    5 or 6=>((address^(address>>8)^(p.Algorithm==6?1:0))&1)!=0?10:5,
                    9=>(address>>(p.Index/2*4))&15,14=>prbs[position],_=>p.Pattern
                };
                int location=scenario==6?address&~256:address;
                bool march=p.Algorithm is 2 or 11 or 12 or 13;
                for(int sub=0;sub<p.Operations;sub++)
                {
                    s.Suboperation=sub;
                    bool write=march ? p.Index==0 || sub==1 : p.Index%2==0;
                    int datum=sub==0?value:15-value;
                    ObserveOperation?.Invoke(s.Pass,p.Algorithm,p.Index,sub,address,write,datum,s.Reverse);
                    if (write) { residue=datum;memory[location]=(byte)datum; s.Writes++; }
                    else
                    {
                        int actual=Inject(memory[location],address,p.Algorithm);
                        LastExpected=datum;LastActual=actual;LastRead=address;
                        s.Reads++;
                        int error=(actual^datum)&config.DqMask;
                        s.Verified[address]=1;
                        if (error!=0)
                        {
                            Record(address,datum,actual,error);
                            if (config.ErrorLimit>0 && s.Errors>=config.ErrorLimit)
                            { Finish(DeviceState.Fail,"Osiągnięto limit błędów"); s.Complete=false; return; }
                        }
                    }
                    steps++;
                }
                position++; budget-=p.Operations;
            }
            s.Progress=100.0*(steps-(config.Continuous?(s.Pass-1)*perPass:0))/(perPass*(config.Continuous?1:config.Runs));
            if (config.Refresh) s.Refreshes=(long)(s.Seconds*1e9/config.Timing.Values["Refresh"]);
            if (scenario==13 && steps>=perPass/4) { Finish(DeviceState.Fault,"Utrata PLL LOCK"); return; }
            if (position<n) continue;
            position=0;
            if (++phaseIndex!=plan.Length) continue;
            if (!config.Continuous && s.Pass>=config.Runs)
            {
                s.Finished=true;
                Finish(s.Errors==0&&s.Presence<=Presence.Responding?DeviceState.Pass:DeviceState.Fail);
                return;
            }
            phaseIndex=0;
            s.Pass++;
        }
    }
    public int LastExpected,LastActual,LastRead;
    int Inject(int value,int address,int algo)
    {
        if(scenario==17)
        {
            if(algo is 5 or 6 && config.Timing.SampleNs<90 && address>0)
                return memory[address-1];
            return value;
        }
        if(scenario>=14)return scenario==14?15:scenario==15?0:residue;
        int key=unchecked((address*1103515245+config.Seed*13)&int.MaxValue);
        int delta=scenario switch
        {
            1 when address==Math.Clamp(0x41B7,config.Start,config.End)=>2,
            2=>value&4,3 when address>>8==0x61=>9,4 when (address&255)==0x92=>3,
            5 when random.Next(1500)==0=>1<<random.Next(4),
            7 when slowMargin < (key%2600)/100.0=>1<<(key%4),
            8 when (algo==15?config.RetentionMs:config.Delay4Ms?4:0)>=3+key%420=>1<<((key>>4)%4),
            9=>1+key%15,12 when key%73==0=>5,_=>0
        };
        return value^delta;
    }
    void Record(int address,int expected,int actual,int mask)
    {
        var s=State;
        s.Errors++;
        s.Bits+=BitOperations.PopCount((uint)mask);
        for (int i=0;i<4;i++) s.Dq[i]+=(mask>>i)&1;
        if (s.Masks[address]==0) s.Unique++;
        s.Masks[address]|=(byte)mask;
        if (s.Hits[address]<255) s.Hits[address]++;
        var error=new ErrorRecord(s.RunId,s.Pass,s.Algorithm,s.Phase,address,expected,actual,mask,s.Seconds,config.Timing.Speed,sample);
        s.First??=error; s.Last=error;
        if (s.Records.Count<(scenario==12?4:32)) s.Records.Add(error); else s.Dropped++;
    }
}
