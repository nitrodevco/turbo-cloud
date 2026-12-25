"""A Banzai game with a locked tile, stopped: started in the finish of an empty one, and started after a finish has run out."""
from lab import *
W = "UpdateAction"
place += [["BC", "bb_counter", 21, 4], ["P1", "bb_patch1", 16, 4], ["P2", "bb_patch1", 18, 4], ["SR", "bb_score_r", 25, 4]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("AGS")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(14, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(16, ["TS", "wf_trg_click_furni"], ["ES", "wf_act_control_clock"])
for k in "AGS": trg("T" + k, k)
save(W, "EA", [1, 1], d=[0], us=[0]); save(W, "EG", [0], stuff=["BC"], d=[0], fs=[100]); save(W, "ES", [1], stuff=["BC"], d=[0], fs=[100])
walk(15, 4, 5000); click("A")
def lock():
    for _ in range(3): walk(16, 4, 1100); walk(15, 4, 1100)
    walk(16, 4, 1100); walk(15, 4, 1100)
note("z1 started, and stopped"); click("G", 1500); click("S", 1800)
note("z2 started in the finish of z1, a tile locked, and stopped"); click("G", 1200); lock(); click("S", 6500)
note("z3 started after it, a tile locked, and stopped"); click("G", 1200); lock(); click("S", 7000)
write("ctx51", ["@team.color"])
