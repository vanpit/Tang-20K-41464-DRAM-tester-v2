using static System.Buffers.Binary.BinaryPrimitives;
using System.IO.Ports;
using System.Diagnostics;

namespace DramTester.Core;

public record Frame(byte Type, byte Command, ushort Sequence, byte[] Payload, byte Flags = 0);

public static class Dtp
{
    public const int Limit = 1024;
    public const int MaxWire = 1040;
    public static ushort Crc(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 65535;
        foreach (byte value in bytes)
        {
            crc ^= (ushort)(value << 8);
            for (int i = 0; i < 8; i++)
                crc = (ushort)((crc << 1) ^ ((crc & 32768) != 0 ? 0x1021 : 0));
        }
        return crc;
    }
    public static byte[] Cobs(ReadOnlySpan<byte> raw)
    {
        byte[] wire = new byte[raw.Length + raw.Length / 254 + 2];
        int start = 0, n = 1;
        foreach (byte b in raw)
        {
            if (b != 0) wire[n++] = b;
            if (b == 0 || n - start == 255)
            {
                wire[start] = (byte)(n - start);
                start = n++;
            }
        }
        wire[start] = (byte)(n - start);
        return wire[..n];
    }
    public static byte[] Uncobs(ReadOnlySpan<byte> src)
    {
        if (src.IsEmpty || src.Contains((byte)0)) throw new InvalidDataException("COBS");
        byte[] raw = new byte[src.Length];
        int n = 0;
        while (!src.IsEmpty)
        {
            int code = src[0];
            if (code > src.Length) throw new InvalidDataException("COBS");
            src[1..code].CopyTo(raw.AsSpan(n));
            src = src[code..];
            n += code - 1;
            if (code != 255 && !src.IsEmpty) raw[n++] = 0;
        }
        return raw[..n];
    }
    public static byte[] Encode(Frame frame)
    {
        if (frame.Payload.Length > Limit) throw new ArgumentOutOfRangeException(nameof(frame));
        Span<byte> data = stackalloc byte[10 + frame.Payload.Length];
        data[0] = 1; data[1] = frame.Type; data[2] = frame.Command; data[3] = frame.Flags;
        WriteUInt16LittleEndian(data[4..], frame.Sequence);
        WriteUInt16LittleEndian(data[6..], (ushort)frame.Payload.Length);
        frame.Payload.CopyTo(data[8..]);
        WriteUInt16LittleEndian(data[^2..], Crc(data[..^2]));
        return [.. Cobs(data), 0];
    }
    public static Frame Decode(ReadOnlySpan<byte> wire)
    {
        if (wire.Length is < 2 or > MaxWire || wire[^1] != 0) throw new InvalidDataException("Długość ramki");
        ReadOnlySpan<byte> raw = Uncobs(wire[..^1]);
        if (raw.Length is < 10 or > Limit + 10 || ReadUInt16LittleEndian(raw[6..]) != raw.Length - 10)
            throw new InvalidDataException("Długość danych");
        if (Crc(raw[..^2]) != ReadUInt16LittleEndian(raw[^2..])) throw new InvalidDataException("CRC");
        if (raw[0] != 1 || raw[1] is < 1 or > 4 || raw[3] != 0) throw new InvalidDataException("Nagłówek DTP");
        return new(raw[1], raw[2], ReadUInt16LittleEndian(raw[4..]), raw[8..^2].ToArray(), raw[3]);
    }
}

public sealed class FrameParser
{
    readonly byte[] buffer = new byte[Dtp.MaxWire];
    int length;
    bool discard;
    public int CrcErrors { get; private set; }
    public int Invalid { get; private set; }
    public void Reset() { length = 0; discard = false; }
    public void Feed(ReadOnlySpan<byte> bytes, Action<Frame> accepted)
    {
        foreach (byte value in bytes)
        {
            if (discard) { discard = value != 0; continue; }
            if (value == 0 && length == 0) continue;
            buffer[length++] = value;
            if (value == 0)
            {
                Frame frame;
                int size = length;
                length = 0;
                try { frame = Dtp.Decode(buffer.AsSpan(0, size)); }
                catch (InvalidDataException ex)
                {
                    if (ex.Message == "CRC") CrcErrors++; else Invalid++;
                    continue;
                }
                accepted(frame);
            }
            else if (length == buffer.Length) { Invalid++; discard = true; length = 0; }
        }
    }
}

public interface ITransport : IAsyncDisposable
{
    ValueTask WriteAsync(byte[] bytes, CancellationToken token);
    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token);
}

internal sealed class SerialLink : ITransport
{
    readonly SerialPort port;
    public SerialLink(string name, int baud)
    {
        port = new(name, baud, Parity.None, 8, StopBits.One) { Handshake = Handshake.None, ReadTimeout = 100, WriteTimeout = 500 };
        try { port.Open(); }
        catch { port.Dispose(); throw; }
    }
    public ValueTask WriteAsync(byte[] bytes, CancellationToken token) =>
        new(Task.Run(() => port.Write(bytes, 0, bytes.Length), token));
    // Windows SerialStream.ReadAsync may ignore cancellation. Bound each blocking read instead.
    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token) =>
        new(Task.Run(() =>
        {
            var temp = new byte[buffer.Length];
            while (true)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    int n = port.Read(temp, 0, temp.Length);
                    temp.AsMemory(0, n).CopyTo(buffer);
                    return n;
                }
                catch (TimeoutException) { }
            }
        }, token));
    public ValueTask DisposeAsync() => new(Task.Run(port.Dispose));
}

public sealed class DeviceException(byte code) : Exception(code switch
{
    1 => "Urządzenie zajęte", 2 => "Niewłaściwy stan", 3 => "Nieznana komenda",
    4 => "Niepoprawny parametr", 5 => "Niedozwolony timing", 6 => "Wersja protokołu",
    7 => "Funkcja niedostępna", 8 => "CRC", 9 => "Przepełnienie bufora", _ => "Błąd urządzenia"
})
{
    public byte Code { get; } = code;
}

public sealed class Client(ITransport link) : IAsyncDisposable
{
    readonly SemaphoreSlim gate = new(1,1);
    readonly CancellationTokenSource stop = new();
    readonly byte[] buffer = new byte[2048];
    ushort sequence = (ushort)Random.Shared.Next(1, 65535);
    public FrameParser Parser { get; } = new();
    public long Tx { get; private set; }
    public long Rx { get; private set; }
    public int TimeoutMs { get; init; } = 800;
    public event Action<Frame>? Event;
    public async Task<byte[]> RequestAsync(byte command, byte[]? payload = null, CancellationToken token = default)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, token);
        await gate.WaitAsync(lifetime.Token).ConfigureAwait(false);
        try
        {
            byte[] wire = Dtp.Encode(new(1, command, ++sequence, payload ?? []));
            for (int attempt = 0; attempt < 3; attempt++)
            {
                using var expiry = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                expiry.CancelAfter(TimeoutMs);
                try
                {
                    await link.WriteAsync(wire, expiry.Token).ConfigureAwait(false);
                    Tx++;
                    Frame? answer = null;
                    while (answer == null)
                    {
                        int n = await link.ReadAsync(buffer, expiry.Token).ConfigureAwait(false);
                        if (n == 0) throw new EndOfStreamException("Rozłączono transport");
                        Parser.Feed(buffer.AsSpan(0,n), f =>
                        {
                            Rx++;
                            if (f.Type == 3) Event?.Invoke(f);
                            else if (f.Sequence == sequence && f.Command == command && f.Type is 2 or 4) answer = f;
                        });
                    }
                    if (answer.Type == 4) throw new DeviceException(answer.Payload.FirstOrDefault());
                    return answer.Payload;
                }
                catch (OperationCanceledException) when (!lifetime.IsCancellationRequested) { Parser.Reset(); }
            }
            throw new TimeoutException("Brak odpowiedzi DTP po 3 próbach");
        }
        finally { gate.Release(); }
    }
    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        await gate.WaitAsync().ConfigureAwait(false);
        try { await link.DisposeAsync().ConfigureAwait(false); }
        finally { gate.Release(); stop.Dispose(); }
    }
}
