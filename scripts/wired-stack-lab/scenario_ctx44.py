"""Wired toggling, and writing @state of, a counter at rest, running, held, stopped and at 0: a down counter and a Wired Game Counter."""
from lab import *
W = "UpdateAction"
place += [["BC", "bb_counter", 21, 4], ["P1", "bb_patch1", 16, 4], ["UC", "wf_game_upcounter1", 23, 4]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("ABG")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_toggle_state"])
stack(14, ["TB", "wf_trg_click_furni"], ["EB", "wf_act_change_var_val"])
stack(16, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(18, ["TI", "wf_trg_click_furni"], ["EI", "wf_act_adjust_clock"]); place.append(["I", "lamp_armas", 15, 11])
for k in "ABGI": trg("T" + k, k)
save(W, "EA", [0], stuff=["BC", "UC"], d=[0], fs=[100])
def clock(n): save(W, "EG", [n], stuff=["BC", "UC"], d=[0], fs=[100])
def state(n): save(W, "EB", [0, 0, 0, 0, n, -10, 0], stuff=["BC", "UC"], d=[0], fs=[100, 200], us=[0, 200], v=["=@state", "0"])
state(5); clock(3)
note("c1 @state set to 5 at rest"); click("B", 1500)
note("c2 toggled at rest"); click("A", 2500)
note("c3 toggled running"); click("A", 2500)
note("c4 held by wired"); click("G", 1200)
note("c4 toggled held"); click("A", 2500)
note("c5 held again, @state set to 5"); click("G", 1200); click("B", 1500)
note("c5 toggled after it"); click("A", 2200); clock(1)
note("c6 stopped by wired"); click("G", 1200)
note("c6 toggled stopped"); click("A", 2500); clock(2)
note("c7 reset by wired"); click("G", 1200)
save(W, "EI", [2, 0, 0, 2], stuff=["BC"], d=[0], fs=[100]); note("c8 started, set to 2 seconds, runs out"); click("A", 1200); click("I", 3500)
note("c8 toggled at 0"); click("A", 3000); clock(1); click("G", 1500)
write("ctx44", [])
