// All FPGA replies fit a single <= 74 byte raw frame. Backpatch each COBS
// code in local storage before handing the result to the UART.
module dtp_tx(
    input wire clk, rst,
    input wire go, input wire [7:0] kind, cmd, input wire [15:0] seq_id,
    input wire [6:0] size, input wire [511:0] data,
    output wire ready, output wire [7:0] octet, output wire send, input wire busy
);
    localparam IDLE=0, BYTE_IN=1, CRC=2, LOW=3, HIGH=4, LAST=5, DELIM=6, SEND=7;
    reg [2:0] state;
    reg [575:0] shift;
    reg [6:0] remaining, code_addr, pos, read_ptr;
    reg [7:0] code;
    reg [2:0] bit_no;
    reg [15:0] crc;
    reg [7:0] packet[0:75];
    wire [7:0] value = state==LOW ? crc[7:0] :
                       state==HIGH ? crc[15:8] : shift[7:0];
    wire write_code = state==LAST || (state!=DELIM && value==0);
    wire [6:0] waddr = write_code ? code_addr : pos;
    wire [7:0] wdata = write_code ? code : state==DELIM ? 8'd0 : value;
    assign octet = packet[read_ptr];
    assign ready = state==IDLE;
    assign send = state==SEND && !busy;
    always @(posedge clk) begin
        if(state==BYTE_IN || state==LOW || state==HIGH || state==LAST || state==DELIM)
            packet[waddr] <= wdata;
        if(rst) state <= IDLE;
        else begin
            if(state==BYTE_IN || state==LOW || state==HIGH) begin
                pos <= pos+1'b1;
                if(value==0) begin
                    code_addr <= pos;
                    code <= 1;
                end else code <= code+1'b1;
            end
            case(state)
                IDLE: if(go) begin
                    shift <= {data,9'd0,size,seq_id,8'd0,cmd,kind,8'd1};
                    remaining <= size+7'd8;
                    crc <= 16'hffff;
                    code_addr <= 0;
                    pos <= 1;
                    code <= 1;
                    state <= BYTE_IN;
                end
                BYTE_IN: begin
                    shift <= {8'd0,shift[575:8]};
                    remaining <= remaining-1'b1;
                    crc[15:8] <= crc[15:8]^shift[7:0];
                    bit_no <= 7;
                    state <= CRC;
                end
                CRC: begin
                    crc <= {crc[14:0],1'b0} ^ (crc[15] ? 16'h1021 : 16'h0000);
                    bit_no <= bit_no-1'b1;
                    if(bit_no==0) state <= remaining==0 ? LOW : BYTE_IN;
                end
                LOW: state <= HIGH;
                HIGH: state <= LAST;
                LAST: state <= DELIM;
                DELIM: begin
                    read_ptr <= 0;
                    state <= SEND;
                end
                SEND: if(!busy) begin
                    if(read_ptr==pos) state <= IDLE;
                    else read_ptr <= read_ptr+1'b1;
                end
            endcase
        end
    end
endmodule
