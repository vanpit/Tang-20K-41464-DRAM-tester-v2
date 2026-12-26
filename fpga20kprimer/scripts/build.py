"""Offline Gowin build matrix. Never runs a programmer or touches a board."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import time

ROOT = Path(__file__).resolve().parents[1]
FREQS = [81,108,135,162,189,216,243,270]
GOWIN = (os.environ.get("GW_SH") or shutil.which("gw_sh") or
         next(Path("C:/Gowin").glob("*/IDE/bin/gw_sh.exe"), None))


def prepare(mhz, *, place=1, route=1, fan=23, output_iob=0, ddr=1, trace=1, suffix=""):
    out = ROOT / "build" / (str(mhz)+suffix)
    out.mkdir(exist_ok=True, parents=True)
    mult = mhz // 27
    odiv = 4 if mhz>=135 else 8
    for f in [*(ROOT/"src").glob("*.sv*"), ROOT/"ip/gowin_rpll.v",
              ROOT/"constraints/primer.cst", ROOT/"constraints/primer.sdc", ROOT/"scripts/build.tcl"]:
        contents = f.read_text(encoding="utf-8-sig")
        if f.name=="top.sv":
            contents,n = re.subn(r"parameter MULT=\d+",f"parameter MULT={mult}",contents)
            assert n==1, "Missing TOP frequency parameter"
            contents=contents.replace("DDR=1, TRACE=1",f"DDR={ddr}, TRACE={trace}")
        elif f.name=="gowin_rpll.v":
            for key, value in [("FBDIV_SEL",mult-1),("ODIV_SEL",odiv)]:
                contents,n = re.subn(rf"rpll_inst\.{key} = \d+;",f"rpll_inst.{key} = {value};",contents)
                assert n==1, "Missing PLL divider"
        elif f.name=="primer.sdc":
            contents,n = re.subn(r"-multiply_by \d+",f"-multiply_by {mult}",contents)
            assert n==1
        elif f.name=="build.tcl":
            contents = contents.replace("run all", f"set_option -place_option {place}\n"
                                        f"set_option -route_option {route}\n"
                                        f"set_option -route_maxfan {fan}\n"
                                        f"set_option -oreg_in_iob {output_iob}\nrun all")
        (out/f.name).write_text(contents,encoding="utf-8")
    stale = {p.name for p in out.glob("*.sv")} - {p.name for p in (ROOT/"src").glob("*.sv")}
    if stale:
        raise RuntimeError(f"Stale HDL in {out}: {stale}")
    return out


def analyze(mhz, suffix=""):
    out = ROOT/"build"/(str(mhz)+suffix)
    pnr = out/"impl/pnr"
    tr = (pnr/"dram_v2.tr").read_text(errors="replace")
    rpt = (pnr/"dram_v2.rpt.txt").read_text(errors="replace")
    assert re.search(rf"fast +Generated +[\d.]+ +{mhz}\.00\dMHz",tr)
    assert "TC_GENERATED_CLOCK   Actived" in tr and "GW2A-LV18PG256C8/I7" in tr
    def field(pattern,source=tr):
        return re.search(pattern, source, re.M).group(1)
    options = (pnr/"cmd.do").read_text(errors="replace")
    tcl=(out/"build.tcl" if (out/"build.tcl").exists() else out/"route.tcl")
    iob=0 if tcl.exists() and "-oreg_in_iob 0" in tcl.read_text() else 1
    result = dict(mhz=mhz, tick_ns=round(1000/mhz,5), vco_mhz=mhz*(4 if mhz>=135 else 8),
                  place=int(field(r"^-place_option (\d+)",options)),
                  route=int(field(r"^-route_option (\d+)",options)),
                  route_maxfan=int(field(r"^-route_maxfan (\d+)",options)),
                  output_iob=iob,
                  lut=int(field(r"\((\d+) LUT",rpt)), ff=int(field(r"^  Register +\| (\d+)",rpt)),
                  bsram=int(field(r"^  BSRAM +\| (\d+)",rpt)),
                  dsp=float(field(r"^  DSP +\| ([\d.]+)",rpt)) if "  DSP " in rpt else 0,
                  fast_fmax=float(field(r" fast +[\d.]+\(MHz\) +([\d.]+)\(MHz\)")),
                  paths=int(field(r"Paths Analyzed>:(\d+)")), unconstrained=None)
    for name, label in [("iddr_count","--IDDR"),("iologic_count","IOLOGIC"),("io_ff_count","--I/O Register as FF")]:
        match=re.search(r"^  +"+re.escape(label)+r" +\| (\d+)",rpt,re.M)
        result[name]=int(match[1]) if match else None
    for check in ["Setup","Hold"]:
        result[check.lower()+"_violations"]=int(field(check+r" Violated Endpoints>:(\d+)"))
        vals=re.findall(r"^  (?:fast|clk) +"+check.lower()+r" +([-\d.]+)",tr,re.M)
        assert len(vals)==2
        result[check.lower()+"_domain_tns"]=round(sum(map(float,vals)),3)
    for check in ["Setup","Hold","Recovery","Removal","Minimum Pulse Width"]:
        section = tr.split(check+(" Paths" if check!="Minimum Pulse Width" else "")+" Table")[-1]
        section = re.split(r"\n3\.\d", section)[0]
        rows = [s.split() for s in section.splitlines() if re.match(r"^ +\d+ +[-.\d]+ ",s)]
        key=check.lower().replace(" ","_")
        result[key+"_slack"]=float(rows[0][1]) if rows else None
        if check in ["Setup", "Hold"]:
            # Gowin per-domain TNS excludes inter-clock paths. Sum the worst
            # negative path for each endpoint only if the table covers all.
            if rows:
                result[key+"_critical_clocks"]=rows[0][4:6]
                result[key+"_critical_skew_ns"]=float(rows[0][7])
            endpoints = {}
            cross = set()
            for row in rows:
                if float(row[1])<0:
                    endpoints.setdefault(row[3],float(row[1]))
                    if row[4].split(":")[0]!=row[5].split(":")[0]:
                        cross.add(row[3])
            # The report only lists 25 paths: absence here is not proof of no crossings.
            result[key+"_cross_violating_endpoints_shown"]=len(cross)
            result[key+"_endpoint_tns"]=(round(sum(endpoints.values()),3)
                                         if len(endpoints)==result[key+"_violations"] else None)
        if rows and check!="Minimum Pulse Width":
            result[key+"_critical"]=" -> ".join(rows[0][2:4])
    result["internal_ok"] = (not (result["setup_violations"] or result["hold_violations"])
                             and all(v>=0 for k,v in result.items() if k.endswith("_slack") and v is not None)
                             and all(result[k+"_slack"] is not None for k in ("setup","hold","minimum_pulse_width")))
    result["sha256_fs"] = sha256((pnr/"dram_v2.fs").read_bytes()).hexdigest()
    result["sources"] = {p.name:sha256(p.read_bytes()).hexdigest() for p in sorted(out.iterdir())
                         if p.suffix in [".sv",".svh",".v",".cst",".sdc",".tcl"]}
    report=out/"result.json" if suffix else ROOT/f"reports/{mhz}.json"
    report.write_text(json.dumps(result,indent=2)+"\n")
    print(f"{out.name}: WNS {result['setup_slack']}, hold {result['hold_slack']}, "
          f"recovery {result['recovery_slack']}, removal {result['removal_slack']}, "
          f"internal_ok={result['internal_ok']}",flush=True)
    return result["internal_ok"]


def build(mhz, *, place=1, route=1, fan=23, output_iob=0, ddr=1, trace=1, suffix=""):
    if not GOWIN:
        raise SystemExit("Set GW_SH to the location of gw_sh.exe")
    out = prepare(mhz,place=place,route=route,fan=fan,output_iob=output_iob,ddr=ddr,trace=trace,suffix=suffix)
    stamp=time.time()
    print(f"Building {mhz} MHz ...", flush=True)
    with (out/"build.log").open("w") as log:
        proc=subprocess.run([GOWIN,"build.tcl"],cwd=out,stdout=log,stderr=subprocess.STDOUT)
    if proc.returncode or any(not f.is_file() or f.stat().st_mtime<stamp-1 for f in
                              [out/("impl/pnr/dram_v2."+s) for s in ["fs","tr","rpt.txt"]]):
        raise RuntimeError(f"Gowin build failed: {out/'build.log'}")
    return analyze(mhz,suffix)


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("--mhz",type=int,choices=FREQS,nargs="+",default=[189])
    parser.add_argument("--jobs",type=int,default=1)
    parser.add_argument("--analyze",action="store_true",help="parse existing local report only")
    args=parser.parse_args()
    with ThreadPoolExecutor(args.jobs) as pool:
        results=list(pool.map(analyze if args.analyze else build,dict.fromkeys(args.mhz)))
    if not all(results):
        raise SystemExit("Timing violations: do not use failing variants on hardware.")
