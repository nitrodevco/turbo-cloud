"""The Link in its own room, given time, and Has Variable asked about a global variable.

ctx14 whispered a received message to its triggering user, and a received message has none;
here it goes to the Habbos a selector picks, with local messages received and then not.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []
GLOBAL = -10


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def probe(label, button, wait=6000):
    steps.append(["note", label]); steps.append(["click", button, wait])


place = [[k, "lamp_armas", 1 + n, 26] for n, k in enumerate(["D", "J"])]
place += [
    ["LK", "wf_link", 14, 26], ["VG", "wf_var_room", 16, 26],
    ["TK", "wf_trg_click_furni", 8, 28], ["CH2", "wf_cnd_has_var", 8, 28], ["MK", "wf_act_show_message", 8, 28],
    ["TL", "wf_trg_click_furni", 20, 28], ["EL", "wf_act_send_message", 20, 28], ["MS", "wf_act_show_message", 20, 28],
    ["TRL", "wf_trg_receive_message", 22, 28], ["SU", "wf_slc_users_bytype", 22, 28], ["ML", "wf_act_show_message", 22, 28],
    ["TS", "wf_trg_says_something", 24, 28], ["ES", "wf_act_send_message", 24, 28],
]

save("UpdateVariable", "VG", [1], "lgh")
trg("TK", "D"); save("UpdateCondition", "CH2", [GLOBAL], d=[0], fs=[100], us=[0], v=["=lgh"]); msg("MK", "g-has")
trg("TL", "J"); save("UpdateAction", "EL", [1], "hi", stuff=["LK"], d=[0], fs=[100]); msg("MS", "sent")
# A received message has no triggering user: the whisper goes to the selector's Habbos.
save("UpdateTrigger", "TRL", stuff=["LK"], fs=[100]); save("UpdateSelector", "SU", [1], d=[False, False]); msg("ML", "L=$(trigger_text)", 200)
save("UpdateTrigger", "TS", [0, 0, 1], "zq-link"); save("UpdateAction", "ES", [0], stuff=["LK"], d=[0], fs=[100])

probe("h1 Has Variable asked about a global variable nothing was done to", "D", 1500)
probe("n1 a custom message through a Link with no network", "J", 5000)
steps.append(["link", "LK", "zqlab"]); steps.append(["wait", 3000])
probe("lk1 a custom message is sent through the Link, local messages received", "J")
save("UpdateAction", "EL", [0], "hi", stuff=["LK"], d=[0], fs=[100]); probe("lk2 the trigger's text is sent, and a click has none", "J")
steps.append(["note", "lk3 the trigger's text is sent, and the trigger is a said word"]); steps.append(["say", "zq-link", 6000])
save("UpdateAction", "EL", [1], "g is $(g)", stuff=["LK"], d=[0], fs=[100]); probe("lk4 a custom message with a placeholder nothing in the stack fills", "J")
steps.append(["linklocal", "LK", False]); steps.append(["wait", 2000])
save("UpdateAction", "EL", [1], "hi", stuff=["LK"], d=[0], fs=[100]); probe("lk5 a custom message, local messages not received", "J")
msg("ML", "off", 201); msg("MS", "off", 201); msg("MK", "off", 201)
steps.append(["unlink", "LK"])

json.dump({"name": "ctx18", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
