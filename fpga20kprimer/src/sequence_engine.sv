// One advance per completed memory transaction. March element sub-operations
// share an address. The retained-row cursor never crosses a row during a gap.
module sequence_engine(
 input clk,rst,start,advance, input [255:0] cfg,
 output reg [7:0] algo,phase,output reg [15:0] address,output reg [3:0] value,
 output reg wr,output reg finished,gap,output reg [31:0] pass_no,output [3:0] cursor);
 wire [7:0] suite=cfg[7:0];
 wire [15:0] lo=cfg[47:32],hi=cfg[63:48],seed=cfg[95:80];
 wire [15:0] step=cfg[12]?16'd256:16'd1;
 wire permute=algo==1 && lo==0 && hi==65535 && !cfg[12];
 reg [15:0] lfsr,base;
 reg [1:0] subop;
 wire march=algo==2 || (algo>=11&&algo<=13);
 wire down=(march ? ((algo==11)?(phase==3||phase==4):phase==2) : 1'b0)^cfg[11];
 assign cursor={finished,down,subop};
 wire last_addr=permute ? (address==(down?16'h9e36:16'h61c9)) : address==(down?lo:hi);
 wire last_row=address[7:0]==255 || address==hi || cfg[12];
 wire [15:0] delta=permute?16'h9e37:step;
 wire [15:0] first=cfg[11]?hi:lo;
 wire [3:0] folded=address[3:0]^address[7:4]^address[11:8]^address[15:12];
 reg [3:0] mask;
 reg [7:0] final_phase;
 reg [1:0] final_sub;
 always @* begin
   case(phase[3:1])
    0:mask=5;1:mask=10;2:mask=3;3:mask=12;4:mask=6;5:mask=9;6:mask=15;default:mask=0;
   endcase
   final_phase=1;final_sub=0;wr=!phase[0];value=0;
   case(algo)
    1:begin value=folded^mask;final_phase=15;end
    2,11,12,13:begin
      final_phase=(algo==11)?5:((algo==12)?3:2);
      wr=phase==0 || subop==1;
      if(phase!=0 && !((algo==11||algo==12)&&phase==final_phase))begin
        final_sub=(algo==13&&phase==2)?2:1;
        value={4{(subop==0)?!phase[0]:(subop==1&&phase[0])}};
      end
    end
    4:value=15;
    5,6:value=(address[8]^address[0]^(algo==6))?4'ha:4'h5;
    7,8,10:begin
      value=(4'b1<<phase[2:1])^{4{algo==8 || phase[3]}};
      final_phase=algo==10?15:7;
    end
    9:begin
      final_phase=7;
      case(phase[2:1])
        0:value=address[3:0];1:value=address[7:4];2:value=address[11:8];3:value=address[15:12];
      endcase
    end
    14:value=lfsr[3:0];
    15:value=cfg[227:224];
   endcase
 end
 wire [7:0] initial_algo=(suite==0||suite>=16)?1:suite;
 wire [7:0] next_algo=algo==1 && suite!=1 ? 2 :
    (suite==16 && algo==2)?11:(suite==17 && algo<14)?algo+1'b1:0;
 always @(posedge clk) begin
   gap<=0;
   if(rst||start) begin
     address<=first;base<=lo;algo<=initial_algo;phase<=0;subop<=0;
     pass_no<=1;finished<=0;lfsr<=seed;
   end else if(advance && !finished) begin
     if(subop!=final_sub)subop<=subop+1'b1;
     else begin
       subop<=0;
       if(algo==15 && last_row && wr)begin
         phase<=1;gap<=1;address<=base;
       end else if(!last_addr)begin
         address<=down?address-delta:address+delta;
         lfsr<={lfsr[14:0],lfsr[15]^lfsr[13]^lfsr[12]^lfsr[10]};
         if(algo==15 && last_row)begin base<=address+step;phase<=0;end
       end else begin
         lfsr<=seed;address<=first;
         if(phase!=final_phase)begin
           phase<=phase+1'b1;
           if(algo==1&&wr&&cfg[9])gap<=1;
           if(march && ((phase==1 && algo!=11)||(phase==2 && algo==11)))
              address<=cfg[11]?lo:hi;
           else if(algo==11&&phase==3)address<=cfg[11]?lo:hi;
         end else begin
           phase<=0;base<=lo;
           if(next_algo!=0)algo<=next_algo;
           else if(cfg[8]||pass_no<={16'b0,cfg[79:64]})begin
              algo<=initial_algo;if(!(&pass_no))pass_no<=pass_no+1'b1;
           end else finished<=1;
         end
       end
     end
   end
 end
endmodule
