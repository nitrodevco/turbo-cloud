"""The counters that run the game, held and used by hand, and the one that counts up through the same boxes."""
from lab import *
W = "UpdateAction"
T = ["P1", "P2"]
place += [[t, "bb_patch1", 16 + n, 4] for n, t in enumerate(T)]
place += [["GR", "bb_gate_r", 13, 5], ["GB", "bb_gate_b", 13, 7], ["BC", "bb_counter", 21, 4], ["UC", "wf_game_upcounter1", 23, 6], ["SR", "bb_score_r", 25, 4], ["SB", "bb_score_b", 25, 6]]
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
C = "BC"
def ctl(n, t, ms=2500): save(W, "EG", [n], stuff=[C], d=[0], fs=[100]); note(t); click("G", ms)
def hand(n, t, ms=2500): note(t); use(C, n, ms)

note("e0 red as a Banzai team"); click("A")
hand(1, "e1 started by hand"); hand(1, "e1 held by hand"); hand(2, "e1 reset by hand while held", 3500); hand(2, "e1 reset by hand at rest");
for _ in range(5): use(C, 2, 700)
hand(1, "e2 started by hand"); ctl(3, "e2 held by wired"); hand(1, "e2 gone on with by hand"); step(); hand(1, "e2 held by hand"); ctl(4, "e2 resumed by wired"); step(); ctl(4, "e2 resumed while it runs")
ctl(1, "e3 stopped by wired"); hand(2, "e3 reset by hand after the stop"); hand(1, "e3 started by hand"); ctl(1, "e3 stopped by wired again")
save(W, "EI", [3, 0, 0, 2], stuff=["BC"], d=[0], fs=[100]); hand(1, "e4 used by hand: counts on without a game"); note("e4 set to 3 seconds, runs out"); click("I", 5500); hand(1, "e4 used by hand at 0"); ctl(2, "e4 reset by wired in the game", 3000)
save(W, "EI", [20, 0, 0, 2], stuff=["BC"], d=[0], fs=[100]); note("e5 set to 20 at rest"); click("I"); hand(1, "e5 started by hand"); ctl(0, "e5 started by wired while it runs"); note("e5 set to 3 seconds and left to run out"); save(W, "EI", [3, 0, 0, 2], stuff=["BC"], d=[0], fs=[100]); click("I", 5500); ctl(4, "e5 resumed by wired at 0"); ctl(2, "e5 reset by wired at 0"); ctl(2, "e5 reset by wired at rest")
C = "UC"
save("UpdateTrigger", "XC", [0, 0, 0], stuff=["BC"], fs=[100])
ctl(0, "u1 up counter started by wired"); step(); ctl(3, "u1 held by wired"); ctl(0, "u1 started by wired while held"); step()
ctl(1, "u2 stopped by wired"); ctl(4, "u2 resumed by wired after the stop"); step(); ctl(1, "u2 stopped by wired again"); hand(1, "u3 used by hand after the stop"); step(); hand(1, "u3 held by hand"); hand(2, "u3 reset by hand while held")
ctl(4, "u4 resumed by wired at rest"); ctl(2, "u4 reset by wired"); hand(1, "u5 started by hand"); hand(2, "u5 reset by hand while it runs"); ctl(3, "u5 held by wired"); ctl(1, "u5 stopped by wired while held"); hand(2, "u5 reset by hand after the stop"); hand(2, "u5 reset by hand at rest")
C = "BC"
hand(2, "e6 reset by hand at rest"); hand(1, "e6 started by hand, both tiles locked", 1500)
for _ in range(3): walk(15, 4, 1200); walk(16, 4, 1200); walk(17, 4, 1200); walk(16, 5, 1200)
note("e6 after it"); steps.append(["wait", 6500])
hand(1, "e7 used by hand after the last tile ended the game", 4000); hand(1, "e7 used by hand again"); hand(2, "e7 reset by hand"); hand(1, "e7 started by hand", 3000); ctl(2, "e7 reset by wired")
reads()
write("ctx36", ["@team.color", "@team.score", "@team.type", "@teams.red.score", "@teams.red.size", "~clock.state", "~clock.pulse_count"])
