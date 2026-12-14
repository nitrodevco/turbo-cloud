"""Movement, third round: what ctx13 left open about Furni To Furni and a tile's way.

Whether Furni To Furni onto a tile repeats, what a tile moved onto a tile leaves behind, two
movers with one and with two targets, and a tile moved into a stack of boxes with nobody on it.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def f2f(movers, targets):
    save("UpdateAction", "ED", stuff=movers, d=[0], fs=[100, 101], stuff2=targets)


def click(button, wait=1800):
    steps.append(["click", button, wait])


def note(label):
    steps.append(["note", label])


def reset():
    note("reset"); click("R"); click("R")


ALL = ["M1", "M3", "T1", "T2", "TU"]
place = [
    ["M1", "lamp_armas", 17, 2], ["M3", "lamp_armas", 17, 4],
    ["T1", "es_tile", 21, 2], ["T2", "es_tile", 21, 4], ["TU", "es_tile", 19, 3],
    ["D", "lamp_armas", 26, 1], ["F", "lamp_armas", 27, 1], ["R", "lamp_armas", 32, 2],
    ["RT", "wf_trg_click_furni", 26, 3], ["RE", "wf_act_match_to_sshot", 26, 3],
    ["TD", "wf_trg_click_furni", 29, 4], ["ED", "wf_act_furni_to_furni", 29, 4],
    # The stack that moves the tile east stands two tiles east of it, in its way.
    ["TF", "wf_trg_click_furni", 22, 3], ["EF", "wf_act_move_rotate", 22, 3],
]

trg("RT", "R"); save("UpdateAction", "RE", [1, 1, 1, 1], stuff=ALL, d=[0], fs=[100])
trg("TD", "D"); f2f(["M1"], ["T1"])
trg("TF", "F"); save("UpdateAction", "EF", [5, 0], stuff=["TU"], d=[0], fs=[100])
click("R")

for n in range(3):
    note(f"a{n + 1} the picked M1 onto a tile"); click("D"); reset()
note("b1 M1 onto the tile, twice without a reset between"); click("D"); click("D"); reset()
f2f(["T1"], ["T2"]); note("b2 a tile onto a tile"); click("D"); reset()
f2f(["M1"], ["T1"]); note("b3 M1 onto the tile, after the tile was sent onto a tile"); click("D"); reset()
f2f(["M1"], ["T2"]); note("b4 M1 onto the other tile"); click("D"); reset()
f2f(["M1"], ["T1"]); note("b5 M1 onto the first tile again"); click("D"); reset()
f2f(["M1", "M3"], ["T1"])
for n in range(3):
    note(f"c{n + 1} M1 and M3 onto one tile"); click("D"); reset()
f2f(["M1", "M3"], ["T1", "T2"])
for n in range(6):
    note(f"e{n + 1} M1 and M3 onto two tiles"); click("D"); reset()
f2f(["M1"], ["T1", "T2"])
for n in range(6):
    note(f"h{n + 1} M1 onto one of two tiles"); click("D"); reset()
f2f([], [])
note("t1 the tile is moved east three times: free, free, into a stack of boxes"); click("F"); click("F"); click("F"); reset()

json.dump({"name": "ctx15", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
