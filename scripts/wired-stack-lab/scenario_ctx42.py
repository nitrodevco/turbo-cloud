"""ctx41's throws were out of reach: a lying snowball, a snowball thrown on the beat of the hold, and a shield, each with the counter held by wired."""
from lab import *
W = "UpdateAction"
F = {(x, y): f"F{x}{y}" for x in range(5) for y in range(3)}  # the field, 16..20 by 4..6
place += [[k, "es_tile", 16 + x, 4 + y] for (x, y), k in F.items()]
place += [["FC", "es_counter", 23, 4], ["SR", "es_score_r", 26, 4], ["EX", "es_exit", 23, 7]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("AG")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(14, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
for k in "AG": trg("T" + k, k)
def clock(n): save(W, "EG", [n], stuff=["FC"], d=[0], fs=[100])
save(W, "EA", [1, 2], d=[0], us=[0]); clock(0)
walk(17, 4, 9000); click("A")
for _ in range(2): use("FC", 2, 600)
note("m1 started"); click("G", 1100); clock(3)
note("m1 a snowball lies, held for 5 s"); use("F21", 0, 900); click("G", 5000); clock(4); note("m1 goes on"); click("G", 4000); clock(3)
note("m2 thrown and held on the same beat"); use("F21", 0, 60); click("G", 4000); clock(4); note("m2 goes on"); click("G", 4000); clock(3)
note("m3 thrown while held"); click("G", 800); use("F21", 0, 3500); clock(4); note("m3 goes on"); click("G", 3500); clock(3)
note("m4 shielded, held for 6 s"); use("F10", 0, 8500); click("G", 6000); clock(4); note("m4 goes on"); click("G", 4000); clock(1); click("G", 1500)
write("ctx42", ["@team.color", "@team.score", "@teams.red.score"])
