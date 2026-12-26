module registers #(parameter MULT=7, DDR=1, TRACE=1)(
 input clk,rst,button,request,input [7:0] cmd,input [10:0] len,input [511:0] payload,
 output reg respond,output reg [7:0] status,output reg [6:0] size,output reg [511:0] data,
 input [31:0] crc_errors,framing_errors,run_id,input [7:0] state,input [511:0] snapshot,
 input [255:0] dq_counts,input busy,error,clearing,cell_done,input [5:0] count,
 input [191:0] record,input [3:0] nibble,output reg [15:0] lookup,output reg [255:0] cfg,
 output reg [63:0] timing,output reg [31:0] trig,output reg start,manual,stop,pause,resume,cell_valid,output reg [7:0] leds,input [63:0] health,input [415:0] metrics);
 `include "dtp_commands.svh"
 localparam [31:0] BUILD_ID=210000+MULT*4+DDR*2+TRACE;
 localparam [15:0] MHZ=27*MULT;
 localparam [15:0] CADENCE=360*MULT;
 localparam [255:0] DEFAULT_CFG={24'd0,8'd15,16'd4000,16'd250,16'd2500,8'd8,8'd255,CADENCE,16'd4,32'd1,
     16'd1,16'd0,16'hffff,16'd0,8'd3,8'd15,8'd0,8'd0};
 function automatic [7:0] ticks(input integer ns);
   ticks=(ns*MHZ+999)/1000;
 endfunction
 localparam [7:0] SP=ticks(210),CF=ticks(25)+ticks(22),EP=SP+8'd6+ticks(120);
 // SET stages both halves. T2 always uses the last atomically committed pair.
 reg [255:0] proposed;
 reg [63:0] edges;
 wire [7:0] profile=proposed[31:24];
 wire [7:0] rac=profile==0?ticks(80):profile==1?ticks(100):profile==2?ticks(120):ticks(150);
 wire [7:0] cac=profile==0?ticks(40):profile==1?ticks(50):profile==2?ticks(60):ticks(80);
 wire [7:0] aa=profile==0?ticks(55):profile==1?ticks(65):profile==2?ticks(75):ticks(95);
 wire [63:0] t=cmd==DTP_SET_TIMINGS&&request?payload[63:0]:edges;
 wire [7:0] col=t[7:0],cf=t[15:8],sp=t[23:16],cr=t[31:24],rr=t[39:32],ep=t[47:40],lead=t[55:48];
 wire safe=col>=ticks(25)&&col<=32&&cf>=col+ticks(15)&&sp>=cf+3&&cr>=sp+3+t[56]&&rr>=cr+3&&ep>={1'b0,rr}+ticks(115)
   &&ep>={1'b0,rr}+lead+ticks(40)+1&&ep<=240&&lead>=4&&lead>=ticks(40)&&lead<=32&&t[63:56]<=DDR;
 wire [31:0] guard_ticks=ep<=140?320:2*ep+40;
 wire window_fits=proposed[159:144]*({1'b0,proposed[167:160]}+1'b1)+guard_ticks<=proposed[223:208]*MHZ;
 wire valid_time=safe&&window_fits&&(proposed[13]||(sp>=rac+ticks(42)&&sp>={1'b0,cf}+cac+ticks(42)&&sp>=col+aa+ticks(42)));
 wire [255:0] p=payload[255:0];
 wire [31:0] span=p[159:144]*({1'b0,p[167:160]}+1'b1);
 wire valid_config=p[7:0]<=17&&p[23:16]>0&&p[23:16]<=15&&p[31:24]<=3&&
    p[47:32]<=p[63:48]&&(!p[12]||p[39:32]==p[55:48])&&!(p[7:0]==15&&p[11])&&
    p[95:80]!=0&&p[143:128]>=1&&p[143:128]<=1000&&p[159:144]>=500&&
    (p[13]||p[167:160]==255)&&p[175:168]>=8&&p[191:176]>=250&&p[207:192]>=200&&
    p[223:208]<=4000&&span+320<=p[223:208]*MHZ&&p[255:228]==0;
 reg [319:0] run_config;
 always @(posedge clk)if(start)run_config<={timing,cfg};
 reg [2:0] wait_for;
 reg [7:0] left;
 reg [10:0] expected_length;
 always @* begin
   case(cmd)
    DTP_SET_TIMINGS:expected_length=8;
    DTP_SET_CONFIG:expected_length=32;
    DTP_SET_TRIGGER:expected_length=4;
    DTP_SET_LED,DTP_GET_ERROR_RECORDS,DTP_SET_POWER:expected_length=1;
    DTP_READ_CELL,DTP_GET_ERROR_BITMAP:expected_length=2;
    DTP_WRITE_CELL:expected_length=3;
    DTP_PING:expected_length=len;
    default:expected_length=0;
   endcase
 end
 always @(posedge clk)begin
   respond<=0;start<=0;stop<=0;manual<=0;pause<=0;resume<=0;cell_valid<=0;
   if(rst)begin
     leds<=0;cfg<=DEFAULT_CFG;proposed<=DEFAULT_CFG;trig<=32'h00000407;wait_for<=0;status<=0;size<=0;lookup<=0;
     edges<={8'd0,ticks(40),EP,SP+8'd6,SP+8'd3,SP,CF,ticks(25)};
     timing<={8'd0,ticks(40),EP,SP+8'd6,SP+8'd3,SP,CF,ticks(25)};
   end else if(wait_for!=0)begin
     case(wait_for)
       1:if(cell_done)begin
         data[7:0]<={4'b0,snapshot[115:112]};size<=cmd==DTP_READ_CELL?1:0;respond<=1;wait_for<=0;
       end else if(!busy)begin status<=2;respond<=1;wait_for<=0;end
       2:if(!error)wait_for<=3;
       3:begin
         data<={nibble,data[511:4]};lookup<=lookup+1'b1;left<=left-1'b1;
         if(left==1)begin respond<=1;size<=64;wait_for<=0;end else wait_for<=2;
       end
       4:begin data[191:0]<=record;respond<=1;size<=24;wait_for<=0;end
     endcase
   end else if(request)begin
     respond<=1;status<=0;size<=0;
     if(start||manual)status<=1;
     else if(len!=expected_length||len>64)status<=4;
     else case(cmd)
       DTP_HELLO,DTP_GET_DEVICE_INFO:begin
         size<=16;data[127:0]<={framing_errors[15:0],crc_errors[15:0],BUILD_ID,16'h0210,MHZ,32'h31505444};
       end
       DTP_GET_CAPABILITIES:begin size<=4;data[31:0]<=32'hfffff|(DDR<<20)|(TRACE<<21);end
       8'h27:begin size<=52;data[415:0]<=metrics;end
       8'h25:begin size<=8;data[63:0]<=health;end
       8'h26:begin size<=40;data[319:0]<=run_config;end
       DTP_PING:begin size<=len[6:0];data<=payload;end
       DTP_SET_CONFIG:if(busy)status<=1;else if(!valid_config)status<=4;else proposed<=p;
       DTP_GET_CONFIG:begin size<=32;data[255:0]<=busy?cfg:proposed;end
       DTP_GET_TIMINGS:begin size<=8;data[63:0]<=busy?timing:edges;end
       DTP_SET_TIMINGS:if(busy)status<=1;else if(!valid_time)status<=5;else edges<=t;
       DTP_VALIDATE_CONFIG:if(busy)status<=1;else if(!valid_time)status<=5;
         else begin cfg<=proposed;timing<=edges;end
       DTP_START_TEST:if(busy)status<=1;else if(!valid_time)status<=5;
         else begin cfg<=proposed;timing<=edges;start<=1;leds<=0;size<=4;data[31:0]<=run_id+1'b1;end
       DTP_STOP_TEST:if(!busy)status<=2;else stop<=1;
       DTP_PAUSE_TEST:if(state!=3||cfg[7:0]==15||cfg[9])status<=2;else pause<=1;
       DTP_RESUME_TEST:if(state!=5)status<=2;else resume<=1;
       DTP_GET_STATUS,DTP_GET_RESULTS:begin size<=64;data<=snapshot;end
       DTP_GET_DQ_STATISTICS:begin size<=32;data[255:0]<=dq_counts;end
       DTP_GET_ERROR_RECORDS:if(count==0||(p[7:0]>=count&&p[7:0]!=255))status<=4;
         else begin respond<=0;wait_for<=4;end
       DTP_GET_ERROR_BITMAP:if(clearing)status<=1;else if(p[6:0]!=0)status<=4;
         else begin lookup<=p[15:0];left<=128;wait_for<=2;respond<=0;end
       DTP_SET_LED:if(busy)status<=1;else if(|p[6:3])status<=4;else leds<=p[7:0];
       DTP_SET_TRIGGER:if(p[7:0]>14||p[15:8]==0)status<=4;else if(busy)status<=1;else trig<=p[31:0];
       DTP_SET_POWER:if(p[7:0]>1)status<=4;else if(!p[0])stop<=1;
         else if(busy)status<=1;else if(!valid_time)status<=5;else begin cfg<=proposed;timing<=edges;manual<=1;end
       DTP_READ_CELL,DTP_WRITE_CELL:if(state!=2)status<=2;else if(cmd==DTP_WRITE_CELL&&p[23:20]!=0)status<=4;
         else begin cell_valid<=1;respond<=0;wait_for<=1;end
       DTP_START_TIMING_SWEEP,DTP_START_RETENTION_SWEEP:status<=7;
       default:status<=3;
     endcase
   end else if(button&&!busy&&!start&&!manual)begin start<=1;leds<=0;end
 end
endmodule
