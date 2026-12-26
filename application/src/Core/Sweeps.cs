namespace DramTester.Core;

public sealed partial class Tester
{
    internal static IEnumerable<double> Axis(double start,double end,double step,bool log=false)
    {
        if (!double.IsFinite(start+end+step)||Math.Min(start,end)<0||step<=0||log&&(step<=1||Math.Min(start,end)<=0))
            throw new ArgumentException("Niepoprawny krok przemiatania");
        bool forward=end>=start;
        double next=start;
        for(int i=0;i<1025;i++)
        {
            if (forward?next>end:next<end) yield break;
            yield return next;
            next=log?forward?next*step:next/step:next+(forward?step:-step);
        }
        throw new ArgumentException("Zbyt wiele punktów");
    }

    public async Task SweepAsync(TestConfig config,SweepPlan plan,IProgress<SweepPoint> progress,CancellationToken token)
    {
        if (sweeping || Status.Active) throw new InvalidOperationException("Test jest aktywny");
        if (plan.X==plan.Y || plan.Runs is <1 or >65536 || plan.Threshold<0) throw new ArgumentException("Nieprawidłowy plan");
        var xs=Axis(plan.From,plan.To,plan.Step,plan.Log).ToArray();
        double?[] ys=plan.Y==null?[null]:Axis(plan.YFrom,plan.YTo,plan.YStep).Select(y=>(double?)y).ToArray();
        if (xs.Length*ys.Length>1024) throw new ArgumentException("Maksymalnie 1024 punkty z mapami");
        bool retention=plan.X=="Retention";
        if (retention && (plan.Y!=null || xs.Any(x=>x is <1 or >1000)))
            throw new ArgumentException("Retencja: 1–1000 ms, jedna oś");
        var baseline=Payload.Copy(config) with { Suite="CHARACTERIZATION", Algorithms=[retention?"Retention":"Checkerboard"],
            Runs=plan.Runs, Continuous=false, Delay4Ms=false, ErrorLimit=0, Reverse=false, Refresh=true };
        sweeping=true;
        try
        {
            foreach(var y in ys)
            {
                double? lowest=null;
                foreach(var x in xs)
                {
                    if (await Point(x,y,false) && (!lowest.HasValue || x<lowest)) lowest=x;
                }
                if(plan.Recheck && lowest.HasValue) await Point(lowest.Value,y,true);
            }
        }
        finally { sweeping=false; }

        async Task<bool> Point(double x,double? y,bool recheck)
        {
            token.ThrowIfCancellationRequested();
            var c=Payload.Copy(baseline);
            if(retention) c.RetentionMs=(int)Math.Round(x);
            else
            {
                var t=c.Timing;
                t.Experimental=true;
                var v=t.Values;
                v[plan.X]=x;
                if(plan.Y!=null) v[plan.Y]=y!.Value;
                bool Fixed(string key)=>plan.X==key||plan.Y==key;
                double tick=1000/t.MHz;
                // Widen unselected pulses only. Never move a requested edge to hide an invalid point.
                if (!Fixed("tCAS")) v["tCAS"]=Math.Max(v["tCAS"],(t.Ticks(v["Sample"])+3-t.Ticks(v["tRCD"]))*tick);
                if (!Fixed("tRAS")) v["tRAS"]=Math.Max(v["tRAS"],(t.Ticks(v["tRCD"])+t.Ticks(v["tCAS"])+Math.Max(3,t.Ticks(v["tWR"])))*tick);
                if (Fixed("tRP")) { v["Turnaround"]=115; if(!Fixed("tRC")) v["tRC"]=0; }
                if (Fixed("tRC")) { if(!Fixed("tRP")) v["tRP"]=115; v["Turnaround"]=115; }
                var errors=t.Validate();
                var schedule=t.Schedule();
                if (errors.Length>0 || Fixed("tRP") && schedule[5]-schedule[4]!=t.Ticks(v["tRP"]) ||
                    Fixed("tRC") && schedule[5]!=t.Ticks(v["tRC"]))
                {
                    progress.Report(new(x,y,new(){ State=DeviceState.Aborted,Message=errors.FirstOrDefault()??"Ograniczenie PHY" },false,recheck));
                    return false;
                }
            }
            try
            {
                await StartAsync(c);
                while(Status.Active)
                {
                    await Task.Delay(Demo?1:80,token);
                    await PollAsync();
                }
            }
            catch(OperationCanceledException)
            {
                if(Connected && Status.Active) await StopAsync();
                progress.Report(new(x,y,Status with { Complete=false },false,recheck));
                throw;
            }
            var result=Status;
            bool accepted=result.Complete && result.Errors<=plan.Threshold;
            progress.Report(new(x,y,result,accepted,recheck));
            if(result.State==DeviceState.Fault) throw new InvalidOperationException("Awaria urządzenia: "+result.Message);
            return accepted;
        }
    }
}
