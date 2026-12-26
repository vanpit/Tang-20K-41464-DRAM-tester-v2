from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import argparse, json
import build

parser=argparse.ArgumentParser(description="Isolated offline implementation experiments")
parser.add_argument("label")
parser.add_argument("mhz",nargs="+",type=int,choices=build.FREQS)
parser.add_argument("--route",default=1,type=int)
parser.add_argument("--place",default=1,type=int)
parser.add_argument("--iob",default=0,type=int)
parser.add_argument("--ddr",type=int,choices=[0,1],default=1)
parser.add_argument("--trace",type=int,choices=[0,1],default=1)
args=parser.parse_args()
if not args.label.replace("-","").isalnum() or len(set(args.mhz))!=len(args.mhz):
    parser.error("Use a unique alphanumeric label and distinct frequencies")
if args.trace and not args.ddr:
    parser.error("TRACE requires DDR")
def run(m):
    suffix="-"+args.label
    out=build.ROOT/"build"/(str(m)+suffix)
    if out.exists() or (build.ROOT/"reports"/args.label/f"{m}.json").exists(): raise FileExistsError(out)
    ok=build.build(m,place=args.place,route=args.route,output_iob=args.iob,ddr=args.ddr,trace=args.trace,suffix=suffix)
    report=json.loads((out/"result.json").read_text())
    report.update(ddr=args.ddr,trace=args.trace,phase_deg=[0,180] if args.ddr else [0],
                  dq_step_ns=1000/m/(1+args.ddr),control_step_ns=1000/m,stream_rc_step_ns=1000/m)
    report["verdict"]="PASS / EXPERIMENTAL" if ok else "FAIL / NOT_FOR_HARDWARE"
    dest=build.ROOT/"reports"/args.label
    dest.mkdir(exist_ok=True)
    (dest/f"{m}.json").write_text(json.dumps(report,indent=2)+"\n")
    return ok
with ThreadPoolExecutor(4) as pool:
    results=list(pool.map(run,args.mhz))
if not all(results): raise SystemExit("Failed variants are NOT_FOR_HARDWARE")
