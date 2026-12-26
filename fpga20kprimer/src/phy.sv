// Bundled toggle handshake. Launch bundle held through ack. The four
// request stages outlast the two pipeline stages on all associated data.
module phy(input fast,reset,req,input [15:0] addr,input [3:0] data,
 input wr,refresh,input [63:0] timing,input [31:0] trig,
 input error_pulse,first_error,test_start,phase_start,
 output reg ack,output reg [3:0] result,
 output reg ras,cas,we,oe,dir,disabled,drive,output reg [7:0] a,
 output reg trigger,output reg [3:0] dout,input [3:0] din);
 reg [3:0] sync;
 reg [117:0] b1,b2 /* synthesis syn_preserve=1 */;
 wire [31:0] tr;
 wire [63:0] t;
 wire [15:0] ad;
 wire [3:0] d;
 wire write,refcy;
 assign {tr,t,ad,d,write,refcy}=b2;
 reg [7:0] tick,lead,width;
 reg active,started;
 wire accept=!active && sync[3]!=ack;
 reg ras_at,cas_at,sample_at,release_ras,release_cas,end_at,column_at,enable_at;
 // Compare one tick ahead so no wide comparison feeds an I/O enable.
 always @(posedge fast)begin
   ras_at<=!reset&&active&&!started&&lead==2;
   enable_at<=!reset&&active&&!started&&lead==4;
   column_at<=!reset&&started&&tick==t[7:0]&&!refcy;
   cas_at<=!reset&&started&&tick==t[15:8]&&!refcy;
   sample_at<=!reset&&started&&tick==t[23:16]&&!refcy&&!write;
   release_cas<=!reset&&started&&tick==t[31:24];
   release_ras<=!reset&&started&&tick==t[39:32];
   end_at<=!reset&&started&&tick==t[47:40];
 end
 reg [3:0] ev1,ev2,ev3;
 wire [3:0] ev=ev2&~ev3;
 // Three cycles trigger latency. Register the wide comparator separately.
 reg [14:1] modes,hits;
 reg [3:0] terms;
 reg [2:0] match;
 reg fire;
 genvar j;
 generate for(j=1;j<=14;j=j+1)begin:decode
   always @(posedge fast)modes[j]<=tr[7:0]==j;
 end endgenerate
 reg [7:0] reload;
 always @(posedge fast)begin
   reload<=tr[15:8]-1'b1;
   match<={ad[7:0]==tr[23:16],ad[15:8]==tr[31:24],ad==tr[31:16]};
   hits<=modes & {ev[3:2],match&{3{accept&&!refcy}},ev[1:0],
          sample_at,cas_at,ras_at,accept&&refcy,accept&&!refcy&&write,
          accept&&!refcy&&!write,accept&&!refcy};
   terms<={|hits[14:13],|hits[12:9],|hits[8:5],|hits[4:1]};
   fire<=|terms;
 end
 always @(posedge fast)begin
   if(reset)begin b1<=0;b2<=0;end
   else begin b1<={trig,timing,addr,data,wr,refresh};b2<=b1;end
   ev1<={phase_start,test_start,first_error,error_pulse};ev2<=ev1;ev3<=ev2;
 end
 always @(posedge fast)begin
   if(reset)begin
     sync<=0;ack<=0;active<=0;started<=0;
     ras<=1;cas<=1;we<=1;oe<=1;disabled<=1;dir<=0;drive<=0;
     tick<=0;lead<=0;a<=0;trigger<=0;width<=0;dout<=0;result<=0;
   end else begin
     sync<={sync[2:0],req};
     trigger<=fire||(|width);
     if(fire)width<=reload;
     else if(|width)width<=width-1'b1;
     if(ras_at)begin ras<=0;started<=1;tick<=2;end
     if(release_ras)begin ras<=1;disabled<=1;end
     if(accept)begin
       active<=1;lead<=t[55:48];a<=ad[15:8];dout<=d;
       dir<=write&&!refcy;drive<=write&&!refcy;
     end
     if(active&&!started)lead<=lead-1'b1;
     if(enable_at)begin disabled<=refcy;we<=!write||refcy;end
     if(started)tick<=tick+1'b1;
     if(column_at)a<=ad[7:0];
     if(cas_at)begin cas<=0;oe<=write;end
     if(sample_at)begin
       result<=din;
       // synthesis translate_off
       // Four-state simulation only. Fail closed even when expected == pull level.
       if($isunknown(din))result<=~d;
       // synthesis translate_on
     end
     if(release_cas)begin cas<=1;oe<=1;end
     if(end_at)begin
       active<=0;started<=0;drive<=0;we<=1;ack<=sync[3];
     end
   end
 end
endmodule
