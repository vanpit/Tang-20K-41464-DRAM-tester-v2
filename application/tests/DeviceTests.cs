using System.Text.Json;
using DramTester.Core;
using Xunit;

namespace DramTester.Tests;

public sealed class DeviceTests : IDisposable
{
    readonly string folder=Directory.CreateTempSubdirectory("dtp-test-").FullName;
    public void Dispose() => Directory.Delete(folder,true);
    Tester Demo(int scenario=0)=>new(true,folder){Scenario=scenario,Fast=true};
    static async Task<Snapshot> Run(Tester t,TestConfig c)
    {
        await t.StartAsync(c);
        for(int i=0;t.Status.Active && i<100;i++) await t.PollAsync();
        Assert.False(t.Status.Active);
        return t.Status;
    }
    [Theory,InlineData("CLASSIC_V1",21),InlineData("STANDARD",31),InlineData("QUICK",2),InlineData("EXTENDED",93)]
    public async Task FullSpaceOperations(string suite,int operations)
    {
        await using var t=Demo();
        await t.ConnectAsync();
        TestConfig c=new();c.SelectSuite(suite);
        var s=await Run(t,c);
        Assert.Equal(DeviceState.Pass,s.State);Assert.Equal(100,s.Progress);Assert.True(s.Complete);
        Assert.Equal(65536L*operations,s.Reads+s.Writes);
        Assert.True(s.Verified.All(x=>x==1));Assert.False(s.Power);
    }
    [Theory,InlineData(0,0),InlineData(1,1),InlineData(2,65536),InlineData(3,256),InlineData(4,256),
        InlineData(5,-1),InlineData(6,-1),InlineData(7,-1),InlineData(8,-1),InlineData(9,65536),InlineData(12,-1),InlineData(13,0)]
    public async Task Faults(int scenario,int expected)
    {
        await using var t=Demo(scenario);await t.ConnectAsync();
        var c=new TestConfig {Algorithms=scenario==8?["Retention"]:["Address bus","MATS+"],RetentionMs=12};
        var s=await Run(t,c);
        if (scenario==13){Assert.False(s.Pll);Assert.Equal(DeviceState.Fault,s.State);return;}
        if(expected>=0) Assert.Equal(expected,s.Unique);else Assert.True(s.Unique>0);
        Assert.Equal(s.Dq.Sum(),s.Bits);
        Assert.Equal(s.Unique,s.Masks.Count(b=>b!=0));
        Assert.Equal(s.Errors,s.Records.Count+s.Dropped);
        if (scenario==2) Assert.Equal(s.Errors,s.Dq[2]);
        if (scenario==12) Assert.True(s.Dropped>0);
        Assert.Equal(scenario==0?DeviceState.Pass:DeviceState.Fail,s.State);
        if(s.Errors>0)
        {
            Assert.NotNull(s.First); Assert.NotNull(s.Last);
            Assert.Equal(s.RunId,s.First.RunId);
            Assert.True((s.Masks[s.First.Address]&s.First.Mask)!=0);
        }
    }
    [Fact] public async Task DisconnectReconnect()
    {
        await using var t=Demo(10);await t.ConnectAsync();
        await Assert.ThrowsAsync<IOException>(()=>t.StartAsync(new(){End=255}));
        Assert.False(t.Connected);
        await t.ConnectAsync();Assert.True(t.Connected);Assert.Equal(1u,t.Status.RunId);
        Assert.Equal(DeviceState.Pass,t.Status.State);
        Assert.Single(await t.History.ListAsync());
    }
    [Fact] public async Task CrcRecovery()
    {
        await using var t=Demo(11);await t.ConnectAsync();await Run(t,new(){End=1});
        Assert.Equal(1,t.CrcErrors); Assert.Equal(DeviceState.Pass,t.Status.State);
    }
    [Fact] public async Task PauseResumeStopAndRestart()
    {
        await using var t=Demo();await t.ConnectAsync();t.Fast=false;
        TestConfig c=new() {Continuous=true};
        await t.StartAsync(c);
        c.Algorithms[0]="PRBS";
        Assert.Equal("XOR",t.Config.Algorithms[0]);
        await t.PauseAsync();Assert.Equal(DeviceState.Paused,t.Status.State);
        await t.ResumeAsync();Assert.Equal(DeviceState.Running,t.Status.State);
        await t.StopAsync();Assert.Equal(DeviceState.Aborted,t.Status.State);Assert.False(t.Status.Power);
        t.Fast=true;
        var s=await Run(t,new(){End=127});Assert.Equal(2u,s.RunId);Assert.Equal(DeviceState.Pass,s.State);
        Assert.Equal(2,(await t.History.ListAsync()).Count);
    }
    [Fact] public async Task ManualAndTrigger()
    {
        await using var t=Demo();await t.ConnectAsync();await t.PingAsync();
        await Assert.ThrowsAsync<DeviceException>(()=>t.ReadAsync(0));
        await t.TriggerAsync(10,4,0xdead);
        await t.PowerAsync(true);await t.WriteAsync(0xFFFF,10);
        Assert.Equal(10,await t.ReadAsync(0xFFFF));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(()=>t.WriteAsync(0,16));
        await t.PowerAsync(false);
        await Assert.ThrowsAsync<DeviceException>(()=>t.WriteAsync(0xFFFF,2));
    }
    [Fact] public async Task LedModesAndInterlock()
    {
        var board=new DemoBoard();
        await using var t=new Tester(new DemoLink(board),folder);
        await t.ConnectAsync("Loopback");
        await t.LedAsync(true,true,false,true);Assert.Equal(0x85,board.LedMask);
        await t.LedAsync(false,true,false,true);Assert.Equal(0,board.LedMask);
        await t.StartAsync(new(){Continuous=true});
        await Assert.ThrowsAsync<DeviceException>(()=>t.LedAsync(true,false,false,true));
        await t.StopAsync();
    }
    [Fact] public async Task RectangleAndColumn()
    {
        await using var t=Demo();await t.ConnectAsync();
        var s=await Run(t,new(){MinColumn=7,MaxColumn=15,Start=0x100,End=0x3ff,Algorithms=["PRBS"],Runs=3});
        Assert.Equal(81,s.Reads);Assert.Equal(27,s.Verified.Count(v=>v!=0));
        s=await Run(t,new(){Column=9,Algorithms=["MATS++"]});
        Assert.Equal(256*6,s.Reads+s.Writes);Assert.Equal(1,s.Verified[9]);Assert.Equal(1,s.Verified[0xff09]);
    }
    [Fact] public async Task SeedReplay()
    {
        await using var t=Demo(5);await t.ConnectAsync();
        var c=new TestConfig{Algorithms=["MATS+"]};
        var a=await Run(t,c);var b=await Run(t,c);
        Assert.True(a.Masks.SequenceEqual(b.Masks));Assert.Equal(a.Errors,b.Errors);
        var d=await Run(t,c with {Seed=7});Assert.False(a.Masks.SequenceEqual(d.Masks));
    }
    [Fact] public async Task AllWireNoSideChannel()
    {
        // Test the serial client workflow (including 512 bitmap chunks) against the simulator via DTP only.
        var board=new DemoBoard{ Scenario=1,Fast=true };
        await using var t=new Tester(new DemoLink(board),folder);
        await t.ConnectAsync("Loopback");
        var s=await Run(t,new(){Algorithms=["MATS+"],Runs=2});
        Assert.Equal(DeviceState.Fail,s.State);Assert.Equal(1,s.Unique);Assert.Equal(4,s.Errors);
        Assert.Equal(0x41b7,s.First?.Address);Assert.Equal(4,s.Records.Count);
        Assert.Equal(2,s.Masks[0x41b7]);Assert.Equal(4,s.Dq[1]);Assert.Equal(4,s.Last?.Mask*2);
        Assert.True(t.Tx>512);Assert.Equal(100,s.Progress);Assert.True(s.Complete);
    }
    [Fact] public async Task HistoryAndExports()
    {
        await using var t=Demo(1);await t.ConnectAsync();
        var c=new TestConfig {Manufacturer="Fujitsu",Comment="=1+1",Identifier="k-42",Marking="MB81464",Algorithms=["PRBS"]};
        await Run(t,c);
        var item=Assert.Single(await t.History.ListAsync("fujitsu"));
        var session=await t.History.GetAsync(item.Id);
        Assert.Equal(c.Identifier,session.Config.Identifier); Assert.Equal(1,session.Result.Unique);
        Assert.True(session.Result.Masks.SequenceEqual(t.Status.Masks));
        var real=new HistoryStore(false,folder);
        Assert.Empty(await real.ListAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(()=>real.SaveAsync(session));
        string json=Path.Combine(folder,"session.json"),csv=Path.Combine(folder,"session.csv");
        await HistoryStore.ExportAsync(json,session);await HistoryStore.ExportAsync(csv,session);
        using var doc=JsonDocument.Parse(await File.ReadAllTextAsync(json));
        Assert.True(doc.RootElement.GetProperty("Demo").GetBoolean());
        Assert.Contains("'=1+1",await File.ReadAllTextAsync(csv));
    }
    [Fact] public async Task WireBatchDoesNotMaskEarlierFailure()
    {
        var board=new DemoBoard{ Scenario=2,Fast=true };
        await using var t=new Tester(new DemoLink(board),folder);
        await t.ConnectAsync("Loopback");
        var s=await Run(t,new(){Algorithms=["All ones","All zeros"],End=63});
        Assert.Equal(DeviceState.Fail,s.State);
        Assert.Equal(64,s.Errors);Assert.Equal(128,s.Reads);
        Assert.Equal(2,(await t.History.ListAsync()).Count);
        await t.PollAsync();
        Assert.Equal(DeviceState.Fail,t.Status.State);
    }
    [Fact] public async Task WireAttachToAutonomousRun()
    {
        var board=new DemoBoard{ Scenario=0 };
        board.Execute(new(1,Commands.START_TEST,101,[]));
        await using var t=new Tester(new DemoLink(board),folder);
        await t.ConnectAsync("Loopback");
        Assert.Equal(1u,t.Status.RunId);
        Assert.True(t.Status.Active);
        await t.StopAsync();
        Assert.Equal(DeviceState.Aborted,t.Status.State);
        Assert.Single(await t.History.ListAsync());
    }
    sealed class Capture : List<SweepPoint>,IProgress<SweepPoint>
    {
        public void Report(SweepPoint p)=>Add(p);
    }
    [Fact] public async Task RetentionSweep()
    {
        await using var t=Demo(8);await t.ConnectAsync();
        var points=new Capture();
        await t.SweepAsync(new(),new("Retention",1,128,2,Log:true),points,default);
        Assert.Equal(8,points.Count);Assert.True(points[0].Accepted);Assert.True(points[^1].Result.Errors>0);
        Assert.Equal(0,points[0].Result.Errors);Assert.False(points[^1].Accepted);
        Assert.All(points,p=>Assert.True(p.Result.Complete));
        string path=Path.Combine(folder,"points.csv");
        await HistoryStore.ExportAsync(path,points);Assert.Equal(9,File.ReadAllLines(path).Length);
    }
    [Fact] public async Task TimingSweepAndRecheck()
    {
        await using var t=Demo(7);await t.ConnectAsync();
        var points=new Capture();
        await t.SweepAsync(new(),new("Sample",215,100,5,Y:"tRCD",YFrom:45,YTo:55,YStep:5,Recheck:true),points,default);
        Assert.Contains(points,p=>p.Accepted);Assert.Contains(points,p=>p.Result.Errors>0);
        Assert.Contains(points,p=>p.Recheck && p.Accepted);
    }
    [Fact] public async Task CanceledSweep()
    {
        await using var t=Demo();await t.ConnectAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>t.SweepAsync(new(),new("Retention",1,9,1),new Capture(),new(true)));
        Assert.False(t.Status.Active);
    }
}
