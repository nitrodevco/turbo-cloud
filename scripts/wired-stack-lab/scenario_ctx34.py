"""A Freeze game played through wired by a player who stands on the field when it starts: throws, blasts, blocks, lives, boxes acting in it."""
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
walk(17, 6, 9000)


def away(t, to, ms=5500): use(t, 0, 250); walk(*to, ms)   # throw and walk out of its reach
MID, SAFE = (17, 6), (19, 6)

note("g0 red as a Freeze team on the field, the counter starts"); click("A"); use("FC", 2, 700); click("G", 3000); reads()
note("g1 throw onto F02 and walk to F32"); away("F02", SAFE); reads()
note("g2 two throws at once from F12: F02 then F01"); walk(*MID, 2500); use("F02", 0, 300); use("F01", 0, 300); walk(*SAFE, 5500)
note("g3 onto F31: a blast beside two blocks"); walk(19, 5, 1800); away("F31", (18, 6)); reads()
note("g4 onto the broken block"); walk(20, 5, 3000); reads(); walk(20, 4, 3000); reads(); walk(19, 5, 2500)
note("g5 onto F33: a blast beside X34"); walk(19, 7, 2500); away("F33", (18, 6)); reads(); walk(19, 8, 3500); reads()
note("g6 onto F43 from F33: a blast beside X44"); walk(19, 7, 1800); away("F43", (18, 6)); walk(20, 8, 4000); reads()
note("g7 throw onto F22 and stay"); walk(18, 6, 4000); use("F22", 0, 3200); reads(); walk(18, 5, 6000); reads(); steps.append(["wait", 9000]); reads()
note("g8 hit again, thawed by wired"); walk(18, 6, 2500); use("F22", 0, 3200); click("H", 2000); reads(); steps.append(["wait", 10000])
note("g9 frozen by wired, then a throw onto F12"); click("F"); use("F12", 0, 4000); reads(); click("H", 2000)
note("g10 wired toggles X44 twice"); click("D"); click("D")
note("g11 five points to red"); click("E"); reads()
clock(3); note("g12 held: a throw, points"); click("G"); use("F12", 0, 3000); click("E"); clock(4); click("G", 2500)
note("g13 off the field in the game, a throw from beside it"); walk(15, 6, 5000); reads(); use("F02", 0, 4500)
note("g14 teleported onto F22, a throw onto F12"); click("C", 3000); away("F12", (19, 5)); reads()
note("g15 leaves the team, joins again as a Freeze team, a throw"); click("B"); click("A"); reads(); use("F31", 0, 300); walk(18, 6, 5000)
clock(2); note("g16 the counter is reset in the game"); click("G", 4000); reads()
clock(0); note("g17 started again on the field, then hit until out of lives"); walk(18, 6, 2500); click("G", 3000); reads()
for n in range(4): note(f"g17 hit {n + 1}"); use("F22", 0, 3500); reads(); steps.append(["wait", 15500])
note("g18 after it"); reads()
clock(2); click("G", 3000); note("g19 no team, on the field, the counter starts"); click("B"); walk(18, 6, 7000); clock(0); click("G", 4000); reads()
clock(2); click("G", 3000); join(1, 0); note("g20 a wired team, on the field, the counter starts"); walk(18, 6, 7000); click("A"); clock(0); click("G", 4000); reads(); use("F22", 0, 4000)
clock(2); click("G", 3000); join(1, 1); note("g21 a Banzai team, on the field, the counter starts"); walk(18, 6, 7000); click("B"); click("A"); clock(0); click("G", 4000); reads()
write("ctx34", ["@team.color", "@team.score", "@team.type", "@teams.red.score", "@teams.red.size", "@is_frozen", "@effect_id"])
