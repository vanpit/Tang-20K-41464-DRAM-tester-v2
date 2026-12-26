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

    public record Setting(TestConfig Config,SweepPoint Point);
    public static List<Setting> Prepare(TestConfig config,SweepPlan plan)
    {
        if (plan.X==plan.Y || plan.Runs is <1 or >65536 || plan.Threshold<0) throw new ArgumentException("Nieprawidłowy plan");
        if(plan.HalfTicks && (plan.From%1!=0||plan.To%1!=0||plan.Step%1!=0||plan.X!="Sample"||plan.Y!=null||plan.Ticks))throw new ArgumentException("Półtakty: tylko Sample 1D");
        var xs=Axis(plan.From,plan.To,plan.Step,plan.Log).ToArray();
        double?[] ys=plan.Y==null?[null]:Axis(plan.YFrom,plan.YTo,plan.YStep).Select(y=>(double?)y).ToArray();
        if (xs.Length*ys.Length>1024) throw new ArgumentException("Maksymalnie 1024 punkty z mapami");
        bool retention=plan.X=="Retention";
        if (retention && (plan.Y!=null || xs.Any(x=>x is <1 or >1000)))
            throw new ArgumentException("Retencja: 1–1000 ms, jedna oś");
        var baseline=Payload.Copy(config) with { Suite="CHARACTERIZATION", Algorithms=[retention?"Retention":"Checkerboard"],
            Runs=1, Continuous=false, Delay4Ms=false, ErrorLimit=0, Reverse=false, Refresh=true };
        List<Setting> result=[];
        HashSet<string> ids=[];
        foreach(var rawY in ys)
        foreach(var rawX in xs)
        {
            double unit=retention||!plan.Ticks?1:1000/config.Timing.MHz;
            double x=plan.HalfTicks?Math.Floor(rawX/2)*1000/config.Timing.MHz:rawX*unit;
            double? y=rawY*unit;
            var c=Payload.Copy(baseline);
            if(retention) c.RetentionMs=(int)Math.Round(x);
            else
            {
                var t=c.Timing;
                t.Experimental=true;
                if(plan.HalfTicks)t.Falling=((int)rawX&1)!=0;
                var v=t.Values;
                v[plan.X]=x;
                if(plan.Y!=null) v[plan.Y]=y!.Value;
                bool Fixed(string key)=>plan.X==key||plan.Y==key;
                double tick=1000/t.MHz;
                // Widen unselected pulses only. Never move a requested edge to hide an invalid point.
                if (!Fixed("tCAS")) v["tCAS"]=Math.Max(v["tCAS"],(t.Ticks(v["Sample"])+3+(t.Falling?1:0)-t.Ticks(v["tRCD"]))*tick);
                if (!Fixed("tRAS")) v["tRAS"]=Math.Max(v["tRAS"],(t.Ticks(v["tRCD"])+t.Ticks(v["tCAS"])+Math.Max(3,t.Ticks(v["tWR"])))*tick);
                if (Fixed("tRP")) { v["Turnaround"]=115; if(!Fixed("tRC")) v["tRC"]=0; }
                if (Fixed("tRC")) { if(!Fixed("tRP")) v["tRP"]=115; v["Turnaround"]=115; }
            }
            var profile=c.Timing;
            var schedule=profile.Schedule();
            int Effective(string key)=>key switch
            {
                "Retention"=>c.RetentionMs,"Sample"=>schedule[2],"tRCD"=>schedule[1],
                "tCAS"=>schedule[3]-schedule[1],"tRAS"=>schedule[4],"tRC"=>schedule[5],
                "tRP"=>schedule[5]-schedule[4],_=>throw new ArgumentException("Nieznana oś")
            };
            bool Changed(string key,double requested)=>!retention&&Effective(key)!=profile.Ticks(requested);
            bool invalid=profile.Validate().Length>0||Changed(plan.X,x)||plan.Y!=null&&Changed(plan.Y,y!.Value);
            double resolution=retention?1:1000/profile.MHz;
            int tx=Effective(plan.X);
            int? ty=plan.Y==null?null:Effective(plan.Y);
            string edges=Convert.ToHexString(schedule);
            string id=invalid?$"invalid:{x}:{y}":$"{profile.MHz}:{Convert.ToHexString(Payload.Config(c))}:{edges}";
            if(!ids.Add(id))continue;
            double half=profile.Falling?resolution/2:0;
            result.Add(new(c,new(tx*resolution+(plan.X=="Sample"?half:0),ty*resolution+(plan.Y=="Sample"?half:0),new(),false,false,plan.HalfTicks?rawX*resolution/2:x,y,profile.MHz,id,1,plan.Runs,
                invalid,tx,ty,edges,plan.HalfTicks?resolution/2:resolution){Verdict=invalid?Grade.INVALID:Grade.UNTESTED}));
        }
        if(result.Count*(long)plan.Runs>1024)throw new ArgumentException("Maksymalnie 1024 próby z mapami");
        return result;
    }

    public static Grade Classify(IEnumerable<SweepPoint> group)
    {
        var g=group.ToArray();
        if(g.Length==0)return Grade.UNTESTED;
        if(g.Any(p=>p.Invalid))return Grade.INVALID;
        if(g.GroupBy(p=>p.Recheck).Any(batch=>batch.Select(p=>p.Trial).Distinct().Count()<g[0].Required) || g.Any(p=>!p.Result.Complete))return Grade.INCOMPLETE;
        return g.All(p=>p.Accepted)?Grade.PASS:g.Any(p=>p.Accepted)?Grade.MARGINAL:Grade.FAIL;
    }

    public async Task SweepAsync(TestConfig config,SweepPlan plan,IProgress<SweepPoint> progress,CancellationToken token)
    {
        if(sweeping||Status.Active)throw new InvalidOperationException("Test jest aktywny");
        var settings=Prepare(config,plan);
        Dictionary<string,List<SweepPoint>> attempts=[];
        sweeping=true;
        try
        {
            foreach(var row in settings.GroupBy(s=>s.Point.Y))
            {
                List<Setting> passed=[];
                foreach(var setting in row)
                {
                    if(setting.Point.Invalid){progress.Report(setting.Point);continue;}
                    if(await Measure(setting,false)==Grade.PASS)passed.Add(setting);
                }
                if(plan.Recheck)
                    foreach(var candidate in passed.OrderBy(p=>p.Point.X))
                        if(await Measure(candidate,true)==Grade.PASS)break;
            }
        }
        finally {sweeping=false;}

        async Task<Grade> Measure(Setting setting,bool recheck)
        {
            if(!attempts.TryGetValue(setting.Point.Key,out var trials))
                attempts[setting.Point.Key]=trials=[];
            for(int i=1;i<=plan.Runs;i++)
            {
                var point=setting.Point with {Trial=i,Recheck=recheck};
                try
                {
                    token.ThrowIfCancellationRequested();
                    await StartAsync(setting.Config);
                    while(Status.Active){await Task.Delay(Demo?1:80,token);await PollAsync();}
                }
                catch
                {
                    if(Connected&&Status.Active)await StopAsync();
                    foreach(var trial in trials)trial.Verdict=Grade.INCOMPLETE;
                    progress.Report(point with {Result=new Snapshot(),Verdict=Grade.INCOMPLETE});
                    throw;
                }
                bool ok=Status.Complete && Status.Errors<=plan.Threshold && Status.Presence==Presence.Responding;
                point=point with {Result=Status,Accepted=ok};
                trials.Add(point);
                foreach(var item in trials)item.Verdict=Classify(trials);
                progress.Report(point);
                if(Status.State==DeviceState.Fault)throw new InvalidOperationException("Awaria: "+Status.Message);
            }
            return Classify(trials);
        }
    }
}
