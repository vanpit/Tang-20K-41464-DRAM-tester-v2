// Bundled toggle handshake. Launch bundle held through ack. The four
// request stages outlast the two pipeline stages on all associated data.
module phy #(parameter MULT=7, DDR=1, TRACE=1)(input fast,reset,req,input [15:0] addr,input [3:0] data,
 input wr,refresh,input [63:0] timing,input [31:0] trig,
 input error_pulse,first_error,test_start,phase_start,
 output reg ack,output reg [3:0] result,
 output reg ras,cas,we,oe,dir,disabled,drive,output reg [7:0] a,
 output reg trigger,output reg [3:0] dout,input [3:0] din,
 input stream,last_allowed,cut,input [3:0] mask,output reg retired,rejected,output physical,
 output reg [95:0] trace,output reg [32:0] stamp);
 reg ras_at,cas_at,sample_at,release_ras,release_cas,end_at,column_at,enable_at;
 reg [3:0] sync;
 reg [117:0] b1,b2 /* synthesis syn_preserve=1 */;
 wire [31:0] tr;
 wire [63:0] t;
 reg [15:0] active_addr;
 reg [3:0] active_data;
 reg writing,refreshing,pipelined;
 wire [15:0] ad;
 wire [3:0] d;
 wire write,refcy;
 assign {tr,t,ad,d,write,refcy}=b2;
 reg [7:0] tick,lead,width;
 reg active,started;
 // Return the slot credit at dispatch. The active descriptor is immutable.
 // Retire separately at RAS release. No sequencer changes can move a scheduled edge.
 reg [4:0] policy1,policy2;
 reg [1:0] stop_pipe,limit_pipe;
 reg halted;
 wire streaming=policy2[0];
 wire vacant=!active && sync[3]!=ack;
 reg suppress;
 always @(posedge fast)suppress<=stop_pipe[1]&&!refcy;
 wire cancel=streaming&&(halted||suppress);
 wire accept=vacant&&!cancel;
 assign physical=active;
 reg [7:0] early_end,deadline;
 reg bad_sample;
 reg [3:0] masked_difference;
 reg [31:0] timestamp;
 always @(posedge fast)begin
   timestamp<=reset?0:timestamp+1'b1;
   if(reset)stamp<=0;else if(ras_at)stamp<={~stamp[32],timestamp};
   masked_difference<=(result^active_data)&policy2[4:1];
   bad_sample<=|masked_difference;
   deadline<=pipelined?early_end:t[47:40];
 end
 always @(posedge fast)begin
   policy1<={mask,stream};policy2<=policy1;
   stop_pipe<={stop_pipe[0],cut};limit_pipe<={limit_pipe[0],last_allowed};
   early_end<=t[47:40]-t[55:48]-1'b1;
 end

 // Compare one tick ahead so no wide comparison feeds an I/O enable.
 always @(posedge fast)begin
   ras_at<=!reset&&active&&!started&&lead==2;
   enable_at<=!reset&&active&&!started&&lead==4;
   column_at<=!reset&&started&&tick==t[7:0]&&!refreshing;
   cas_at<=!reset&&started&&tick==t[15:8]&&!refreshing;
   sample_at<=!reset&&started&&tick==t[23:16]&&!refreshing&&!writing;
   release_cas<=!reset&&started&&tick==t[31:24];
   release_ras<=!reset&&started&&tick==t[39:32];
   end_at<=!reset&&started&&tick==deadline;
 end
 reg [3:0] ev1,ev2,ev3;
 wire [3:0] ev=ev2&~ev3;
 // GW2A IDDR: the pair sampled at N and N+1/2 is registered at N+1.
 // At N+2 consumers see that pair. TRACE ends at nominal +2.5 periods.
 wire [3:0] rising,falling;
 generate if(DDR!=0)begin:dual
`ifdef __ICARUS__
   dq_pair model(fast,din,rising,falling);
`elsif VERILATOR
   dq_pair model(fast,din,rising,falling);
`else
   for(genvar lane=0;lane<4;lane=lane+1)begin:input_lane
     IDDR capture(.D(din[lane]),.CLK(fast),.Q0(rising[lane]),.Q1(falling[lane]));
   end
`endif
 end else begin:single
   reg [3:0] d1,d2;
   always @(posedge fast)begin d1<=din;d2<=d1;end
   assign rising=d2;assign falling=d2;
 end endgenerate
 reg [3:0] pipeline;
 reg [55:0] history;
 wire [3:0] selected=t[56]?falling:rising;
 always @(posedge fast)begin
   pipeline<=reset?0:{pipeline[2:0],sample_at};
   history<={falling,rising,history[55:8]};
   if(reset||ev[2])trace<=0;
   else if(TRACE!=0&&pipeline[3])
     trace<={11'b0,1'b1,active_addr,active_data,falling,rising,history};
 end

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
     retired<=0;rejected<=0;halted<=0;pipelined<=0;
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
     if(vacant&&cancel)begin ack<=sync[3];rejected<=1;end
     if(accept)begin
       if(streaming)ack<=sync[3];else halted<=0;
       rejected<=0;
       active_addr<=ad;active_data<=d;writing<=write;refreshing<=refcy;pipelined<=streaming;
       active<=1;lead<=t[55:48];a<=ad[15:8];dout<=d;
       dir<=write&&!refcy;drive<=write&&!refcy;
     end
     if(active&&!started)lead<=lead-1'b1;
     if(enable_at)begin disabled<=refreshing;we<=!writing||refreshing;end
     if(started)tick<=tick+1'b1;
     if(column_at)a<=active_addr[7:0];
     if(cas_at)begin cas<=0;oe<=writing;end
     if(pipeline[1])begin
       result<=selected;
       // synthesis translate_off
       // Four-state simulation only. Fail closed even when expected == pull level.
       if($isunknown(selected))result<=~active_data;
       // synthesis translate_on
     end
     if(release_cas)begin cas<=1;oe<=1;end
     if(release_ras&&pipelined&&!refreshing)begin
       retired<=~retired;
       if(!writing&&limit_pipe[1]&&bad_sample)halted<=1;
     end
     if(end_at)begin
       active<=0;started<=0;drive<=0;we<=1;if(!pipelined)ack<=sync[3];
     end
   end
 end
endmodule

`ifdef __ICARUS__
`define MODEL_DQ
`elsif VERILATOR
`define MODEL_DQ
`endif
`ifdef MODEL_DQ
module dq_pair(input fast,input [3:0] din,output reg [3:0] rising,falling);
 reg [3:0] r,f;
 always @(posedge fast)begin r<=din;rising<=r;falling<=f;end
 always @(negedge fast)f<=din;
endmodule
`undef MODEL_DQ
`endif
