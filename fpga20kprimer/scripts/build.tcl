set_device -device_version C GW2A-LV18PG256C8/I7
set_option -verilog_std sysv2017
set_option -top_module top
set_option -include_path .
set_option -gen_text_timing_rpt 1
set_option -use_ready_as_gpio 1
set_option -use_done_as_gpio 1
set_option -output_base_name dram_v2
add_file gowin_rpll.v
foreach f [glob *.sv] {add_file $f}
add_file primer.sdc
add_file primer.cst
run all
