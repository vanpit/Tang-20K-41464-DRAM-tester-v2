`timescale 1ns/1ps
// Independent edge-driven socket model; time values in ns.
module dram41464 #(parameter TPOWER=200000, TRP=90, TRAS=80, TRC=160, TAH=15, TAS=5,
    TOFF=20, BOARD=6, RET=4000000)(
 input power,enabled,ras,cas,we,oe,drive,dir,disabled,
 input [7:0] a, inout [3:0] dq,input integer access_ns,input integer fault,input [15:0] bad);
 wire # (BOARD) r=ras|!enabled, c=cas|!enabled, w=we|!enabled, o=oe|!enabled;
 wire [7:0] # (BOARD) addr=a;
 wire [3:0] # (BOARD) din=dq;
 reg [3:0] residual;
 reg [3:0] mem[0:65535],q;
 reg [7:0] row;
 time last[0:255],rise,fall,changed,powered,cc,dc;
 integer init=0;
 reg expired,has_col;
 wire [15:0] raw={row,addr};
 wire [15:0] key=fault==8 ? raw&16'hfffe : raw;
 wire reading=power && !r && !c && w && !o && !disabled && !dir && fault!=13;
 wire [3:0] #(BOARD,BOARD,TOFF) bus=reading?q:4'bz;
 assign dq=bus;
 always @(posedge power) begin init=0;powered=$time;rise=0;fall=0;end
 always @(negedge power) begin init=0;q=4'bx;end
 always @(addr) begin
   if(!r && $time-fall<TAH)$fatal(1,"row hold");
   if(!c && $time-cc<TAH)$fatal(1,"column hold");
   changed=$time;
 end
 always @(din)begin
   if(!w&&!c&&$time-cc<20)$fatal(1,"data hold");
   dc=$time;
 end
 always @(negedge r) if(power)begin
   if($time-powered<TPOWER || (rise && $time-rise<TRP) || (fall && $time-fall<TRC) || $time-changed<TAS)$fatal(1,"RAS timing");
   row=addr;fall=$time;has_col=0;q=4'bx;
   expired=($time-last[row]>RET);last[row]=$time;
   if(expired && fault==12) for(integer k=0;k<256;k=k+1)mem[{row,k[7:0]}]=0;
 end
 always @(posedge r) if(power && enabled && fall) begin
   if($time-fall<TRAS || !c)$fatal(1,"RAS width");
   rise=$time;if(!has_col)init=init+1;
 end
 integer delay_ns;
 reg [3:0] val;
 always @(negedge c) if(power) begin
   if(init<8||r||$time-changed<TAS||$time-fall<15)$fatal(1,"CAS setup/init");
   cc=$time;has_col=1;
   if(!w)begin
      if(!drive||!dir||disabled||!o||$isunknown(din)||$time-dc<5)$fatal(1,"write setup");
      residual=din;
      if(fault!=9 || key!=bad || mem[key][0]!==1'b0)mem[key]=din;
      if(fault==10&&key==bad)mem[key^16'h1]=~mem[key^16'h1];
   end else begin
      if(drive || dir || disabled)$fatal(1,"read contention");
      val=mem[key];
      case(fault)
        1:val=val&14;2:val=val|1;
        3,4,5:if(key==bad)val=~val;
        6:if(row==bad[15:8])val=~val;
        7:if(addr==bad[7:0])val=~val;
        11:val=val^4;
        14:val=~val;16:val=15;17:val=0;18:val=residual;19:val=val|4;
      endcase
      delay_ns=access_ns-($time-fall);
      if(delay_ns<access_ns/2)delay_ns=access_ns/2;
      if(delay_ns<30)delay_ns=30;
      q<=#(delay_ns)val;
   end
 end
 always @(posedge c)if(power&&enabled&&has_col&&$time-cc<35)$fatal(1,"CAS width");
endmodule
