// Pin-level functional scoreboard, two-state. Delays and Z are checked in Icarus.
#include "Vcontroller.h"
#include <cstdio>
#include <algorithm>
double sc_time_stamp() { return 0; }
int main() {
    Vcontroller d;
    constexpr int MHz=27*MULT;
    auto ticks=[](int ns)->uint64_t{return (ns*MHz+999)/1000;};
    const uint64_t sp=ticks(210);
    d.timing=ticks(25)|((ticks(25)+ticks(22))<<8)|(sp<<16)|((sp+3)<<24)
            |((sp+6)<<32)|((sp+6+ticks(120))<<40)|(ticks(40)<<48);
    d.cfg[0]=0x030f0000; d.cfg[1]=0xffff0000; d.cfg[2]=65536; d.cfg[3]=1;
    d.cfg[4]=((360*MULT)<<16)|4; d.cfg[5]=(2500<<16)|0x8ff;
    d.cfg[6]=(4000<<16)|250; d.cfg[7]=15; d.trig=0x407;
    unsigned previous[256]={}, max_gap=0, row=0, read=0, written=0, first=0, per=0;
    unsigned char mem[65536]={};
    bool ras=true,cas=true;
    d.fast=d.clk=0; d.rst=d.fast_rst=1; d.eval();
    for(unsigned n=0;n<2u*MHz*1000000;n++) {
        d.rst=d.fast_rst=n<8*MULT;
        d.start=n>=10*MULT && n<11*MULT;
        d.clk=n%MULT==0;d.fast=1;d.eval();
        if(ras&&!d.ras) {
            if(!d.power||!d.enabled)return 2;
            row=d.a;
            if(previous[row])max_gap=std::max(max_gap,n-previous[row]);
            previous[row]=n;
        }
        if(cas&&!d.cas){
            if(d.ras||d.disabled||d.we==d.drive||d.drive!=d.dir||d.oe==d.we)return 3;
            unsigned a=row*256+d.a;
            if(read+written==0)first=n;
            if(read+written==1)per=n-first;
            if(d.we) { d.din=mem[a];read++; }
            else { mem[a]=d.dout; written++; }
        }
        ras=d.ras;cas=d.cas;
        d.fast=0;d.clk=0;d.eval();
        if(d.state>=7) {
            printf("%d MHz state=%u read=%u written=%u refresh=%u max_row_us=%.3f op_ns=%.3f suite_ms=%.6f\n",
               MHz,d.state,read,written,d.snapshot[14],max_gap/double(MHz),per*1000./MHz,(n-10*MULT)/double(MHz*1000));
            return d.state!=7||read!=655360||written!=720896||d.power||d.enabled||
                d.snapshot[4]!=read||d.snapshot[6]!=written||max_gap>4000*MHz||d.snapshot[15];
        }
    }
    return 4;
}
