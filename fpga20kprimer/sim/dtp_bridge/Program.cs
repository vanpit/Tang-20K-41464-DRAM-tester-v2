// No serial port or simulator: encode requests with production code, then decode
// the actual bytes observed on simulated TX by the independent SV testbench.
using DramTester.Core;
using static System.Buffers.Binary.BinaryPrimitives;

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
        new(1,Commands.GET_STATUS,5,[])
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
            Commands.START_TEST => b.Length==4 && ReadUInt32LittleEndian(b)==1,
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
