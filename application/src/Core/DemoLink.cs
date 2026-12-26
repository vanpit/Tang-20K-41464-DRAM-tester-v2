using static DramTester.Core.Commands;
using static System.Buffers.Binary.BinaryPrimitives;
using System.Diagnostics;
using System.Threading.Channels;

namespace DramTester.Core;

// In-process wire with the real COBS parser in both directions. The simulated
// board survives a transport disconnect (including the connection-loss scenario).
internal sealed class DemoBoard
{
    readonly byte[] memory=new byte[65536];
    TestConfig config=new();
    byte[] timing=TimingProfile.Create(100).Schedule();
    byte[] trigger=[0,1,0,0];
    Snapshot idle=new(){ State=DeviceState.Ready,Pll=true };
    Simulation? run;
    public Snapshot Status=>run?.State??idle;
    public TestConfig? Custom { get; set; }
    public bool Fast { get; set; }
    public double DemoSeconds {get;set;}=11;
    public int Scenario { get; set; }=5;
    public byte LedMask { get; private set; }
    public bool Disconnect,Corrupt;
    public double MHz { get; set; } = 189;
    ushort? lastSequence;
    uint id;
    long expiry;
    byte[] rawConfig=Payload.Config(new());
    byte[]? runConfig,runTiming;
    ulong owner;
    uint accepted;
    Frame? cached;
    byte lastCommand;
    public Frame Execute(Frame r)
    {
        if(r.Type==1 && r.Command==5 && r.Payload.Length==8 && ReadUInt64LittleEndian(r.Payload)!=0)
        {
            ulong next=ReadUInt64LittleEndian(r.Payload);
            if(next!=owner){owner=next;accepted=0;cached=null;lastSequence=null;}
            return r with { Type=2 };
        }
        if(r.Command!=6)
        {
            if(owner!=0 && Mutates(r.Command))return new(4,r.Command,r.Sequence,[6]);
            return Plain(r);
        }
        var b=r.Payload;
        if(r.Type!=1 || b.Length is <13 or >45 || owner==0 || owner!=ReadUInt64LittleEndian(b))return new(4,6,r.Sequence,[2]);
        uint key=ReadUInt32LittleEndian(b.AsSpan(8));
        if(key==0||key<accepted||!Mutates(b[12])||key==accepted&&b[12]!=lastCommand)return new(4,6,r.Sequence,[2]);
        if(key==accepted)return cached! with { Sequence=r.Sequence };
        lastSequence=null;
        var response=Plain(new(1,b[12],r.Sequence,b[13..]));
        accepted=key;lastCommand=b[12];
        return cached=new(2,6,r.Sequence,[..b[..12],..response.Type==2?(byte[])[0,..response.Payload]:response.Payload]);
    }
    static bool Mutates(byte cmd)=>cmd is SET_CONFIG or SET_TIMINGS or VALIDATE_CONFIG or START_TEST or STOP_TEST or PAUSE_TEST or RESUME_TEST or SET_POWER or WRITE_CELL or SET_TRIGGER or SET_LED;
    Frame Plain(Frame r)
    {
        if (r.Type!=1) return new(4,r.Command,r.Sequence,[4]);
        try { return new(2,r.Command,r.Sequence,Respond(r)); }
        catch (DeviceException ex) { return new(4,r.Command,r.Sequence,[ex.Code]); }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or OverflowException)
        { return new(4,r.Command,r.Sequence,[4]); }
    }
    byte[] Respond(Frame r)
    {
        if (expiry!=0 && Environment.TickCount64>=expiry) { expiry=0; idle.Power=false;idle.State=DeviceState.Off; }
        var p=r.Payload;
        int n=r.Command switch
        {
            SET_CONFIG=>32,SET_TIMINGS=>8,SET_TRIGGER=>4,GET_ERROR_BITMAP or READ_CELL=>2,
            WRITE_CELL=>3,SET_POWER or GET_ERROR_RECORDS or SET_LED=>1,PING=>p.Length,_=>0
        };
        if (p.Length!=n||p.Length>64) throw new DeviceException(4);
        if (r.Command==START_TEST && lastSequence==r.Sequence) return BitConverter.GetBytes(id);
        if (Status.Active && r.Command is SET_CONFIG or SET_TIMINGS or SET_POWER or WRITE_CELL or READ_CELL or START_TEST or SET_TRIGGER or SET_LED)
            throw new DeviceException(1);
        byte[] response;
        switch(r.Command)
        {
            case HELLO: case GET_DEVICE_INFO:
                response=new byte[16]; "DTP1"u8.CopyTo(response);
                WriteUInt16LittleEndian(response.AsSpan(4),(ushort)MHz);response[7]=2;response[6]=16;
                WriteUInt32LittleEndian(response.AsSpan(8),210031);return response;
            case GET_CAPABILITIES: return BitConverter.GetBytes(0x3fffff);
            case 0x27:
                response=new byte[Tester.MetricsBytes];
                WriteUInt32LittleEndian(response.AsSpan(24),Status.RunId);
                if(run!=null && Status.Reads!=0 && runTiming!=null && runConfig!=null)
                {
                    var active=Payload.ReadConfig(runConfig,MHz);
                    uint intervals=(uint)Math.Clamp(Status.Reads+Status.Writes-1,0,uint.MaxValue);
                    WriteUInt32LittleEndian(response,runTiming[5]);
                    uint max=runTiming[5];
                    if(active.Algorithms.Contains("Retention")){max+=(uint)(active.RetentionMs*MHz*1000);response[20]=1;}
                    WriteUInt32LittleEndian(response.AsSpan(4),max);
                    WriteUInt32LittleEndian(response.AsSpan(48),max);
                    WriteUInt32LittleEndian(response.AsSpan(8),intervals);
                    WriteUInt64LittleEndian(response.AsSpan(12),(ulong)intervals*runTiming[5]+max-runTiming[5]);
                    for(int i=0;i<16;i++)
                    {
                        int value=i<5?15-run.LastExpected:run.LastActual;
                        response[32+i/2]|=(byte)(value<<(i%2*4));
                    }
                    WriteUInt32LittleEndian(response.AsSpan(40),(uint)(0x100000|run.LastRead<<4|run.LastExpected));
                }
                return response;
            case 0x26:return [..(runConfig??rawConfig),..(runTiming??timing)];
            case 0x25:return new byte[8];
            case PING: return p;
            case SET_CONFIG:
                config=Payload.ReadConfig(p,MHz); rawConfig=p; return [];
            case GET_CONFIG:return rawConfig;
            case SET_TIMINGS: timing=p; return [];
            case GET_TIMINGS:return timing;
            case VALIDATE_CONFIG: Check(); return [];
            case SET_TRIGGER:
                if (p[0]>=Tester.Triggers.Length || p[1]==0) throw new DeviceException(4);
                trigger=p; return [];
            case SET_LED:
                if (Status.Power) throw new DeviceException(1);
                if ((p[0]&0x78)!=0) throw new DeviceException(4);
                LedMask=p[0]; return [];
            case START_TEST:
                Check();
                runConfig=[..rawConfig];runTiming=[..timing];
                run=new Simulation(Custom??config,Scenario,++id,Fast,DemoSeconds);
                lastSequence=r.Sequence;expiry=0;
                Corrupt=Scenario==11;Disconnect=Scenario==10;
                return BitConverter.GetBytes(id);
            case STOP_TEST:
                if (run==null || !Status.Active) throw new DeviceException(2);
                run.Finish(DeviceState.Aborted);return [];
            case PAUSE_TEST:case RESUME_TEST:
                if (run==null) throw new DeviceException(2);
                run.Pause(r.Command==PAUSE_TEST);return [];
            case SET_POWER:
                if (p[0]>1) throw new DeviceException(4);
                run=null;
                idle=new(){State=p[0]==1?DeviceState.Ready:DeviceState.Off,Power=p[0]==1,Pll=true};
                expiry=idle.Power?Environment.TickCount64+10000:0;
                if (idle.Power) Array.Clear(memory);
                return [];
            case READ_CELL:case WRITE_CELL:
                if (!Status.Power || expiry==0) throw new DeviceException(2);
                int address=ReadUInt16LittleEndian(p);
                if (r.Command==READ_CELL) return [memory[address]];
                if (p[2]>15) throw new DeviceException(4);
                memory[address]=p[2];return [];
            case GET_STATUS:case GET_RESULTS:
                run?.Advance();
                return StatusBytes(Status);
            case GET_DQ_STATISTICS:
                response=new byte[32];
                for(int i=0;i<4;i++) WriteInt64LittleEndian(response.AsSpan(8*i),Status.Dq[i]);
                return response;
            case GET_ERROR_BITMAP:
                int offset=ReadUInt16LittleEndian(p);
                if ((offset&127)!=0) throw new DeviceException(4);
                response=new byte[64];
                for(int i=0;i<64;i++) response[i]=(byte)(Status.Masks[offset+2*i]|Status.Masks[offset+2*i+1]<<4);
                return response;
            case GET_ERROR_RECORDS:
                var e=p[0]==255?Status.Last:Status.Records.ElementAtOrDefault(p[0]);
                if(e==null) throw new DeviceException(4);
                response=new byte[24];
                WriteUInt32LittleEndian(response,e.RunId);WriteInt32LittleEndian(response.AsSpan(4),e.Pass);
                response[8]=Payload.Algorithm([e.Algorithm]);
                WriteUInt16LittleEndian(response.AsSpan(10),(ushort)e.Address);
                response[12]=(byte)e.Expected; response[13]=(byte)e.Actual;
                response[14]=(byte)e.Mask;response[15]=(byte)e.SampleTicks;
                WriteInt64LittleEndian(response.AsSpan(16),(long)(e.Seconds*MHz*1e6));
                return response;
            case START_TIMING_SWEEP:case START_RETENTION_SWEEP: throw new DeviceException(7);
            default: throw new DeviceException(3);
        }
        void Check()
        {
            config.Timing.LoadSchedule(timing);
            if(config.Timing.Validate().Length>0) throw new DeviceException(5);
            Payload.Validate(config);
        }
    }
    static byte[] StatusBytes(Snapshot s)
    {
        var b=new byte[64];
        b[0]=(byte)s.State;
        if(s.Algorithm.Length>0) b[1]=Payload.Algorithm([s.Algorithm]);
        b[3]=(byte)(s.Power?1:0); WriteUInt32LittleEndian(b.AsSpan(4),s.RunId);
        WriteInt32LittleEndian(b.AsSpan(8),s.Pass); WriteUInt16LittleEndian(b.AsSpan(12),(ushort)s.Address);
        b[14]=(byte)((s.Suboperation<<4)|(s.Reverse?64:0)|(s.Finished?128:0));
        b[15]=(byte)((s.Pll?1:0)|((int)s.Presence<<1));
        WriteInt64LittleEndian(b.AsSpan(16),s.Reads);WriteInt64LittleEndian(b.AsSpan(24),s.Writes);
        WriteInt64LittleEndian(b.AsSpan(32),s.Errors);WriteInt64LittleEndian(b.AsSpan(40),s.Bits);
        WriteInt32LittleEndian(b.AsSpan(48),s.Unique); WriteUInt32LittleEndian(b.AsSpan(52),(uint)s.Dropped);
        WriteUInt32LittleEndian(b.AsSpan(56),(uint)s.Refreshes);WriteUInt32LittleEndian(b.AsSpan(60),(uint)s.Missed);
        return b;
    }
}

internal sealed class DemoLink(DemoBoard board) : ITransport
{
    readonly FrameParser parser=new();
    readonly Channel<byte[]> output=Channel.CreateUnbounded<byte[]>();
    public ValueTask WriteAsync(byte[] bytes,CancellationToken token) => new(Task.Run(()=>
    {
        parser.Feed(bytes,r=>
        {
            var answer=board.Execute(r);
            if (r.Command==GET_STATUS && board.Disconnect && board.Status.Progress>=15)
            { board.Disconnect=false;throw new IOException("DEMO · utrata połączenia"); }
            if (answer.Type==2 && r.Command==START_TEST)
                output.Writer.TryWrite(Dtp.Encode(new(3,2,0,answer.Payload)));
            byte[] data=Dtp.Encode(answer);
            if (board.Corrupt && r.Command==GET_STATUS)
            {
                data[^2]=data[^2]==1?(byte)2:(byte)1;
                board.Corrupt=false;
            }
            output.Writer.TryWrite(data);
        });
    },token));
    public async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token)
    {
        var message=await output.Reader.ReadAsync(token);
        message.CopyTo(buffer);
        return message.Length;
    }
    public ValueTask DisposeAsync() { output.Writer.TryComplete();return ValueTask.CompletedTask; }
}
