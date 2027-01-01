"""Carry Users backwards: in ctx79 a walker carried from (11, 5) back to (8, 5) took one step and stood.

The same with other distances, with the walk begun elsewhere, and without the second furni, which
lay at (10, 5) on the way there.
"""
from lab import *

place += [["LC", "lamp_armas", 15, 28], ["TC", "wf_trg_click_furni", 15, 30],
          ["EC", "wf_act_rel_mov", 15, 30], ["XC", "wf_xtra_mov_carry_users", 15, 30],
          ["ONTO", "es_tile", 11, 5], ["FROM", "es_tile", 30, 20]]
trg("TC", "LC"); save("UpdateAddon", "XC", [0], us=[900])

def back(name, dx, home, times=1):
    save("UpdateAction", "EC", [dx, 0], stuff=["ONTO"], d=[0], fs=[100])
    for n in range(times):
        steps.append(["walkto", home, 5]); note(f"c{n} {name}")
        walk(26, 5, 0); steps.append(["clickon", "LC", 11, 5, 2400])
        steps.append(["move", "ONTO", 11, 5, 500])

back("BACK 3 from 8", -3, 8, 2)
back("BACK 3 from 6", -3, 6)
back("BACK 1 from 8", -1, 8)
back("BACK 2 from 8", -2, 8)
steps.append(["move", "FROM", 10, 5, 500])
back("BACK 3 from 6, tile at 10", -3, 6)
back("BACK 4 from 8, tile at 10", -4, 8)
steps.append(["walkto", 8, 5])
write("ctx83", [], status=True, watch=["WiredMovements"])
