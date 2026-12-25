"""Freeze through wired: what a blast does at a whole block, how often a broken one leaves something, what each thing does, and the boxes in a long game."""
from lab import *
W = "UpdateAction"
F = {(x, y): f"F{x}{y}" for x in range(5) for y in range(5)}  # the field, 16..20 by 4..8
place += [[k, "es_tile", 16 + x, 4 + y] for (x, y), k in F.items()]
# Two blocks on each arm of the middle tile, F22: one beside it and one behind that.
ARMS = [(2, 1), (2, 0), (3, 2), (4, 2), (2, 3), (2, 4), (1, 2), (0, 2)]
BOX = {f"X{x}{y}": (x, y) for x, y in ARMS}
place += [[k, "es_box", 16 + x, 4 + y] for k, (x, y) in BOX.items()]
place += [["GR", "es_gate_r", 13, 5], ["GB", "es_gate_b", 13, 7], ["FC", "es_counter", 23, 4], ["SR", "es_score_r", 26, 4], ["EX", "es_exit", 13, 9]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("ABCDEFGHI")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(13, ["TB", "wf_trg_click_furni"], ["EB", "wf_act_leave_team"])
stack(14, ["TC", "wf_trg_click_furni"], ["EC", "wf_act_teleport_to"])
stack(15, ["TD", "wf_trg_click_furni"], ["ED", "wf_act_toggle_state"])
stack(16, ["TE", "wf_trg_click_furni"], ["EE", "wf_act_give_score_tm"])
stack(17, ["TF", "wf_trg_click_furni"], ["EF", "wf_act_freeze"])
stack(18, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(19, ["TH", "wf_trg_click_furni"], ["EH", "wf_act_unfreeze"])
stack(22, ["X1", "wf_trg_score_achieved"], ["S1", "wf_slc_users_bytype"], ["M1", "wf_act_show_message"])
stack(24, ["XS", "wf_trg_game_starts"], ["SS", "wf_slc_users_bytype"], ["MS", "wf_act_show_message"])
stack(25, ["XE", "wf_trg_game_ends"], ["SE", "wf_slc_users_bytype"], ["ME", "wf_act_show_message"])
stack(26, ["XW", "wf_trg_walks_on_furni"], ["MW", "wf_act_show_message"])
stack(27, ["XT", "wf_trg_stuff_state"], ["ST", "wf_slc_users_bytype"], ["MT", "wf_act_show_message"])

def join(team, kind): save(W, "EA", [team, kind], d=[0], us=[0])
def clock(n): save(W, "EG", [n], stuff=["FC"], d=[0], fs=[100])
def tele(t): save(W, "EC", [0], stuff=[t], d=[0], fs=[100], us=[0])
def toggle(t): save(W, "ED", [0], stuff=[t], d=[0], fs=[100])
def throw(t, ms=4500): use(t, 0, ms)
LIVES = 7000  # a hit, the freeze and the thaw

for k in "ABCDEFGH": trg("T" + k, k)
join(1, 2); save(W, "EB", d=[0], us=[0]); tele("F22"); toggle("X21"); save(W, "EE", [5, 0, 1], d=[0]); clock(0)
save(W, "EF", [1, 0], d=[0], us=[0]); save(W, "EH", d=[0], us=[0])
save("UpdateTrigger", "X1", [1, 0]); msg("M1", "score1", 200)
save("UpdateTrigger", "XS"); msg("MS", "starts", 200); save("UpdateTrigger", "XE"); msg("ME", "ends", 200)
save("UpdateTrigger", "XW", [0], stuff=["F22", "EX"], fs=[100]); msg("MW", "on")
save("UpdateTrigger", "XT", [0], stuff=["X21", "F22", "I"], fs=[100]); msg("MT", "state", 200)
for k in ("SS", "SE", "ST", "S1"): save("UpdateSelector", k, [1], d=[False, False])

# The player stands on F11, diagonal to the middle: no straight blast reaches it.
AT = (17, 5)
walk(*AT, 9000)
note("h0 red as a Freeze team"); click("A")
for _ in range(5): use("FC", 2, 600)
for n in range(8):
    note(f"h1 game {n + 1}"); click("G", 1100); use("F22", 0, 2700); use("F22", 0, 2700)
note("h2 over the blocks beside the middle"); walk(18, 5, 1600); walk(19, 6, 2100); walk(18, 7, 2100); walk(17, 6, 2100); walk(*AT, 1600); reads()
note("h2 a throw after it"); use("F22", 0, 3000); use("F22", 0, 300); use("F21", 0, 300); use("F12", 0, 3000)
note("h3 over the blocks at the ends"); walk(18, 4, 2100); walk(20, 6, 2600); walk(18, 8, 2600); walk(16, 6, 2600); walk(*AT, 1600); reads()
note("h3 a throw after it"); use("F22", 0, 3000); use("F22", 0, 300); use("F21", 0, 300); use("F12", 0, 3000)
note("h4 hit"); use("F11", 0, 3000); reads(); steps.append(["wait", 8500]); reads()
note("h5 a new game, hit, thawed by wired"); click("G", 1100); use("F11", 0, 3000); click("H", 2500); reads(); steps.append(["wait", 8500])
note("h6 frozen by wired, then a throw"); click("F"); use("F22", 0, 3000); reads(); steps.append(["wait", 3000]); click("H", 2000)
note("h7 wired toggles a block twice"); click("D"); click("D")
note("h8 five points to red"); click("E"); reads()
clock(3); note("h9 held: a throw, points"); click("G"); use("F22", 0, 3000); click("E"); clock(4); click("G", 2500)
note("h10 off the field in the game, a throw from beside it"); walk(15, 5, 2600); reads(); use("F01", 0, 3500)
note("h11 teleported onto F22, a throw onto F12"); click("C", 3000); use("F12", 0, 300); walk(19, 5, 5000); reads()
note("h12 leaves the team, joins again as a Freeze team, a throw"); click("B"); click("A"); reads(); use("F31", 0, 3500)
clock(2); note("h13 the counter is reset with a snowball lying"); use("F22", 0, 900); click("G", 4000); reads(); clock(0); note("h14 a new game"); click("G", 3000); reads()
write("ctx37", ["@team.color", "@team.score", "@team.type", "@is_frozen", "@teams.red.score", "@teams.red.size"])
