"""Move User To Furni's "closer" on a diagonal walk, either side of where ctx77 puts the limit.

Moved while stepping from (10, 9) onto (11, 10) on the way to (20, 19): 13.5 steps are left after
that one, a diagonal counting one and a half. ctx77 ended the walk from 15 and 15.5. The tiles here
are 14.5, 14 and 13.5 off.
"""
from lab import *

place += [["LX", "lamp_armas", 15, 28], ["TX", "wf_trg_click_furni", 15, 30], ["EX", "wf_act_user_to_furni", 15, 30]]
TILES = {"T145": (19, 5), "T140": (20, 5), "T135": (19, 6)}
place += [[k, "es_tile", x, y] for k, (x, y) in TILES.items()]
trg("TX", "LX")
for tile in TILES:
    save("UpdateAction", "EX", [0], stuff=[tile], d=[0], fs=[100], us=[0])
    for n in range(2):
        steps.append(["walkto", 6, 5]); note(f"d{tile}{n} moved while walking diagonally")
        walk(20, 19, 0); steps.append(["clickon", "LX", 11, 10, 1200])
steps.append(["walkto", 6, 5])
write("ctx78", [], status=True, watch=["WiredMovements"])
