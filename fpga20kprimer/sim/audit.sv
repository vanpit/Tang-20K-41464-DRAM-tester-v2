`timescale 1ns/1ps
module audit;
reg clk=0,rst_n=0,pll_lock=1,test_read=0,test_write=0,reset_results=0,test_in_progress=0;
reg [1:0] dram_speed_sel;
wire [3:0] dram_io; wire dram_ras,dram_cas,dram_oe,result_fail,dram_ready,dram_power_sw;
reg [7:0] row_address=1,col_address=2;
reg [3:0] test_data=5;
dramroutines old(.clk,.rst_n,.pll_lock,.test_read,.test_write,.test_in_progress,.dram_speed_sel,.row_address,.col_address,.test_data,.dram_io,.dram_ras,.dram_cas,.dram_oe,.result_fail,.dram_ready,.reset_results,.dram_power_sw);
always #2.6455 clk=~clk;
integer n=0,r,c,i;
always @(posedge clk) n=n+1;
always @(negedge dram_ras) r=n;
always @(posedge dram_cas) c=n;
initial begin
 repeat(4) @(negedge clk); rst_n=1;
 for(i=0;i<4;i=i+1)begin
 dram_speed_sel=i;test_in_progress=1;repeat(7) @(negedge clk);
 test_read=1;repeat(4) @(negedge clk);test_read=0;
 @(posedge result_fail);
 $display("V1 profile=%d release=%d sample=%d late=%d ticks",i,c-r,n-r,n-c);
 if(!dram_cas || !dram_oe || n<=c)$fatal;
 test_in_progress=0; @(negedge dram_power_sw);$display("power off with READ=%b",old.state==1);
 wait(dram_ready);reset_results=1;repeat(5) @(negedge clk);reset_results=0;
 end
 $finish;
end
endmodule
