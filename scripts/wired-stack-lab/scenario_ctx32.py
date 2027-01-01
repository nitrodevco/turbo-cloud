"""How a Battle Banzai game stops: by a counter stopped, reset, run out or picked up, and by a field with no tile left."""
from lab import *
W = "UpdateAction"
T = [f"P{n+1}" for n in range(9)]
place += [[t, "bb_patch1", 16 + n % 3, 4 + n // 3] for n, t in enumerate(T)]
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
join(1, 1); save(W, "EB", d=[0], us=[0]); tele("P5"); toggle("P9"); save(W, "EE", [5, 0, 1], d=[0]); state("P7", 5); clock(0)
save(W, "EH", [2, -1], d=[0], us=[0]); save(W, "EI", [5, 0, 0, 0], stuff=["BC"], d=[0], fs=[100])
save("UpdateTrigger", "X1", [1, 0]); msg("M1", "score1"); save("UpdateTrigger", "X3", [3, 1]); msg("M3", "red3", 200)
save("UpdateTrigger", "XS"); msg("MS", "starts", 200); save("UpdateTrigger", "XE"); msg("ME", "ends", 200)
save("UpdateTrigger", "XW", [0], stuff=T, fs=[100]); msg("MW", "on")
save("UpdateTrigger", "XT", [0], stuff=T + ["I"], fs=[100]); msg("MT", "state")
save("UpdateTrigger", "XC", [5, 0, 0], stuff=["BC"], fs=[100]); msg("MC", "at 0:05", 200)
for k in ("SS", "SE", "SC", "S3"): save("UpdateSelector", k, [1], d=[False, False])
walk(15, 4, 9000)


def lock(x, y, back):
    for _ in range(3): walk(x, y, 1100); walk(*back, 1100)
def play():
    """P1 locked for red, P4 a shade of red."""
    lock(16, 4, (15, 4)); walk(16, 5, 1100); walk(15, 5, 1100); walk(15, 4, 1100)

note("c1 a lamp is used: Furni State Is Changed fires"); use("I", 0, 1500)
note("s0 red joins as a Banzai team, the counter at 0:30 starts"); click("A"); click("G", 1500); play(); reads()
clock(1); note("s1 the counter is stopped by wired"); click("G", 8000); reads()
clock(0); note("s2 started again"); click("G", 1500); play()
clock(2); note("s3 the counter is reset by wired"); click("G", 8000); reads()
clock(0); note("s4 started again, then held and gone on with by hand"); click("G", 1500); walk(16, 4, 1100); walk(15, 4, 1100); use("BC", 1, 1500); use("BC", 1, 1500)
join(3, 1); note("s5 blue as a Banzai team in the game: over red's shade, then a new tile"); click("A"); walk(16, 4, 1100); walk(15, 4, 1100); walk(16, 5, 1100); walk(15, 5, 1100); walk(15, 4, 1100); reads()
save(W, "EI", [7, 0, 0, 2], stuff=["BC"], d=[0], fs=[100]); note("s6 set to 7 seconds and left to run out"); click("I", 13500); reads()
save(W, "EE", [2, 0, 1], d=[0]); note("s7 a new game: points to red, 2 by 2"); click("G", 1500); click("E"); click("E"); click("E"); reads()
note("s8 started by wired while it runs"); click("G", 2000); reads()
steps.append(["pickup", "BC"]); note("s9 the counter was picked up in the game"); steps.append(["wait", 7000]); reads()
write("ctx32", ["@team.color", "@team.score", "@team.type", "@teams.red.score", "@teams.blue.score", "@teams.red.size", "@teams.blue.size"])
