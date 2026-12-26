using System.Text.Json;
using System.Buffers.Binary;
using DramTester.Core;
using Xunit;
using static DramTester.Core.Commands;

namespace DramTester.Tests;

public class ProtocolTests
{
    [Fact] public void CrcGolden() => Assert.Equal(0x29b1,Dtp.Crc("123456789"u8));
    [Fact] public void SharedVectors()
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"test-vectors.json")));
        Assert.True(doc.RootElement.GetArrayLength()>=7);
        foreach (var test in doc.RootElement.EnumerateArray())
        {
            var raw=Convert.FromHexString(test.GetProperty("raw").GetString()!);
            var wire=Convert.FromHexString(test.GetProperty("wire").GetString()!);
            Assert.Equal(raw,Dtp.Uncobs(wire.AsSpan(0,wire.Length-1)));
            Assert.Equal(wire,Dtp.Encode(Dtp.Decode(wire)));
        }
    }
    [Fact] public void CommandConstants()
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"commands.json")));
        foreach(var p in doc.RootElement.EnumerateObject()) Assert.Equal(p.Value.GetByte(),typeof(Commands).GetField(p.Name)!.GetRawConstantValue());
    }
    [Theory,InlineData(0),InlineData(1),InlineData(253),InlineData(254),InlineData(255),InlineData(508),InlineData(1024)]
    public void CobsRoundTrip(int size)
    {
        var random=new Random(1729);
        foreach(var data in new[] {new byte[size],Enumerable.Repeat((byte)1,size).ToArray(),Enumerable.Range(0,size).Select(_=>(byte)random.Next(256)).ToArray()})
        {
            var encoded=Dtp.Cobs(data);
            Assert.DoesNotContain((byte)0,encoded);
            Assert.Equal(data,Dtp.Uncobs(encoded));
            var wire=Dtp.Encode(new(1,PING,65530,data));
            Assert.Equal(0,wire[^1]);Assert.Equal(data,Dtp.Decode(wire).Payload);
        }
    }
    [Fact] public void TooLong()=>Assert.Throws<ArgumentOutOfRangeException>(()=>Dtp.Encode(new(1,PING,12,new byte[1025])));
    [Fact] public void Streaming()
    {
        var parser=new FrameParser();
        var frames=new List<Frame>();
        var a=Dtp.Encode(new(1,PING,123,[0,0,9]));
        var b=Dtp.Encode(new(2,PING,124,[]));
        parser.Feed(a[..4],frames.Add);Assert.Empty(frames);
        parser.Feed([..a[4..],0,..b,..a],frames.Add);
        Assert.Equal(new ushort[]{123,124,123},frames.Select(f=>f.Sequence));
    }
    [Fact] public void MalformedFramesAndResync()
    {
        var parser=new FrameParser();
        var got=new List<Frame>();
        var good=Dtp.Encode(new(1,PING,123,[9,8,7]));
        var raw=Dtp.Uncobs(good[..^1]); raw[9]^=1;
        parser.Feed([..Dtp.Cobs(raw),0],got.Add);
        Assert.Equal(1,parser.CrcErrors);
        raw[6]=100;BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(raw.Length-2),Dtp.Crc(raw[..^2]));
        parser.Feed([..Dtp.Cobs(raw),0,99,1,0,..Enumerable.Repeat((byte)1,2000),0,..good],got.Add);
        Assert.Equal(3,parser.Invalid);Assert.Single(got);
    }
    [Fact] public void DuplicateSequenceDoesNotRestart()
    {
        var board=new DemoBoard();
        Frame start=new(1,START_TEST,12,[]);
        Assert.Equal(1u,BinaryPrimitives.ReadUInt32LittleEndian(board.Execute(start).Payload));
        board.Execute(new(1,GET_STATUS,13,[]));
        Assert.Equal(1u,BinaryPrimitives.ReadUInt32LittleEndian(board.Execute(start).Payload));
        Assert.Equal(1u,board.Status.RunId);
        Assert.Equal(1,board.Execute(start with {Sequence=14}).Payload[0]);
    }
    [Theory,InlineData(255,3),InlineData(START_TIMING_SWEEP,7),InlineData(SET_CONFIG,4)]
    public async Task NegativeReply(byte cmd,byte expected)
    {
        await using var client=new Client(new DemoLink(new()));
        var e=await Assert.ThrowsAsync<DeviceException>(()=>client.RequestAsync(cmd));
        Assert.Equal(expected,e.Code);
    }
    sealed class Wire(bool retry):ITransport
    {
        public readonly List<Frame> Received=[];
        public ValueTask WriteAsync(byte[] bytes,CancellationToken token) {Received.Add(Dtp.Decode(bytes));return ValueTask.CompletedTask;}
        public async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token)
        {
            if(!retry||Received.Count<2) await Task.Delay(-1,token);
            var r=Received[^1];
            byte[] replies=[..Dtp.Encode(r with { Type=2, Sequence=(ushort)(r.Sequence-1),Payload=[0] }),
                ..Dtp.Encode(r with { Type=3, Sequence=0 }), ..Dtp.Encode(r with { Type=2,Payload=[88] })];
            replies.CopyTo(buffer);return replies.Length;
        }
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    [Fact] public async Task LateResponseRetryAndEvent()
    {
        var wire=new Wire(true);
        await using var client=new Client(wire){TimeoutMs=20};
        int events=0;
        client.Event+=_=>events++;
        Assert.Equal(88,(await client.RequestAsync(PING))[0]);Assert.Equal(1,events);
        Assert.Equal(2,wire.Received.Count);Assert.Equal(wire.Received[0].Sequence,wire.Received[1].Sequence);
    }
    [Fact] public async Task Timeout()
    {
        var wire=new Wire(false);
        await using var client=new Client(wire){TimeoutMs=10};
        await Assert.ThrowsAsync<TimeoutException>(()=>client.RequestAsync(PING));
        Assert.Equal(3,wire.Received.Count);
    }
    [Fact] public async Task Cancellation()
    {
        var wire=new Wire(false);
        await using var client=new Client(wire);
        using var stop=new CancellationTokenSource(30);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>client.RequestAsync(PING,null,stop.Token));
        Assert.Single(wire.Received);
    }
    [Fact] public void BitmapAndCoordinates()
    {
        byte[] unpacked=new byte[4];
        Payload.UnpackBitmap([0x12,0xF5],unpacked);
        Assert.Equal(new byte[]{2,1,5,15},unpacked);
        var e=new ErrorRecord(2,3,"","",0xA55A,0,0,0,0,80,40);
        Assert.Equal(0xA5,e.Row);Assert.Equal(0x5A,e.Column);
    }
    [Fact] public void ConfigRoundTrip()
    {
        TestConfig c=new(){Runs=65536,Seed=65535,DqMask=9,Reverse=true,Column=161,Start=0x1000,End=0xfaff,ErrorLimit=123456789,Continuous=true};
        var bytes=Payload.Config(c);
        Assert.Equal(32,bytes.Length);
        Assert.Equal(16,bytes[0]); Assert.Equal(255,bytes[8]);Assert.Equal(255,bytes[9]);
        var read=Payload.ReadConfig(bytes,189);
        Assert.Equal(c.Runs,read.Runs);Assert.Equal(c.Seed,read.Seed);Assert.Equal(c.ErrorLimit,read.ErrorLimit);
        Assert.True(read.Reverse&&read.Continuous);Assert.Equal(0x10A1,read.Start);Assert.Equal(0xfaa1,read.End);
    }
    [Theory,InlineData(135),InlineData(162),InlineData(189),InlineData(216),InlineData(243),InlineData(270)]
    public void ProfilesAndQuantization(int clock)
    {
        foreach(int speed in TimingProfile.Speeds)
        {
            var p=TimingProfile.Create(speed,clock);
            Assert.Empty(p.Validate());
            Assert.Equal((int)Math.Ceiling(speed*clock/1000.0),p.Ticks(speed));
            Assert.True(p.Rows().Single(v=>v.Name=="Refresh").Delta<=1e-8);
            Assert.True(p.Rows().Single(v=>v.Name=="tRAC").Delta>=-1e-8);
            var s=p.Schedule();Assert.True(s[3]>=s[2]+3 && s[4]>=s[3]+3);
            p.Values["Sample"]-=12;
            Assert.NotEmpty(p.Validate());p.Experimental=true;Assert.Empty(p.Validate());
            p.Values["Sample"]=p.Values["tRCD"];Assert.NotEmpty(p.Validate());
        }
    }
    [Fact] public void InvalidConfiguration()
    {
        var p=TimingProfile.Create(100);
        p.Values["Refresh"]=20000;
        Assert.NotEmpty(p.Validate());
        Assert.Throws<ArgumentException>(()=>Payload.Config(new(){Runs=0}));
        Assert.Throws<ArgumentException>(()=>Payload.Config(new(){DqMask=0}));
        Assert.Throws<ArgumentException>(()=>Payload.Config(new(){Seed=0}));
    }
}
