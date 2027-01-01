"""Where a walking user is to the selectors that go by a tile: an area of one tile, and the one tile
in the middle of a neighbourhood round the triggering user.

As ctx81: ctx82's x+4 had the Habbo at 11 while they stepped from (10, 5) onto (11, 5).
"""
from lab import *

for n, k in enumerate(("A", "N")):
    place += [["L" + k, "lamp_armas", 15 + n, 28], ["T" + k, "wf_trg_click_furni", 15 + 2 * n, 30],
              ["M" + k, "wf_act_show_message", 15 + 2 * n, 30]]
place += [["SA", "wf_slc_users_area", 15, 30], ["SN", "wf_slc_users_neighborhood", 17, 30]]
for k in ("A", "N"): trg("T" + k, "L" + k)
msg("MA", "in the area", 200); msg("MN", "in the neighbourhood", 200)
save("UpdateSelector", "SN", [1, 0, 0, 1], fs=[100], us=[0], d=[False, False])

def crossing(name, lamp):
    for n in range(2):
        steps.append(["walkto", 8, 5]); note(f"s{n} {name}")
        walk(26, 5, 0); steps.append(["clickon", lamp, 11, 5, 900])

for x in (10, 11):
    save("UpdateSelector", "SA", [x, 5, 1, 1], d=[False, False])
    crossing(f"AREA {x},5", "LA")
crossing("NEIGHBOURHOOD", "LN")
steps.append(["walkto", 8, 5]); note("s0 STANDING NEIGHBOURHOOD"); click("LN", 900)
write("ctx85", [], status=True, watch=["WiredMovements"])
