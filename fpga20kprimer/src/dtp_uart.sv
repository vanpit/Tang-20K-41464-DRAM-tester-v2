// Full duplex UART. A low STOP never produces valid data; require idle after break.
module dtp_uart #(
    parameter integer DIV = 1641
)(
    input wire clk, rst, rx, output wire tx,
    output reg [7:0] rx_byte, output reg rx_strobe, bad_stop,
    input wire [7:0] tx_byte, input wire send, output wire busy
);
    (* ASYNC_REG="TRUE" *) reg [1:0] sync_rx;
    reg [15:0] rx_timer, tx_timer;
    reg [3:0] rx_bit, tx_bits;
    reg [7:0] shift_rx;
    reg [9:0] shift_tx;
    assign busy = tx_bits != 0;
    assign tx = shift_tx[0];

    always @(posedge clk) begin
        sync_rx <= {sync_rx[0],rx};
        bad_stop <= 0;
        rx_strobe <= 0;
        if (rst) begin
            sync_rx <= 3;
            rx_bit <= 0;
            rx_timer <= 0;
        end else if (rx_bit==0) begin
            if (!sync_rx[1]) begin
                rx_timer <= DIV/2-1;
                rx_bit <= 1;
            end
        end else if (rx_bit==11) begin
            if(sync_rx[1]) rx_bit <= 0;
        end else if (rx_timer!=0)
            rx_timer <= rx_timer-1'b1;
        else begin
            rx_timer <= DIV-1;
            rx_bit <= rx_bit+1'b1;
            case(rx_bit)
                1: if(sync_rx[1]) rx_bit <= 0; // glitch shorter than half a bit
                10: begin
                    rx_strobe <= sync_rx[1];
                    bad_stop <= !sync_rx[1];
                    rx_byte <= shift_rx;
                    rx_bit <= sync_rx[1] ? 0 : 11;
                end
                default: shift_rx <= {sync_rx[1],shift_rx[7:1]};
            endcase
        end

        if(rst) begin
            tx_bits <= 0;
            shift_tx <= 10'h3ff;
            tx_timer <= 0;
        end else if(!busy) begin
            if(send) begin
                shift_tx <= {1'b1,tx_byte,1'b0};
                tx_bits <= 10;
                tx_timer <= DIV-1;
            end
        end else if(tx_timer!=0)
            tx_timer <= tx_timer-1'b1;
        else begin
            tx_timer <= DIV-1;
            shift_tx <= {1'b1,shift_tx[9:1]};
            tx_bits <= tx_bits-1'b1;
        end
    end
endmodule
