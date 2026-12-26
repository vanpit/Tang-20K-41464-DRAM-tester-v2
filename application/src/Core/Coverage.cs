namespace DramTester.Core;

public sealed partial class Tester
{
    // Replay the committed prefix, not the current (possibly speculative) address.
    // Whole prior passes have identical coverage, so this is bounded for burn-in.
    internal static void Reconstruct(TestConfig c,Snapshot s)
    {
        var addresses=Enumerable.Range(0,65536).Where(i=>c.Column>=0 ?
            (i&255)==c.Column && i>>8>=c.Start>>8 && i>>8<=c.End>>8 :
            i>=c.Start && i<=c.End && (i&255)>=c.MinColumn && (i&255)<=c.MaxColumn).ToArray();
        var phases=Simulation.Plan(c).ToArray();
        long reads=0,writes=0;
        foreach(var p in phases)
        {
            int n=p.Length==0?addresses.Length:p.Length;
            for(int j=0;j<p.Operations;j++)
                if(Write(p,j))writes+=n;else reads+=n;
        }
        s.Complete=!c.Continuous && s.Finished && s.State is (DeviceState.Pass or DeviceState.Fail)
            && reads*c.Runs==s.Reads && writes*c.Runs==s.Writes && s.Pass==c.Runs;
        s.Written=new byte[65536];s.Verified=new byte[65536];s.Completed=new byte[65536];
        if(reads+writes==0)return;
        long whole=(s.Reads+s.Writes)/(reads+writes);
        if(whole>0)
            foreach(int i in addresses)s.Written[i]=s.Verified[i]=1;
        if(s.Complete){s.Completed=[..s.Verified];return;}
        long left=s.Reads+s.Writes-whole*(reads+writes);
        bool final=!c.Continuous && whole==c.Runs-1;
        foreach(var p in phases)
        {
            if(left<=0)break;
            int n=p.Length==0?addresses.Length:p.Length;
            bool down=p.Descending^c.Reverse;
            for(int i=0;i<n&&left>0;i++)
            {
                int addr=p.Algorithm==1&&n==65536 ? (down?65535-i*0x9e37:i*0x9e37)&65535 :
                    addresses[p.First+(down?n-1-i:i)];
                for(int j=0;j<p.Operations&&left>0;j++,left--)
                {
                    if(Write(p,j))s.Written[addr]=1;else s.Verified[addr]=1;
                    if(final && j+1==p.Operations && (p==phases[^1]||p.Algorithm==15&&p.Index==1&&c.Algorithms[^1]=="Retention"))
                        s.Completed[addr]=1;
                }
            }
        }
        static bool Write(Simulation.Phase p,int sub)=>p.Algorithm is 2 or 11 or 12 or 13 ?
            p.Index==0||sub==1 : p.Index%2==0;
    }
}