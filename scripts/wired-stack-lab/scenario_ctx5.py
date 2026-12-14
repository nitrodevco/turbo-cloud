import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def give(key, src, picks=()):
    save("UpdateAction", key, [0, 0, 1, 0, 0, -10, 0], stuff=picks, d=[0], fs=[src, 200], us=[0, 200], v=["=lfv", "0"])


def picks(key, *p, f=False, inv=False):
    save("UpdateSelector", key, stuff=p, d=[f, inv])



def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])

def cond(src, q, picks=()):
    save("UpdateCondition", "PC", [0], stuff=picks, d=[q], fs=[src], us=[0], v=["=lfv"])

def probe(label, button="A", reads="ABCD", reset=True, wait=1800):
    steps.append(["note", label])
    steps.append(["click", button, wait])
    for k in reads:
        steps.append(["readf", k])
    if reset:
        steps.append(["click", "RB", 1200])

place = [
    ["A", "wf_upcounter1", 1, 28], ["B", "wf_upcounter1", 2, 28], ["C", "wf_upcounter1", 3, 28], ["D", "wf_upcounter1", 4, 28],
    ["RB", "wf_upcounter1", 5, 28], ["ANT", "wf_antenna2", 7, 28],
    ["VF", "wf_var_furni", 9, 28],
    ["RT", "wf_trg_click_furni", 11, 28], ["RE", "wf_act_remove_var", 11, 28],
    ["PT", "wf_trg_click_furni", 13, 28], ["PS", "wf_slc_furni_picks", 13, 28], ["PE", "wf_act_give_var", 13, 28],
    ["ST", "wf_trg_click_furni", 15, 28], ["SS", "wf_slc_furni_picks", 15, 28], ["SE", "wf_act_send_signal", 15, 28],
    ["QT", "wf_trg_recv_signal", 17, 28], ["QE", "wf_act_give_var", 17, 28],
    ["KT", "wf_trg_says_something", 19, 28], ["KE", "wf_act_send_signal", 19, 28],
    ["ZT", "wf_trg_click_furni", 21, 28], ["ZE", "wf_act_give_var", 21, 28],
    ["PC", "wf_cnd_has_var", 13, 28], ["PM", "wf_act_show_message", 13, 28],
    ["XT", "wf_trg_click_furni", 23, 28], ["XE", "wf_act_call_stacks", 23, 28],
    ["YT", "wf_trg_click_furni", 25, 28], ["YE", "wf_act_give_var", 25, 28],
]
SIG = dict(ints=[0, 0], stuff=["ANT"], d=[0])
place += [
    ["UV", "wf_var_user", 26, 28],
    ["UT", "wf_trg_click_furni", 27, 28], ["USL", "wf_slc_users_bytype", 27, 28], ["UG", "wf_act_give_var", 27, 28],
    ["UM", "wf_act_show_message", 27, 28], ["UN", "wf_xtra_text_output_username", 27, 28],
    ["R2T", "wf_trg_click_furni", 29, 28], ["RS1", "wf_slc_users_bytype", 29, 28], ["RS2", "wf_slc_users_bytype", 29, 28],
    ["RS3", "wf_slc_users_bytype", 29, 28], ["RR", "wf_act_remove_var", 29, 28],
    ["CT", "wf_trg_click_furni", 31, 28], ["CC1", "wf_cnd_has_var", 31, 28], ["CC2", "wf_cnd_has_var", 31, 28],
    ["CO", "wf_xtra_or_eval", 31, 28], ["CM", "wf_act_show_message", 31, 28],
    ["LT", "wf_trg_click_furni", 8, 28], ["LL", "wf_xtra_execution_limit", 8, 28], ["LM", "wf_act_show_message", 8, 28],
]

def giveu(key, src):
    save("UpdateAction", key, [1, 0, 1, 0, 0, -10, 0], d=[0], fs=[0, 200], us=[src, 200], v=["=luv", "0"])

def bytype(key, mask):
    save("UpdateSelector", key, [mask], d=[False, False])

def name(src):
    save("UpdateAddon", "UN", [1], "u\t,", us=[src])

def uprobe(label, button="A", wait=1800):
    steps.append(["note", label])
    steps.append(["click", button, wait])
    steps.append(["readu", 3]); steps.append(["readu", 5])
    steps.append(["click", "RB", 1200])

# Everything the rig relies on, at rest.
save("UpdateVariable", "VF", [1, 1], "lfv")
save("UpdateVariable", "UV", [0, 1], "luv")
trg("RT", "RB")
save("UpdateAction", "RE", [0], stuff=["A", "B", "C", "D", "ANT"], d=[0], fs=[100], us=[0], v=["=lfv"])
trg("R2T", "RB"); bytype("RS1", 1); bytype("RS2", 2); bytype("RS3", 4)
save("UpdateAction", "RR", [1], d=[0], fs=[100], us=[200], v=["=luv"])
trg("PT", "A"); picks("PS", "B", "C"); give("PE", 100, [])
save("UpdateCondition", "PC", [0], stuff=["C"], d=[0], fs=[100], us=[0], v=["=lfv"]); msg("PM", "off")
trg("ST", "B"); picks("SS", "A", "D")
save("UpdateAction", "SE", fs=[100, 101], us=[0], **SIG)
save("UpdateTrigger", "QT", stuff=["ANT"], fs=[100]); give("QE", 100, [])
save("UpdateTrigger", "ZT", stuff=["ANT"], fs=[100])
save("UpdateAction", "ZE", [0, 0, 1, 0, 0, -10, 0], stuff=["A"], d=[0], fs=[100, 200], us=[0, 200], v=["=lfv", "0"])
trg("XT", "C"); save("UpdateAction", "XE", stuff=[], d=[0], fs=[100])
save("UpdateTrigger", "YT", stuff=["ANT"], fs=[100]); give("YE", 100, [])
save("UpdateTrigger", "KT", [0, 0, 1], "zq-off"); save("UpdateAction", "KE", fs=[100, 101], us=[200], **SIG)
trg("UT", "A"); bytype("USL", 1); giveu("UG", 0); msg("UM", "U=$(u)"); name(0)
trg("CT", "D")
save("UpdateCondition", "CC1", [0], stuff=["A"], d=[0], fs=[100], us=[0], v=["=lfv"])
save("UpdateCondition", "CC2", [0], stuff=["C"], d=[0], fs=[100], us=[0], v=["=lfv"])
save("UpdateAddon", "CO", [0, 0, 0], fs=[100]); msg("CM", "ok")
trg("LT", "C"); save("UpdateAddon", "LL", [100, 1]); msg("LM", "lim")

place += [
    ["WT", "wf_trg_click_furni", 6, 28], ["WS", "wf_slc_furni_with_var", 6, 28], ["WR", "wf_act_remove_var", 6, 28],
    ["MT", "wf_trg_click_furni", 10, 28], ["M1", "wf_slc_furni_picks", 10, 28], ["M2", "wf_slc_furni_picks", 10, 28],
    ["M3", "wf_slc_furni_bytype", 10, 28], ["MA", "wf_slc_furni_area", 10, 28], ["MG", "wf_act_give_var", 10, 28],
]
msg("UM", "off", 201); msg("LM", "off", 201); msg("CM", "off", 201)
trg("PT", "RB"); trg("UT", "D")
trg("WT", "RB")
save("UpdateSelector", "WS", [2, 0, 0, 0, -10, 0], d=[False, False], fs=[100], us=[0], v=["=lfv", "0"])
save("UpdateAction", "WR", [0], d=[0], fs=[200], us=[0], v=["=lfv"])
trg("MT", "A"); give("MG", 200)

def sel(key, *p, f=False, inv=False):
    picks(key, *p, f=f, inv=inv)
def bytype_f(src, p=(), flag=0, f=False, inv=False):
    save("UpdateSelector", "M3", [flag], stuff=p, d=[f, inv], fs=[src])
def area(x, y, w, h, f=False, inv=False):
    save("UpdateSelector", "MA", [x, y, w, h], d=[f, inv])
def rest():
    sel("M1"); sel("M2"); bytype_f(100); area(0, 0, 0, 0)
def mprobe(label):
    steps.append(["note", label]); steps.append(["click", "A", 1800])
    for k in ["A", "B", "C", "D", "RB", "ANT"]:
        steps.append(["readf", k])
    steps.append(["click", "RB", 1500])


place += [
    ["VF2", "wf_var_furni", 20, 28],
    ["MW", "wf_slc_furni_with_var", 10, 28], ["MF", "wf_xtra_filter_furni_by_var", 10, 28],
    ["VT", "wf_trg_click_furni", 12, 28], ["VS", "wf_slc_furni_picks", 12, 28], ["VC", "wf_act_change_var_val", 12, 28],
    ["ET", "wf_trg_click_furni", 14, 28], ["ES", "wf_slc_furni_picks", 14, 28], ["EC", "wf_cnd_var_val_match", 14, 28], ["EM", "wf_act_show_message", 14, 28],
    ["TT", "wf_trg_click_furni", 16, 28], ["TS", "wf_slc_furni_picks", 16, 28], ["TN", "wf_xtra_text_output_variable", 16, 28], ["TM", "wf_act_show_message", 16, 28],
    ["GT", "wf_trg_var_changed", 18, 28], ["GM", "wf_act_show_message", 18, 28],
]
rest()
save("UpdateVariable", "VF2", [1, 1], "lgv")
save("UpdateAction", "RE", [0], stuff=["A", "B", "C", "D", "ANT"], d=[0], fs=[100], us=[0], v=["=lgv"])
save("UpdateAction", "ZE", [0, 0, 5, 0, 0, -10, 0], stuff=["A", "B"], d=[0], fs=[100, 200], us=[0, 200], v=["=lfv", "0"])
save("UpdateAction", "YE", [0, 0, 9, 0, 0, -10, 0], stuff=["C"], d=[0], fs=[100, 200], us=[0, 200], v=["=lfv", "0"])
save("UpdateAction", "MG", [0, 0, 1, 0, 0, -10, 0], d=[0], fs=[200, 200], us=[0, 200], v=["=lgv", "0"])

def withvar(ints, f=False, inv=False):
    save("UpdateSelector", "MW", ints, d=[f, inv], fs=[100], us=[0], v=["=lfv", "0"])
NOVAR = [1, 1, -1, -123456, -10, 0]  # equals a number nothing holds
def change(src, op, kind=0, value=0, picks=(), same=0, v2="0", src2=200, picks2=()):
    save("UpdateAction", "VC", [0, op, kind, 0 if value >= 0 else -1, value, 0 if kind else -10, same], stuff=picks, d=[0],
         fs=[src, src2], us=[0, 200], v=["=lfv", v2], stuff2=picks2)
def match(src, cmp, value, q=0, picks=()):
    save("UpdateCondition", "EC", [0, cmp, 0, 0, value, -10, 0], stuff=picks, d=[q], fs=[src, 200], us=[0, 200], v=["=lfv", "0"])
def text(src, all_=0, picks=(), mode=0):
    save("UpdateAddon", "TN", [all_, 0, mode], "v\t," if all_ else "v", stuff=picks, fs=[src], us=[0], v=["=lfv"])
def vprobe(label, button, reads="ABCD"):
    steps.append(["note", label]); steps.append(["click", button, 1800])
    for k in reads:
        steps.append(["readf", k])
    steps.append(["click", "RB", 1500]); steps.append(["click", "ANT", 1500])

withvar(NOVAR)
save("UpdateAddon", "MF", [1000, 0, 0, 0], fs=[100], us=[0], v=["=lfv", "0"])
trg("VT", "A"); picks("VS", "B", "C"); change(100, 1, value=0)
trg("ET", "B"); picks("ES", "A", "C"); match(100, 1, -123456); msg("EM", "vok")
trg("TT", "D"); picks("TS", "B", "C"); text(100); msg("TM", "off", 201)
save("UpdateTrigger", "GT", [1, 1, 0, 7, -1, 0], v=["=lfv"]); msg("GM", "off", 201)
steps.append(["click", "RB", 1500]); steps.append(["click", "ANT", 1500])
steps.append(["note", "v0 the seed: A and B hold 5, C holds 9, D nothing"])
for k in "ABCD":
    steps.append(["readf", k])

# Change Variable Value by source and operation.
change(100, 1, value=3, picks=["A", "C", "D"]); vprobe("v1 add 3 to the picked A C D (D holds none)", "A")
change(0, 0, value=7); vprobe("v2 set the triggering furni to 7", "A")
change(200, 3, value=2); vprobe("v3 multiply the selector's B C by 2", "A")
change(201, 0, value=1); vprobe("v4 set the signal's furni outside a signal", "A")
change(100, 2, value=9, picks=["A"]); vprobe("v5 subtract 9 from A", "A")
change(100, 4, value=0, picks=["A"]); vprobe("v6 divide A by 0", "A")
change(100, 4, value=2, picks=["A", "C"]); vprobe("v7 divide A and C by 2", "A")
change(100, 6, value=4, picks=["A", "C"]); vprobe("v8 A and C modulo 4", "A")
change(100, 5, value=3, picks=["A"]); vprobe("v9 A to the power 3", "A")
change(100, 40, value=7, picks=["A", "C"]); vprobe("v10 operation 40 with 7 on A and C", "A")
change(100, 41, value=7, picks=["A", "C"]); vprobe("v11 operation 41 with 7 on A and C", "A")
change(100, 60, value=0, picks=["A"]); vprobe("v12 operation 60 on A", "A")
change(100, 1, kind=1, picks=["A", "B"], same=1, v2="=lfv", src2=100); vprobe("v13 add its own value to A and B (same holder)", "A")
change(100, 1, kind=1, picks=["A", "B"], same=0, v2="=lfv", src2=101, picks2=["C"]); vprobe("v14 add C's value to A and B (second pick)", "A")
change(100, 1, kind=1, picks=["A"], same=0, v2="=lfv", src2=101, picks2=["D"]); vprobe("v15 add the value of D, which holds none, to A", "A")
change(100, 1, kind=1, picks=["A"], same=0, v2="=lfv", src2=101, picks2=["B", "C"]); vprobe("v16 add the value of two holders, B and C, to A", "A")
change(100, 1, value=0)

# Variable Value by source and quantifier: a click on B asks.
for label, src, cmp, value, q, p in [
    ("e1 picked A = 5", 100, 1, 5, 0, ["A"]), ("e2 picked A D = 5, all (D holds none)", 100, 1, 5, 0, ["A", "D"]),
    ("e3 picked A D = 5, any", 100, 1, 5, 1, ["A", "D"]), ("e4 picked A C > 4, all", 100, 2, 4, 0, ["A", "C"]),
    ("e5 picked A C = 9, all", 100, 1, 9, 0, ["A", "C"]), ("e6 picked A C = 9, any", 100, 1, 9, 1, ["A", "C"]),
    ("e7 triggering B >= 5", 0, 5, 5, 0, []), ("e8 selector A C < 6, all", 200, 0, 6, 0, []), ("e9 selector A C < 6, any", 200, 0, 6, 1, []),
    ("e10 picked D != 5, all (D holds none)", 100, 4, 5, 0, ["D"]), ("e11 picked D != 5, any", 100, 4, 5, 1, ["D"]),
    ("e12 signal outside a signal = 5, all", 201, 1, 5, 0, []), ("e13 picked A <= 5", 100, 3, 5, 0, ["A"]),
]:
    match(src, cmp, value, q, p); steps.append(["note", label]); steps.append(["click", "B", 1500])
match(100, 1, -123456)

# Furni With Variable, and the highest/lowest filter: a click on A gives lgv to what is selected.
change(100, 1, value=0)
for label, ints in [("w1 holds lfv", [2, 0, 0, 0, -10, 0]), ("w2 lfv > 5", [2, 1, 0, 5, -10, 0]), ("w3 lfv < 9", [0, 1, 0, 9, -10, 0]),
                    ("w4 lfv = 5", [1, 1, 0, 5, -10, 0]), ("w5 lfv != 5", [4, 1, 0, 5, -10, 0]), ("w6 lfv >= 9", [5, 1, 0, 9, -10, 0]),
                    ("w7 lfv <= 4", [3, 1, 0, 4, -10, 0])]:
    withvar(ints); vprobe(label + " (Furni With Variable gives lgv)", "A")
withvar([2, 0, 0, 0, -10, 0], f=False, inv=True); sel("M1", "A", "D")
vprobe("w8 Furni Picks A D, and Furni With Variable inverted without filter", "A", "ABCD")
withvar([2, 0, 0, 0, -10, 0], f=True, inv=True)
vprobe("w9 Furni Picks A D, and Furni With Variable an inverted filter", "A")
withvar(NOVAR); sel("M1", "A", "B", "C", "D")
save("UpdateAddon", "MF", [1, 0, 0, 0], fs=[100], us=[0], v=["=lfv", "0"]); vprobe("f1 of A B C D the 1 with the highest lfv", "A")
save("UpdateAddon", "MF", [2, 1, 0, 0], fs=[100], us=[0], v=["=lfv", "0"]); vprobe("f2 of A B C D the 2 with the lowest lfv", "A")
save("UpdateAddon", "MF", [3, 0, 0, 0], fs=[100], us=[0], v=["=lfv", "0"]); vprobe("f3 of A B C D the 3 with the highest lfv (D holds none)", "A")
save("UpdateAddon", "MF", [4, 1, 0, 0], fs=[100], us=[0], v=["=lfv", "0"]); vprobe("f4 of A B C D the 4 with the lowest lfv", "A")
save("UpdateAddon", "MF", [1000, 0, 0, 0], fs=[100], us=[0], v=["=lfv", "0"]); sel("M1")

# Variable placeholder by source: a click on D prints.
msg("TM", "V=$(v)", 0)
for label, src, all_, p, mode in [
    ("x1 picked C", 100, 0, ["C"], 0), ("x2 triggering D, which holds none", 0, 0, [], 0), ("x3 selector B C, all", 200, 1, [], 0),
    ("x4 selector B C, first", 200, 0, [], 0), ("x5 picked A D, all (D holds none)", 100, 1, ["A", "D"], 0), ("x6 signal outside a signal", 201, 0, [], 0),
    ("x7 picked C, text mode 1", 100, 0, ["C"], 1),
]:
    text(src, all_, p, mode); steps.append(["note", label]); steps.append(["click", "D", 1500])
msg("TM", "off", 201)

# Variable Changed, as a fresh box has it, with lfv picked: every change above again, in brief.
msg("GM", "chg", 0)
change(100, 1, value=3, picks=["A"]); vprobe("g1 add 3 to A", "A", "")
change(100, 1, value=0, picks=["A"]); vprobe("g2 add 0 to A", "A", "")
change(100, 0, value=5, picks=["A"]); vprobe("g3 set A to the 5 it holds", "A", "")
change(100, 1, value=1, picks=["A", "C"]); vprobe("g4 add 1 to A and C", "A", "")
msg("GM", "off", 201); change(100, 1, value=0); msg("EM", "off", 201)
steps.append(["click", "RB", 1500])

json.dump({"name": "ctx5", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
