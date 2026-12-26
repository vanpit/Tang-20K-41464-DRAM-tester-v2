module diagnostics #(parameter MULT=7)(
 input clk,rst,start,active,done,wr,input [15:0] addr,input [3:0] expected,actual,mask,
 input [31:0] run_id,pass_no,input [7:0] algo,phase,sample_point,
 input [7:0] index,input [15:0] lookup,
 output reg [3:0] nibble,output reg [191:0] record,output reg [5:0] count,
 output reg [63:0] reads,writes,errors,bits,output reg [31:0] distinct_count,drops,
 output [255:0] dq_counts,output error,output reg clearing);
 reg [3:0] bitmap [0:65535];
 reg [191:0] fifo [0:31];
 reg [191:0] latest;
 reg [63:0] dq [0:3];
 reg [63:0] elapsed;
 reg [15:0] cursor,saved;
 reg [3:0] delta;
 reg pending;
 wire [3:0] diff=(expected^actual)&mask;
 wire [2:0] bit_errors={2'b0,diff[0]}+diff[1]+diff[2]+diff[3];
 wire [2:0] tail_sum={1'b0,bits[1:0]}+bit_errors;
 assign error=done&&!wr&&(|diff);
 assign dq_counts={dq[3],dq[2],dq[1],dq[0]};
 wire [191:0] detail={elapsed,sample_point,4'b0,diff,4'b0,actual,4'b0,expected,addr,phase,algo,pass_no,run_id};
 // Single synchronous read port. A diagnostic read retries on a collision.
 always @(posedge clk)begin
   nibble<=bitmap[error?addr:lookup];
   if(clearing||pending)bitmap[clearing?cursor:saved]<=clearing?4'b0:nibble|delta;
   if(error&&count<32)fifo[count[4:0]]<=detail;
   record<=index==255?latest:fifo[index[4:0]];
 end
 integer i;
 always @(posedge clk)begin
   if(start||rst)begin
     reads<=0;writes<=0;errors<=0;bits<=0;distinct_count<=0;drops<=0;count<=0;
     cursor<=0;clearing<=1;pending<=0;elapsed<=0;
     for(i=0;i<4;i=i+1)dq[i]<=0;
   end else begin
     if(clearing)begin cursor<=cursor+1'b1;if(&cursor)clearing<=0;end
     if(active)elapsed<=elapsed+MULT;
     pending<=error;
     if(pending&&nibble==0)distinct_count<=distinct_count+1'b1;
     if(done&&wr&&!(&writes))writes<=writes+1'b1;
     if(done&&!wr&&!(&reads))reads<=reads+1'b1;
     if(error)begin
       saved<=addr;delta<=diff;latest<=detail;
       if(count<32)count<=count+1'b1;else if(!(&drops))drops<=drops+1'b1;
       if(!(&errors))errors<=errors+1'b1;
       if((&bits[63:2])&&tail_sum[2])bits<=64'hffffffffffffffff;
       else bits<=bits+bit_errors;
       for(i=0;i<4;i=i+1)if(diff[i]&&!(&dq[i]))dq[i]<=dq[i]+1'b1;
     end
   end
 end
endmodule
