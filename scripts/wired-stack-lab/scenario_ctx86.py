"""Which moves of a walking user the walk goes on after: in ctx83 a walker carried two tiles back
walked on, and one carried three or four back took one step and stood.

@position moves the Habbo off the step from (10, 5) onto (11, 5), 15 steps before the goal, to tiles
17 and 18 steps off, and to tiles as many steps off that are further to walk, for a diagonal step
counts one and a half.
"""
from lab import *

place += [["LV", "lamp_armas", 15, 28], ["TV", "wf_trg_click_furni", 15, 30], ["EV", "wf_act_change_var_val", 15, 30]]
trg("TV", "LV")
for x, y in ((8, 5), (9, 5), (8, 8), (9, 9), (10, 12), (11, 15)):
    save("UpdateAction", "EV", [1, 0, 0, 0, (x << 8) | y, -10, 0], d=[0], fs=[0, 200], us=[0, 200], v=["-234", "0"])
    steps.append(["walkto", 8, 5]); note(f"b0 {x},{y}")
    walk(26, 5, 0); steps.append(["clickon", "LV", 11, 5, 2000])
steps.append(["walkto", 8, 5])
write("ctx86", [], status=True, watch=["WiredMovements"])
