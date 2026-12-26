using DramTester.Core;
using Xunit;

namespace DramTester.Tests;
public class AuditTests
{
    [Fact] public void QuantizedConfigurationsAndBoundary()
    {
        var settings=Tester.Prepare(new(),new("Sample",100,105,1));
        Assert.Equal(new[]{19,20},settings.Select(s=>s.Point.Ticks));
        Assert.Equal(105.820,settings[1].Point.X,3);
        Assert.Equal(2,Tester.Prepare(new(),new("Retention",1,2,.25)).Count);
        var p=new SweepPoint(10,null,new(){Complete=true},true);
        Assert.Equal(Grade.MARGINAL,Tester.Classify([p,p with {Accepted=false,Recheck=true}]));
        Assert.Equal(Grade.INCOMPLETE,Tester.Classify([p with {Required=2}]));
        var two=p with {Required=2};
        Assert.Equal(Grade.INCOMPLETE,Tester.Classify([two,two with {Trial=2},two with {Recheck=true}]));
    }
    [Theory,InlineData(false),InlineData(true)]
    public void XorPrefix(bool reverse)
    {
        TestConfig c=new(){Algorithms=["XOR"],Reverse=reverse};
        Snapshot s=new(){Writes=65536,Reads=2,State=DeviceState.Aborted};
        Tester.Reconstruct(c,s);
        Assert.Equal(2,s.Verified.Sum(x=>(int)x));
        Assert.Equal(1,s.Verified[reverse?0x61c8:0x9e37]);
        Assert.All(s.Completed,x=>Assert.Equal(0,x));
    }
    [Fact] public void MarchPrefixAndIncompletePass()
    {
        TestConfig c=new(){Algorithms=["MATS+"],Start=2,End=5};
        Snapshot s=new(){Writes=9,Reads=5,State=DeviceState.Pass,Pass=1,Finished=true};
        Tester.Reconstruct(c,s);
        Assert.False(s.Complete);Assert.Equal(1,s.Completed[5]);Assert.Equal(0,s.Completed[4]);
        s.Writes=12;s.Reads=8;Tester.Reconstruct(c,s);Assert.True(s.Complete);
        s.Reads--;s.Writes++;Tester.Reconstruct(c,s);Assert.False(s.Complete);
    }
    [Theory,InlineData(14,"All ones"),InlineData(15,"All zeros"),InlineData(16,"All ones")]
    public async Task SilentBusNeverPasses(int scenario,string algorithm)
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            await using var t=new Tester(true,temp.FullName){Scenario=scenario,Fast=true};
            await t.ConnectAsync();
            var c=new TestConfig{Algorithms=[algorithm],End=3};
            await t.StartAsync(c);
            Assert.Equal(DeviceState.Fail,t.Status.State);
            Assert.Equal(Presence.NoResponse,t.Status.Presence);
            Assert.Equal(0,t.Status.Errors);Assert.Equal(4,t.Status.Reads);
            await t.StartAsync(c with {ContinueSuspect=false});
            Assert.Equal(0,t.Status.Reads);Assert.False(t.Status.Complete);
        }
        finally{temp.Delete(true);}
    }
    [Theory,InlineData(189),InlineData(216),InlineData(243),InlineData(270)]
    public void DdrSweepAndTrace(int mhz)
    {
        foreach(int speed in TimingProfile.Speeds)Assert.Empty(TimingProfile.Create(speed,mhz).Validate());
        var settings=Tester.Prepare(new(){Timing=TimingProfile.Create(100,mhz)},new("Sample",70,73,1,HalfTicks:true));
        Assert.Equal(4,settings.Count);Assert.All(settings,x=>Assert.False(x.Point.Invalid));
        Assert.Equal(500.0/mhz,settings[1].Point.X-settings[0].Point.X,8);
        var b=new byte[52];b[42]=16;b[32]=255;b[33]=255;
        Snapshot s=new(){Reads=1};
        Tester.DecodeMetrics(s,b,settings[1].Config.Timing,true);
        Assert.Equal(11,s.Trace!.Nominal);Assert.Equal(4,s.Trace.Inspect(0).Stable);
        Assert.False(s.Trace.Inspect(0).Ambiguous);
        b[24]=2;
        Assert.Throws<InvalidDataException>(()=>Tester.DecodeMetrics(s,b,settings[0].Config.Timing,true));
    }
    [Fact] public void QualifiedResults()
    {
        Snapshot s=new(){State=DeviceState.Pass};
        TestConfig c=new();
        Assert.Equal("LAB / UNVERIFIED",c.ResultLabel(s));
        s.Presence=Presence.Responding;
        Assert.Equal("PASS",c.ResultLabel(s));
        Assert.Equal("PASS / RET",(c with {Algorithms=["Retention"]}).ResultLabel(s));
        Assert.Equal("PASS / STRESS",(c with {Refresh=false}).ResultLabel(s));
    }
    [Fact] public void SessionReplayAndReboot()
    {
        var board=new DemoBoard{Fast=true,Scenario=0};
        Frame Open(byte id)=>new(1,5,65535,[id,0,0,0,0,0,0,0]);
        Frame Start(byte id)=>new(1,6,0,[..Open(id).Payload,1,0,0,0,Commands.START_TEST]);
        board.Execute(Open(1));
        Assert.Equal(1,board.Execute(Start(1)).Payload[13]);
        for(int i=0;i<3;i++)board.Execute(new(1,Commands.GET_STATUS,1,[]));
        Assert.Equal(1,board.Execute(Start(1)).Payload[13]);
        board.Execute(Open(2));
        Assert.Equal(4,board.Execute(Start(1)).Type);
        Assert.Equal(2,board.Execute(Start(2)).Payload[13]);
        Assert.Equal(4,new DemoBoard().Execute(Start(2)).Type);
    }
}