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
steps.append(["click", "RB", 1500])
steps.append(["note", "u0 after a reset over three Users By Type selectors"])
steps.append(["readu", 3]); steps.append(["readu", 5])

# User sources.
uprobe("u1 give, name and message from the triggering user; a Habbos selector in the stack")
giveu("UG", 200); name(200); uprobe("u2 give and name from the selector, Habbos")
bytype("USL", 4); uprobe("u3 give and name from the selector, bots")
bytype("USL", 2); uprobe("u4 give and name from the selector, pets (none here)")
bytype("USL", 5); uprobe("u4b Users By Type 5 (Habbos and bots, if it is a mask)")
bytype("USL", 1); giveu("UG", 201); name(201); uprobe("u5 give and name from a signal outside a signal")
giveu("UG", 0); name(0)
msg("UM", "U=$(u)", 200); uprobe("u6 message to the selector's users, Habbos")
bytype("USL", 4); uprobe("u7 message to the selector's users, bots")
bytype("USL", 1); msg("UM", "U=$(u)", 201); uprobe("u8 message to the signal's users outside a signal")
msg("UM", "U=$(u)", 0)
giveu("UG", 100)
uprobe("u9 give with a user source the editor does not offer (100)")
save("UpdateAction", "UG", [0, 0, 1, 0, 0, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=luv", "0"])
uprobe("u10 give the user variable with the furni target")
save("UpdateAction", "UG", [1, 0, 1, 0, 0, -10, 0], d=[0], fs=[0, 200], us=[200, 200], v=["=luv", "0"])
msg("UM", "off", 201)

# Users through a signal: click B sends, the receiver gives the user variable.
giveu("QE", 201); uprobe("g1 forwarded triggering user, receiver signal source", "B")
save("UpdateAction", "SE", fs=[100, 101], us=[200], **SIG); uprobe("g2 forwarded selector users, no user selector in the sender", "B")
save("UpdateAction", "SE", fs=[100, 101], us=[201], **SIG); uprobe("g3 forwarded signal users outside a signal", "B")
save("UpdateAction", "SE", fs=[100, 101], us=[0], **SIG)
giveu("QE", 0); uprobe("g4 receiver triggering user", "B")
giveu("QE", 200); uprobe("g5 receiver selector users, no selector", "B")
give("QE", 100, [])

# At least one condition is true. A holds lfv, C does not: CC1 is true, CC2 false.
steps.append(["click", "ANT", 1500])
def oprobe(label, ints, over=()):
    save("UpdateAddon", "CO", ints, stuff=over, fs=[100])
    steps.append(["note", label]); steps.append(["click", "D", 1500])
for label, ints in [("all", [0, 0, 0]), ("at least one", [1, 0, 0]), ("none", [2, 0, 0]), ("not all", [3, 0, 0]),
                    ("less than 1", [-1, 0, 1]), ("less than 2", [-1, 0, 2]), ("exactly 1", [-1, 1, 1]), ("exactly 2", [-1, 1, 2]),
                    ("more than 0", [-1, 2, 0]), ("more than 1", [-1, 2, 1])]:
    oprobe("o " + label + ", one true one false", ints)
oprobe("o all over the false one only", [0, 0, 0], ["CC2"])
oprobe("o none over the false one only", [2, 0, 0], ["CC2"])
oprobe("o all over the true one only", [0, 0, 0], ["CC1"])
oprobe("o at least one over the true one only", [1, 0, 0], ["CC1"])
oprobe("o none over the true one only", [2, 0, 0], ["CC1"])
oprobe("o exactly 0 over the false one only", [-1, 1, 0], ["CC2"])
save("UpdateAddon", "CO", [0, 0, 0], fs=[100])
steps.append(["click", "RB", 1200])

# Execution Limit: [times, pulses].
def burst(label, ints, clicks, gap):
    save("UpdateAddon", "LL", ints)
    steps.append(["wait", 11000])
    steps.append(["note", label])
    for _ in range(clicks):
        steps.append(["click", "C", gap])
burst("l 2 times in 6 pulses, 5 clicks 500 ms apart", [2, 6], 5, 500)
steps.append(["wait", 3000]); steps.append(["click", "C", 1500])
burst("l 1 time in 1 pulse, 6 clicks 300 ms apart", [1, 1], 6, 300)
burst("l 3 times in 20 pulses, 5 clicks 1 s apart", [3, 20], 5, 1000)
steps.append(["wait", 9000]); steps.append(["click", "C", 1500])
save("UpdateAddon", "LL", [100, 1]); msg("LM", "off", 201); msg("CM", "off", 201)

json.dump({"name": "ctx3", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
