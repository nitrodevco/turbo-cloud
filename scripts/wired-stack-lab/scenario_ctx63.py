"""Saves no editor sends, each read back: a neighbourhood without its tiles, Give Variable with a high word, a chest scanner, a leaderboard filter and an fx override on a variable of another kind, fx looks that do not exist, a label too long and one always open for inspectors only, a contract for credit furni, a withdrawal of none and of too many; and a placeholder in Write to logs."""
from lab_tx import *
place.extend([["D", "lamp_armas", 12, 16], ["E", "lamp_armas", 14, 16], ["UV", "wf_var_user", 16, 16], ["FV", "wf_var_furni", 18, 16], ["CV", "wf_var_context", 20, 16],
    ["NB", "wf_slc_furni_neighborhood", 12, 18], ["TD", "wf_trg_click_furni", 14, 18], ["GV", "wf_act_give_var", 14, 18],
    ["TE", "wf_trg_click_furni", 16, 18], ["LG", "wf_act_log", 16, 18], ["UN", "wf_xtra_text_output_username", 16, 18],
    ["LB", "wf_label", 18, 18], ["SC", "wf_xtra_scan_chest_furni_by_type", 20, 18], ["LE", "wf_xtra_var_leaderboard", 22, 18], ["FX", "wf_xtra_varfx_prog", 24, 18]])
def box(key, label, kind, ints, s="", **more): note(label); save(kind, key, ints, s, **more); steps.append(["box", key])
save("UpdateVariable", "UV", [1, 0], "zqu"); save("UpdateVariable", "FV", [0, 1], "zqf"); save("UpdateVariable", "CV", [1], "zqc")
trg("TD", "D"); trg("TE", "E")
box("NB", "n1 a neighbourhood of three tiles", "UpdateSelector", [1, 0, 0, 7] + [0] * 14, fs=[100], us=[0], d=[False, False])
box("NB", "n2 the same, sent without its tiles", "UpdateSelector", [1, 1, 1], fs=[100], us=[0], d=[False, False])
box("GV", "v1 given 5 x 2^32 + 7", "UpdateAction", [1, 5, 7, 0, 0, -10, 0], d=[0], fs=[0, 200], us=[0, 200], v=["=zqu", "0"])
click("D", 900); steps.append(["readu", "self"])
box("SC", "s1 a chest scanner on a user variable", "UpdateAddon", [0], fs=[0, 100], v=["=zqu"])
box("SC", "s2 on a furni variable", "UpdateAddon", [0], fs=[0, 100], v=["=zqf"])
box("SC", "s3 on a context variable", "UpdateAddon", [0], fs=[0, 100], v=["=zqc"])
BOARD, BLANK = [0, 2, 0, 1, -1, -1, 1, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0], "\t".join(["t"] + [""] * 16)
box("LE", "l1 a leaderboard filtered by a user variable", "UpdateAddon", BOARD, BLANK, v=["=zqu"] + ["0"] * 11)
box("LE", "l2 by a furni variable", "UpdateAddon", BOARD, BLANK, v=["=zqf"] + ["0"] * 11)
FX = [1, 2, 0, 7, 0, 3000, 0, -1, -1, -1, 0, 0, 0, 100, 0, 0, 1, 1, 0, 0, 0, 0, 0]
def fx(label, vars_=("0", "0", "0"), **at): ints = list(FX); [ints.__setitem__(int(k[1:]), n) for k, n in at.items()]; box("FX", label, "UpdateAddon", ints, v=list(vars_))
fx("f1 a style that is not there", _6=99)
fx("f2 a colour, a width and a renderer that are not there", _7=99, _8=99, _9=99)
fx("f3 the lowest value read on a furni variable, the fx being a user's", ("=zqf", "0", "0"), _14=1)
fx("f4 read on a furni, the fx being a user's", ("=zqu", "0", "0"), _14=1, _16=0)
fx("f5 a value for an audience it has not", _18=0, _19=5)
note("b1 a label of 1000 characters, then 1200"); steps.append(["label", "LB", 1000]); steps.append(["label", "LB", 1200])
note("b2 always open, for everyone, then for inspectors"); steps.append(["label", "LB", 1, 0, True]); steps.append(["label", "LB", 1, 1, True])
save("UpdateAddon", "UN", [0], "who", us=[0]); save("UpdateAction", "LG", [0], "log of $(who)", d=[0])
note("w1 written to the logs"); click("E", 1200); steps.append(["logs", 5])
note("c1 a contract for bronze coins"); steps.append(["contract", "CP", PAYMENT, [[[2064, 1]]], 0, 1])
note("p1 two put in, none withdrawn, five, two"); steps.append(["put", "CH", 0, 1]); steps.extend([["withdraw", "CH", n] for n in (0, 5, 2)])
write("ctx63", INTERNAL, existing=CHEST)
