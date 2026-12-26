`timescale 1ns/1ps
module sequence_tb;
reg clk=0,start=0,advance=0;
always #1 clk=!clk;
reg [255:0] cfg=0;
wire [7:0] algo,phase;
wire [15:0] address;
wire [3:0] value;
wire wr,finished,gap;
wire [31:0] pass_no;
sequence_engine s(clk,1'b0,start,advance,cfg,algo,phase,address,value,wr,finished,gap,pass_no,);
reg [3:0] mem[0:65535];
reg seen[0:65535];
integer i,n,span;
task run(input integer test_id,input integer count,input integer last,input integer reps);
begin
 cfg=0;cfg[7:0]=test_id;cfg[63:48]=last;cfg[79:64]=reps-1;cfg[95:80]=123;
 start=1;advance=0;@(negedge clk);start=0;advance=1;n=0;
 while(!finished)begin
   if(algo==1&&last==65535)begin
     if(address!==((n*40503)&65535))$fatal(1,"permutation");
     if(n<65536)begin if(seen[address]===1'b1)$fatal;seen[address]=1;end
   end
   if(wr)mem[address]=value;else if(mem[address]!==value)$fatal(1,"mismatch %d %d %h",algo,phase,address);
   n=n+1;if(n>count*(last+1)*reps)$fatal(1,"loop");
   @(negedge clk);
 end
 if(n!=count*(last+1)*reps ||pass_no!=reps)$fatal(1,"count %d",n);
 $display("PASS algorithm %0d, %0d operations, %0d passes",test_id,n,reps);
end endtask
initial begin
 run(0,21,65535,1);run(1,16,63,2);run(2,5,63,2);
 for(i=3;i<=6;i=i+1)run(i,2,63,2);
 run(7,8,63,2);run(8,8,63,2);run(9,8,63,2);run(10,16,63,2);
 run(11,10,63,2);run(12,6,63,2);run(13,6,63,2);run(14,2,63,2);run(15,2,576,2);
 run(16,31,63,2);run(17,93,63,2);run(3,2,0,65536);$finish;
end
endmodule
