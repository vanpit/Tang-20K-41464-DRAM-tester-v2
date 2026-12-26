"""Compare Gowin placement/routing algorithms without overwriting the selected build."""
from concurrent.futures import ThreadPoolExecutor
import argparse
import json
from build import ROOT, FREQS, analyze, build

parser = argparse.ArgumentParser()
parser.add_argument("--mhz",type=int,choices=FREQS,default=189)
parser.add_argument("--jobs",type=int,default=2)
parser.add_argument("--analyze",action="store_true")
args = parser.parse_args()


def variant(pair):
    place,route,fan,iob=pair
    suffix=f"-p{place}r{route}"
    if fan!=23: suffix+=f"f{fan}"
    if not iob: suffix+="io0"
    out=ROOT/"build"/f"{args.mhz}{suffix}"
    if args.analyze:
        analyze(args.mhz,suffix)
    else:
        build(args.mhz,place=place,route=route,fan=fan,output_iob=iob,suffix=suffix)
    path=out/"result.json"
    result=json.loads(path.read_text())
    assert (result["place"],result["route"],result["route_maxfan"])==pair[:3]
    assert result["output_iob"]==iob
    result.pop("sources")
    return result


with ThreadPoolExecutor(args.jobs) as pool:
    cases=[(p,r,23,1) for p in range(3) for r in range(3)]
    cases.extend((p,r,f,1) for p,r in [(0,0),(1,2)] for f in (12,40))
    cases.extend((p,r,23,0) for p,r in [(0,0),(1,2),(1,1)])
    variants=list(pool.map(variant,cases))
report=ROOT/"reports"/f"{args.mhz}-routes.json"
report.write_text(json.dumps(variants,indent=2)+"\n")
passed=[v for v in variants if v["internal_ok"]]
if not passed:
    raise SystemExit("No viable variant.")
best=max(passed,key=lambda r:r["setup_slack"])
print("Best setup, check hold margin too:", {k:best[k] for k in
      ("place","route","route_maxfan","output_iob","setup_slack","hold_slack")})
