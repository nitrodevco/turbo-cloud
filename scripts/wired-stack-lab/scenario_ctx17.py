"""Movement, fifth round: which furni may be moved onto which.

A Freeze tile, a Banzai tile and a floor switch, all walked on, sent onto each other, onto a
stack of boxes and under a lamp by Furni To Furni.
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


ALL = ["M1", "P1", "P2", "T1", "S1"]
place = [
    ["M1", "lamp_armas", 17, 2], ["P1", "bb_patch1", 21, 2], ["P2", "bb_patch1", 21, 4],
    ["T1", "es_tile", 23, 2], ["S1", "wf_floor_switch1", 23, 4],
    ["D", "lamp_armas", 26, 1], ["R", "lamp_armas", 32, 2],
    ["RT", "wf_trg_click_furni", 26, 3], ["RE", "wf_act_match_to_sshot", 26, 3],
    ["TD", "wf_trg_click_furni", 29, 4], ["ED", "wf_act_furni_to_furni", 29, 4],
]

trg("RT", "R"); save("UpdateAction", "RE", [1, 1, 1, 1], stuff=ALL, d=[0], fs=[100])
trg("TD", "D"); f2f(["P1"], ["P2"])
click("R")

PROBES = [
    ("P1", "P2", "a Banzai tile onto a Banzai tile"), ("P1", "T1", "a Banzai tile onto a Freeze tile"),
    ("T1", "P1", "a Freeze tile onto a Banzai tile"), ("S1", "T1", "a floor switch onto a Freeze tile"),
    ("T1", "S1", "a Freeze tile onto a floor switch"), ("S1", "P1", "a floor switch onto a Banzai tile"),
    ("P1", "S1", "a Banzai tile onto a floor switch"), ("M1", "P1", "a lamp onto a Banzai tile"),
    ("M1", "S1", "a lamp onto a floor switch"), ("P1", "RT", "a Banzai tile onto a stack of boxes"),
    ("S1", "RT", "a floor switch onto a stack of boxes"), ("P1", "M1", "a Banzai tile onto a lamp"),
]
for n, (mover, target, label) in enumerate(PROBES):
    f2f([mover], [target]); note(f"k{n + 1} {label}"); click("D"); reset()
f2f([], [])

json.dump({"name": "ctx17", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
