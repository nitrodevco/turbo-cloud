"""Bots and pets as triggerers: who a stack's triggering user is when it was not a Habbo.

The room's bot is sent to a chair and back by Bot Move; the Habbo walks onto another chair; a
pet is put down inside a ring of Freeze tiles, so its first step is onto one. Each stack gives a
user variable of its own to its triggering user, and the walk-on stack a furni variable to its
triggering furni; all are read after every probe.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
BOT_NAME = "Robbie"
PET_NAME = "PuppyFace"
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def giveu(key, var, us=0):
    save("UpdateAction", key, [1, 0, 1, 0, 0, -10, 0], d=[0], fs=[0, 200], us=[us, 200], v=["=" + var, "0"])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def reads(pet=False):
    steps.append(["readu", "self"]); steps.append(["readu", "bot"])
    if pet:
        steps.append(["readu", "pet"])
    for k in WALKED:
        steps.append(["readf", k])


def reset():
    steps.append(["note", "reset"]); steps.append(["click", "RL", 1500])


RING = [(x, y) for x in (14, 15, 16) for y in (8, 9, 10) if (x, y) != (15, 9)]
WALKED = ["W0", "W1", "W2"]
VARS = ["bon", "boff", "breach", "btype", "bclick", "bclicked"]
place = [
    ["W0", "chair_silo", 6, 13], ["W1", "chair_silo", 8, 13], ["W2", "chair_silo", 10, 26], ["RL", "lamp_armas", 12, 26],
]
place += [[f"P{n}", "es_tile", x, y] for n, (x, y) in enumerate(RING)]
place += [[f"V{n}", "wf_var_user", 22 + n, 10] for n in range(len(VARS))] + [["VF", "wf_var_furni", 29, 10]]
place += [
    ["TGO", "wf_trg_says_something", 22, 12], ["EGO", "wf_act_bot_move", 22, 12],
    ["TBK", "wf_trg_says_something", 23, 12], ["EBK", "wf_act_bot_move", 23, 12],
    ["TON", "wf_trg_walks_on_furni", 24, 12], ["GON", "wf_act_give_var", 24, 12], ["GFV", "wf_act_give_var", 24, 12], ["MON", "wf_act_show_message", 24, 12],
    ["TOF", "wf_trg_walks_off_furni", 25, 12], ["GOF", "wf_act_give_var", 25, 12],
    ["TRE", "wf_trg_bot_reached_stf", 26, 12], ["GRE", "wf_act_give_var", 26, 12],
    ["TTY", "wf_trg_walks_on_furni", 27, 12], ["CTY", "wf_cnd_triggerer_match", 27, 12], ["GTY", "wf_act_give_var", 27, 12],
    ["TCL", "wf_trg_click_user", 28, 12], ["GCL", "wf_act_give_var", 28, 12], ["GCD", "wf_act_give_var", 28, 12],
    ["TR", "wf_trg_click_furni", 30, 12], ["R1", "wf_slc_users_bytype", 30, 12], ["R2", "wf_slc_users_bytype", 30, 12], ["R3", "wf_slc_users_bytype", 30, 12],
    ["RF", "wf_act_remove_var", 30, 12],
] + [[f"RV{n}", "wf_act_remove_var", 30, 12] for n in range(len(VARS))]

ALL_WALKED = WALKED + [f"P{n}" for n in range(len(RING))]
for n, name in enumerate(VARS):
    save("UpdateVariable", f"V{n}", [0, 1], name)
save("UpdateVariable", "VF", [1, 1], "bfv")
save("UpdateTrigger", "TGO", [0, 0, 1], "zq-go"); save("UpdateAction", "EGO", s=BOT_NAME, stuff=["W1"], d=[0], fs=[100], us=[100])
save("UpdateTrigger", "TBK", [0, 0, 1], "zq-back"); save("UpdateAction", "EBK", s=BOT_NAME, stuff=["W0"], d=[0], fs=[100], us=[100])
trg("TON", *ALL_WALKED); giveu("GON", "bon")
save("UpdateAction", "GFV", [0, 0, 1, 0, 0, -10, 0], d=[0], fs=[0, 200], us=[0, 200], v=["=bfv", "0"])
msg("MON", "on")
trg("TOF", *ALL_WALKED); giveu("GOF", "boff")
save("UpdateTrigger", "TRE", s=BOT_NAME, stuff=WALKED, fs=[100], us=[100]); giveu("GRE", "breach")
trg("TTY", *ALL_WALKED); save("UpdateCondition", "CTY", [4], d=[0], us=[0, 0]); giveu("GTY", "btype")
save("UpdateTrigger", "TCL", [1, 0]); giveu("GCL", "bclick"); giveu("GCD", "bclicked", 11)
trg("TR", "RL")
save("UpdateSelector", "R1", [1], d=[False, False]); save("UpdateSelector", "R2", [2], d=[False, False]); save("UpdateSelector", "R3", [4], d=[False, False])
save("UpdateAction", "RF", [0], stuff=ALL_WALKED, d=[0], fs=[100], us=[0], v=["=bfv"])
for n, name in enumerate(VARS):
    save("UpdateAction", f"RV{n}", [1], d=[0], fs=[100], us=[200], v=["=" + name])
reset()
steps.append(["note", "0 at rest"]); reads()

# The bot.
steps.append(["note", "b1 the bot is sent to the chair W1"]); steps.append(["say", "zq-go", 9000]); reads()
steps.append(["note", "b2 the bot is sent back to the chair W0"]); steps.append(["say", "zq-back", 9000]); reads()
reset()
save("UpdateCondition", "CTY", [1], d=[0], us=[0, 0])
steps.append(["note", "b3 the bot goes to W1; the type condition asks for a Habbo"]); steps.append(["say", "zq-go", 9000]); reads()
steps.append(["say", "zq-back", 9000])
reset()

# The Habbo.
steps.append(["note", "h1 the Habbo walks onto the chair W2; the type condition asks for a Habbo"]); steps.append(["walk", 10, 26, 6000]); reads()
steps.append(["note", "h2 the Habbo walks off it"]); steps.append(["walk", 11, 24, 5000]); reads()
reset()
save("UpdateCondition", "CTY", [4], d=[0], us=[0, 0])
steps.append(["note", "h3 the Habbo walks onto W2; the type condition asks for a bot"]); steps.append(["walk", 10, 26, 5000]); reads()
steps.append(["walk", 11, 24, 5000])
reset()

# A click on a user.
steps.append(["note", "k1 the Habbo clicks the bot"]); steps.append(["clickuser", "bot", 1500]); reads()
reset()
steps.append(["note", "k2 the Habbo clicks itself"]); steps.append(["clickuser", "self", 1500]); reads()
reset()

# The pet: put down in a ring of tiles, its first step is onto one.
save("UpdateCondition", "CTY", [2], d=[0], us=[0, 0])
steps.append(["note", "p1 a pet is put down and walks onto a tile; the type condition asks for a pet"])
steps.append(["placepet", PET_NAME, 15, 9]); steps.append(["wait", 25000]); reads(pet=True)
for n in range(len(RING)):
    steps.append(["readf", f"P{n}"])
steps.append(["note", "k3 the Habbo clicks the pet"]); steps.append(["clickuser", "pet", 1500]); reads(pet=True)
steps.append(["removepet"])
reset()

json.dump({"name": "ctx12", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
