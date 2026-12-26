using static DramTester.Core.Commands;
using static System.Buffers.Binary.BinaryPrimitives;
using System.IO.Ports;

namespace DramTester.Core;

public sealed partial class Tester : IAsyncDisposable
{
    public static readonly string[] Scenarios=["Sprawna pamięć","Uszkodzony adres","DQ2 stuck-at-0","Uszkodzony wiersz",
        "Uszkodzona kolumna","Błędy sporadyczne","Alias adresu","Zbyt wolna pamięć","Słaba retencja","Masowe błędy",
        "Utrata połączenia","Błąd CRC","Przepełnienie FIFO","Utrata PLL","Magistrala • stałe F","Magistrala • stałe 0","Magistrala • resztkowa","Poprzednie dane • Sample < 90 ns"];
    public static readonly string[] Triggers=["OFF","EVERY_OPERATION","READ","WRITE","REFRESH","RAS_ASSERT","CAS_ASSERT",
        "DATA_SAMPLE","ERROR","FIRST_ERROR","MATCH_ADDRESS","MATCH_ROW","MATCH_COLUMN","TEST_START","PHASE_START"];
    public static string[] Ports() => SerialPort.GetPortNames().Order().ToArray();
    public bool Demo { get; }
    public bool Fast { get; set; }
    internal double DemoSeconds { get; set; }=11;
    public bool Connected => client!=null;
    public Snapshot Status { get; private set; }=new();
    public TestConfig Config { get; private set; }=new();
    public int Scenario { get; set; }=5;
    public long LastSessionId { get; private set; }
    public bool Downloading { get; private set; }
    public HistoryStore History { get; }
    public string Firmware { get; private set; }="—";
    public string Build { get; private set; }="—";
    public double MHz { get; private set; }=189;
    public int CrcErrors => crc+(client?.Parser.CrcErrors??0);
    public int FramingErrors => framing+(client?.Parser.Invalid??0);
    public long Tx=>client?.Tx??0;
    public long Rx=>client?.Rx??0;
    public uint Capabilities { get; private set; }
    public byte LedMask { get; private set; }
    public Session Current => new(started,Demo,Config,Status,Firmware,Build,MHz,"2.2.0",activeScenario);
    readonly DemoBoard? board;
    readonly ITransport? testLink;
    readonly SemaphoreSlim operations=new(1,1);
    Client? client;
    DateTimeOffset started;
    int activeScenario,crc,framing;
    uint? pending;
    int bitmapBlock;
    long total;
    bool sweeping;
    int[]? columnPlan;
    int columnIndex,algorithmIndex,batchPass;
    TestConfig? batch;
    Snapshot? aggregate;
    uint? batchFinal;
    string? endpoint;
    public Tester(bool demo,string? storageFolder=null)
    {
        Demo=demo; History=new(demo,storageFolder);
        if (demo) board=new();
    }
    // Test the entire hardware path with a byte-level loopback and an isolated database.
    internal Tester(ITransport testLink,string storageFolder):this(false,storageFolder) => this.testLink=testLink;
    async Task Exclusive(Func<Task> work)
    {
        await operations.WaitAsync().ConfigureAwait(false);
        try { await work().ConfigureAwait(false); }
        catch (Exception ex) when(ex is IOException or TimeoutException)
        {
            await Close().ConfigureAwait(false);
            throw;
        }
        finally { operations.Release(); }
    }
    byte[] session=[];
    uint token;
    async Task<byte[]> Ask(byte cmd,byte[]? payload=null,int? size=null)
    {
        var c=client??throw new InvalidOperationException("Brak połączenia");
        byte[] data;
        if(cmd is SET_CONFIG or SET_TIMINGS or VALIDATE_CONFIG or START_TEST or STOP_TEST or PAUSE_TEST or RESUME_TEST or SET_POWER or WRITE_CELL or SET_TRIGGER or SET_LED)
        {
            byte[] key=[..session,..BitConverter.GetBytes(checked(++token))];
            var reply=await c.RequestAsync(6,[..key,cmd,..payload??[]]).ConfigureAwait(false);
            if(reply.Length<13 || !reply.AsSpan(0,12).SequenceEqual(key)) throw new IOException("Nieaktualna sesja DTP");
            if(reply[12]!=0) throw new DeviceException(reply[12]);
            data=reply[13..];
        }
        else data=await c.RequestAsync(cmd,payload).ConfigureAwait(false);
        if (size!=null && data.Length!=size) throw new InvalidDataException($"DTP: oczekiwano {size} B");
        return data;
    }
    public Task ConnectAsync(string port="DEMO",int baud=115200) => Exclusive(async () =>
    {
        if (client!=null) throw new InvalidOperationException("Połączenie jest już aktywne");
        if (!Demo && (string.IsNullOrWhiteSpace(port)||port=="DEMO"||baud!=115200))
            throw new ArgumentException("Wybierz konkretny port COM i 115200 baud");
        if (endpoint!=port) { pending=null;batchFinal=null;aggregate=null;started=default; }
        endpoint=port;
        client=new(testLink??(Demo?new DemoLink(board!):await Task.Run(()=>new SerialLink(port,baud))));
        try
        {
            var info=await Ask(HELLO,null,16);
            if (!info.AsSpan(0,4).SequenceEqual("DTP1"u8)) throw new InvalidDataException("Nieznany identyfikator urządzenia");
            MHz=ReadUInt16LittleEndian(info.AsSpan(4));
            if (MHz is < 1 or > 400) throw new InvalidDataException("Nieznana częstotliwość");
            Firmware=info[6]==16?"v2.1.0":$"v{info[7]}.0.{info[6]}"; Build=ReadUInt32LittleEndian(info.AsSpan(8)).ToString();
            crc=ReadUInt16LittleEndian(info.AsSpan(12)); framing=ReadUInt16LittleEndian(info.AsSpan(14));
            Capabilities=ReadUInt32LittleEndian(await Ask(GET_CAPABILITIES,null,4));
            if((Capabilities&0x40000)==0)throw new InvalidDataException("Wymagany DTP 1.1 z kontrolą sesji");
            session=Guid.NewGuid().ToByteArray()[..8];token=0;
            if(!(await Ask(5,session,8)).SequenceEqual(session))throw new IOException("Sesja DTP");
            if (!Demo)
            {
                var previous=Config;
                Config=await ReadConfig();
                if(pending!=null) Config=Config with {Manufacturer=previous.Manufacturer, Marking=previous.Marking,
                    Identifier=previous.Identifier,DateCode=previous.DateCode,Comment=previous.Comment};
                total=Operations(Config);
            }
            await Poll();
        }
        catch { await Close(); throw; }
    });
    async Task Close()
    {
        var old=client; client=null;
        if (old!=null) await old.DisposeAsync();
        Status=new(){Message="Rozłączono"};
        batch=null;aggregate=null;batchFinal=null;
    }
    public Task DisconnectAsync()=>Exclusive(Close);
    public ValueTask DisposeAsync()=>new(DisconnectAsync());
    public Task PingAsync()=>Exclusive(async ()=>
    {
        var nonce=Guid.NewGuid().ToByteArray();
        if (!(await Ask(PING,nonce)).SequenceEqual(nonce)) throw new InvalidDataException("PING bez zgodnego echa");
    });
    public Task TriggerAsync(int mode,int width,int address)=>Exclusive(async ()=>
    {
        if (mode<0||mode>=Triggers.Length||width is <1 or >255||address is <0 or >65535) throw new ArgumentOutOfRangeException(nameof(mode));
        await Ask(SET_TRIGGER,[(byte)mode,(byte)width,..Payload.Word(address)],0);
    });
    public Task LedAsync(bool manual,bool ready,bool pass,bool fail)=>Exclusive(async ()=>
    {
        byte mask=manual?(byte)(0x80 | (ready?1:0) | (pass?2:0) | (fail?4:0)):(byte)0;
        await Ask(SET_LED,[mask],0);
        LedMask=mask;
    });
    public Task PowerAsync(bool on)=>Exclusive(async ()=>
    {
        if (Status.Active) throw new InvalidOperationException("Najpierw zatrzymaj test");
        await Ask(SET_POWER,[(byte)(on?1:0)],0);
        for(int i=0;i<30;i++)
        {
            await Poll();
            if(on?Status.State==DeviceState.Ready:!Status.Power) return;
            await Task.Delay(20);
        }
        throw new TimeoutException("Brak potwierdzenia stanu DUT");
    });
    public Task WriteAsync(int address,int value)=>Exclusive(async ()=>
    {
        if(address is <0 or >65535 || value is <0 or >15) throw new ArgumentOutOfRangeException(nameof(value));
        await Ask(WRITE_CELL,[..Payload.Word(address),(byte)value],0);
    });
    public async Task<byte> ReadAsync(int address)
    {
        if (address is <0 or >65535) throw new ArgumentOutOfRangeException(nameof(address));
        byte result=0;
        await Exclusive(async ()=>result=(await Ask(READ_CELL,Payload.Word(address),1))[0]);
        return result;
    }
    async Task<TestConfig> ReadConfig()
    {
        var c=Payload.ReadConfig(await Ask(GET_CONFIG,null,32),MHz);
        c.Timing.LoadSchedule(await Ask(GET_TIMINGS,null,8));
        return c;
    }
    public async Task<TimingProfile> ReadTimingAsync()
    {
        TestConfig? c=null;
        await Exclusive(async ()=>c=await ReadConfig());
        return c!.Timing;
    }
    public Task ApplyAsync(TestConfig c)=>Exclusive(()=>Apply(Payload.Copy(c)));
    async Task Apply(TestConfig c)
    {
        if (Status.Active) throw new InvalidOperationException("Test jest aktywny");
        if(c.Timing.Falling&&!Ddr)throw new NotSupportedException("Brak DDR");
        if (c.Timing.MHz!=MHz) throw new ArgumentException($"Wymagany profil {MHz:g} MHz");
        Payload.Validate(c);
        if (!Demo && Rectangle(c)) throw new NotSupportedException("Prostokąt wymaga sekwencji testów z PC");
        TestConfig wire=c;
        if (board!=null)
        {
            board.Custom=c;
            try { Payload.Algorithm(c.Algorithms); }
            catch(NotSupportedException) { wire=c with { Algorithms=[c.Algorithms[0]] }; }
        }
        await Ask(SET_CONFIG,Payload.Config(wire),0);
        await Ask(SET_TIMINGS,c.Timing.Schedule(),0);
        await Ask(VALIDATE_CONFIG,null,0);
        Config=c;
    }
    static bool Rectangle(TestConfig c)=>c.Column<0 && (c.MinColumn!=0||c.MaxColumn!=255);
    public Task StartAsync(TestConfig config,CancellationToken cancel=default)=>Exclusive(async ()=>
    {
        cancel.ThrowIfCancellationRequested();
        var c=Payload.Copy(config);
        if (Status.Active) throw new InvalidOperationException("Test jest aktywny");
        Payload.Validate(c);
        batch=null;aggregate=null;batchFinal=null;
        if (!Demo)
        {
            bool native=!Rectangle(c);
            try { Payload.Algorithm(c.Algorithms); }
            catch(NotSupportedException) { native=false; }
            if (!native)
            {
                batch=c;
                columnPlan=Rectangle(c)?Enumerable.Range(c.MinColumn,c.MaxColumn-c.MinColumn+1).ToArray():[c.Column];
                columnIndex=algorithmIndex=batchPass=0;
                aggregate=new(){Complete=true};
                await StartBatchPart();
                return;
            }
        }
        await StartOne(c,cancel:cancel);
    });
    async Task StartBatchPart()
    {
        var c=batch!;
        int col=columnPlan![columnIndex];
        int first=c.Start, last=c.End;
        if (Rectangle(c))
        {
            first=(first&0xff00)|col; last=(last&0xff00)|col;
            if(first<c.Start) first+=256;
            if(last>c.End) last-=256;
            if(last<first) throw new ArgumentException("Pusty przekrój kolumny");
        }
        int remaining=c.ErrorLimit>0 ? (int)Math.Max(1,c.ErrorLimit-aggregate!.Errors) : 0;
        await StartOne(c with { Algorithms=[c.Algorithms[algorithmIndex]],Column=col,Start=first,End=last,
            Continuous=false,Runs=1,Suite="CUSTOM",ErrorLimit=remaining },false);
    }
    async Task StartOne(TestConfig c,bool pollImmediately=true,CancellationToken cancel=default)
    {
        await Apply(c);
        if(board!=null)
        {
            if ((uint)Scenario>=Scenarios.Length) throw new ArgumentOutOfRangeException(nameof(Scenario));
            board.DemoSeconds=DemoSeconds;board.Scenario=Scenario;board.Fast=sweeping || Fast;
        }
        activeScenario=Demo?Scenario:-1;
        started=DateTimeOffset.Now;
        cancel.ThrowIfCancellationRequested();
        pending=ReadUInt32LittleEndian(await Ask(START_TEST,null,4));
        total=Operations(c);
        bitmapBlock=0;
        Status=new(){State=DeviceState.Initializing,RunId=pending.Value,Pll=true,Pass=1,Algorithm=c.Algorithms[0]};
        if(pollImmediately) await Poll();
    }
    static long Operations(TestConfig c)
    {
        long size=c.Column<0 ? c.End-c.Start+1 : (c.End>>8)-(c.Start>>8)+1;
        return Simulation.Plan(c).Sum(p=>(p.Length==0?size:p.Length)*p.Operations)*(c.Continuous?1:c.Runs);
    }
    public Task PauseAsync()=>Control(PAUSE_TEST);
    public Task ResumeAsync()=>Control(RESUME_TEST);
    public Task StopAsync()=>Control(STOP_TEST);
    Task Control(byte cmd)=>Exclusive(async ()=>
    {
        if(cmd==STOP_TEST) batch=null;
        await Ask(cmd,null,0);
        await Poll();
    });
    public Task PollAsync()=>Exclusive(Poll);
    async Task Poll()
    {
        var data=await Ask(GET_STATUS,null,64);
        uint id=ReadUInt32LittleEndian(data.AsSpan(4));
        if(pending.HasValue&&pending!=id && data[0]==(byte)DeviceState.Pass)
            throw new InvalidDataException("PASS obcego Run ID");
        var s=id==Status.RunId?Status with {}:new Snapshot();
        Payload.Status(data,s);
        if (pending!=id && (s.Active && s.State!=DeviceState.Initializing || id!=Status.RunId && s.State is DeviceState.Pass or DeviceState.Fail or DeviceState.Aborted))
        {
            var active=await Ask(0x26,null,40);
            Config=Payload.ReadConfig(active[..32],MHz);
            Config.Timing.LoadSchedule(active[32..]);
            started=DateTimeOffset.Now;
            total=Operations(Config);pending=id;batch=null;aggregate=null;batchFinal=null;
            s.Message="Dołączono do testu • czas od połączenia";
        }
        bool terminal=s.State is DeviceState.Pass or DeviceState.Fail or DeviceState.Aborted or DeviceState.Fault;
        if(terminal && batchFinal==id && aggregate!=null) return;
        bool save=terminal && pending==id;
        if(board!=null)
        {
            var live=board.Status;
            // Each batch is finished before copying. The UI never reads the mutable simulation arrays.
            if (s.Active || save || id!=Status.RunId)
            {
                s=live with { Masks=[..live.Masks], Hits=[..live.Hits], Verified=[..live.Verified], Records=[..live.Records], Dq=[..live.Dq] };
                Payload.Status(data,s);
                s.Phase=live.Phase; s.Algorithm=live.Algorithm;s.MapComplete=true;
            }
            else { s.Phase=live.Phase; s.Algorithm=live.Algorithm;s.MapComplete=true; }
        }
        else if(s.Active||save||id!=Status.RunId && terminal)
        {
            if(terminal)
            {
                var results=await Ask(GET_RESULTS,null,64);
                if(results[0]!=(byte)s.State || ReadUInt32LittleEndian(results.AsSpan(4))!=id) throw new InvalidDataException("Zmiana Run ID przy odczycie wyników");
                Payload.Status(results,s);
            }
            if(started!=default) s.Seconds=(DateTimeOffset.Now-started).TotalSeconds;
            if(total>0) s.Progress=Math.Clamp(100*((double)s.Reads+s.Writes)/total,0,100);
            Downloading=terminal && s.Errors>0;
            try { await ReadDetails(s,terminal); } finally { Downloading=false; }
        }
        if(!terminal && (s.Active || board==null) || terminal && (id!=Status.RunId || save || s.State!=Status.State))
        {
            if(board==null)
            {
                var health=await Ask(0x25,null,8);
                s.PllLosses=ReadUInt32LittleEndian(health);s.Interrupted=(health[4]&8)!=0;
            }
            if(Streaming && terminal && s.State!=DeviceState.Fault && (save || id!=Status.RunId))
                DecodeMetrics(s,await Ask(0x27,null,MetricsBytes),Config.Timing,TraceAvailable);
            if(s.Active||terminal)Reconstruct(Config,s);
        }
        if(s.State==DeviceState.Pass && (!s.Complete || s.Errors>0 || s.Missed>0 || !s.MapComplete || !s.Pll || s.Power ||
            s.Presence!=(Config.SkipPresence?Presence.Unverified:Presence.Responding) || !s.Finished || s.Dq.Any(x=>x!=0) || s.Unique!=0 || s.Bits!=0))
        { s.State=DeviceState.Fault; s.Message="Niespójny status PASS";s.Complete=false; }
        Status=s;
        if(save)
        {
            LastSessionId=await History.SaveAsync(Current);
            pending=null;
            if (batch is {} b && s.State is DeviceState.Pass or DeviceState.Fail)
            {
                Accumulate(s);
                if (b.ErrorLimit>0 && aggregate!.Errors>=b.ErrorLimit) { FinishBatch(b);return; }
                if (++columnIndex>=columnPlan!.Length)
                {
                    columnIndex=0;
                    if (++algorithmIndex>=b.Algorithms.Length)
                    {
                        algorithmIndex=0;
                        if (++batchPass>=b.Runs && !b.Continuous) { FinishBatch(b);return; }
                    }
                }
                await StartBatchPart();
            }
        }
    }
    void Accumulate(Snapshot part)
    {
        var a=aggregate!;
        a.Complete&=part.Complete; a.Presence=(Presence)Math.Max((int)a.Presence,(int)part.Presence);
        a.Bits+=part.Bits; a.Errors+=part.Errors; a.Writes+=part.Writes; a.Reads+=part.Reads;
        a.Refreshes+=part.Refreshes; a.Missed+=part.Missed;
        a.Seconds+=part.Seconds; a.Dropped+=part.Dropped; a.First??=part.First;
        if(part.Last!=null)a.Last=part.Last;
        a.RunId=part.RunId; a.Pll=part.Pll;a.Pass=batchPass+1;
        for(int i=0;i<4;i++)a.Dq[i]+=part.Dq[i];
        foreach(var e in part.Records) { if(a.Records.Count<1024)a.Records.Add(e);else a.Dropped++; }
        for(int i=0;i<a.Masks.Length;i++)
        {
            if(a.Masks[i]==0 && part.Masks[i]!=0)a.Unique++;
            a.Masks[i]|=part.Masks[i];
            a.Written[i]|=part.Written[i];a.Verified[i]|=part.Verified[i];
            a.Hits[i]=(byte)Math.Min(255,a.Hits[i]+part.Hits[i]);
        }
    }
    void FinishBatch(TestConfig c)
    {
        var s=aggregate!;
        s.State=s.Errors>0 || s.Presence>Presence.Responding?DeviceState.Fail:DeviceState.Pass;
        s.MapComplete=s.Masks.Count(b=>b!=0)==s.Unique;
        s.Algorithm="CUSTOM";s.Phase="Seria PC";s.Message="Suma serii PC; osobne Run ID w historii";
        if(s.Complete){s.Progress=100;s.Completed=[..s.Verified];}
        started=DateTimeOffset.Now-TimeSpan.FromSeconds(s.Seconds);
        Config=c;Status=s;batchFinal=s.RunId;batch=null;
    }
    async Task ReadDetails(Snapshot s,bool terminal)
    {
        var dq=await Ask(GET_DQ_STATISTICS,null,32);
        s.Dq=Enumerable.Range(0,4).Select(i=>Payload.Count(dq.AsSpan(i*8))).ToArray();
        if(s.Errors>0)
        {
            int target=(int)Math.Min(32,Math.Max(0,s.Errors-s.Dropped));
            if(!terminal) target=Math.Min(target,s.Records.Count+2);
            s.Records=[..s.Records];
            for(int i=s.Records.Count;i<target;i++)
            {
                var e=await Record((byte)i);
                s.First??=e;s.Records.Add(e);
                s.Hits[e.Address]++;s.Masks[e.Address]|=(byte)e.Mask;
            }
            s.Last=await Record(255);
            for (int i=0;i<(terminal?512:1);i++)
            {
                int offset=bitmapBlock++%512*128;
                var packed=await Ask(GET_ERROR_BITMAP,Payload.Word(offset),64);
                Payload.UnpackBitmap(packed,s.Masks.AsSpan(offset));
            }
        }
        if(terminal)
        {
            var end=await Ask(GET_STATUS,null,64);
            if(end[0]!=(byte)s.State || ReadUInt32LittleEndian(end.AsSpan(4))!=s.RunId) throw new InvalidDataException("Zmiana Run ID podczas pobierania");
            s.MapComplete=s.Masks.Count(x=>x!=0)==s.Unique;
            for(int i=0;i<s.Masks.Length;i++) if(s.Masks[i]!=0 && s.Hits[i]==0)s.Hits[i]=1;
        }
        return;
        async Task<ErrorRecord> Record(byte index)
        {
            var e=Payload.Error(await Ask(GET_ERROR_RECORDS,[index],24),Config.Timing.Speed,MHz);
            if(e.RunId!=s.RunId) throw new InvalidDataException("Niezgodny Run ID rekordu");
            return e;
        }
    }
}
