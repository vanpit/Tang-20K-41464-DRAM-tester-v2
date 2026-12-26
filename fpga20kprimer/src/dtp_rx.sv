// Streaming COBS RX. Keep a two-octet tail so the CRC never includes itself.
// Decode the complete 1024-byte envelope even when the command layer is smaller.
module dtp_rx #(
    parameter integer GAP=525120
)(
    input wire clk, rst,
    input wire [7:0] octet, input wire strobe, bad_stop,
    input wire consume, output reg pending,
    output reg [7:0] cmd, output reg [15:0] seq_id, output reg [10:0] len,
    output reg [511:0] payload, output reg [7:0] reject,
    output reg [31:0] crc_errors, framing_errors
);
    reg [23:0] idle;
    reg active, discard, insert_zero;
    reg [7:0] left;
    reg [10:0] count;
    reg [7:0] version, kind, flags;
    reg [4:0] len_high;
    reg [15:0] crc, tail;
    reg [3:0] bits_left;
    reg raw_valid, finish;
    reg [7:0] raw_byte;

    // One encoded character produces at most one raw character. A code
    // implies a zero BEFORE that block, except after 0xff and at SOF.
    always @(posedge clk) begin
        raw_valid <= 0;
        finish <= 0;
        if(rst) begin
            idle <= 0;
            active <= 0;
            discard <= 0;
            insert_zero <= 0;
            left <= 0;
            framing_errors <= 0;
        end else if(bad_stop || (active && idle==GAP-1)) begin
            idle <= 0;
            active <= bad_stop;
            discard <= bad_stop;
            left <= 0;
            insert_zero <= 0;
            if(!discard || bad_stop)
                if(!(&framing_errors)) framing_errors <= framing_errors+1'b1;
        end else if(strobe) begin
            idle <= 0;
            if(octet==0) begin
                active <= 0;
                discard <= 0;
                left <= 0;
                insert_zero <= 0;
                if(active && !discard && left==0 && count>=10)
                    finish <= 1;
                else if(active && !(&framing_errors))
                    framing_errors <= framing_errors+1'b1;
            end else begin
                active <= 1;
                if(pending || count>=1035) discard <= 1;
                else if(!discard) begin
                    if(left==0) begin
                        raw_valid <= insert_zero;
                        raw_byte <= 0;
                        left <= octet-1'b1;
                        insert_zero <= octet!=255;
                    end else begin
                        raw_valid <= 1;
                        raw_byte <= octet;
                        left <= left-1'b1;
                    end
                end
            end
        end else if(active) idle <= idle+1'b1;
    end

    // Header and payload are stable until the dispatcher accepts the packet.
    always @(posedge clk) begin
        if(consume) pending <= 0;
        if(rst) begin
            count <= 0;
            bits_left <= 0;
            crc <= 16'hffff;
            pending <= 0;
            crc_errors <= 0;
        end else if(finish) begin
            if(crc!=tail) begin
                if(!(&crc_errors)) crc_errors <= crc_errors+1'b1;
            end else begin
                pending <= 1;
                if(version!=1) reject <= 6;
                else if(kind!=1 || flags!=0 || len_high!=0 ||
                    len>64 || count!=len+11'd10) reject <= 4;
                else reject <= 0;
            end
            count <= 0;
            crc <= 16'hffff;
            bits_left <= 0;
        end else if(!active) begin
            count <= 0;
            bits_left <= 0;
            crc <= 16'hffff;
        end else if(raw_valid) begin
            count <= count+1'b1;
            tail <= {raw_byte,tail[15:8]};
            if(count>=2) begin
                crc[15:8] <= crc[15:8]^tail[7:0];
                bits_left <= 8;
            end
            case(count)
                0: version <= raw_byte;
                1: kind <= raw_byte;
                2: cmd <= raw_byte;
                3: flags <= raw_byte;
                4: seq_id[7:0] <= raw_byte;
                5: seq_id[15:8] <= raw_byte;
                6: len[7:0] <= raw_byte;
                7: {len_high,len[10:8]} <= raw_byte;
                default: if(count<72 && count<11'd8+len)
                    payload[(count[6:0]-7'd8)*8+:8] <= raw_byte;
            endcase
        end else if(bits_left!=0) begin
            crc <= {crc[14:0],1'b0} ^ (crc[15] ? 16'h1021 : 16'h0000);
            bits_left <= bits_left-1'b1;
        end
    end
endmodule
