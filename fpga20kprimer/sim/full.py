"""Fast full-space Classic run with Verilator and a local Zig C++ driver."""
from pathlib import Path
import os, shutil, subprocess as sp, sys
root=Path(__file__).resolve().parents[2]
src=root/'fpga20kprimer/src'
exe=Path(shutil.which('verilator_bin.exe') or shutil.which('verilator_bin') or 'verilator_bin')
vroot=Path(os.environ.setdefault('VERILATOR_ROOT',str(exe.parent.parent/'share/verilator')))
os.environ['PATH']=str(exe.parent.parent/'lib')+os.pathsep+os.environ['PATH']
inc=vroot/'include'
zig=shutil.which('zig') or root/'build/compiler/ziglang/zig.exe'
for mhz in map(int,sys.argv[1:] or [189]):
    assert mhz in (108,135,162,189,216,243,270)
    out=root/'build'/f'full{mhz}'
    out.mkdir(exist_ok=True,parents=True)
    sp.run([exe,'--cc','--top-module','controller',f'-GMULT={mhz//27}','--Mdir','.', '-Wno-fatal',
            *(src/(s+'.sv') for s in ('phy','sequence_engine','diagnostics','controller'))],cwd=out,check=True)
    (out/'model.cpp').write_text(''.join(f'#include "{f.name}"\n' for f in sorted(out.glob('Vcontroller*.cpp'))))
    sp.run([zig,'c++','-std=c++20','-O2','-I.','-I',inc,'-I',inc/'vltstd',f'-DMULT={mhz//27}',
            'model.cpp',inc/'verilated.cpp',inc/'verilated_threads.cpp',Path(__file__).with_suffix('.cpp').resolve(),
            '-o','full.exe'],cwd=out,check=True)
    if os.getenv('BENCH'):
        from concurrent.futures import ThreadPoolExecutor
        def bench(pair):
            return sp.check_output([out/'full.exe',*map(str,pair)],cwd=out,text=True)
        with ThreadPoolExecutor(6) as pool:
            with (root/f'fpga20kprimer/reports/{os.environ["BENCH"]}-bench.txt').open('w') as log:
                for line in pool.map(bench,[(alg,ns) for ns in [80,100,120,150] for alg in [3,1,2,11,0,16]]):
                    print(line.rstrip(),file=log,flush=True)
        continue
    result=sp.check_output([out/'full.exe'],cwd=out,text=True)
    print(result,flush=True)
    (root/f'fpga20kprimer/reports/full-{mhz}.txt').write_text(result)
