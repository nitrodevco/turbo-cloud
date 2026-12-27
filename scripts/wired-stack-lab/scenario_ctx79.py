"""Carry Users under a walking user: which of the two tiles of a step counts as standing on the furni.

The Habbo walks row 5 from (8, 5) to (26, 5). A lamp is clicked while they step from (10, 5) onto
(11, 5), and a furni of one of those tiles moves two tiles south, ahead or back with a Relative Move
and Carry Users. The last probes have (11, 5) as the goal, so the step under way is the last one.
"""
from lab import *

place += [["LC", "lamp_armas", 15, 28], ["TC", "wf_trg_click_furni", 15, 30],
          ["EC", "wf_act_rel_mov", 15, 30], ["XC", "wf_xtra_mov_carry_users", 15, 30],
          ["ONTO", "es_tile", 11, 5], ["FROM", "es_tile", 10, 5]]
AT = {"ONTO": (11, 5), "FROM": (10, 5)}
trg("TC", "LC"); save("UpdateAddon", "XC", [0], us=[900])

for name, furni, dx, dy, goal in (
    ("ONTO south", "ONTO", 0, 2, 26), ("ONTO ahead", "ONTO", 2, 0, 26), ("ONTO back", "ONTO", -3, 0, 26),
    ("FROM south", "FROM", 0, 2, 26), ("LAST south", "ONTO", 0, 2, 11),
):
    save("UpdateAction", "EC", [dx, dy], stuff=[furni], d=[0], fs=[100])
    for n in range(2):
        steps.append(["walkto", 8, 5]); note(f"c{n} {name}")
        walk(goal, 5, 0); steps.append(["clickon", "LC", 11, 5, 1400])
        steps.append(["move", furni, *AT[furni], 500])
steps.append(["walkto", 8, 5])
write("ctx79", [], status=True, watch=["WiredMovements"])
