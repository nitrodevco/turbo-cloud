"""The game counter through wired: started, stopped, held and reset in every order; teams joined before the start; a field with no tile left."""
from lab import *
W = "UpdateAction"
T = ["P1", "P2"]
place += [[t, "bb_patch1", 16 + n, 4] for n, t in enumerate(T)]
place += [["GR", "bb_gate_r", 13, 5], ["GB", "bb_gate_b", 13, 7], ["BC", "bb_counter", 21, 4], ["SR", "bb_score_r", 25, 4], ["SB", "bb_score_b", 25, 6]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("ABCDEFGHI")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(13, ["TB", "wf_trg_click_furni"], ["EB", "wf_act_leave_team"])
stack(14, ["TC", "wf_trg_click_furni"], ["EC", "wf_act_teleport_to"])
stack(15, ["TD", "wf_trg_click_furni"], ["ED", "wf_act_toggle_state"])
stack(16, ["TE", "wf_trg_click_furni"], ["EE", "wf_act_give_score_tm"])
stack(17, ["TF", "wf_trg_click_furni"], ["EF", "wf_act_change_var_val"])
stack(18, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(19, ["TH", "wf_trg_click_furni"], ["EH", "wf_act_move_rotate_user"])
stack(20, ["TI", "wf_trg_click_furni"], ["EI", "wf_act_adjust_clock"])
stack(22, ["X1", "wf_trg_score_achieved"], ["M1", "wf_act_show_message"])
stack(23, ["X3", "wf_trg_score_achieved"], ["S3", "wf_slc_users_bytype"], ["M3", "wf_act_show_message"])
stack(24, ["XS", "wf_trg_game_starts"], ["SS", "wf_slc_users_bytype"], ["MS", "wf_act_show_message"])
stack(25, ["XE", "wf_trg_game_ends"], ["SE", "wf_slc_users_bytype"], ["ME", "wf_act_show_message"])
stack(26, ["XW", "wf_trg_walks_on_furni"], ["MW", "wf_act_show_message"])
stack(27, ["XT", "wf_trg_stuff_state"], ["MT", "wf_act_show_message"])
stack(28, ["XC", "wf_trg_clock_counter"], ["SC", "wf_slc_users_bytype"], ["MC", "wf_act_show_message"])

def join(team, kind): save(W, "EA", [team, kind], d=[0], us=[0])
def clock(n): save(W, "EG", [n], stuff=["BC"], d=[0], fs=[100])
def tele(t): save(W, "EC", [0], stuff=[t], d=[0], fs=[100], us=[0])
def toggle(t): save(W, "ED", [0], stuff=[t], d=[0], fs=[100])
def state(t, n): save(W, "EF", [0, 0, 0, 0, n, -10, 0], stuff=[t], d=[0], fs=[100, 200], us=[0, 200], v=["=@state", "0"])

for k in "ABCDEFGHI": trg("T" + k, k)
join(1, 1); save(W, "EB", d=[0], us=[0]); tele("P1"); toggle("P2"); save(W, "EE", [5, 0, 1], d=[0]); state("P2", 5); clock(0)
save(W, "EH", [2, -1], d=[0], us=[0]); save(W, "EI", [5, 0, 0, 0], stuff=["BC"], d=[0], fs=[100])
save("UpdateTrigger", "X1", [1, 0]); msg("M1", "score1"); save("UpdateTrigger", "X3", [3, 1]); msg("M3", "red3", 200)
save("UpdateTrigger", "XS"); msg("MS", "starts", 200); save("UpdateTrigger", "XE"); msg("ME", "ends", 200)
save("UpdateTrigger", "XW", [0], stuff=T, fs=[100]); msg("MW", "on")
save("UpdateTrigger", "XT", [0], stuff=T + ["I"], fs=[100]); msg("MT", "state")
save("UpdateTrigger", "XC", [5, 0, 0], stuff=["BC"], fs=[100]); msg("MC", "at 0:05", 200)
for k in ("SS", "SE", "SC", "S3"): save("UpdateSelector", k, [1], d=[False, False])
walk(15, 4, 9000)


def step(): walk(16, 4, 1200); walk(15, 4, 1200)
def ctl(n, t, ms=2500): clock(n); note(t); click("G", ms)

join(1, 0); note("d1 red as a wired team before the start, then P1"); click("A"); ctl(0, "d1 started"); step(); reads()
join(1, 1); note("d2 red as a Banzai team in the game, then P1"); click("B"); click("A"); step(); reads()
ctl(3, "d3 held by wired"); ctl(0, "d3 started by wired while held"); step(); reads()
ctl(3, "d4 held by wired"); ctl(1, "d4 stopped by wired while held", 7500)
ctl(4, "d5 resume by wired on a stopped counter"); step()
ctl(1, "d6 stopped by wired", 7500); note("d6 started by hand after it"); use("BC", 1, 2500); step()
ctl(2, "d7 reset by wired in the game", 7500); ctl(2, "d7 reset by wired at rest"); ctl(2, "d7 reset by wired at rest again"); ctl(1, "d7 stopped at rest"); ctl(3, "d7 paused at rest"); ctl(4, "d7 resumed at rest", 2500)
note("d8 held by hand, reset by hand"); use("BC", 1, 1500); use("BC", 2, 7500); use("BC", 2, 1200)
save(W, "EI", [45, 0, 0, 2], stuff=["BC"], d=[0], fs=[100]); note("d9 set to 45 seconds at rest"); click("I"); ctl(0, "d9 started from it"); ctl(1, "d9 stopped", 7500); ctl(0, "d9 started again"); ctl(2, "d9 reset", 7500)
click("B"); join(1, 2); note("d10 red as a Freeze team before the start, then P1"); click("A"); ctl(0, "d10 started"); step(); reads(); click("B"); ctl(1, "d10 stopped", 7500)
join(1, 1); note("d11 red as a Banzai team locks both tiles"); click("A"); ctl(0, "d11 started")
for _ in range(3): walk(16, 4, 1200); walk(17, 4, 1200); walk(16, 5, 1200); walk(15, 4, 1200)
reads(); note("d11 after it"); steps.append(["wait", 8000]); reads(); ctl(0, "d12 started again", 3000); reads()
write("ctx33", ["@team.color", "@team.score", "@team.type", "@teams.red.score", "@teams.blue.score", "@teams.red.size", "@teams.blue.size"])
