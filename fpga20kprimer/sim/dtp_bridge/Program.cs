// No serial port or simulator: encode requests with production code, then decode
// the actual bytes observed on simulated TX by the independent SV testbench.
using DramTester.Core;
using static System.Buffers.Binary.BinaryPrimitives;

if (args is ["vectors"])
{
    // Use the real DEMO execution, not a second hand-written pattern table.
    for(int id=0;id<=17;id++)
    foreach(bool column in new[]{false,true})
    {
        var c=new TestConfig{Start=column?0xFC97:0x00FD,End=column?0xFF97:0x0102,
            Column=column?0x97:-1,Reverse=column && id!=15,Runs=2,RetentionMs=1,
            DqMask=0xB,Seed=0xB731,Timing=TimingProfile.Create(TimingProfile.Speeds[id%4])};
        if(id is 0 or 16 or 17)c.SelectSuite(Payload.Name(id));
        else c.Algorithms=[Payload.Name(id)];
        List<string> ops=[];
        var sim=new Simulation(c,0,1,true){
            ObserveOperation=(pass,alg,phase,sub,address,write,datum,down)=>
                ops.Add($"{pass} {alg} {phase} {sub} {address} {(write?1:0)} {datum} {(down?1:0)}")
        };
        sim.Advance();
        if(sim.State.State!=DeviceState.Pass)throw new InvalidDataException($"DEMO {id}");
        Console.WriteLine($"{Convert.ToHexString(Payload.Config(c).Reverse().ToArray())} {ReadUInt64LittleEndian(c.Timing.Schedule()):X16} {ops.Count}");
        foreach(var op in ops)Console.WriteLine(op);
    }
    return;
}

if (args is ["top", var mode, var mhzText])
{
    int mhz = int.Parse(mhzText);
    byte[] config = new byte[32];
    config[2] = 15; config[3] = 3; config[6] = 15; config[10] = 1;
    config[16] = 4;
    WriteUInt16LittleEndian(config.AsSpan(18), (ushort)(360 * (mhz/27)));
    config[20] = 255; config[21] = 8; config[22] = 250; config[24] = 200;
    WriteUInt16LittleEndian(config.AsSpan(26), 4000);
    config[28] = 15;
    Frame[] frames = [
        new(1,Commands.HELLO,1,[]),
        new(1,Commands.PING,2,[0,0x55,0xaa,0]),
        new(1,5,3,BitConverter.GetBytes(123UL)),
        new(1,6,3,[..BitConverter.GetBytes(123UL),1,0,0,0,Commands.SET_CONFIG,..config]),
        new(1,6,4,[..BitConverter.GetBytes(123UL),2,0,0,0,Commands.START_TEST]),
        new(1,6,4,[..BitConverter.GetBytes(123UL),2,0,0,0,Commands.START_TEST]),
        new(1,Commands.GET_STATUS,5,[]),
        new(1,0x27,6,[])
    ];
    if (mode=="encode")
    {
        foreach (var f in frames) Console.WriteLine(Convert.ToHexString(Dtp.Encode(f)));
        return;
    }
    int index=0, events=0;
    while (Console.ReadLine() is { } line)
    {
        var f = Dtp.Decode(Convert.FromHexString(line));
        if (f.Type==3)
        {
            if (f.Payload.Length!=4 || ReadUInt32LittleEndian(f.Payload)!=1)
                throw new InvalidDataException("Event Run ID");
            events++;
            continue;
        }
        var req = frames[index++];
        if (f.Type!=2 || f.Command!=req.Command || f.Sequence!=req.Sequence)
            throw new InvalidDataException($"Response {index}: {f}");
        byte[] b=f.Payload;
        bool ok=f.Command switch
        {
            Commands.HELLO => b.Length==16 && b.AsSpan(0,4).SequenceEqual("DTP1"u8)
                && ReadUInt16LittleEndian(b.AsSpan(4))==mhz,
            Commands.PING => b.SequenceEqual(req.Payload),
            5 => b.SequenceEqual(req.Payload),
            6 => b.AsSpan(0,12).SequenceEqual(req.Payload.AsSpan(0,12)) && b[12]==0 && (index==4 ? b.Length==13 : b.Length==17 && ReadUInt32LittleEndian(b.AsSpan(13))==1),
            0x27 => b.Length==52 && ReadUInt32LittleEndian(b.AsSpan(24))==1 &&
                ReadUInt32LittleEndian(b)==ReadUInt32LittleEndian(b.AsSpan(4)) &&
                ReadUInt32LittleEndian(b.AsSpan(8))>=335 && (b[42]&16)!=0,
            Commands.GET_STATUS => b.Length==64 && b[0]==7 && b[3]==0 && ReadUInt32LittleEndian(b.AsSpan(4))==1
                && ReadUInt64LittleEndian(b.AsSpan(16))==160 && ReadUInt64LittleEndian(b.AsSpan(24))==176
                && ReadUInt64LittleEndian(b.AsSpan(32))==0,
            _ => false
        };
        if (!ok) throw new InvalidDataException($"Response {index}: {line}");
    }
    if (index!=frames.Length || events==0) throw new InvalidDataException("No events or responses");
    Console.WriteLine($"DTP .NET -> RTL top -> socket -> .NET: {index} replies, {events} events OK");
    return;
}

byte[] pattern = Enumerable.Range(0, 64).Select(i => (byte)(i * 13)).ToArray();
Frame[] requests = [
    new(1, 4, 65535, pattern),
    new(1, 32, 0, []),
    new(1, 32, 0, []),
    new(1, 250, 1, []),
    new(1, 4, 2, new byte[1024])
];
if (args is ["encode"])
{
    foreach (var frame in requests)
        Console.WriteLine(Convert.ToHexString(Dtp.Encode(frame)));
    return;
}

byte[][] bodies = [pattern, [1,0,0,0], [1,0,0,0], [3], [4]];
foreach (var (index, request) in requests.Index())
{
    var line = Console.ReadLine() ?? throw new EndOfStreamException();
    Frame answer = Dtp.Decode(Convert.FromHexString(line));
    if (answer.Sequence != request.Sequence || answer.Command != request.Command ||
        answer.Type != (index < 3 ? 2 : 4) || !answer.Payload.SequenceEqual(bodies[index]))
        throw new InvalidDataException($"Mismatch on request {index}");
}
if (Console.ReadLine() != null) throw new InvalidDataException("Unexpected peripheral response");
Console.WriteLine($"DTP .NET -> RTL UART -> .NET: {requests.Length} round trips OK");
