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

rest()
steps.append(["click", "RB", 1500])
mprobe("m0 four selectors that pick nothing")
sel("M1", "A", "B", "C"); sel("M2", "B", "C", "D"); mprobe("m1 two Furni Picks, A B C and B C D")
sel("M2", "B", "C", "D", f=True); mprobe("m2 the second one a filter")
sel("M2", "B", "C", "D", f=True, inv=True); mprobe("m3 the second one a filter, inverted")
sel("M1", "A", "B", "C", f=True); sel("M2", "B", "C", "D"); mprobe("m4 the first one a filter, the second plain")
sel("M1", "A", "B", "C", f=True); sel("M2", "B", "C", "D", f=True); mprobe("m5 both filters")
sel("M1", "A", "B", "C"); sel("M2", "B", "C", "D", inv=True); mprobe("m6 the second one inverted, no filter")
sel("M1", "A", "B", "C", inv=True); sel("M2"); mprobe("m7 one inverted selector alone")
rest()
bytype_f(100, ["A"]); mprobe("y1 Furni By Type of the picked A")
bytype_f(0); mprobe("y2 Furni By Type of the triggering furni")
bytype_f(201); mprobe("y3 Furni By Type of the signal's furni outside a signal")
bytype_f(100, ["A"], 1); mprobe("y4 Furni By Type of the picked A, its checkbox ticked")
bytype_f(100, ["A"]); sel("M1", "B", "ANT", f=True); mprobe("y5 Furni By Type of A, then a Furni Picks filter of B and the antenna")
sel("M1", "B", "ANT"); bytype_f(100, ["A"], f=True); mprobe("y6 Furni Picks of B and the antenna, then Furni By Type of A as a filter")
rest()
area(1, 28, 3, 1); mprobe("a1 Furni In Area over A B C")
sel("M1", "B", "D", f=True); mprobe("a2 the area, and a Furni Picks filter of B D below it in the stack")
sel("M1", "A", "B", "C", "D"); area(1, 28, 3, 1, f=True, inv=True); mprobe("a3 Furni Picks A B C D, the area a filter inverted")
rest()

# Users By Type with what its editor never writes.
giveu("UG", 200); name(200); msg("UM", "U=$(u)", 0)
for mask in [0, 3, 6, 7, 8, -1]:
    bytype("USL", mask)
    steps.append(["note", "b Users By Type %d" % mask]); steps.append(["click", "D", 1800])
    steps.append(["readu", 3]); steps.append(["readu", 5]); steps.append(["click", "RB", 1200])
bytype("USL", 1); msg("UM", "off", 201)

json.dump({"name": "ctx4", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
