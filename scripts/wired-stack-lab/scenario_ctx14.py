"""The variable boxes other than furni and user variables, and the Link.

A global variable given, changed, printed, asked about and removed; a context variable given in
one stack and printed there, across a signal, in a called stack and after a delay; an Echo of a
global and of a furni variable; a Link that receives its own room's messages.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []
GLOBAL, CONTEXT = -10, -20


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def msg(key, text, us=0, delay=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[delay], us=[us])


def give(key, target, var, value, override=0, fs=100):
    save("UpdateAction", key, [target, 0, value, override, 0, -10, 0], d=[0], fs=[fs, 200], us=[0, 200], v=["=" + var, "0"])


def change(key, target, var, op, value):
    save("UpdateAction", key, [target, op, 0, 0 if value >= 0 else -1, value, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=" + var, "0"])


def text(key, target, var, name):
    save("UpdateAddon", key, [0, target, 0], name, fs=[100], us=[0], v=["=" + var])


def probe(label, button, wait=1500, reads=("g",)):
    steps.append(["note", label]); steps.append(["click", button, wait])
    for r in reads:
        steps.append(["readg"] if r == "g" else ["readf", r])


BUTTONS = ["A", "B", "C", "D", "E", "F", "H", "I", "J", "K"]
place = [[k, "lamp_armas", 1 + n, 26] for n, k in enumerate(BUTTONS)]
place += [
    ["ANT", "wf_antenna2", 12, 26], ["LK", "wf_link", 14, 26],
    ["VG", "wf_var_room", 16, 26], ["VC", "wf_var_context", 17, 26], ["VF", "wf_var_furni", 18, 26],
    ["VE", "wf_var_echo", 19, 26], ["VE2", "wf_var_echo", 20, 26],
    ["TG", "wf_trg_click_furni", 2, 28], ["EGV", "wf_act_give_var", 2, 28],
    ["TC", "wf_trg_click_furni", 4, 28], ["ECV", "wf_act_change_var_val", 4, 28],
    ["TM", "wf_trg_click_furni", 6, 28], ["XN", "wf_xtra_text_output_variable", 6, 28], ["MM", "wf_act_show_message", 6, 28],
    ["TK", "wf_trg_click_furni", 8, 28], ["CK", "wf_cnd_var_val_match", 8, 28], ["CH2", "wf_cnd_has_var", 8, 28], ["MK", "wf_act_show_message", 8, 28],
    ["TR", "wf_trg_click_furni", 10, 28], ["ER", "wf_act_remove_var", 10, 28],
    # The context stack: boxes are placed in the order Execute In Order is to run them.
    ["TX", "wf_trg_click_furni", 12, 28], ["XO", "wf_xtra_exec_in_order", 12, 28], ["XTN", "wf_xtra_text_output_variable", 12, 28],
    ["GX", "wf_act_give_var", 12, 28], ["MX", "wf_act_show_message", 12, 28], ["SX", "wf_act_send_signal", 12, 28], ["KX", "wf_act_call_stacks", 12, 28],
    ["TY", "wf_trg_recv_signal", 14, 28], ["YN", "wf_xtra_text_output_variable", 14, 28], ["MY", "wf_act_show_message", 14, 28],
    ["TV", "wf_trg_click_furni", 16, 28], ["VN", "wf_xtra_text_output_variable", 16, 28], ["MV", "wf_act_show_message", 16, 28],
    ["TF", "wf_trg_click_furni", 18, 28], ["EF", "wf_act_give_var", 18, 28],
    ["TL", "wf_trg_click_furni", 20, 28], ["EL", "wf_act_send_message", 20, 28],
    ["TRL", "wf_trg_receive_message", 22, 28], ["ML", "wf_act_show_message", 22, 28],
    ["TS", "wf_trg_says_something", 24, 28], ["ES", "wf_act_send_message", 24, 28],
]

save("UpdateVariable", "VG", [1], "lgl")
save("UpdateVariable", "VC", [1], "lcx")
save("UpdateVariable", "VF", [1, 1], "lfw")
save("UpdateVariable", "VE", s="lec", v=["=lgl"])
save("UpdateVariable", "VE2", s="lef", v=["=lfw"])
trg("TG", "A"); give("EGV", GLOBAL, "lgl", 5)
trg("TC", "B"); change("ECV", GLOBAL, "lgl", 1, 3)
trg("TM", "C"); text("XN", GLOBAL, "lgl", "g"); msg("MM", "G=$(g)")
trg("TK", "D"); save("UpdateCondition", "CK", [GLOBAL, 1, 0, 0, 5, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=lgl", "0"])
save("UpdateCondition", "CH2", [GLOBAL], d=[0], fs=[100], us=[0], v=["=lgl"]); msg("MK", "g-holds")
trg("TR", "E"); save("UpdateAction", "ER", [GLOBAL], d=[0], fs=[100], us=[0], v=["=lgl"])
trg("TX", "F"); save("UpdateAddon", "XO"); text("XTN", CONTEXT, "lcx", "c"); give("GX", CONTEXT, "lcx", 7); msg("MX", "C=$(c)")
save("UpdateAction", "SX", [0, 0], stuff=["ANT"], d=[0], fs=[100, 101], us=[0]); save("UpdateAction", "KX", stuff=["TV"], d=[0], fs=[100])
save("UpdateTrigger", "TY", stuff=["ANT"], fs=[100]); text("YN", CONTEXT, "lcx", "c"); msg("MY", "S=$(c)")
trg("TV", "H"); text("VN", CONTEXT, "lcx", "c"); msg("MV", "V=$(c)")
trg("TF", "I"); give("EF", 0, "lfw", 4, fs=0)
trg("TL", "J"); save("UpdateAction", "EL", [1], "hi", stuff=["LK"], d=[0], fs=[100])
save("UpdateTrigger", "TRL", stuff=["LK"], fs=[100]); msg("ML", "L=$(trigger_text)")
save("UpdateTrigger", "TS", [0, 0, 1], "zq-link"); save("UpdateAction", "ES", [0], stuff=["LK"], d=[0], fs=[100])
steps.append(["link", "LK", "zqlab"])
probe("0 the global variable is removed, if an earlier run left it", "E")

# A global variable.
probe("gl0 printed and asked about while the room does not hold it", "C"); steps.append(["click", "D", 1500])
probe("gl1 give the room lgl = 5", "A")
probe("gl2 printed", "C"); probe("gl3 holds it, and it equals 5", "D")
probe("gl4 add 3", "B"); probe("gl5 it no longer equals 5", "D")
give("EGV", GLOBAL, "lgl", 9); probe("gl6 give it again as 9, not overriding", "A")
give("EGV", GLOBAL, "lgl", 9, override=1); probe("gl7 give it again as 9, overriding", "A")
change("ECV", GLOBAL, "lec", 1, 1); probe("gl8 add 1 through its Echo", "B")
probe("gl9 remove it", "E"); probe("gl10 printed once removed", "C")
change("ECV", GLOBAL, "lgl", 1, 3); probe("gl11 add 3 to a variable the room does not hold", "B")
msg("MK", "off", 201)

# An Echo of a furni variable.
probe("ec1 give the lamp clicked lfw = 4: what its Echo reads", "I", reads=("I",))

# A context variable.
probe("cx1 given 7 and printed in its stack, across a signal and in a called stack", "F", wait=2500, reads=())
probe("cx2 printed by a stack that was not given it", "H", reads=())
msg("MX", "C=$(c)", delay=2); probe("cx3 printed after a delay of 2", "F", wait=3500, reads=())
msg("MX", "off", 201); msg("MY", "off", 201); msg("MV", "off", 201)

# The Link, receiving its own room's messages.
probe("lk1 a custom message is sent through the Link", "J", wait=2500, reads=())
save("UpdateAction", "EL", [0], "hi", stuff=["LK"], d=[0], fs=[100]); probe("lk2 the trigger's text is sent, and a click has none", "J", wait=2500, reads=())
steps.append(["note", "lk3 the trigger's text is sent, and the trigger is a said word"]); steps.append(["say", "zq-link", 2500])
save("UpdateAction", "EL", [1], "g is $(g)", stuff=["LK"], d=[0], fs=[100]); probe("lk4 a custom message with a placeholder nothing in the stack fills", "J", wait=2500, reads=())
msg("ML", "off", 201)
steps.append(["unlink", "LK"])

json.dump({"name": "ctx14", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
