module controller #(parameter MULT=7)(
 input clk,fast,rst,fast_rst,start,manual,stop,pause,resume,cell_valid,cell_write,
 input [15:0] cell_addr,input [3:0] cell_data,input [255:0] cfg,input [63:0] timing,input [31:0] trig,
 input [7:0] index,input [15:0] lookup,output [3:0] nibble,output [191:0] record,output [5:0] count,
 output [255:0] dq_counts,output [511:0] snapshot,output reg [31:0] run_id,
 output reg [7:0] state,output reg power,enabled,output busy,cell_done,error,clearing,
 output reg [7:0] event_id,
 output ras,cas,we,oe,dir,disabled,drive,output [7:0] a,output trigger,output [3:0] dout,input [3:0] din,output [63:0] health);
 localparam OFF=0,INIT=1,READY=2,RUN=3,PAUSING=4,PAUSED=5,STOPPING=6,COMPLETE=7,FAILED=8,ABORTED=9,FAULT=10;
 // Survives a warm loss of lock. Initial value is loaded at FPGA configuration.
 reg has_locked=0;
 reg [3:0] stage;
 localparam IDLE=0,POWER_ON=1,STABLE=2,ENABLE=3,INITIALIZE=4,TEST=5,DRAIN=6,ISOLATE=7,DOWN=8;
 reg [31:0] timer,watchdog,refreshes,late;
 reg [16:0] budget;
 reg [7:0] init_left,row,old_phase,terminal;
 reg [15:0] tx_addr,manual_addr;
 reg [3:0] tx_data,manual_data;
 reg tx_wr,tx_ref,req,outstanding,manual_mode,manual_pending,manual_wr,settle;
 wire ack;
 reg [1:0] ack_sync;
 reg return_ack;
 reg [3:0] return_value,events;
 reg [3:0] captured;
 wire [3:0] result;
 wire [7:0] algo,phase;
 wire [15:0] addr;
 wire [3:0] value;
 wire wr,finished,gap;
 wire [31:0] pass_no;
 wire [63:0] reads,writes,errors,bits;
 wire [31:0] distinct_count,drops;
 wire done=outstanding&&ack_sync[1]==req;
 wire [3:0] cursor;
 // 27 MHz supervisor: rst is asynchronously asserted and synchronously released by LOCK.
 reg previous_lock=0, interrupted=0;
 reg [31:0] losses=0;
 always @(posedge clk)begin
   previous_lock<=!rst;
   if(previous_lock&&rst)begin
     if(!(&losses))losses<=losses+1'b1;
     interrupted<=busy&&!manual_mode;
   end
 end
 reg probing;
 reg [5:0] probe_index;
 reg [3:0] seen_high,seen_low,mismatch;
 reg [2:0] presence; // 0 unchecked, 1 responsive, 2 constant, 3 stuck bit, 4 inconsistent
 assign health={10'b0,probe_index,mismatch,seen_high,seen_low,interrupted,|losses,2'b0,losses};
 wire advance=done&&!tx_ref&&!manual_mode&&!probing;
 function automatic [3:0] pattern(input [2:0] group);
   case(group)
    0:pattern=0;1:pattern=15;2:pattern=5;3:pattern=10;4:pattern=3;default:pattern=12;
   endcase
 endfunction
 // Four writes before any read. The final drive differs from the first expected nibble.
 wire [3:0] probe_data=pattern(probe_index[5:3]) ^ { {2{probe_index[0]}},{2{probe_index[1]}} };
 wire [15:0] probe_addr={ {8{probe_index[1]}},{8{probe_index[0]}} };
 wire [3:0] changed=seen_low&seen_high;
 wire [3:0] probe_diff=(captured^tx_data)&cfg[19:16];

 assign busy=stage!=IDLE;
 assign cell_done=done&&!tx_ref&&manual_mode;
 assign snapshot={late,refreshes,drops,distinct_count,bits,errors,writes,reads,4'b0,presence,!rst,cursor,captured,addr,pass_no,run_id,7'b0,power,phase,algo,state};
 sequence_engine seq(clk,rst,start,advance,cfg,algo,phase,addr,value,wr,finished,gap,pass_no,cursor);
 diagnostics #(.MULT(MULT)) stats(clk,rst,start,busy,advance,tx_wr,tx_addr,tx_data,captured,cfg[19:16],
    run_id,pass_no,algo,phase,timing[23:16],index,lookup,nibble,record,count,reads,writes,errors,bits,
    distinct_count,drops,dq_counts,error,clearing);
 // Falling edge separates the PLL and reference clock insertion delays.
 always @(negedge fast)begin return_ack<=ack;return_value<=result;end
 reg [95:0] schedule /* synthesis syn_preserve=1 */;
 always @(posedge clk)schedule<={timing,trig};
 always @(posedge clk)events<={old_phase!=phase,start,error&&errors==0,error};
 phy bus(fast,fast_rst,req,tx_addr,tx_data,tx_wr,tx_ref,schedule[95:32],schedule[31:0],events[0],events[1],events[2],events[3],
    ack,result,ras,cas,we,oe,dir,disabled,drive,a,trigger,dout,din);
 wire refresh_enabled=manual_mode||(!cfg[10]&&algo!=15);
 wire due=budget[16]||budget<=MULT;
 wire limit_hit=cfg[127:96]!=0 && errors>=cfg[127:96];
 wire [31:0] pause_ticks=algo==15 ? cfg[143:128]*27000:108000;
 task launch(input is_refresh,input [15:0] location,input writing,input [3:0] val);
   begin
     tx_ref<=is_refresh;tx_addr<=location;tx_wr<=writing;tx_data<=val;
     req<=~req;outstanding<=1;
   end
 endtask
 always @(posedge clk)begin
   ack_sync<={ack_sync[0],return_ack};captured<=return_value;old_phase<=phase;
   event_id<=0;settle<=advance;
   if(rst)begin
     probing<=0;presence<=0;probe_index<=0;seen_high<=0;seen_low<=0;mismatch<=0;
     stage<=IDLE;state<=has_locked?FAULT:OFF;power<=0;enabled<=0;outstanding<=0;req<=0;
     if(!has_locked)run_id<=0;timer<=0;manual_mode<=0;manual_pending<=0;
     late<=0;refreshes<=0;tx_ref<=0;tx_wr<=0;tx_addr<=0;tx_data<=0;
   end else begin
     has_locked<=1;
     if(timer!=0)timer<=timer-1'b1;
     if(done)outstanding<=0;
     if(error)event_id<=count==32&&drops==0?9:5;
     else if(advance&&addr[11:0]==0)event_id<=3;
     else if(old_phase!=phase&&state==RUN)event_id<=4;
     if(cell_valid)begin
       manual_pending<=1;manual_addr<=cell_addr;manual_data<=cell_data;manual_wr<=cell_write;
     end
     case(stage)
       IDLE:if(start||manual)begin
         probing<=!manual&&!cfg[14];probe_index<=0;presence<=0;
         seen_high<=0;seen_low<=0;mismatch<=0;
         manual_mode<=manual;manual_pending<=0;
         if(start)begin run_id<=run_id+1'b1;event_id<=2;refreshes<=0;late<=0;end
         state<=INIT;stage<=POWER_ON;terminal<=OFF;
       end
       POWER_ON:begin power<=1;timer<=cfg[191:176]*27;stage<=STABLE;end
       STABLE:if(timer==0)begin enabled<=1;timer<=cfg[207:192]*27;stage<=ENABLE;end
       ENABLE:if(timer==0)begin init_left<=cfg[175:168];stage<=INITIALIZE;end
       INITIALIZE:if(done&&probing&&!tx_ref)begin
         probe_index<=probe_index+1'b1;
         if(!tx_wr)begin
           seen_high<=seen_high|captured;seen_low<=seen_low|~captured;
           mismatch<=mismatch|probe_diff;
         end
       end else if(!outstanding)begin
         if(init_left!=0)begin
           launch(1,{init_left,8'b0},0,0);init_left<=init_left-1'b1;
         end else if(probing&&probe_index<48)begin
           launch(0,probe_addr,!probe_index[2],probe_data);
         end else if(probing)begin
           probing<=0;
           presence<=!mismatch?1:!(changed&cfg[19:16])?2:|(cfg[19:16]&~changed)?3:4;
           if(|mismatch&&!cfg[15])begin stage<=DRAIN;state<=STOPPING;terminal<=FAILED;end
         end else if(!clearing)begin
           state<=manual_mode?READY:RUN;stage<=TEST;row<=0;budget<=cfg[159:144];
           watchdog<=270000000;event_id<=1;
         end
       end
       TEST:begin
         if(manual_mode&&watchdog!=0)watchdog<=watchdog-1'b1;
         if(cell_valid)watchdog<=270000000;
         if(pause&&state==RUN)state<=PAUSING;
         if(resume&&state==PAUSED)state<=RUN;
         if(state==PAUSING&&!outstanding)state<=PAUSED;
         // Absolute cadence: carry unused fraction into the next interval.
         if(gap)begin timer<=pause_ticks;budget<=cfg[159:144];end
         else if(timer==0&&refresh_enabled)begin
           if(!due)budget<=budget-MULT;
           else if(!outstanding)begin
             launch(1,{row,8'b0},0,0);row<=row==cfg[167:160]?0:row+1'b1;
             budget<=budget+cfg[159:144]-MULT;
             if(!(&refreshes))refreshes<=refreshes+1'b1;
           end else begin
             budget<=budget-MULT;
             if(budget[16]&&budget<17'd130762)begin
               late<=late+1'b1;stage<=DRAIN;state<=STOPPING;terminal<=FAULT;
             end
           end
         end
         if(!outstanding&&!settle&&!gap&&timer==0&&(!refresh_enabled||!due))begin
           if(manual_mode&&manual_pending)begin
             launch(0,manual_addr,manual_wr,manual_data);manual_pending<=0;
           end else if(state==RUN&&!pause&&!finished&&!limit_hit&&!stop)launch(0,addr,wr,value);
         end
         if(!manual_mode&&(finished||limit_hit))begin
           state<=STOPPING;stage<=DRAIN;terminal<=errors!=0||presence>1?FAILED:COMPLETE;
         end
         if(manual_mode&&watchdog==0&&!manual_pending&&!cell_valid)begin
           state<=STOPPING;stage<=DRAIN;terminal<=OFF;
         end
       end
       DRAIN:if(!outstanding)begin enabled<=0;timer<=16;stage<=ISOLATE;end
       ISOLATE:if(timer==0)begin power<=0;stage<=DOWN;end
       DOWN:begin
         state<=terminal;stage<=IDLE;event_id<=terminal==FAULT?8:terminal==ABORTED?7:6;
       end
       default:begin power<=0;enabled<=0;stage<=IDLE;state<=FAULT;event_id<=8;end
     endcase
     if(stop&&stage!=IDLE&&stage<=TEST)begin
       state<=STOPPING;stage<=DRAIN;terminal<=manual_mode?OFF:ABORTED;
     end
   end
 end
endmodule
