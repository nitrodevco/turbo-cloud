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


def probe(label, button="A"):
    steps.append(["note", label])
    steps.append(["click", button, 1800])
    for k in "ABCD":
        steps.append(["readf", k])
    steps.append(["click", "RB", 1200])


place = [
    ["A", "wf_upcounter1", 1, 28], ["B", "wf_upcounter1", 2, 28], ["C", "wf_upcounter1", 3, 28], ["D", "wf_upcounter1", 4, 28],
    ["RB", "wf_upcounter1", 5, 28], ["ANT", "wf_antenna2", 7, 28],
    ["VF", "wf_var_furni", 9, 28],
    ["RT", "wf_trg_click_furni", 11, 28], ["RE", "wf_act_remove_var", 11, 28],
    ["PT", "wf_trg_click_furni", 13, 28], ["PS", "wf_slc_furni_picks", 13, 28], ["PE", "wf_act_give_var", 13, 28],
    ["ST", "wf_trg_click_furni", 15, 28], ["SS", "wf_slc_furni_picks", 15, 28], ["SE", "wf_act_send_signal", 15, 28],
    ["QT", "wf_trg_recv_signal", 17, 28], ["QE", "wf_act_give_var", 17, 28],
]

save("UpdateVariable", "VF", [1, 1], "lfv")
trg("RT", "RB")
save("UpdateAction", "RE", [0], stuff=["A", "B", "C", "D"], d=[0], fs=[100], us=[0], v=["=lfv"])
trg("PT", "A")
picks("PS", "B", "C")
trg("ST", "B")
picks("SS", "A", "D")
save("UpdateTrigger", "QT", stuff=["ANT"], fs=[100])
steps.append(["click", "RB", 1200])

# The probe stack: click A, a Furni Picks selector of B and C, Give Variable.
give("PE", 0); probe("p1 triggering furni, selector in the stack")
give("PE", 100, ["C"]); probe("p2 picked C")
give("PE", 100, ["C", "D"]); probe("p2b picked C D")
give("PE", 200); probe("p3 selector B C")
give("PE", 201); probe("p4 signal source, no signal")
picks("PS"); give("PE", 200); probe("p5 selector with no picks")
give("PE", 100, []); probe("p6 picked, nothing picked")
picks("PS", "B", "C")
give("PE", 101, ["D"]); probe("p7 source 101 on a slot that has no second pick")

# Signals: click B sends on ANT; the receiver gives the variable.
give("PE", 100, [])  # the probe stack rests
save("UpdateAction", "SE", [0, 0], stuff=["ANT"], d=[0], fs=[100, 101], us=[200], stuff2=["C", "D"])
give("QE", 201); probe("s1 forwarded second picks C D, receiver signal source", "B")
give("QE", 0); probe("s2 receiver triggering furni", "B")
give("QE", 200); probe("s3 receiver selector source, no selector", "B")
give("QE", 100, ["A"]); probe("s4 receiver picked A", "B")
give("QE", 201)
save("UpdateAction", "SE", [0, 0], stuff=["ANT"], d=[0], fs=[100, 0], us=[200])
probe("s5 forwarded triggering furni B", "B")
save("UpdateAction", "SE", [0, 0], stuff=["ANT"], d=[0], fs=[100, 200], us=[200])
probe("s6 forwarded selector A D", "B")
save("UpdateAction", "SE", [0, 0], stuff=["ANT"], d=[0], fs=[100, 100], us=[200])
probe("s7 forwarded source picked: the antenna list itself", "B")
save("UpdateAction", "SE", [0, 0], stuff=["ANT"], d=[0], fs=[100, 201], us=[200])
probe("s8 forwarded signal source outside a signal", "B")
save("UpdateAction", "SE", [0, 0], stuff=["ANT"], d=[0], fs=[0, 101], us=[200], stuff2=["C"])
probe("s9 antenna from the triggering furni B, which is no antenna", "B")
save("UpdateAction", "SE", [0, 0], stuff=["ANT"], d=[0], fs=[200, 101], us=[200], stuff2=["C"])
probe("s10 antenna from the selector A D", "B")

json.dump({"name": "ctx1", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
