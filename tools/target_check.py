"""Dry run only. Does not import USB drivers or launch external utilities."""
from dataclasses import dataclass, replace

@dataclass(frozen=True)
class Probe:
    vid:int
    pid:int
    serial:str
    path:str
    chain:tuple[int,...]
    model:str
    selectable:bool=True

def preview(inventory, selected, rescan, image, mode='SRAM'):
    if mode!='SRAM': raise ValueError('FLASH disabled')
    if not selected.path or not selected.chain or not selected.selectable:
        raise ValueError('No unambiguous JTAG selector')
    for snapshot in (inventory,rescan):
        if [p for p in snapshot if p.path==selected.path]!=[selected]:
            raise ValueError('Missing, ambiguous or changed USB identity')
    if image!=(selected.model,selected.chain,'Primer 20K','PCB 1.1'):
        raise ValueError('Image or chain mismatch')
    return 'DRY RUN ONLY: simulated SRAM target '+selected.path

if __name__=='__main__':
    a=Probe(0xffff,0xffff,'SIM-A','SIM/1',(0x12345678,),'GW2A-LV18PG256C8/I7')
    b=replace(a,serial='SIM-B',path='SIM/2')
    image=(a.model,a.chain,'Primer 20K','PCB 1.1')
    print(preview([a,b],b,[b,a],image))
    for targets,target,after,manifest,mode in [
        ([a,a],a,[a],image,'SRAM'),([a],a,[b],image,'SRAM'),
        ([a],a,[a],image,'FLASH'),([a],a,[a],(), 'SRAM'),
        ([a],replace(a,selectable=False),[a],image,'SRAM')]:
        try:preview(targets,target,after,manifest,mode)
        except ValueError:continue
        raise AssertionError('unsafe preview')
    print('PASS: 5 ambiguous or prohibited cases blocked')
