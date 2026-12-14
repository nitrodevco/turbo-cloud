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
SIG = dict(ints=[0, 0], stuff=["ANT"], d=[0], us=[200])

save("UpdateVariable", "VF", [1, 1], "lfv")
trg("RT", "RB")
save("UpdateAction", "RE", [0], stuff=["A", "B", "C", "D", "ANT"], d=[0], fs=[100], us=[0], v=["=lfv"])
trg("PT", "A")
picks("PS", "B", "C")
trg("ST", "B")
picks("SS", "A", "D")
save("UpdateTrigger", "QT", stuff=["ANT"], fs=[100])
save("UpdateTrigger", "ZT", stuff=["ANT"], fs=[100])
save("UpdateAction", "ZE", [0, 0, 1, 0, 0, -10, 0], stuff=[], d=[0], fs=[100, 200], us=[0, 200], v=["=lfv", "0"])
trg("XT", "C")
save("UpdateAction", "XE", stuff=[], d=[0], fs=[100])
save("UpdateTrigger", "YT", stuff=["ANT"], fs=[100])
give("YE", 100, [])
give("QE", 100, [])
save("UpdateTrigger", "KT", [0, 0, 1], "zq-off")
save("UpdateAction", "KE", fs=[100, 101], **SIG)
save("UpdateCondition", "PC", [0], stuff=["A"], d=[1], fs=[0], us=[0], v=["=lfv"])
msg("PM", "off")
steps.append(["click", "RB", 1500])

# What a receiver's "triggering furni" is.
give("PE", 100, [])
save("UpdateAction", "SE", fs=[100, 101], stuff2=["C", "D"], **SIG)
give("QE", 0); probe("t1 receiver triggering furni after a click on B, antenna read too", "B", "ABCD!")
save("UpdateTrigger", "KT", [0, 0, 1], "zq1")
save("UpdateAction", "KE", fs=[100, 101], stuff2=["C"], **SIG)
steps.append(["note", "t2 receiver triggering furni when the sender had none (said a word)"])
steps.append(["say", "zq1", 1800])
for k in ["A", "B", "C", "D", "ANT"]:
    steps.append(["readf", k])
steps.append(["click", "RB", 1200])
save("UpdateTrigger", "KT", [0, 0, 1], "zq-off")

# Execute Stacks: what the called stack's triggering furni is. Click C calls the stack at YT
# (which listens for a click on RB's neighbour that nobody clicks: D is never clicked here).
save("UpdateTrigger", "ZT", stuff=["ANT"], fs=[100])
trg("XT", "C")
save("UpdateAction", "XE", stuff=["YT"], d=[0], fs=[100])
save("UpdateTrigger", "YT", stuff=["ANT"], fs=[100])
give("YE", 0); probe("x1 called stack, triggering furni", "C", "ABCD!")
give("YE", 200); probe("x2 called stack, selector source with no selector", "C")
save("UpdateAction", "XE", stuff=[], d=[0], fs=[0]); give("YE", 0)
probe("x3 call stacks from the triggering furni C (no box there)", "C")
save("UpdateAction", "XE", stuff=["YT"], d=[0], fs=[100]); give("YE", 100, [])

# Conditions by source. A and B hold lfv, C and D do not; nothing resets it.
save("UpdateAction", "ZE", [0, 0, 1, 0, 0, -10, 0], stuff=["A", "B"], d=[0], fs=[100, 200], us=[0, 200], v=["=lfv", "0"])
steps.append(["click", "ANT", 1500])
picks("PS", "B", "C")
msg("PM", "cpass")
for label, src, q, p in [
    ("c1 triggering A, all", 0, 0, []), ("c2 picked A B, all", 100, 0, ["A", "B"]), ("c3 picked B C, all", 100, 0, ["B", "C"]),
    ("c4 picked B C, any", 100, 1, ["B", "C"]), ("c5 picked C D, any", 100, 1, ["C", "D"]),
    ("c6 selector B C, all", 200, 0, []), ("c7 selector B C, any", 200, 1, []),
    ("c8 signal source outside a signal, all", 201, 0, []), ("c9 signal source outside a signal, any", 201, 1, []),
    ("c10 picked nothing, all", 100, 0, []), ("c11 picked nothing, any", 100, 1, []),
]:
    cond(src, q, p); probe(label, "A", "", False, 1500)
picks("PS")
cond(200, 0); probe("c12 selector that picks nothing, all", "A", "", False, 1500)
cond(200, 1); probe("c13 selector that picks nothing, any", "A", "", False, 1500)
picks("PS", "B", "C")
cond(100, 0, ["C"])
msg("PM", "off")
steps.append(["click", "RB", 1200])

steps = [[("ANT" if x == "!" else x) for x in s] if s[0] == "readf" else s for s in steps]
json.dump({"name": "ctx2", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
