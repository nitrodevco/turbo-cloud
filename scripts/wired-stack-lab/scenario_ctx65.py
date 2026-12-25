"""What ctx64 left open: which variable a leaderboard may be filtered by, how strong a Brighten may be, a neighbourhood of one tile int, and what an fx that has no range or takes a room's variable keeps."""
from lab_tx import *
place.extend([["UV", "wf_var_user", 16, 16], ["FV", "wf_var_furni", 18, 16],
    ["LE", "wf_xtra_var_leaderboard", 22, 18], ["UT", "wf_var_user", 22, 18], ["FX", "wf_xtra_varfx_prog", 24, 18], ["FN", "wf_xtra_varfx_number", 12, 22], ["FL", "wf_xtra_varfx_levelling", 14, 20],
    ["HL", "wf_act_set_highlight", 18, 20], ["NU", "wf_slc_users_neighborhood", 24, 20], ["D", "lamp_armas", 12, 16]])
def box(key, label, kind, ints, s="", **more): note(label); save(kind, key, ints, s, **more); steps.append(["box", key])
save("UpdateVariable", "UT", [0, 1], "zqt")
def board(label, var, compare, literal=""): box("LE", label, "UpdateAddon", [0, 2, 0, 1, -1, -1, 1, compare, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0], "\t".join(["t", "", "aa", "bb", "", "", literal] + [""] * 10), v=[var] + ["0"] * 11)
board("l1 a user variable beside it, compared with 0", "=zqt", 1, "0")
board("l2 the same, not compared", "=zqt", 0)
board("l3 a user variable of another stack, compared", "=zqu", 1, "0")
board("l4 a furni variable, compared", "=zqf", 1, "0")
board("l5 no variable", "0", 1, "0")
FX = [1, 2, 0, 7, 0, 3000, 0, -1, -1, -1, 0, 0, 0, 100, 0, 0, 1, 1, 0, 0, 0, 0, 0]
def fx(key, label, vars_=("0", "0", "0"), **at): ints = list(FX); [ints.__setitem__(int(k[1:]), n) for k, n in at.items()]; box(key, label, "UpdateAddon", ints, v=list(vars_))
fx("FN", "f1 a number's lowest and highest value, with an override", ("=zqu", "0", "0"), _11=5, _13=50, _14=1)
fx("FL", "f2 a level's, with an override", ("=zqu", "0", "0"), _11=5, _13=50, _14=1, _21=2)
fx("FX", "f3 read on the room, without an override", _16=-10, _17=-10)
fx("FX", "f4 a style past the last, its colour, width and renderer kept", _6=99, _7=5, _8=3, _9=2)
fx("FX", "f5 a renderer of another look", _6=1, _7=5, _8=3, _9=3)
def glow(strength): box("HL", f"e1 Brighten {strength}, pulsating", "UpdateAction", [0, 4, strength, 16771584, 1, 4, 0], stuff=["D"], d=[0], fs=[100], us=[0, 0])
for n in (39, 37, 0): glow(n)
box("NU", "n1 a users' neighbourhood of four ints", "UpdateSelector", [1, 1, 1, 7], fs=[100], us=[0], d=[False, False])
write("ctx65", INTERNAL, existing=CHEST)
