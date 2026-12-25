"""What a counter held by wired does to a lying snowball, a frozen player and a shield; and a wired start on a down counter set to another time at rest."""
from lab import *
W = "UpdateAction"
F = {(x, y): f"F{x}{y}" for x in range(5) for y in range(3)}  # the field, 16..20 by 4..6
place += [[k, "es_tile", 16 + x, 4 + y] for (x, y), k in F.items()]
place += [["FC", "es_counter", 23, 4], ["SR", "es_score_r", 26, 4], ["EX", "es_exit", 23, 7]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("AGI")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(14, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(16, ["TI", "wf_trg_click_furni"], ["EI", "wf_act_adjust_clock"])
for k in "AGI": trg("T" + k, k)
def clock(n): save(W, "EG", [n], stuff=["FC"], d=[0], fs=[100])
save(W, "EA", [1, 2], d=[0], us=[0]); clock(0)
walk(17, 4, 9000); click("A")
for _ in range(5): use("FC", 2, 600)
note("m1 started"); click("G", 1100); clock(3)
note("m1 a snowball lies, held for 5 s"); use("F32", 0, 900); click("G", 5000); clock(4); note("m1 goes on"); click("G", 4000); clock(3)
note("m2 frozen, held for 8 s"); use("F10", 0, 3500); click("G", 8000); clock(4); note("m2 goes on"); click("G", 3500); clock(3)
note("m3 shielded, held for 8 s"); click("G", 8000); clock(4); note("m3 goes on"); click("G", 7500)
note("m4 thrown and held on the same beat"); clock(3); use("F32", 0, 60); click("G", 3000); clock(4); note("m4 goes on"); click("G", 4000)
clock(1); note("m5 stopped by wired"); click("G", 1500); clock(2); note("m5 reset by wired"); click("G", 1500)
save(W, "EI", [20, 0, 0, 2], stuff=["FC"], d=[0], fs=[100]); note("m5 set to 20 at rest"); click("I", 1500)
clock(0); note("m5 started by wired from it"); click("G", 3500); clock(1); click("G", 1500)
write("ctx41", ["@team.color", "@team.score", "@teams.red.score"])
