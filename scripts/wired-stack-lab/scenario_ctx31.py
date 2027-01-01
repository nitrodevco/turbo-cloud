"""A Freeze game played through wired: throws, blasts, blocks, lives, and boxes acting in the game."""
from lab import *
W = "UpdateAction"
F = {(x, y): f"F{x}{y}" for x in range(5) for y in range(5)}  # the field, 16..20 by 4..8
place += [[k, "es_tile", 16 + x, 4 + y] for (x, y), k in F.items()]
BOX = {"X40": (4, 0), "X41": (4, 1), "X02": (0, 0), "X44": (4, 4), "X04": (0, 4), "X34": (3, 4)}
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
stack(22, ["X1", "wf_trg_score_achieved"], ["M1", "wf_act_show_message"])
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
join(1, 2); save(W, "EB", d=[0], us=[0]); tele("F22"); toggle("X44"); save(W, "EE", [5, 0, 1], d=[0]); clock(0)
save(W, "EF", [1, 0], d=[0], us=[0]); save(W, "EH", d=[0], us=[0])
save("UpdateTrigger", "X1", [1, 0]); msg("M1", "score1")
save("UpdateTrigger", "XS"); msg("MS", "starts", 200); save("UpdateTrigger", "XE"); msg("ME", "ends", 200)
save("UpdateTrigger", "XW", [0], stuff=["F22", "EX"], fs=[100]); msg("MW", "on")
save("UpdateTrigger", "XT", [0], stuff=["X40", "X41", "X44", "F22", "I"], fs=[100]); msg("MT", "state", 200)
for k in ("SS", "SE", "ST"): save("UpdateSelector", k, [1], d=[False, False])
walk(15, 6, 9000)

note("0 at rest"); reads()
note("c1 a lamp is used: Furni State Is Changed fires"); use("I", 0, 1500)
note("f1 no game: toggle a block twice"); click("D"); click("D")
note("f2 no game: throw onto F02 with no team"); throw("F02")
note("f3 wired joins red as a Freeze team"); click("A"); reads()
note("f4 no game: throw onto F02"); throw("F02")
note("f5 the counter's time button five times"); [use("FC", 2, 700) for _ in range(5)]
note("f6 wired starts the counter"); click("G", 3000); reads()
note("f7 throw onto F02 from beside the field"); throw("F02", 5000); reads()
note("f8 two throws at once: F02 then F01"); throw("F02", 400); throw("F01", 6000); reads()
note("f9 onto F12, throw onto F12 and walk off to 15,9"); walk(17, 6, 2000); throw("F12", 200); walk(15, 9, 6000); reads()
note("f10 teleported onto F22"); click("C", 2500)
note("f11 throw onto F22 and stay: frozen"); throw("F22", 3200); reads(); steps.append(["wait", LIVES]); reads()
note("f12 frozen by wired, then a throw onto F22"); click("F"); reads(); throw("F22", 5000); reads()
note("f13 wired unfreezes"); click("H", 2500); reads()
note("f14 off the field, wired toggles X44 twice in the game"); walk(15, 6, 4000); click("D"); click("D"); reads()
note("f15 five points to red"); click("E"); reads()
clock(3); note("f16 paused: a throw and points"); click("G"); throw("F02"); click("E"); reads()
clock(4); note("f17 the counter goes on"); click("G", 4000)
note("f18 onto F22, throw and be hit, unfrozen by wired"); steps.append(["wait", 6000]); walk(18, 6, 3500); throw("F22", 3000); click("H", 2000); reads(); steps.append(["wait", 9000])
note("f19 leaves the team in the game, then a throw"); click("B"); reads(); walk(15, 6, 3000); throw("F02")
join(1, 0); note("f20 joins red as a wired team in the game, then a throw"); click("A"); reads(); throw("F02")
click("B"); join(1, 2); note("f21 joins red as a Freeze team in the game, then a throw"); click("A"); reads(); throw("F02"); reads()
clock(2); note("f22 the counter is reset in the game"); click("G", 4000); reads()
clock(0); note("f23 started again, then hit until out of lives"); click("G", 3000); click("C", 2000)
for _ in range(4): throw("F22", 3500); reads(); steps.append(["wait", 12000])
note("f24 after it"); reads(); walk(15, 6, 4000); reads()
write("ctx31", ["@team.color", "@team.score", "@team.type", "@teams.red.score", "@teams.red.size", "@is_frozen", "@effect_id"])
