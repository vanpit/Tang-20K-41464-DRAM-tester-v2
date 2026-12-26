"""Offline test entrypoint. No physical transports, programming tools or device discovery."""
from pathlib import Path
import argparse, os, shutil, subprocess as sp, sys
root=Path(__file__).resolve().parents[1]
src=root/'fpga20kprimer/src'
sim=src.parent/'sim'
os.chdir(root)
(root/'build').mkdir(exist_ok=True)
parser=argparse.ArgumentParser()
parser.add_argument('--quick',action='store_true',help='skip socket and serial top-level integration')
parser.add_argument('--audit',action='store_true',help='also read original V1 RTL in the adjacent repository')
parser.add_argument('--full',action='store_true',help='also run four-state Classic at 65536 addresses')
parser.add_argument('--rtl-only',action='store_true')
args=parser.parse_args()
binpath=Path(shutil.which('iverilog') or Path.home()/'tools/oss-cad-suite/bin/iverilog.exe').parent
os.environ['PATH']=os.pathsep.join(map(str,[binpath,binpath.parent/'lib',os.environ['PATH']]))
def run(*cmd):
    print('+',*cmd,flush=True)
    sp.run(cmd,check=True)
def bench(name,files,extra=()):
    path=root/'build'/f'{name}.vvp'
    run('iverilog','-g2012','-I',src,'-s',name,'-o',path,sim/(name+'.sv'),*files)
    run('vvp',path,*extra)
if args.audit:
    ref=root.parent/'Tang-20K-41464-DRAM-tester/Firmware/Tang 41464 dram tester/src'
    bench('audit',[ref/'dramroutines.v'])
    bench('v1_mats',sorted(ref.glob('*.v'),key=lambda f:f.name!='uart_tx_opts_pkg.v'))
bench('stats_tb',[src/'diagnostics.sv'])
bench('edges_tb',[src/'phy.sv'])
bench('registers_tb',[src/'registers.sv',src/'sequence_engine.sv'])
bench('sequence_tb',[src/'sequence_engine.sv'])
run(sys.executable,sim/'dtp_test.py',*(() if args.rtl_only else ('--integration',)))
if not args.quick:
    files=[*src.glob('*.sv'),sim/'dram41464.sv']
    bench('controller_tb',files)
    run('vvp',root/'build/controller_tb.vvp','+matrix')
    run('vvp',root/'build/controller_tb.vvp','+drain')
    bench('pll_tb',[*files,sim/'dtp_top_tb.sv'])
    if not args.rtl_only:run(sys.executable,sim/'dtp_test.py','--top','189')
if args.full:bench('controller_tb',[*src.glob('*.sv'),sim/'dram41464.sv'],['+full'])
if not args.rtl_only:run('dotnet','test','application/tests/Tests.csproj','-c','Release')
print('PASS: selected offline suites')
