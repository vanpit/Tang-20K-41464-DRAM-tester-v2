`timescale 1ns/1ps
module registers_tb;
reg clk=0,rst=1,button=0,request=0,busy=0,error=0,clearing=0,cell_done=0;
always #5 clk=!clk;
reg [7:0] cmd=0,state=0;
reg [10:0] len=0;
reg [511:0] payload=0;
wire respond,start,manual,stop,pause,resume,cell_valid;
wire [7:0] status,leds;
wire [6:0] size;
wire [511:0] data;
wire [15:0] lookup;
wire [255:0] cfg;
wire [63:0] timing;
wire [31:0] trig;
reg [3:0] nibble;
always @(posedge clk)nibble<=lookup[3:0];
registers regs(.health(64'd0),.crc_errors(32'd0),.framing_errors(32'd0),.run_id(32'd0),.snapshot(512'd0),.dq_counts(256'd0),
               .count(6'd0),.record(192'd0),.*);
task send(input [7:0] code,input integer bytes,input [511:0] contents,input integer expected);
begin
 @(negedge clk);cmd=code;len=bytes;payload=contents;request=1;
 @(negedge clk);request=0;
 while(!respond)@(negedge clk);
 if(status!==expected[7:0])$fatal(1,"cmd %h expected %d got %d",cmd,expected,status);
end endtask
reg [255:0] next_cfg;
reg [63:0] edges;
initial begin
 repeat(4)@(negedge clk);rst=0;
 send(20,0,0,0);
 next_cfg=cfg;next_cfg[7:0]=3;next_cfg[63:48]=15;edges=timing;edges[23:16]=39;
 send(17,32,next_cfg,0);send(18,8,edges,0);
 if(cfg==next_cfg||timing==edges)$fatal(1,"partial commit");
 button=1;@(negedge clk);button=0;if(!start)$fatal;
 cmd=17;request=1;len=32;payload=next_cfg;@(negedge clk);request=0;
 if(status!=1)$fatal(1,"button race");
 send(20,0,0,0);if(cfg!=next_cfg||timing!=edges)$fatal;
 send(18,8,0,5);send(17,32,0,4);send(17,31,next_cfg,4);
 next_cfg[159:144]=4000;send(17,32,next_cfg,4);
 busy=1;send(17,32,cfg,1);send(18,8,timing,1);send(32,0,0,1);busy=0;
 send(68,1,135,0);if(leds!=135)$fatal;
 send(50,2,1,4);send(50,2,128,0);if(data!=={8{64'hfedcba9876543210}})$fatal(1,"bitmap order");
 send(64,2,0,2);send(65,3,0,2);send(80,0,0,7);send(255,0,0,3);
 $display("PASS registers: atomic pair, T2 race, guards, LED, bitmap, errors");$finish;
end
initial begin #50000;$fatal;end
endmodule
