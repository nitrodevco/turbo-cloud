"""What ctx63 set up wrongly, again: a value with a high word given to a user, a chest scanner, a leaderboard filter and an fx override on a variable of another kind, a label too long and one always open for inspectors only, a contract for credit furni opened; and fx looks of other kinds, a steady Brighten, a long name in Triggerer Matches, a dataframe without its ids."""
from lab_tx import *
place.extend([["D", "lamp_armas", 12, 16], ["UV", "wf_var_user", 16, 16], ["FV", "wf_var_furni", 18, 16], ["CV", "wf_var_context", 20, 16],
    ["TD", "wf_trg_click_furni", 14, 18], ["GV", "wf_act_give_var", 14, 18],
    ["LB", "wf_label", 18, 18], ["SC", "wf_xtra_scan_chest_furni_by_type", 20, 18], ["LE", "wf_xtra_var_leaderboard", 22, 18], ["FX", "wf_xtra_varfx_prog", 24, 18],
    ["FH", "wf_xtra_varfx_hp", 12, 20], ["FL", "wf_xtra_varfx_levelling", 14, 20], ["FS", "wf_xtra_varfx_status", 16, 20],
    ["HL", "wf_act_set_highlight", 18, 20], ["DF", "wf_act_send_dataframe", 20, 20], ["TM", "wf_cnd_triggerer_match", 22, 20], ["NU", "wf_slc_users_neighborhood", 24, 20]])
def box(key, label, kind, ints, s="", **more): note(label); save(kind, key, ints, s, **more); steps.append(["box", key])
save("UpdateVariable", "UV", [0, 1], "zqu"); save("UpdateVariable", "FV", [0, 1], "zqf"); save("UpdateVariable", "CV", [1], "zqc")
trg("TD", "D")
box("NU", "n1 a users' neighbourhood of sixteen ints", "UpdateSelector", [1, 1, 1, 7] + [0] * 12, fs=[100], us=[0], d=[False, False])
box("GV", "v1 given 5 x 2^32 + 7", "UpdateAction", [1, 5, 7, 1, 0, -10, 0], d=[0], fs=[0, 200], us=[0, 200], v=["=zqu", "0"])
click("D", 900); steps.append(["readu", "self"])
box("SC", "s1 a chest scanner on a user variable", "UpdateAddon", [0], fs=[0, 100], v=["=zqu"])
BOARD = [0, 2, 0, 1, -1, -1, 1, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0]
def text(*names, literal=""): return "\t".join(["t", ""] + (list(names) + [""] * 4)[:4] + [literal] + [""] * 10)
def board(label, v=("0", "0"), s=text("aa", "bb"), **at): ints = list(BOARD); [ints.__setitem__(int(k[1:]), n) for k, n in at.items()]; box("LE", label, "UpdateAddon", ints, s, v=list(v) + ["0"] * 10)
board("l1 a leaderboard filtered by a user variable", ("=zqu", "0"))
board("l2 by a furni variable", ("=zqf", "0"))
board("l3 no filter, its variable, a comparison and a number sent all the same", ("=zqu", "=zqu"), text("aa", "bb", literal="5"), _6=0, _7=1, _8=1)
board("l4 two columns, the types, widths and names of four", s=text("aa", "bb", "cc", "dd"), _6=0, _4=2, _5=3, _16=1, _17=2)
FX = [1, 2, 0, 7, 0, 3000, 0, -1, -1, -1, 0, 0, 0, 100, 0, 0, 1, 1, 0, 0, 0, 0, 0]
def fx(key, label, vars_=("0", "0", "0"), **at): ints = list(FX); [ints.__setitem__(int(k[1:]), n) for k, n in at.items()]; box(key, label, "UpdateAddon", ints, v=list(vars_))
fx("FX", "f1 the lowest value read on a furni, the fx being a user's", ("=zqu", "0", "0"), _14=1, _16=0)
fx("FX", "f2 a furni's fx, its lowest value read on a user", ("=zqf", "0", "0"), _0=0, _14=1, _16=1)
fx("FX", "f3 an override asked for without a variable", _14=1)
fx("FX", "f4 a variable without its override", ("=zqu", "0", "0"))
fx("FX", "f5 an audience's variable and value, everyone seeing it", ("0", "0", "=zqu"), _19=5)
fx("FX", "f6 an audience of holders of a value", ("0", "0", "=zqu"), _1=4, _19=5)
fx("FX", "f7 an audience of holders", ("0", "0", "=zqu"), _1=3, _19=5)
fx("FX", "f8 a furni's fx for the user alone", _0=0, _1=0)
fx("FX", "f9 segments on a bar without them", _20=7)
fx("FH", "h1 the second look, no colour", _6=1)
fx("FH", "h2 the third look, a colour, a width and a renderer", _6=2, _7=5, _8=2, _9=10)
fx("FL", "g1 a lowest and a highest value", _11=5, _13=50, _21=2)
fx("FS", "t1 the look of the fifth", _6=4, _9=3)
def glow(label, kind, strength, moving): box("HL", label, "UpdateAction", [0, kind, strength, 16771584, moving, 4, 0], stuff=["D"], d=[0], fs=[100], us=[0, 0])
glow("e1 Brighten 38, steady", 4, 38, 0); glow("e2 Brighten 38, pulsating", 4, 38, 1); glow("e3 Brighten 100, pulsating", 4, 100, 1); glow("e4 Brighten 100, steady", 4, 100, 0)
box("DF", "e5 a dataframe of one row without its ids", "UpdateAction", [1, 0, 0, -20], "", d=[0], fs=[100], us=[0])
for n in (100, 500): box("TM", f"m1 Triggerer Matches, a name of {n}", "UpdateCondition", [1], "x" * n, d=[0], us=[0, 101])
note("b1 a label of 1000 characters, then 1200"); steps.append(["label", "LB", 1000]); steps.append(["label", "LB", 1200])
note("b2 always open, for everyone, then for inspectors, then a colour not offered"); steps.append(["label", "LB", 4278912, 0, True]); steps.append(["label", "LB", 4278912, 1, True]); steps.append(["label", "LB", 4278912, 0, True]); steps.append(["label", "LB", 1, 0, False])
note("c1 a payment of a credit furni, opened"); steps.append(["lock", "CH", False]); steps.append(["contract", "CP", PAYMENT, [[[2064, 1]]], 0, 1]); init("CP"); trg("TA", "A"); click("A", 1500); steps.append(["canceltrade"])
write("ctx64", INTERNAL + ["zqu"], existing=CHEST)
