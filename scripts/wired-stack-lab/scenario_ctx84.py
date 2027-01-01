"""A furni raised under a walking user, with Carry Users and without, then under a standing one.

The furni is a pitch of 3x3 on (11, 4): the Freeze tile of ctx80's UP stayed on the floor with nobody
on it either, which the first probes repeat beside a Battle Banzai tile.
"""
from lab import *

for n, k in enumerate(("A", "B")):
    place += [["L" + k, "lamp_armas", 15 + n, 28], ["T" + k, "wf_trg_click_furni", 15 + 2 * n, 30],
              ["E" + k, "wf_act_set_altitude", 15 + 2 * n, 30]]
place += [["XA", "wf_xtra_mov_carry_users", 15, 30], ["PITCH", "fball_ptch0", 11, 4],
          ["ICE", "es_tile", 20, 12], ["PATCH", "bb_patch1", 22, 12]]
for k in ("A", "B"): trg("T" + k, "L" + k)
save("UpdateAddon", "XA", [0], us=[900])

def height(at, furni="PITCH"):
    for k in ("EA", "EB"): save("UpdateAction", k, [at, 2], stuff=[furni], d=[0], fs=[100])

steps.append(["walkto", 8, 5])
for furni in ("ICE", "PATCH", "PITCH"):
    height(50, furni)
    for lamp in ("LA", "LB"): note(f"c0 EMPTY {furni} 0.5 {lamp}"); click(lamp, 700)
for at, name, lamp in ((0, "carry", "LA"), (50, "carry", "LA"), (0, "no carry", "LB"), (50, "no carry", "LB")):
    height(at)
    steps.append(["walkto", 8, 5]); note(f"c0 WALKER to {at} {name}")
    walk(26, 5, 0); steps.append(["clickon", lamp, 11, 5, 1400])
height(0)
steps.append(["walkto", 12, 5]); note("c0 STANDING to 0 no carry"); click("LB", 1400)
steps.append(["walkto", 8, 5])
write("ctx84", [], status=True, watch=["WiredMovements"])
