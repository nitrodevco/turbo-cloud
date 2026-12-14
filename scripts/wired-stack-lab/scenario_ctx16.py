"""Movement, fourth round: which of two movers lands, movers from a selector, and what may land where.

Two picked movers onto one tile in either pick order, movers that come from a selector, a chair
onto a tile, and a tile and a lamp moved onto a tile and into a stack of boxes.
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


ALL = ["M1", "M3", "CH", "T1", "T2", "TA", "TB", "L"]
place = [
    ["M1", "lamp_armas", 17, 2], ["M3", "lamp_armas", 17, 4], ["CH", "chair_silo", 19, 1],
    ["T1", "es_tile", 21, 2], ["T2", "es_tile", 21, 4],
    ["TA", "es_tile", 23, 2], ["TB", "es_tile", 24, 2], ["L", "lamp_armas", 23, 4],
    ["D", "lamp_armas", 26, 1], ["F", "lamp_armas", 27, 1], ["G", "lamp_armas", 28, 1], ["R", "lamp_armas", 32, 2],
    ["RT", "wf_trg_click_furni", 26, 3], ["RE", "wf_act_match_to_sshot", 26, 3],
    ["TD", "wf_trg_click_furni", 29, 4], ["SD", "wf_slc_furni_picks", 29, 4], ["ED", "wf_act_furni_to_furni", 29, 4],
    ["TF", "wf_trg_click_furni", 30, 3], ["EF", "wf_act_move_rotate", 30, 3],
    # The stack that moves the lamp L east stands on the tile east of it.
    ["TG", "wf_trg_click_furni", 24, 4], ["EG", "wf_act_move_rotate", 24, 4],
]


def sel(*picks):
    save("UpdateSelector", "SD", stuff=picks, d=[False, False])


def f2fs(movers, targets, source):
    save("UpdateAction", "ED", stuff=movers, d=[0], fs=[source, 101], stuff2=targets)


trg("RT", "R"); save("UpdateAction", "RE", [1, 1, 1, 1], stuff=ALL, d=[0], fs=[100])
trg("TD", "D"); sel("CH"); f2f(["M3", "M1"], ["T1"])
trg("TF", "F"); save("UpdateAction", "EF", [5, 0], stuff=["TA"], d=[0], fs=[100])
trg("TG", "G"); save("UpdateAction", "EG", [5, 0], stuff=["L"], d=[0], fs=[100])
click("R")

for n in range(3):
    note(f"a{n + 1} M3 and M1, picked in that order, onto one tile"); click("D"); reset()
f2f(["M1", "M3"], ["T1"])
for n in range(3):
    note(f"b{n + 1} M1 and M3, picked in that order, onto one tile"); click("D"); reset()
sel("M1"); f2fs([], ["T1"], 200)
for n in range(2):
    note(f"c{n + 1} the selector's M1 onto a tile"); click("D"); reset()
sel("M1", "M3")
for n in range(3):
    note(f"d{n + 1} the selector's M1 and M3 onto one tile"); click("D"); reset()
sel("T2"); f2f(["M1"], ["T1"])
for n in range(2):
    note(f"e{n + 1} the picked M1 onto a tile, a selector of another tile in the stack"); click("D"); reset()
sel("CH")
for n in range(2):
    note(f"f{n + 1} the picked M1 onto a tile, a selector of a chair in the stack"); click("D"); reset()
f2f(["CH"], ["T1"]); note("k1 a chair onto a tile"); click("D"); reset()
f2f(["T1"], ["CH"]); note("k2 a tile onto a chair"); click("D"); reset()
f2f(["M1"], ["RT"]); note("k3 a lamp onto a stack of boxes"); click("D"); reset()
f2f(["T1"], ["RT"]); note("k4 a tile onto a stack of boxes"); click("D"); reset()
f2f([], [])
note("t1 a tile is moved east onto the tile beside it"); click("F"); reset()
note("t2 a lamp is moved east into a stack of boxes"); click("G"); reset()
save("UpdateAction", "EF", [5, 0], stuff=["CH"], d=[0], fs=[100])
note("t3 a chair is moved east, twice"); click("F"); click("F"); reset()

json.dump({"name": "ctx16", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
