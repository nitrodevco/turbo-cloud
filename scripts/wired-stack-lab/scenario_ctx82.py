"""A user's @position and @direction written while they walk, continued from ctx81.

Adding to a part tells what it reads in the middle of a step. @position is x and y in one number.
"""
from lab import *

place += [["LV", "lamp_armas", 15, 28], ["TV", "wf_trg_click_furni", 15, 30], ["EV", "wf_act_change_var_val", 15, 30]]
trg("TV", "LV")
X, Y, DIRECTION, POSITION = "-230", "-231", "-232", "-234"

def writes(var, op, value):
    save("UpdateAction", "EV", [1, op, 0, 0, value, -10, 0], d=[0], fs=[0, 200], us=[0, 200], v=[var, "0"])

for name, var, op, value, goal, times in (
    ("x+4", X, 1, 4, 26, 2), ("y+2", Y, 1, 2, 26, 1), ("position 12,9", POSITION, 0, (12 << 8) | 9, 26, 2),
    ("LAST y=7", Y, 0, 7, 11, 2), ("direction 4", DIRECTION, 0, 4, 26, 2),
):
    writes(var, op, value)
    for n in range(times):
        steps.append(["walkto", 8, 5]); note(f"v{n} {name}")
        walk(goal, 5, 0); steps.append(["clickon", "LV", 11, 5, 1400])
steps.append(["walkto", 8, 5]); note("v0 STANDING direction 4"); click("LV", 1400)
steps.append(["walkto", 8, 5])
write("ctx82", [], status=True, watch=["WiredMovements"])
