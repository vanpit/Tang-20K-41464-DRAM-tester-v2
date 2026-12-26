// Test the RMW port under concurrent lookup, independent of the UART.
module stats_tb;
  reg clk=0,rst=1,start=0,done=0,wr=0;
  reg [15:0] addr=0,lookup=0;
  reg [3:0] actual=0;
  wire [3:0] nibble;
  wire clearing;
  always #5 clk=~clk;
  diagnostics dut(.clk(clk),.rst(rst),.start(start),.active(1'b1),.done(done),.wr(wr),
    .addr(addr),.expected(4'b0),.actual(actual),.mask(4'hf),.run_id(32'd1),.pass_no(32'd1),
    .algo(8'd0),.phase(8'd0),.sample_point(8'd25),.index(8'hff),.lookup(lookup),
    .nibble(nibble),.clearing(clearing));
  task automatic retire(input [15:0] a,input [3:0] d);
    begin
      @(negedge clk);addr=a;actual=d;done=1;lookup=~a;
      @(negedge clk);done=0;
      repeat(2) @(negedge clk);
      if(nibble!==dut.bitmap[~a]) $fatal(1,"lookup did not recover");
    end
  endtask
  initial begin
    @(negedge clk);rst=0;wait(!clearing);
    retire(0,1);retire(0,4);retire(16'hffff,2);
    if(dut.bitmap[0]!==5||dut.bitmap[65535]!==2||dut.distinct_count!==2||
       dut.errors!==3||dut.bits!==3) $fatal(1,"RMW mismatch");
    dut.bits=64'hfffffffffffffffc;
    dut.reads='1;dut.errors='1;dut.dq[0]='1;
    retire(0,1);
    if(dut.bits!==64'hfffffffffffffffd) $fatal(1,"premature saturation");
    retire(0,15);
    if(!(&dut.bits)||!(&dut.reads)||!(&dut.errors)||!(&dut.dq[0])) $fatal(1,"counter wrapped");
    repeat(35) retire(0,1);
    if(dut.count!==32||dut.drops!==8||dut.distinct_count!==2||dut.bitmap[0]!==15)
       $fatal(1,"overflow affected map");
    @(negedge clk);start=1;@(negedge clk);start=0;wait(!clearing);
    if(dut.bitmap[0]!==0||dut.bitmap[65535]!==0||dut.count!==0||dut.errors!==0)
       $fatal(1,"new run");
    $display("PASS stats: saturation, OR, lookup, distinct, overflow, clear");
    $finish;
  end
endmodule
