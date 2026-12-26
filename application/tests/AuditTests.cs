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