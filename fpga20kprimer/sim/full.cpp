// Pin-level functional scoreboard, two-state. Delays and Z are checked in Icarus.
#include "Vcontroller.h"
#include <cstdio>
#include <cstdlib>
#include <climits>
#include <algorithm>
double sc_time_stamp() { return 0; }
struct Stats {
    unsigned count=0,lo=UINT_MAX,hi=0;
    uint64_t sum=0;
    void add(unsigned x){lo=std::min(lo,x);hi=std::max(hi,x);sum+=x;count++;}
};
int main(int argc,char** argv) {
    Stats pair[4],rp,rc;
    unsigned lastProbe=0,probeCount=0;
    unsigned last=0,rise=0,now=0,firstTest=0,probe=0,initialized=0;
    int prev=-1;
    int alg=argc>1?atoi(argv[1]):0, speed=argc>2?atoi(argv[2]):150;
    unsigned factor=alg==0?21:alg==1?16:alg==2?5:alg==11?10:alg==16?31:2;
    Vcontroller d;
    constexpr int MHz=27*MULT;
    auto ticks=[](int ns)->uint64_t{return (ns*MHz+999)/1000;};
    const uint64_t sp=ticks(210);
    d.timing=ticks(25)|((ticks(25)+ticks(22))<<8)|(sp<<16)|((sp+3)<<24)
            |((sp+6)<<32)|((sp+6+ticks(120))<<40)|(ticks(40)<<48);
    d.cfg[0]=0x030f0000; d.cfg[1]=0xffff0000; d.cfg[2]=65536; d.cfg[3]=1;
    d.cfg[4]=((360*MULT)<<16)|4; d.cfg[5]=(2500<<16)|0x8ff;
    d.cfg[6]=(4000<<16)|250; d.cfg[7]=15; d.trig=0x407;
    if(argc>1){
        // Reference TimingProfile.Create at 189 MHz, all four speed grades.
        if(MHz!=189)return 5;
        int idx=speed==80?0:speed==100?1:speed==120?2:3;
        uint64_t sample=std::max(ticks(speed),9+ticks(idx==3?80:speed/2))+ticks(42);
        d.timing=5|(9ULL<<8)|(sample<<16)|((sample+3)<<24)|((sample+6)<<32)|((sample+28)<<40)|(8ULL<<48);
        d.cfg[0]=(idx<<24)|0xf0000|alg;
        d.cfg[4]=(2500<<16)|4;d.cfg[5]=(250<<16)|0x8ff;d.cfg[6]=(4000<<16)|200;
    }
    unsigned previous[256]={}, max_gap=0, row=0, read=0, written=0, first=0, per=0;
    unsigned char mem[65536]={};
    bool ras=true,cas=true;
    d.fast=d.clk=0; d.rst=d.fast_rst=1; d.eval();
    for(unsigned n=0;n<3u*MHz*1000000;n++) {
        d.rst=d.fast_rst=n<8*MULT;
        d.start=n>=10*MULT && n<11*MULT;
        d.clk=n%MULT==0;d.fast=1;d.eval();
        if(ras&&!d.ras) {
            if(!d.power||!d.enabled)return 2;
            row=d.a;
            if(!initialized)initialized=n;
            if(d.state==3){
                if(!firstTest)firstTest=n;
                if(now){rc.add(n-now);rp.add(n-rise);}
                now=n;
            }
            if(d.state==3&&previous[row])max_gap=std::max(max_gap,n-previous[row]);
            if(d.state==3)previous[row]=n;
        }
        if(!ras&&d.ras)rise=n;
        if(cas&&!d.cas){
            if(!probe)probe=n;
            if(d.state!=3){lastProbe=n;probeCount++;}
            if(d.state==3){
                if(prev>=0)pair[2*prev+d.we].add(now-last);
                prev=d.we;last=now;
            }
            if(d.ras||d.disabled||d.we==d.drive||d.drive!=d.dir||d.oe==d.we)return 3;
            unsigned a=row*256+d.a;
            if(d.state==3&&read+written==0)first=n;
            if(d.state==3&&read+written==1)per=n-first;
            if(d.we) { d.din=mem[a];if(d.state==3)read++; }
            else { mem[a]=d.dout; if(d.state==3)written++; }
        }
        ras=d.ras;cas=d.cas;
        d.fast=0;d.clk=0;d.eval();
        if(d.state>=7) {
            printf("%d MHz state=%u read=%u written=%u refresh=%u max_row_us=%.3f op_ns=%.3f suite_ms=%.6f\n",
               MHz,d.state,read,written,d.snapshot[14],max_gap/double(MHz),per*1000./MHz,(n-10*MULT)/double(MHz*1000));
            if(argc>1){
                printf("grade=%d alg=%d timing=%llx init_at=%u probe_at=%u test_at=%u end=%u",speed,alg,(unsigned long long)d.timing,initialized,probe,firstTest,n);
                auto show=[](const char* name,Stats v){if(v.count)printf(" %s=%u/%u/%.4f/%u",name,v.count,v.lo,double(v.sum)/v.count,v.hi);};
                printf(" last_probe_cas=%u",lastProbe);
                show("RC",rc);show("RP",rp);show("WW",pair[0]);show("WR",pair[1]);show("RW",pair[2]);show("RR",pair[3]);puts("");
            }
            // Do not accept a faster result from a dropped operation, missed
            // refresh or incomplete presence check. Cross-check pin timestamps.
            if(probeCount!=48 || d.metrics[0]!=rc.lo || d.metrics[1]!=rc.hi ||
               d.metrics[2]!=rc.count || d.metrics[3]!=unsigned(rc.sum) ||
               d.metrics[4]!=unsigned(rc.sum>>32) || d.metrics[5]!=0 ||
               rc.lo!=rc.hi || rc.lo!=((d.timing>>40)&255) ||
               rc.count+1!=read+written+d.snapshot[14])return 6;
            return d.state!=7||read+written!=65536*factor||(!alg&&(read!=655360||written!=720896))||d.power||d.enabled||
                d.snapshot[4]!=read||d.snapshot[6]!=written||max_gap>4000*MHz||d.snapshot[15];
        }
    }
    return 4;
}
