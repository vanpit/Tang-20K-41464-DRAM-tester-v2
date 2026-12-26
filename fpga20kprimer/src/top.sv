module top #(parameter MULT=7, DDR=1, TRACE=1)(
 input clk,input_button,uart_rx,output uart_tx,oscilloscope_trigger,
 output dram_power_sw,dram_io_chip_oe,dram_io_chip_dir,dram_oe,dram_we,dram_ras,dram_cas,
 output dram_oe_we_ras_cas_chip_ce,dram_addr_chip_ce,output [7:0] dram_addr,
 inout [3:0] dram_io,output led_ready,led_ok,led_fail);
 wire fast,lock_raw;
 Gowin_rPLL pll(fast,lock_raw,clk);
 reg [3:0] release_main=0,release_fast=0;
 always @(posedge clk or negedge lock_raw)
   if(!lock_raw)release_main<=0;else release_main<={release_main[2:0],1'b1};
 always @(posedge fast or negedge lock_raw)
   if(!lock_raw)release_fast<=0;else release_fast<={release_fast[2:0],1'b1};
 wire rst=!release_main[3],fast_rst=!release_fast[3];
 reg [1:0] btn;
 reg [18:0] debounce;
 reg pressed,button,armed;
 always @(posedge clk)begin
   btn<={btn[0],!input_button};button<=0;
   if(rst)begin pressed<=1;debounce<=0;armed<=0;end
   else if(btn[1]==pressed)debounce<=0;
   else if(&debounce)begin
     debounce<=0;pressed<=btn[1];armed<=1;button<=btn[1]&&armed;
   end else debounce<=debounce+1'b1;
 end
 wire request,respond;
 wire [7:0] cmd,status,event_id,state,leds;
 wire [15:0] seq_id;
 wire [10:0] len;
 wire [6:0] size;
 wire [511:0] payload,data,snapshot;
 wire [31:0] crc_errors,framing_errors,run_id,trig;
 wire [255:0] cfg,dq_counts;
 wire [63:0] timing,health;
 wire [415:0] metrics;
 wire start,manual,stop,pause,resume,cell_valid,cell_done,busy,error,clearing;
 wire [15:0] lookup;
 wire [3:0] nibble,dout;
 wire [191:0] record;
 wire [5:0] count;
 wire power,enabled,drive,disabled;
 dtp #(.CLK_HZ(27000000)) link(clk,rst,uart_rx,uart_tx,request,cmd,seq_id,len,payload,respond,status,size,data,
    crc_errors,framing_errors,|event_id,event_id,run_id);
 registers #(.MULT(MULT),.DDR(DDR),.TRACE(TRACE)) regs(clk,rst,button,request,cmd,len,payload,respond,status,size,data,
    crc_errors,framing_errors,run_id,state,snapshot,dq_counts,busy,error,clearing,cell_done,count,record,nibble,
    lookup,cfg,timing,trig,start,manual,stop,pause,resume,cell_valid,leds,health,metrics);
 controller #(.MULT(MULT),.DDR(DDR),.TRACE(TRACE)) core(clk,fast,rst,fast_rst,start,manual,stop,pause,resume,cell_valid,cmd==8'h41,
    payload[15:0],payload[19:16],cfg,timing,trig,payload[7:0],lookup,nibble,record,count,dq_counts,snapshot,
    run_id,state,power,enabled,busy,cell_done,error,clearing,event_id,
    dram_ras,dram_cas,dram_we,dram_oe,dram_io_chip_dir,disabled,drive,dram_addr,oscilloscope_trigger,dout,dram_io,health,metrics);
 // Independent of both running clocks when LOCK falls.
 assign dram_power_sw=power&&!rst;
 assign dram_addr_chip_ce=!enabled||rst;
 assign dram_oe_we_ras_cas_chip_ce=!enabled||rst;
 assign dram_io_chip_oe=disabled||rst||!enabled;
 assign dram_io=drive&&!rst&&enabled?dout:4'bz;
 wire lamp_test=leds[7]&&!busy&&!rst;
 assign led_ready=lamp_test?!leds[0]:rst||busy;
 assign led_ok=lamp_test?!leds[1]:state!=7||snapshot[123:121]!=1||rst;
 assign led_fail=lamp_test?!leds[2]:!(state==8||state==10);
endmodule
