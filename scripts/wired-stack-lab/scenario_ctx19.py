"""A context variable and Execute Stacks: does the called stack read its caller's context variable.

ctx14 gave the variable and called a stack from one stack, with Execute In Order between them.
Here the variable is given in one stack, which signals a second; the second prints it and calls
a third, so the variable was there before the calling stack began.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []
CONTEXT = -20


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def text(key, name):
    save("UpdateAddon", key, [0, CONTEXT, 0], name, fs=[100], us=[0], v=["=lcy"])


def probe(label, button, wait=2500):
    steps.append(["note", label]); steps.append(["click", button, wait])


place = [
    ["F", "lamp_armas", 1, 26], ["H", "lamp_armas", 2, 26], ["ANT", "wf_antenna2", 12, 26], ["VC", "wf_var_context", 17, 26],
    ["TX", "wf_trg_click_furni", 12, 28], ["GX", "wf_act_give_var", 12, 28], ["SX", "wf_act_send_signal", 12, 28],
    ["TY", "wf_trg_recv_signal", 14, 28], ["YN", "wf_xtra_text_output_variable", 14, 28], ["MY", "wf_act_show_message", 14, 28], ["KY", "wf_act_call_stacks", 14, 28],
    ["TV", "wf_trg_click_furni", 16, 28], ["VN", "wf_xtra_text_output_variable", 16, 28], ["MV", "wf_act_show_message", 16, 28],
    # A stack that only calls: the caller defines no placeholder, the called one does.
    ["TW", "wf_trg_click_furni", 18, 28], ["GW", "wf_act_give_var", 18, 28], ["KW", "wf_act_call_stacks", 18, 28],
]

save("UpdateVariable", "VC", [1], "lcy")
trg("TX", "F"); save("UpdateAction", "GX", [CONTEXT, 0, 7, 0, 0, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=lcy", "0"])
save("UpdateAction", "SX", [0, 0], stuff=["ANT"], d=[0], fs=[100, 101], us=[0])
save("UpdateTrigger", "TY", stuff=["ANT"], fs=[100]); text("YN", "c"); msg("MY", "S=$(c)")
save("UpdateAction", "KY", stuff=["TV"], d=[0], fs=[100])
trg("TV", "H"); text("VN", "c"); msg("MV", "V=$(c)")
trg("TW", "H"); save("UpdateAction", "GW", [CONTEXT, 0, 9, 0, 0, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=lcy", "0"])
save("UpdateAction", "KW", stuff=["TV"], d=[0], fs=[100])
trg("TW", "ANT")

for n in range(2):
    probe(f"cy{n + 1} given 7, signalled; the receiver prints it and calls a stack that prints it", "F")
probe("cy3 the called stack clicked by itself", "H")
trg("TW", "H"); trg("TV", "ANT")
for n in range(4):
    probe(f"cz{n + 1} one stack gives 9 and calls, with no Execute In Order", "H")
msg("MY", "off", 201); msg("MV", "off", 201)

json.dump({"name": "ctx19", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
