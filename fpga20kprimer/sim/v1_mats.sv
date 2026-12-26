`timescale 1ns/1ps
module Gowin_rPLL(output reg clkout=0,output reg lock=0,input clkin);
 initial #100 lock=1;
 always #2.646 clkout=!clkout;
endmodule
module v1_mats;
 reg clk=0;
 always #18.522 clk=!clk;
 wire dram_cas,dram_we;
 wire [3:0] dram_io;
 main old(.clk,.input_button(1'b1),.uart_rx(1'b1),.dram_cas,.dram_we,.dram_io);
 integer writes=0;
 time last,first;
 initial begin
   wait(old.rst_n);repeat(10)@(negedge clk);
   force old.btn_start_test=1;@(negedge clk);release old.btn_start_test;
   wait(old.test_stage==3 && !old.dram_op_pending);
   @(negedge clk);
   old.test_mode_mats=1;
   repeat(65537)begin
     @(negedge dram_cas);
     if(!dram_we)begin
       if(writes==0)first=$time;
       if(old.row_address_latch==0)last=$time;
       writes=writes+1;
     end else begin
       $display("V1 writes=%0d row0_gap_ns=%0d full_write_ns=%0d",writes,$time-last,$time-first);
       if(writes!=65536 || $time-last<4000000)$fatal;
       $finish;
     end
   end
   $fatal;
 end
 initial begin #60000000;$fatal(1,"timeout"); end
endmodule
