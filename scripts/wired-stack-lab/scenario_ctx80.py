"""Carry Users under a walking user, continued: a furni that covers both tiles of the step, the other
carry mode, no Carry Users at all, and a standing user. The furni that only goes up is ctx84's: here
the click on it did nothing, with no control to say why.

As ctx79 on row 5. The pitch of 3x3 lies at (10, 11), and the Habbo crosses it along row 12.
"""
from lab import *

for n, k in enumerate(("C", "N", "A")):
    place += [["L" + k, "lamp_armas", 15 + n, 28], ["T" + k, "wf_trg_click_furni", 15 + 2 * n, 30]]
place += [["EC", "wf_act_rel_mov", 15, 30], ["XC", "wf_xtra_mov_carry_users", 15, 30],
          ["EN", "wf_act_rel_mov", 17, 30],
          ["EA", "wf_act_set_altitude", 19, 30], ["XA", "wf_xtra_mov_carry_users", 19, 30],
          ["ONTO", "es_tile", 11, 5], ["PITCH", "fball_ptch0", 10, 11]]
for k in ("C", "N", "A"): trg("T" + k, "L" + k)
save("UpdateAddon", "XC", [0], us=[900]); save("UpdateAddon", "XA", [0], us=[900])
save("UpdateAction", "EN", [0, 2], stuff=["ONTO"], d=[0], fs=[100])

def crosses(name, lamp, row=5, goal=26):
    steps.append(["walkto", 8, row]); note(name)
    walk(goal, row, 0); steps.append(["clickon", lamp, 11, row, 1400])

save("UpdateAction", "EC", [0, 3], stuff=["PITCH"], d=[0], fs=[100])
for n in range(2):
    crosses(f"c{n} PITCH south", "LC", 12); steps.append(["move", "PITCH", 10, 11, 500])
save("UpdateAction", "EC", [0, 2], stuff=["ONTO"], d=[0], fs=[100])
steps.append(["walkto", 11, 5]); note("c0 STANDING south"); click("LC", 1400)
steps.append(["walkto", 8, 5]); steps.append(["move", "ONTO", 11, 5, 500])
crosses("c0 NO CARRY south", "LN"); steps.append(["move", "ONTO", 11, 5, 500])
save("UpdateAddon", "XC", [1], us=[900])
crosses("c0 MODE 1 south", "LC"); steps.append(["move", "ONTO", 11, 5, 500])
for n, height in enumerate((100, 200)):
    save("UpdateAction", "EA", [height, 2], stuff=["ONTO"], d=[0], fs=[100])
    crosses(f"c{n} UP", "LA")
steps.append(["walkto", 8, 5])
write("ctx80", [], status=True, watch=["WiredMovements"])
