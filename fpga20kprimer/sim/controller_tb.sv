`timescale 1ns/1ps
module controller_tb;
reg clk=0,fast=0,rst=1,fast_rst=1,start=0,manual=0,stop=0,pause=0,resume=0,cell_valid=0,cell_write=0;
always #2.6455 fast=!fast;
always #18.519 clk=!clk;
reg [15:0] cell_addr=123,lookup=0;
reg [3:0] cell_data=12;
reg [255:0] cfg;
reg [63:0] timing;
reg [31:0] trig=32'h407;
reg [7:0] index=0;
wire [3:0] nibble,dout,din;
wire [191:0] record;
wire [5:0] count;
wire [255:0] dq_counts;
wire [511:0] snapshot;
wire [31:0] run_id;
wire [7:0] state,event_id,a;
wire power,enabled,busy,cell_done,error,clearing,ras,cas,we,oe,dir,disabled,drive,trigger;
wire [63:0] health;
controller dut(.*);
tri [3:0] dq;
assign dq=drive?dout:4'bz;
assign din=dq;
integer access_ns=150,fault=0;
reg [15:0] bad=0;
dram41464 chip(power&&!fast_rst,enabled&&!fast_rst,ras,cas,we,oe,drive,dir,disabled,a,dq,access_ns,fault,bad);
time began,last_ref[0:255],last_write;
integer n=0,samples=0,gaps=0;
reg invalid=0;
always @(posedge fast)if(!fast_rst)begin
 if(!power&&(enabled||!disabled||drive))$fatal(1,"OFF");
 if(drive&&!disabled&&!dir)$fatal(1,"direction");
 if(dut.bus.sample_at)begin
   samples=samples+1;
   if(cas||ras||oe||!we||drive||disabled)$fatal(1,"sample");
   if($isunknown(dq))begin invalid=1;if(fault!=13&&fault!=15)$fatal(1,"X/Z at %h",dut.tx_addr);end
 end
end
always @(negedge ras)begin
 if(!power||!enabled)$fatal(1,"RAS OFF");
 if(dut.tx_ref&&state>=3)begin
   if(last_ref[a]>began&&$time-last_ref[a]>4000000&&!cfg[9])$fatal(1,"refresh overdue");
   last_ref[a]=$time;
 end
 if(state==3&&!dut.tx_ref&&dut.algo==15)begin
    if(!we)last_write=$time;
    else if(dut.tx_addr[7:0]==0)begin
      gaps=gaps+1;$display("retention row %h: %0d ns",a,$time-last_write);
      if($time-last_write<cfg[143:128]*1000000||$time-last_write>cfg[143:128]*1000000+1000)$fatal;
    end
 end
end
task launch(input integer alg,input integer last,input integer f);
begin
 cfg[7:0]=alg;cfg[63:48]=last;fault=f;invalid=0;
 @(negedge clk);start=1;@(negedge clk);start=0;wait(busy);began=$time;
end endtask
task check_end(input integer expected_state);
begin
 wait(!busy);@(negedge clk);
 if(state!==expected_state||power||enabled||!disabled||drive||dut.late!=0)
    $fatal(1,"state=%d expected %d err %d",state,expected_state,dut.errors);
 if(state==8 && dut.presence<=1 && (!dut.errors||!dut.distinct_count||!count))$fatal(1,"statistics");
 n=n+1;
 $display("PASS case=%0d alg=%d fault=%d state=%d ns=%0d reads=%0d writes=%0d errors=%0d refresh=%0d",n,cfg[7:0],fault,state,$time-began,dut.reads,dut.writes,dut.errors,dut.refreshes);
end endtask
integer i;
initial begin
 cfg={24'd0,8'd15,16'd4000,16'd200,16'd250,8'd8,8'd255,16'd2500,16'd5,32'd0,16'd1,16'd0,16'hffff,16'd0,8'd3,8'd15,8'd0,8'd0};
 timing={8'd0,8'd8,8'd66,8'd44,8'd41,8'd38,8'd9,8'd5};
 repeat(6)@(negedge clk);rst=0;fast_rst=0;
 if($test$plusargs("full"))begin
    launch(0,65535,0);check_end(7);
    if(dut.reads!=655360||dut.writes!=720896)$fatal;
    $finish;
 end
 for(i=0;i<4;i=i+1)begin
    case(i)
     0:begin access_ns=80;timing[23:16]=25;end
     1:begin access_ns=100;timing[23:16]=27;end
     2:begin access_ns=120;timing[23:16]=31;end
     3:begin access_ns=150;timing[23:16]=38;end
    endcase
    cfg[31:24]=i;launch(0,63,0);
    if(i==0)begin
      wait(state==3);$dumpfile("build/cycles.vcd");$dumpvars(0,ras,cas,we,oe,dq,a,dir,disabled,drive,trigger,power,enabled);
      repeat(1800)@(negedge clk);$dumpoff;
    end
    check_end(7);if(dut.reads!=640||dut.writes!=704)$fatal;
 end
 cfg[15]=1; // continue diagnostic coverage even on a failed sanity check
 for(i=1;i<=11;i=i+1)begin
    bad=i==5?65535:0;
    cfg[47:32]=i==5?65520:0;
    launch(0,i==5?65535:63,i);check_end(8);
    if(i>=3&&i<=5 && (record[95:80]!==bad||dut.distinct_count!=1))$fatal(1,"record");
 end
 cfg[47:32]=0;launch(15,511,12);check_end(8);if(gaps!=2)$fatal;
 launch(3,255,14);check_end(8);
 if(count!=32||dut.drops!=224||dut.bits!=1024||dut.distinct_count!=256||nibble!=15)$fatal(1,"overflow");
 cfg[127:96]=1;launch(3,63,14);check_end(8);if(dut.errors!=1)$fatal;
 cfg[127:96]=0;
 for(i=0;i<2;i=i+1)begin
   launch(3,63,0);wait(!cas&&we==i);@(negedge clk);stop=1;@(negedge clk);stop=0;check_end(9);
 end
 launch(3,15,0);wait(state==3);@(negedge clk);pause=1;@(negedge clk);pause=0;wait(state==5);
 repeat(110000)@(negedge clk);if(dut.refreshes<256)$fatal;
 resume=1;@(negedge clk);resume=0;check_end(7);
 launch(3,15,0);wait(!cas);@(negedge clk);fast_rst=1;rst=1;repeat(5)@(negedge clk);
 if(health[31:0]!=1||!health[35]||power||enabled||drive||!disabled||state!=10)$fatal;
 rst=0;fast_rst=0;launch(3,15,0);check_end(7);
 cfg[15]=0;
 for(i=13;i<=15;i=i+2)begin
    access_ns=i==15?230:150;launch(3,0,i);check_end(8);if(!invalid||!dut.mismatch)$fatal;
 end
 access_ns=150;
 for(i=16;i<=19;i=i+1)begin
   launch(4,3,i);check_end(8);if(dut.reads||dut.writes||dut.presence<2)$fatal;
   launch(3,3,i);check_end(8);
 end
 cfg[15]=1;launch(4,3,16);check_end(8);
 if(dut.errors||dut.reads!=4||dut.presence!=2)$fatal;
 cfg[15]=0;cfg[19:16]=11;launch(4,3,19);check_end(7);
 cfg[19:16]=15;fault=0;access_ns=150;
 @(negedge clk);manual=1;@(negedge clk);manual=0;began=$time;wait(state==2);
 cell_write=1;@(negedge clk);cell_valid=1;@(negedge clk);cell_valid=0;wait(cell_done);
 @(negedge clk);cell_write=0;cell_valid=1;@(negedge clk);cell_valid=0;wait(cell_done);
 if(snapshot[115:112]!=12)$fatal(1,"manual read");
 @(negedge clk);stop=1;@(negedge clk);stop=0;check_end(0);
 cfg[8]=1;launch(4,0,0);wait(dut.pass_no==5);@(negedge clk);stop=1;@(negedge clk);stop=0;check_end(9);
 cfg[8]=0;cfg[9]=1;launch(1,0,0);wait(dut.gap);repeat(108000)@(negedge clk);
 if(dut.reads!=0||dut.refreshes!=0)$fatal(1,"legacy gap");
 wait(dut.reads==1);@(negedge clk);stop=1;@(negedge clk);stop=0;check_end(9);
 $display("PASS %0d controller cases, samples %0d",n,samples);$finish;
end
initial begin #2000000000; $fatal(1,"timeout"); end
endmodule
