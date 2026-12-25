"""A Banzai game started while the last one's finish still runs, and how its own finish looks: after a stop with nothing locked, and out of a flashing field."""
from lab import *
W = "UpdateAction"
place += [["BC", "bb_counter", 21, 4], ["P1", "bb_patch1", 16, 4], ["SR", "bb_score_r", 25, 4]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("AGS")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(14, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(16, ["TS", "wf_trg_click_furni"], ["ES", "wf_act_control_clock"])
for k in "AGS": trg("T" + k, k)
save(W, "EA", [1, 1], d=[0], us=[0]); save(W, "EG", [0], stuff=["BC"], d=[0], fs=[100]); save(W, "ES", [1], stuff=["BC"], d=[0], fs=[100])
walk(15, 4, 5000); click("A")
def lock(wait):
    for _ in range(2): walk(16, 4, 1100); walk(15, 4, 1100)
    walk(16, 4, wait); walk(15, 4, 1100)
note("y1 started, and stopped"); click("G", 1500); click("S", 1800)
note("y2 started in the finish of y1, the tile locked"); click("G", 1200); lock(3000)
note("y3 started in the flashes of y2, the tile locked"); click("G", 1200); lock(7000)
write("ctx50", ["@team.color"])
