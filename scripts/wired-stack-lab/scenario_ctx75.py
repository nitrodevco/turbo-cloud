"""Move User To Furni: a standing user, and what "closer" is for a walking one; and a walk asked
for while a Teleport To is on its way.

The Habbo walks row 5 from (6, 5) to (26, 5) and is moved while stepping from (10, 5) onto
(11, 5), so every tile below lies at a known distance from the goal by any measure. With "Keep
walking if moved closer" the walk going on or not tells which measure Habbo compares, and with
which of the two tiles. A Teleport To lands 1.5 to 2 seconds after it fires: a standing user asks
to walk 0.3, 1.1 and 1.5 seconds into it, and 0.1 seconds into a fast one.
"""
from lab import *

LANE, GOAL, HOME = 5, 26, 6
place += [["LX", "lamp_armas", 15, 28], ["TX", "wf_trg_click_furni", 15, 30], ["EX", "wf_act_user_to_furni", 15, 30]]
TILES = {
    "FROM": (10, 5), "ONTO": (11, 5), "BESIDE": (10, 7), "NEXT": (11, 7),
    "D5": (12, 10), "D7": (12, 12), "D9": (12, 14), "GOAL": (26, 5),
}
place += [[k, "es_tile", x, y] for k, (x, y) in TILES.items()]
place += [["LT", "lamp_armas", 17, 28], ["TT", "wf_trg_click_furni", 17, 30], ["ET", "wf_act_teleport_to", 17, 30],
          ["THERE", "es_tile", 18, 8]]
trg("TX", "LX"); trg("TT", "LT")
save("UpdateAction", "ET", [0], stuff=["THERE"], d=[0], fs=[100], us=[0])

def aim(tile, mode=0): save("UpdateAction", "EX", [mode], stuff=[tile], d=[0], fs=[100], us=[0])

for mode in (0, 1, 2):
    aim("D5", mode)
    steps.append(["walkto", HOME, LANE]); note(f"s{mode} moved while standing"); click("LX", 1800)
for tile in TILES:
    aim(tile)
    for n in range(2):
        steps.append(["walkto", HOME, LANE]); note(f"w0{tile}{n} moved while walking")
        walk(GOAL, LANE, 0); steps.append(["clickon", "LX", 11, LANE, 1900])
for mode, tile in ((1, "FROM"), (1, "GOAL"), (2, "ONTO"), (2, "FROM")):
    aim(tile, mode)
    steps.append(["walkto", HOME, LANE]); note(f"w{mode}{tile} moved while walking")
    walk(GOAL, LANE, 0); steps.append(["clickon", "LX", 11, LANE, 1900])
for wait in (300, 1100, 1500):
    for n in range(2):
        steps.append(["walkto", HOME, LANE]); note(f"p{wait}{n} asks to walk {wait} ms into a teleport")
        click("LT", wait); walk(GOAL, LANE, 4300 - wait)
save("UpdateAction", "ET", [1], stuff=["THERE"], d=[0], fs=[100], us=[0])
for n in range(3):
    steps.append(["walkto", HOME, LANE]); note(f"q{n} a fast teleport while standing"); click("LT", 2300 + 170 * n)
steps.append(["walkto", HOME, LANE]); note("r asks to walk 100 ms into a fast teleport"); click("LT", 100); walk(GOAL, LANE, 3000)
steps.append(["walkto", HOME, LANE])
write("ctx75", [], status=True, watch=["WiredMovements"])
