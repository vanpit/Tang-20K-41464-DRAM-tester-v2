create_clock -name clk -period 37.037 [get_ports {clk}]
create_generated_clock -name fast -source [get_ports {clk}] -multiply_by 7 [get_nets {fast}]
