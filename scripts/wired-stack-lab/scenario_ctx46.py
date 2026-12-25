"""A Freeze player hit while the counter is held, and points given by wired then: what counts."""
from lab import *
W = "UpdateAction"
F = {(x, y): f"F{x}{y}" for x in range(4) for y in range(2)}  # 16..19 by 4..5
place += [[k, "es_tile", 16 + x, 4 + y] for (x, y), k in F.items()]
place += [["FC", "es_counter", 23, 4], ["SR", "es_score_r", 26, 4], ["EX", "es_exit", 23, 7], ["AP", "bb_apparatus", 21, 7]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("AGS")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(14, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(16, ["TS", "wf_trg_click_furni"], ["ES", "wf_act_give_score_tm"])
for k in "AGS": trg("T" + k, k)
def clock(n): save(W, "EG", [n], stuff=["FC"], d=[0], fs=[100])
save(W, "EA", [1, 2], d=[0], us=[0]); save(W, "ES", [3, 9, 1], d=[0]); clock(0)
walk(17, 4, 7000); click("A"); use("FC", 2, 600)
note("q1 started"); click("G", 1100); clock(3)
note("q2 points by wired in the game"); click("S", 1200)
note("q3 thrown under the player, held as it lies, hit"); use("F10", 0, 1000); click("G", 3500)
note("q4 points by wired while held"); click("S", 1500); clock(4)
note("q5 goes on"); click("G", 6000)
note("q5 points by wired again"); click("S", 1200); clock(1); click("G", 1500)
place.append(["L", "lamp_armas", 17, 11]); place.append(["K", "lamp_armas", 16, 11])
stack(18, ["TK", "wf_trg_click_furni"], ["EK", "wf_act_change_var_val"]); trg("TK", "K")
for n in (1, 2, 1, 3, 1, 5, -1):
    save(W, "EK", [0, 0, 0, 0, n, -10, 0], stuff=["L"], d=[0], fs=[100, 200], us=[0, 200], v=["=@state", "0"]); note(f"q6 a lamp's @state set to {n}"); click("K", 700)
write("ctx46", ["@team.color", "@team.score", "@teams.red.score"])
