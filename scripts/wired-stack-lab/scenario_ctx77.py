"""What Move User To Furni's "closer" is measured from: a diagonal walk, and one around a wall.

ctx75 and ctx76 fit a diagonal step that costs 1.5 and a move no further off than the tile the
step under way began on. Here that step is a diagonal one, so the tile it began on and the one it
goes to lie 1.5 apart; then a wall across the lane makes the way left 18 long where the goal lies
16 off, and the tile moved to 17 by either measure.
"""
from lab import *

place += [["LX", "lamp_armas", 15, 28], ["TX", "wf_trg_click_furni", 15, 30], ["EX", "wf_act_user_to_furni", 15, 30]]
TILES = {"SAME": (20, 4), "HALF": (19, 4), "AROUND": (10, 7)}
place += [[k, "es_tile", x, y] for k, (x, y) in TILES.items()]
trg("TX", "LX")

def aim(tile): save("UpdateAction", "EX", [0], stuff=[tile], d=[0], fs=[100], us=[0])

for tile in ("SAME", "HALF"):
    aim(tile)
    for n in range(2):
        steps.append(["walkto", 6, 5]); note(f"d{tile}{n} moved while walking diagonally")
        walk(20, 19, 0); steps.append(["clickon", "LX", 11, 10, 1400])
aim("AROUND")
place += [[f"WALL{y}", "lamp_armas", 22, y] for y in (4, 5, 6)]
for n in range(2):
    steps.append(["walkto", 6, 5]); note(f"wAROUND{n} moved while walking to a goal behind a wall")
    walk(26, 5, 0); steps.append(["clickon", "LX", 11, 5, 1400])
steps.append(["walkto", 6, 5])
write("ctx77", [], status=True, watch=["WiredMovements"])
