// DTP v1, single outstanding request. All logic runs from clk, never from RX.
module dtp #(
    parameter integer CLK_HZ = 189000000,
    parameter integer BAUD = 115200
)(
    input wire clk, rst, rx, output wire tx,
    output reg request, output wire [7:0] cmd, output wire [15:0] seq_id,
    output wire [10:0] len, output wire [511:0] payload,
    input wire respond, input wire [7:0] status, input wire [6:0] size,
    input wire [511:0] data,
    output wire [31:0] crc_errors, framing_errors,
    input wire event_valid, input wire [7:0] event_id, input wire [31:0] event_run
);
    `include "dtp_commands.svh"
    localparam integer DIV = (CLK_HZ+BAUD/2)/BAUD;
    wire rx_strobe, bad_stop, send, busy, pending, tx_ready;
    wire [7:0] rx_byte, tx_byte, reject;
    reg consume, go;
    reg [7:0] reply_type, reply_cmd;
    reg [15:0] reply_seq;
    reg [6:0] reply_size;
    reg [511:0] reply;

    dtp_uart #(.DIV(DIV)) serial(clk,rst,rx,tx,rx_byte,rx_strobe,bad_stop,tx_byte,send,busy);
    dtp_rx #(.GAP(320*DIV)) receiver(clk,rst,rx_byte,rx_strobe,bad_stop,consume,
        pending,cmd,seq_id,len,payload,reject,crc_errors,framing_errors);
    dtp_tx sender(clk,rst,go,reply_type,reply_cmd,reply_seq,reply_size,reply,
        tx_ready,tx_byte,send,busy);

    // Events are hints, not a journal. Coalesce each kind separately and
    // retain its Run ID. A request at a packet boundary always wins.
    reg [8:0] queued;
    reg [31:0] runs[0:8];
    reg [20:0] cooldown;
    reg [3:0] priority_index;
    integer i;
    always @* begin
        priority_index = 0;
        for(i=0;i<9;i=i+1)
            if(queued[i]) priority_index = i[3:0];
    end

    localparam ARBITRATE=0, CHECK=1, WAIT_REPLY=2, ISSUE=3;
    reg [1:0] state;
    reg cached;
    reg [15:0] last_start;
    reg [31:0] last_run;
    always @(posedge clk) begin
        consume <= 0;
        request <= 0;
        go <= 0;
        if(rst) begin
            queued <= 0;
            cooldown <= 0;
            cached <= 0;
            state <= ARBITRATE;
        end else begin
            if(cooldown!=0) cooldown <= cooldown-1'b1;
            case(state)
                ARBITRATE: if(tx_ready && !go) begin
                    if(pending) begin
                        reply_seq <= seq_id;
                        reply_cmd <= cmd;
                        state <= CHECK;
                    end else if(queued!=0 && cooldown==0) begin
                        reply_type <= 3;
                        reply_seq <= 0;
                        reply_cmd <= {4'd0,priority_index}+8'd1;
                        reply_size <= 4;
                        reply[31:0] <= runs[priority_index];
                        queued[priority_index] <= 0;
                        cooldown <= CLK_HZ/200;
                        go <= 1;
                    end
                end
                CHECK: begin
                    if(reject!=0) begin
                        reply_type <= 4;
                        reply_size <= 1;
                        reply[7:0] <= reject;
                        state <= ISSUE;
                    end else if(cmd==DTP_START_TEST && cached && seq_id==last_start && len==0) begin
                        // START replies can be lost. Never restart on the last accepted ID.
                        reply_type <= 2;
                        reply_size <= 4;
                        reply[31:0] <= last_run;
                        state <= ISSUE;
                    end else begin
                        request <= 1;
                        state <= WAIT_REPLY;
                    end
                end
                WAIT_REPLY: if(respond) begin
                    if(status==0 && size<=64) begin
                        reply_type <= 2;
                        reply_size <= size;
                        reply <= data;
                        if(cmd==DTP_START_TEST && size==4) begin
                            cached <= 1;
                            last_start <= seq_id;
                            last_run <= data[31:0];
                        end
                    end else begin
                        reply_type <= 4;
                        reply_size <= 1;
                        reply[7:0] <= status!=0 ? status : 8'd10;
                    end
                    state <= ISSUE;
                end
                ISSUE: begin
                    consume <= 1;
                    go <= 1;
                    state <= ARBITRATE;
                end
            endcase
            if(event_valid && event_id>=1 && event_id<=9) begin
                queued[event_id[3:0]-1'b1] <= 1;
                runs[event_id[3:0]-1'b1] <= event_run;
            end
        end
    end
endmodule
