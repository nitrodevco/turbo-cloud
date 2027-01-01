"""The Banzai sphere through the life of a game: started, held, gone on, stopped, won by a team, reset; and with a Freeze counter's game."""
from lab import *
W = "UpdateAction"
place += [["AP", "bb_apparatus", 19, 4], ["BC", "bb_counter", 21, 4], ["FC", "es_counter", 23, 4], ["P1", "bb_patch1", 16, 4], ["P2", "bb_patch1", 17, 4], ["SR", "bb_score_r", 25, 4]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("AGH")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(14, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(16, ["TH", "wf_trg_click_furni"], ["EH", "wf_act_control_clock"])
for k in "AGH": trg("T" + k, k)
def clock(n): save(W, "EG", [n], stuff=["BC"], d=[0], fs=[100])
save(W, "EA", [1, 1], d=[0], us=[0]); save(W, "EH", [0], stuff=["FC"], d=[0], fs=[100]); clock(0)
walk(15, 4, 7000); click("A")
note("a1 started"); click("G", 1500); clock(3)
note("a2 held"); click("G", 1500); clock(4)
note("a3 goes on"); click("G", 1500); clock(1)
note("a4 stopped"); click("G", 1500); clock(0)
note("a5 started again"); click("G", 1500)
note("a6 red locks both tiles")
for _ in range(3): walk(16, 4, 1100); walk(17, 4, 1100); walk(15, 4, 1600)
steps.append(["wait", 6500])
note("a7 started after it"); click("G", 1500); clock(2)
note("a8 reset by wired in the game"); click("G", 2500)
note("a9 a Freeze counter starts"); click("H", 1500); save(W, "EH", [1], stuff=["FC"], d=[0], fs=[100]); note("a9 and stops"); click("H", 2000)
write("ctx45", ["@team.color"])
