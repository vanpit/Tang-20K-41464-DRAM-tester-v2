"""Protocol regression, no devices. Optional .NET/RTL codec interoperability round trip."""
from pathlib import Path
import json
import os
import shutil
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SRC = ROOT / "fpga20kprimer" / "src"
SIM = SRC.parent / "sim"
sys.path.insert(0, str(ROOT / "protocol"))
from generate import frame, COMMANDS

# Path changes are private to the test process.
iverilog = shutil.which("iverilog")
if not iverilog:
    raise SystemExit("Install Icarus or put OSS CAD Suite bin on PATH.")
bin_dir = Path(iverilog).resolve().parent
os.environ["PATH"] = os.pathsep.join([str(bin_dir), str(bin_dir.parent / "lib"), os.environ["PATH"]])


def run(directory, stimuli, div=12, top_mhz=None):
    (directory / "stimuli.txt").write_text(" ".join(map(str, stimuli))+"\n")
    if top_mhz:
        options = ["-s", "dtp_top_tb", "-Pdtp_top_tb.MULT="+str(top_mhz//27),
                   *sorted(SRC.glob("*.sv")), SIM/"dram41464.sv", SIM/"dtp_top_tb.sv"]
    else:
        options = ["-s", "dtp_tb", "-Pdtp_tb.DIV="+str(div),
                   *sorted(SRC.glob("dtp*.sv")), SIM / "dtp_tb.sv"]
    subprocess.run([iverilog, "-g2012", "-I", SRC, "-o", "test.vvp", *options],
                   check=True, cwd=directory)
    result = subprocess.run(["vvp", "test.vvp", "+script=stimuli.txt"], cwd=directory,
                            text=True, capture_output=True, timeout=600)
    if result.returncode:
        raise RuntimeError(result.stdout + result.stderr)
    lines = result.stdout.splitlines()
    counts = next(line for line in lines if line.startswith("COUNTS "))
    replies = [bytes.fromhex(line) for line in lines[:lines.index(counts)]]
    return replies, counts


def regression(directory):
    stimuli, expected = [], []

    def exchange(wire, cmd, payload, seq, kind=2):
        stimuli.extend([*wire, 256])
        expected.append(frame(cmd, payload, seq, kind)[1])

    vectors = json.loads((ROOT / "protocol/test-vectors.json").read_text())
    for item in vectors:
        raw = bytes.fromhex(item["raw"])
        wire = bytes.fromhex(item["wire"])
        cmd, seq, body = raw[2], int.from_bytes(raw[4:6], "little"), raw[8:-2]
        assert frame(cmd, body, seq) == (raw, wire)
        if cmd == 1: body = b"DTP1"
        if cmd == 32: body = bytes([1,0,0,0])
        if len(body)>64: exchange(wire, cmd, b"\x04", seq, 4)
        else: exchange(wire, cmd, body, seq)
    exchange(wire, 32, body, seq)  # same START sequence ID: no new execution
    exchange(frame(32,seq=8)[1], 32, bytes([2,0,0,0]), 8)
    for cmd, err, kwargs in [(252,3,{}),(4,6,dict(version=2)),(4,4,dict(size=1)),
                             (4,4,dict(flags=1)),(4,4,dict(kind=2))]:
        exchange(frame(cmd, **kwargs)[1], cmd, bytes([err]), 0x345, 4)

    broken = bytearray(frame(4, b"abc")[1])
    broken[-2] ^= 0x10
    stimuli.extend([*broken, 9, 1, 0, 257, 259, 260, 2, 1, 259, 0, 0])
    exchange(frame(4, b"ok")[1], 4, b"ok", 0x345)
    # First event starts immediately, two queued identical events coalesce.
    stimuli.extend([258, 256])
    for event_id in [3,9]:
        expected.append(frame(event_id, bytes.fromhex("44332211"), 0, 3)[1])

    got, counts = run(directory, stimuli)
    for n, (a,b) in enumerate(zip(got, expected)):
        assert a==b, f"reply {n}: {a.hex()} vs {b.hex()}"
    assert len(got)==len(expected), (got, expected)
    assert counts=="COUNTS 1 3 8 2", counts
    print(f"DTP UART: {len(expected)} replies/events verified; CRC, COBS, STOP, timeout, glitch and START replay OK")

    # No operation (including a manual write) may reach the backend twice.
    # Deliberately wrap transport sequence numbers and change owner.
    stimuli.clear()
    expected.clear()
    owner = (123).to_bytes(8,"little")
    exchange(frame(5,owner,65535)[1],5,owner,65535)
    mutations = [(17,32),(18,8),(20,0),(32,0),(34,0),(35,0),(33,0),(65,3),(66,1),(67,4),(68,1)]
    for token,(cmd,size) in enumerate(mutations,1):
        key=owner+token.to_bytes(4,"little")
        req=key+bytes([cmd])+bytes(size)
        response=key+b"\0"+(bytes([1,0,0,0]) if cmd==32 else b"")
        for seq in [65535,0]:
            exchange(frame(6,req,seq)[1],6,response,seq)
    stale=owner+bytes([1,0,0,0,32])
    exchange(frame(6,stale,1)[1],6,bytes([2]),1,4)
    other=(456).to_bytes(8,"little")
    exchange(frame(5,other,2)[1],5,other,2)
    exchange(frame(6,req,3)[1],6,bytes([2]),3,4)
    exchange(frame(6,other+stale[8:],4)[1],6,other+bytes([1,0,0,0,0,2,0,0,0]),4)
    got, counts=run(directory,stimuli)
    assert got==expected and counts=="COUNTS 0 0 12 2", counts
    print("DTP: replay of 11 mutations, sequence wrap, stale token and owner change OK")

    # Maximum payload, no idle bit between frames. Independently validate the
    # responses, then verify resynchronization with a single outstanding ping.
    flood = [frame(4,bytes(range(64)),seq=i)[1] for i in range(32)]
    expected = [frame(4,bytes(range(64)),seq=i,kind=2)[1] for i in range(32)]
    paced = [x for packet in flood for x in [*packet,256]]
    got, counts = run(directory,paced)
    assert got==expected and counts=="COUNTS 0 0 32 0", counts
    # Deliberately violate single-outstanding DTP: pending RX rejects a
    # second frame. Every loss must be accounted for, never a partial reply.
    got, counts = run(directory,[*b"".join(flood),256,256,*frame(4,b"end")[1],256])
    assert got[-1]==frame(4,b"end",kind=2)[1], counts
    indices=[expected.index(wire) for wire in got[:-1]]
    assert sorted(set(indices))==indices and len(indices)==22, (counts,indices)
    assert counts=="COUNTS 0 10 23 0", counts
    print("DTP UART: 32/32 paced; illegal flood 22/32, 10 reported drops, recovery OK")
    # Actual nominal 189 MHz integer baud divider; separate from accelerated regression.
    ping = frame(COMMANDS["PING"], b"uart")[1]
    for divisor in [234,1641]:
        got, counts = run(directory, [*ping,256], div=divisor)
        assert got==[frame(4,b"uart",kind=2)[1]] and counts=="COUNTS 0 0 1 0"
        print(f"DTP UART: DIV={divisor} OK")


def integration(directory):
    csproj = SIM / "dtp_bridge" / "Bridge.csproj"
    subprocess.run(["dotnet", "build", csproj, "-c", "Release", "--nologo"], check=True)
    bridge = ["dotnet", csproj.parent / "bin/Release/net10.0/Bridge.dll"]
    (directory/"vectors.txt").write_bytes(subprocess.check_output([*bridge,"vectors"]))
    subprocess.run([iverilog,"-g2012","-I",SRC,"-s","registers_tb","-o","vectors.vvp",
                    SRC/"registers.sv",SRC/"sequence_engine.sv",SIM/"registers_tb.sv"],cwd=directory,check=True)
    subprocess.run(["vvp","vectors.vvp","+vectors"],cwd=directory,check=True)
    lines = subprocess.check_output([*bridge, "encode"], text=True).splitlines()
    stimuli = []
    for line in lines:
        stimuli.extend([*bytes.fromhex(line), 256])
    replies, counts = run(directory, stimuli)
    assert counts=="COUNTS 0 0 3 1", counts
    subprocess.run([*bridge, "verify"], text=True, check=True,
                   input="".join(reply.hex()+"\n" for reply in replies))
    if "--top" in sys.argv:
        mhz = int(sys.argv[sys.argv.index("--top")+1])
        assert mhz in [108,135,162,189,216,243,270]
        lines = subprocess.check_output([*bridge, "top", "encode", str(mhz)], text=True).splitlines()
        stimuli = []
        for i,line in enumerate(lines):
            if i==5:
                stimuli.append(257)  # exercise replay even after autonomous completion
            stimuli.extend([*bytes.fromhex(line), 256])
        replies, counts = run(directory, stimuli, top_mhz=mhz)
        assert counts.startswith("COUNTS 0 0 336 "), counts
        print(f"CAS-to-CAS mean incl. refresh: {int(counts.split()[-1])/335:.3f} ns")
        subprocess.run([*bridge, "top", "verify", str(mhz)], text=True, check=True,
                       input="".join(reply.hex()+"\n" for reply in replies))


if __name__=="__main__":
    with tempfile.TemporaryDirectory() as work:
        if "--top" not in sys.argv or "--integration" in sys.argv:
            regression(Path(work))
        if "--integration" in sys.argv or "--top" in sys.argv:
            integration(Path(work))
