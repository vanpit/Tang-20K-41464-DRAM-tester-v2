`timescale 1ns/1ps
// Simulation only: phase-related clocks, no vendor library or physical UART.
module Gowin_rPLL(output reg clkout=0, output reg lock=0, input clkin);
    parameter integer MULT=7;
    initial begin repeat(8) @(posedge clkin); lock=1; end
    always #(500.0/(27*MULT)) clkout=~clkout;
endmodule

module dtp_top_tb;
    parameter integer MULT=7;
    localparam DIV=234;
    reg clk=0, uart_rx=1, input_button=1;
    always #18.5185 clk=~clk;
    wire uart_tx,oscilloscope_trigger,dram_power_sw,dram_io_chip_oe,dram_io_chip_dir;
    wire dram_oe,dram_we,dram_ras,dram_cas,dram_oe_we_ras_cas_chip_ce,dram_addr_chip_ce;
    wire [7:0] dram_addr;
    tri [3:0] dram_io;
    wire led_ready,led_ok,led_fail;
    top #(.MULT(MULT)) dut(.*);
    defparam dut.pll.MULT=MULT;
    dram41464 chip(dram_power_sw,!dram_oe_we_ras_cas_chip_ce&&!dram_addr_chip_ce,
        dram_ras,dram_cas,dram_we,dram_oe,dut.drive,dram_io_chip_dir,dram_io_chip_oe,
        dram_addr,dram_io,150,0,16'h0);
    integer bit_no, tx_frames=0, starts=0, operations=0;
    time first_cas,last_cas;
    reg [7:0] sampled;
    always @(posedge dut.start) starts=starts+1;
    always @(negedge dram_cas) if(dram_power_sw && dut.state==3) begin
        if(operations==0) first_cas=$time;
        last_cas=$time;
        operations=operations+1;
    end
    initial begin
        wait(dut.rst===0);
        forever begin
            @(negedge uart_tx);
            repeat(DIV/2) @(negedge clk);
            if(uart_tx!==0) $fatal(1,"false start");
            for(bit_no=0;bit_no<8;bit_no=bit_no+1) begin
                repeat(DIV) @(negedge clk);
                sampled[bit_no]=uart_tx;
            end
            repeat(DIV) @(negedge clk);
            if(uart_tx!==1 || $isunknown(sampled)) $fatal(1,"TX STOP/data");
            $write("%02x", sampled);
            if(sampled==0) begin $display(""); tx_frames=tx_frames+1; end
        end
    end

    integer src,op,i,prev;
    initial begin
        src=$fopen("stimuli.txt","r");
        if(!src) $fatal(1,"no stimuli");
        wait(dut.rst===0);
        repeat(5) @(negedge clk);
        while($fscanf(src,"%d",op)==1) begin
            if(op==256) begin
                // Backend has returned the response; wait until the entire
                // packet has left TX. A queued event may follow in parallel.
                wait(dut.link.state==0 && !dut.link.pending && !dut.link.go &&
                     dut.link.tx_ready && !dut.link.busy);
                repeat(DIV*2) @(negedge clk);
            end else if(op==257) begin
                wait(dut.state==7 || dut.state==8 || dut.state==10);
            end else begin
                uart_rx=0; repeat(DIV) @(negedge clk);
                for(i=0;i<8;i=i+1) begin
                    uart_rx=op[i]; repeat(DIV) @(negedge clk);
                end
                uart_rx=1; repeat(DIV) @(negedge clk);
            end
        end
        wait(dut.link.queued==0 && !dut.link.go && dut.link.tx_ready && !dut.link.busy);
        repeat(DIV) @(negedge clk);
        if(dut.state!==7 || dram_power_sw!==0 || !dram_io_chip_oe || !dram_addr_chip_ce ||
            !dram_oe_we_ras_cas_chip_ce || led_ok!==0 || led_fail!==1 || starts!=1 || operations!=336)
            $fatal(1,"state=%0d starts=%0d operations=%0d",dut.state,starts,operations);
        $display("COUNTS %0d %0d %0d %0d",dut.crc_errors,dut.framing_errors,operations,last_cas-first_cas);
        $finish;
    end
    initial begin #80000000; $fatal(1,"UART timeout"); end
endmodule
