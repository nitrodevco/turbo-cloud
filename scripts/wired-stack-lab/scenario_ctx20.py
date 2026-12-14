"""When Execute Stacks runs among its stack's other effects, and what its called stack then reads.

A stack adds 1 to a global variable, gives a context variable 7, calls a stack and adds 10 more,
the boxes stacked in that order. The called stack prints both variables: the global tells when
the call was made, the context variable whether the caller's own was there to read.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []
GLOBAL, CONTEXT = -10, -20


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def change(key, op, value):
    save("UpdateAction", key, [GLOBAL, op, 0, 0, value, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=lgq", "0"])


def givec(key):
    save("UpdateAction", key, [CONTEXT, 0, 7, 0, 0, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=lcq", "0"])


def text(key, target, var, name):
    save("UpdateAddon", key, [0, target, 0], name, fs=[100], us=[0], v=["=" + var])


def probe(label, button):
    steps.append(["note", "reset"]); steps.append(["click", "R", 1200])
    steps.append(["note", label]); steps.append(["click", button, 2200]); steps.append(["readg"])


place = [[k, "lamp_armas", 1 + n, 26] for n, k in enumerate(["A", "B", "C", "R", "X"])]
place += [
    ["VG", "wf_var_room", 14, 26], ["VC", "wf_var_context", 15, 26],
    ["TR", "wf_trg_click_furni", 2, 28], ["ER", "wf_act_change_var_val", 2, 28],
    ["TV", "wf_trg_click_furni", 4, 28], ["VG1", "wf_xtra_text_output_variable", 4, 28], ["VC1", "wf_xtra_text_output_variable", 4, 28], ["MV", "wf_act_show_message", 4, 28],
    # With Execute In Order, bottom to top: add 1, give, call, add 10.
    ["TA", "wf_trg_click_furni", 6, 28], ["XA", "wf_xtra_exec_in_order", 6, 28], ["A1", "wf_act_change_var_val", 6, 28], ["AG", "wf_act_give_var", 6, 28],
    ["AK", "wf_act_call_stacks", 6, 28], ["A2", "wf_act_change_var_val", 6, 28],
    # The same without it.
    ["TB", "wf_trg_click_furni", 8, 28], ["B1", "wf_act_change_var_val", 8, 28], ["BG", "wf_act_give_var", 8, 28],
    ["BK", "wf_act_call_stacks", 8, 28], ["B2", "wf_act_change_var_val", 8, 28],
    # With Execute In Order, the call below everything else.
    ["TC", "wf_trg_click_furni", 10, 28], ["XC", "wf_xtra_exec_in_order", 10, 28], ["CK", "wf_act_call_stacks", 10, 28], ["C1", "wf_act_change_var_val", 10, 28],
    ["CG", "wf_act_give_var", 10, 28],
]

save("UpdateVariable", "VG", [1], "lgq"); save("UpdateVariable", "VC", [1], "lcq")
trg("TR", "R"); change("ER", 0, 0)
trg("TV", "X"); text("VG1", GLOBAL, "lgq", "g"); text("VC1", CONTEXT, "lcq", "c"); msg("MV", "V g=$(g) c=$(c)")
trg("TA", "A"); save("UpdateAddon", "XA"); change("A1", 1, 1); givec("AG"); save("UpdateAction", "AK", stuff=["TV"], d=[0], fs=[100]); change("A2", 1, 10)
trg("TB", "B"); change("B1", 1, 1); givec("BG"); save("UpdateAction", "BK", stuff=["TV"], d=[0], fs=[100]); change("B2", 1, 10)
trg("TC", "C"); save("UpdateAddon", "XC"); save("UpdateAction", "CK", stuff=["TV"], d=[0], fs=[100]); change("C1", 1, 1); givec("CG")

for n in range(3):
    probe(f"a{n + 1} in order: add 1, give, call, add 10", "A")
for n in range(4):
    probe(f"b{n + 1} no order add-on: add 1, give, call, add 10", "B")
for n in range(2):
    probe(f"c{n + 1} in order: call, add 1, give", "C")
msg("MV", "off", 201)

json.dump({"name": "ctx20", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
