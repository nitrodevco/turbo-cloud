"""When a walk goes on after Carry Users and after Move/Rotate User.

@position ended the walk where Move User To Furni's "closer" does (ctx86): the way from the new tile
is over 16, one more than what is left after the step under way. Carried, the Habbo took a step first
(ctx83). The carries here leave a way of 17.5, 18, 17.5 and 18, which a step makes 16 or 16.5;
Move/Rotate User pushes them to 16.5 (south-west) and 16 (west).
"""
from lab import *

place += [["LC", "lamp_armas", 15, 28], ["TC", "wf_trg_click_furni", 15, 30],
          ["EC", "wf_act_rel_mov", 15, 30], ["XC", "wf_xtra_mov_carry_users", 15, 30],
          ["LP", "lamp_armas", 16, 28], ["TP", "wf_trg_click_furni", 17, 30],
          ["EP", "wf_act_move_rotate_user", 17, 30], ["ONTO", "es_tile", 11, 5]]
trg("TC", "LC"); trg("TP", "LP"); save("UpdateAddon", "XC", [0], us=[900])
for dx, dy in ((0, 5), (0, 6), (-2, 1), (-2, 2)):
    save("UpdateAction", "EC", [dx, dy], stuff=["ONTO"], d=[0], fs=[100])
    steps.append(["walkto", 8, 5]); note(f"k0 CARRY {11 + dx},{5 + dy}")
    walk(26, 5, 0); steps.append(["clickon", "LC", 11, 5, 1900])
    steps.append(["move", "ONTO", 11, 5, 400])
for name, direction in (("SW", 5), ("W", 6)):
    save("UpdateAction", "EP", [direction, -1], d=[0], us=[0])
    for n in range(2):
        steps.append(["walkto", 8, 5]); note(f"k{n} PUSH {name}")
        walk(26, 5, 0); steps.append(["clickon", "LP", 11, 5, 1400])
steps.append(["walkto", 8, 5])
write("ctx87", [], status=True, watch=["WiredMovements"])
