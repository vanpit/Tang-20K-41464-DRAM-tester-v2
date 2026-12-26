from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import argparse, json, shutil
import build

parser=argparse.ArgumentParser(description="Isolated offline implementation experiments")
parser.add_argument("label")
parser.add_argument("mhz",nargs="+",type=int,choices=build.FREQS)
parser.add_argument("--route",default=1,type=int)
parser.add_argument("--place",default=1,type=int)
parser.add_argument("--iob",default=0,type=int)
args=parser.parse_args()
assert args.label.replace("-","").isalnum()
def run(m):
    suffix="-"+args.label
    out=build.ROOT/"build"/(str(m)+suffix)
    if (out/"result.json").exists(): raise FileExistsError(out)
    ok=build.build(m,place=args.place,route=args.route,output_iob=args.iob,suffix=suffix)
    report=json.loads((out/"result.json").read_text())
    report["verdict"]="PASS / EXPERIMENTAL" if ok else "FAIL / NOT_FOR_HARDWARE"
    dest=build.ROOT/"reports"/args.label
    dest.mkdir(exist_ok=True)
    (dest/f"{m}.json").write_text(json.dumps(report,indent=2)+"\n")
    return ok
with ThreadPoolExecutor(4) as pool:
    results=list(pool.map(run,args.mhz))
if not all(results): raise SystemExit("Failed variants are NOT_FOR_HARDWARE")
