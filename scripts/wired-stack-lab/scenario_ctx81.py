"""A user's @position written while they walk: from which tile the part not written is taken, and
what becomes of the walk.

As ctx75 on row 5: Change Variable Value writes while the Habbo steps from (10, 5) onto (11, 5) on
the way to (26, 5). Then once while they stand.
"""
from lab import *

place += [["LV", "lamp_armas", 15, 28], ["TV", "wf_trg_click_furni", 15, 30], ["EV", "wf_act_change_var_val", 15, 30]]
trg("TV", "LV")
X, Y = "-230", "-231"

def writes(var, op, value):
    save("UpdateAction", "EV", [1, op, 0, 0, value, -10, 0], d=[0], fs=[0, 200], us=[0, 200], v=[var, "0"])

for name, var, value in (("y=7", Y, 7), ("x=10", X, 10), ("x=11", X, 11), ("x=18", X, 18)):
    writes(var, 0, value)
    for n in range(2):
        steps.append(["walkto", 8, 5]); note(f"v{n} {name}")
        walk(26, 5, 0); steps.append(["clickon", "LV", 11, 5, 1400])
writes(Y, 0, 7)
steps.append(["walkto", 8, 5]); note("v0 STANDING y=7"); click("LV", 1400)
steps.append(["walkto", 8, 5])
write("ctx81", [], status=True, watch=["WiredMovements"])
