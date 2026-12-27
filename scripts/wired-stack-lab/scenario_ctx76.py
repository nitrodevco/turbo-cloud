"""What "closer" is to Move User To Furni's "Keep walking if moved closer", from a walk's length.

As ctx75: moved while stepping from (10, 5), 16 straight steps from the goal (26, 5). There (11, 7)
went on and (12, 10) did not, so a diagonal step costs more than a straight one. The tiles here lie
where the costs 1.4, 1.5 and the root of 2 part, one costs the same 16, and one has a wall that
makes the way longer without moving it further off. Then "Keep walking" on the last step of a walk.
"""
from lab import *

LANE, GOAL, HOME = 5, 26, 6
place += [["LX", "lamp_armas", 15, 28], ["TX", "wf_trg_click_furni", 15, 30], ["EX", "wf_act_user_to_furni", 15, 30]]
TILES = {"M4": (12, 9), "M7": (13, 12), "M9": (14, 14), "M10": (14, 15), "EQUAL": (26, 21), "WALLED": (11, 7)}
place += [[k, "es_tile", x, y] for k, (x, y) in TILES.items()]
place += [[f"WALL{y}", "lamp_armas", 12, y] for y in (6, 7, 8)]
trg("TX", "LX")
for tile in TILES:
    save("UpdateAction", "EX", [0], stuff=[tile], d=[0], fs=[100], us=[0])
    for n in range(2):
        steps.append(["walkto", HOME, LANE]); note(f"w{tile}{n} moved while walking")
        walk(GOAL, LANE, 0); steps.append(["clickon", "LX", 11, LANE, 1400])
save("UpdateAction", "EX", [1], stuff=["M4"], d=[0], fs=[100], us=[0])
for n in range(2):
    steps.append(["walkto", HOME, LANE]); note(f"last{n} moved on the last step, to keep walking")
    walk(11, LANE, 0); steps.append(["clickon", "LX", 11, LANE, 3000])
steps.append(["walkto", HOME, LANE])
write("ctx76", [], status=True, watch=["WiredMovements"])
