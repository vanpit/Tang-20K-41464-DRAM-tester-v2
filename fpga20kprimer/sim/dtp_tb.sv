`timescale 1ns/1ps
// UART pin-level harness. The command stub only acknowledges HELLO, echoes PING,
// and returns monotonic IDs for START, so duplicate execution is observable.
module dtp_tb;
    parameter integer DIV=12;
    reg clk=0, rst=1, rx=1;
    always #2.6455 clk=~clk;
    wire tx, request;
    wire [7:0] cmd;
    wire [15:0] seq_id;
    wire [10:0] len;
    wire [511:0] payload;
    reg respond=0, event_valid=0;
    reg [7:0] status, event_id;
    reg [6:0] size;
    reg [511:0] data;
    wire [31:0] crc_errors, framing_errors;
    integer starts=0, requests=0;
    dtp #(.CLK_HZ(115200*DIV)) dut(clk,rst,rx,tx,request,cmd,seq_id,len,payload,
        respond,status,size,data,crc_errors,framing_errors,event_valid,event_id,32'h11223344);

    always @(posedge clk) begin
        respond <= request;
        if(request) begin
            requests <= requests+1;
            data <= payload;
            status <= 0;
            size <= len[6:0];
            case(cmd)
                1: begin size <= 4; data <= 32'h31505444; end
                4: if(len>64) $fatal(1,"Oversized payload escaped validator");
                32: begin
                    starts <= starts+1;
                    data <= starts+1;
                    size <= 4;
                end
                default: status <= 3;
            endcase
        end
    end

    // Independent TX decoder, not a second instance of the block under test.
    integer bit_index;
    reg [7:0] sampled;
    initial begin
        wait(!rst);
        forever begin
            @(negedge tx);
            repeat(DIV/2) @(negedge clk);
            if(tx!==0) $fatal(1,"TX false start");
            for(bit_index=0;bit_index<8;bit_index=bit_index+1) begin
                repeat(DIV) @(negedge clk);
                sampled[bit_index]=tx;
            end
            repeat(DIV) @(negedge clk);
            if(tx!==1 || (^sampled)===1'bx) $fatal(1,"TX stop or data");
            $write("%02x", sampled);
            if(sampled==0) $display("");
        end
    end

    task automatic send_byte(input [7:0] b, input stop);
        integer i;
        begin
            rx=0; repeat(DIV) @(negedge clk);
            for(i=0;i<8;i=i+1) begin
                rx=b[i]; repeat(DIV) @(negedge clk);
            end
            rx=stop; repeat(DIV) @(negedge clk);
            rx=1;
        end
    endtask
    integer source, op;
    string script;
    initial begin
        if(!$value$plusargs("script=%s",script)) $fatal(1,"no script");
        source=$fopen(script,"r");
        if(!source) $fatal(1,"no input");
        repeat(5) @(negedge clk); rst=0;
        repeat(3) @(negedge clk);
        while($fscanf(source,"%d",op)==1) begin
            case(op)
                256: repeat(DIV*820+800) @(negedge clk);
                257: begin send_byte(8'haa,0); repeat(2*DIV) @(negedge clk); end
                258: begin
                    event_valid=1; event_id=3; @(negedge clk);
                    event_id=9; @(negedge clk);
                    event_id=9; @(negedge clk);
                    event_valid=0;
                end
                259: repeat(DIV*325) @(negedge clk);
                260: begin rx=0; repeat(DIV/4) @(negedge clk); rx=1; repeat(DIV) @(negedge clk); end
                default: send_byte(op[7:0],1);
            endcase
        end
        $display("COUNTS %0d %0d %0d %0d",crc_errors,framing_errors,requests,starts);
        $finish;
    end
endmodule
