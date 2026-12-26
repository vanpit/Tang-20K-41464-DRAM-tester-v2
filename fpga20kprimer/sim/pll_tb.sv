`timescale 1ns/1ps
// Use the behavioral clock source from dtp_top_tb. Only T2, configuration,
// PAUSE and the PLL fault are injected; power and bus pins are observed.
module pll_tb;
reg clk=0,input_button=1,uart_rx=1;
always #18.519 clk=!clk;
wire uart_tx,oscilloscope_trigger,dram_power_sw,dram_io_chip_oe,dram_io_chip_dir;
wire dram_oe,dram_we,dram_ras,dram_cas,dram_oe_we_ras_cas_chip_ce,dram_addr_chip_ce;
wire [7:0] dram_addr;
tri [3:0] dram_io;
wire led_ready,led_ok,led_fail;
top dut(.*);
dram41464 chip(dram_power_sw,!dram_addr_chip_ce,dram_ras,dram_cas,dram_we,dram_oe,
 dut.drive,dram_io_chip_dir,dram_io_chip_oe,dram_addr,dram_io,150,0,16'd0);
integer i;
reg [255:0] config_word;
initial begin
 wait(!dut.rst);repeat(10)@(negedge clk);
 if(dut.health[31:0]!=0||dut.state!=0)$fatal(1,"cold");
 config_word=dut.cfg;config_word[191:176]=250;config_word[207:192]=200;
 for(i=0;i<8;i=i+1)begin
   if(i!=0)begin
     config_word[7:0]=i==6?15:3;
     force dut.cfg=config_word;
     force dut.button=1;@(negedge clk);release dut.button;
     wait(dut.busy);
   end
   case(i)
     1:wait(dram_power_sw&&!dram_addr_chip_ce);
     2:wait(dut.state==3&&!dram_cas&&dram_we);
     3:wait(dut.state==3&&!dram_cas&&!dram_we);
     4:wait(dut.state==3&&!dram_ras&&dut.core.bus.refreshing);
     5:begin wait(dut.state==3);@(negedge clk);force dut.pause=1;@(negedge clk);release dut.pause;wait(dut.state==5);end
     6:wait(dut.core.gap);
     7:wait(!uart_tx);
   endcase
   #1 dut.pll.lock=0;#1;
   if(dram_power_sw||!dram_io_chip_oe||!dram_addr_chip_ce||!dram_oe_we_ras_cas_chip_ce||!led_ok)$fatal(1,"isolation");
   repeat(10)@(negedge clk);release dut.cfg;dut.pll.lock=1;
   wait(!dut.rst);repeat(20)@(negedge clk);
   if(dut.state!=10||dut.health[31:0]!=i+1||dut.health[35]!=(i!=0)||dut.busy||dram_power_sw)$fatal(1,"loss %d",i);
   $display("PASS PLL case %d health=%h",i,dut.health);
 end
 $finish;
end
initial begin #50000000;$fatal(1,"timeout %d",i);end
endmodule