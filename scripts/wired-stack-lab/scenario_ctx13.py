"""Movement, second round: what ctx10 left open.

The order Match To Snapshot takes its furni in, a group move with a member that cannot land,
Furni To Furni onto tiles furni can stand on, turning a furni that has several directions, and a
tile moved from under a Habbo with and without Carry Users.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []
INTERNAL = ["@position.x", "@position.y"]


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def rel(key, dx, dy, p=()):
    save("UpdateAction", key, [dx, dy], stuff=p, d=[0], fs=[100])


def click(button, wait=1800):
    steps.append(["click", button, wait])


def note(label):
    steps.append(["note", label])


def reset():
    note("reset"); click("R"); click("R")


ALL = ["M1", "M3", "CH", "T1", "T2", "TU"]
place = [
    ["M1", "lamp_armas", 17, 2], ["M3", "lamp_armas", 17, 4], ["CH", "chair_silo", 19, 3],
    ["T1", "es_tile", 21, 2], ["T2", "es_tile", 21, 4], ["TU", "es_tile", 23, 3],
]
place += [[k, "lamp_armas", 26 + n, 1] for n, k in enumerate(["A", "B", "C", "D", "E", "F", "G"])]
place += [["R", "lamp_armas", 32, 2]]
place += [
    ["RT", "wf_trg_click_furni", 26, 3], ["RE", "wf_act_match_to_sshot", 26, 3],
    ["TA", "wf_trg_click_furni", 26, 4], ["EA", "wf_act_rel_mov", 26, 4],
    ["TB", "wf_trg_click_furni", 27, 4], ["EB", "wf_act_rel_mov", 27, 4],
    ["TC", "wf_trg_click_furni", 28, 4], ["EC", "wf_act_move_rotate", 28, 4],
    ["TD", "wf_trg_click_furni", 29, 4], ["SD", "wf_slc_furni_picks", 29, 4], ["ED", "wf_act_furni_to_furni", 29, 4],
    ["TE", "wf_trg_click_furni", 30, 4], ["EE", "wf_act_move_rotate", 30, 4], ["XE", "wf_xtra_mov_carry_users", 30, 4],
    ["TF", "wf_trg_click_furni", 31, 4], ["EF", "wf_act_move_rotate", 31, 4],
    ["TG", "wf_trg_click_furni", 32, 4], ["EG", "wf_act_move_furni_as_group", 32, 4],
]

trg("RT", "R"); save("UpdateAction", "RE", [1, 1, 1, 1], stuff=ALL, d=[0], fs=[100])
trg("TA", "A"); rel("EA", 0, 2, ["M3"])
trg("TB", "B"); rel("EB", 0, 2, ["M1"])
trg("TC", "C"); save("UpdateAction", "EC", [0, 1], stuff=["CH"], d=[0], fs=[100])
trg("TD", "D"); save("UpdateSelector", "SD", stuff=["M1", "M3"], d=[False, False])
save("UpdateAction", "ED", stuff=["M1"], d=[0], fs=[100, 101], stuff2=["T1"])
trg("TE", "E"); save("UpdateAction", "EE", [5, 0], stuff=["TU"], d=[0], fs=[100]); save("UpdateAddon", "XE", [0], us=[900])
trg("TF", "F"); save("UpdateAction", "EF", [5, 0], stuff=["TU"], d=[0], fs=[100])
trg("TG", "G"); save("UpdateAction", "EG", [0, 0, 0], stuff=["M1", "M3"], d=[0], fs=[100, 101], us=[0], stuff2=["T2"])
click("R")

# Match To Snapshot: M3 goes two tiles south, M1 onto the tile M3 left; then both are put back.
# M3's way back is M1's tile, so the order they are taken in decides whether M3 gets home.
for n in range(8):
    note(f"o{n + 1} M3 south, M1 onto its tile, then both back (picked M1 first)")
    click("A"); click("B"); click("R"); click("R")
save("UpdateAction", "RE", [1, 1, 1, 1], stuff=list(reversed(ALL)), d=[0], fs=[100])
for n in range(8):
    note(f"q{n + 1} the same, the snapshot's picks the other way round (M3 before M1)")
    click("A"); click("B"); click("R"); click("R")
save("UpdateAction", "RE", [1, 1, 1, 1], stuff=ALL, d=[0], fs=[100])

# A group with a member that cannot land.
note("g1 M1 and M3 as a group onto a tile: both can land"); click("G"); reset()
save("UpdateAction", "EG", [0, 0, 0], stuff=["M1", "M3"], d=[0], fs=[100, 101], us=[0], stuff2=["CH"])
note("g2 the group onto the chair: M1 cannot land, M3 can"); click("G"); reset()
note("g3 M3 two tiles south first, then the group onto the chair"); click("A"); click("G"); reset()
save("UpdateAction", "EG", [0, 0, -1], stuff=["M1", "M3"], d=[0], fs=[100, 101], us=[0], stuff2=["CH"])
note("g4 the group one tile north of the chair: M3 lands on the chair's tile, M1 can land"); click("G"); reset()
save("UpdateAction", "EG", [0, 0, 0], d=[0], fs=[100, 101], us=[0])

# Furni To Furni onto tiles.
note("d1 the picked M1 onto the second pick, a tile"); click("D"); reset()
save("UpdateAction", "ED", stuff=[], d=[0], fs=[0, 101], stuff2=["T1"]); note("d2 the triggering furni, the lamp clicked, onto the tile"); click("D"); reset()
save("UpdateAction", "ED", stuff=[], d=[0], fs=[200, 101], stuff2=["T1"]); note("d3 the selector's M1 and M3 onto one tile"); click("D"); reset()
save("UpdateSelector", "SD", stuff=["T2"], d=[False, False])
save("UpdateAction", "ED", stuff=["M1"], d=[0], fs=[100, 200], stuff2=[]); note("d4 the picked M1 onto the selector's tile"); click("D"); reset()
save("UpdateAction", "ED", stuff=["M1"], d=[0], fs=[100, 201], stuff2=[]); note("d5 the picked M1 onto the signal's furni outside a signal"); click("D"); reset()
save("UpdateAction", "ED", stuff=["T1"], d=[0], fs=[100, 101], stuff2=["T2"]); note("d6 a tile onto a tile"); click("D"); reset()
save("UpdateAction", "ED", stuff=["M1"], d=[0], fs=[100, 101], stuff2=["T1"]); note("d7 M1 onto the tile twice: it is there already"); click("D"); click("D"); reset()
save("UpdateAction", "ED", stuff=[], d=[0], fs=[100, 101], stuff2=[])

# Turning.
note("c1 turn the chair clockwise, four times"); [click("C") for _ in range(4)]; reset()
save("UpdateAction", "EC", [0, 2], stuff=["CH"], d=[0], fs=[100]); note("c2 turn the chair counter-clockwise, twice"); click("C"); click("C"); reset()
save("UpdateAction", "EC", [5, 1], stuff=["CH"], d=[0], fs=[100]); note("c3 move the chair east and turn it"); click("C"); reset()
save("UpdateAction", "EC", [0, 1], stuff=["M1"], d=[0], fs=[100]); note("c4 turn a lamp clockwise, twice"); click("C"); click("C"); reset()
save("UpdateAction", "EC", [0, 1], stuff=["T1"], d=[0], fs=[100]); note("c5 turn a tile clockwise, twice"); click("C"); click("C"); reset()
save("UpdateAction", "EC", [0, 0], d=[0], fs=[100])

# A tile moved from under the Habbo.
note("u0 the Habbo walks onto the tile TU"); steps.append(["walk", 23, 3, 22000]); steps.append(["readu", "self"])
note("u1 the tile is moved east without Carry Users"); click("F"); steps.append(["readu", "self"])
note("u2 the Habbo steps onto the tile again"); steps.append(["walk", 24, 3, 4000]); steps.append(["readu", "self"])
note("u3 the tile is moved east with Carry Users"); click("E"); steps.append(["readu", "self"])
note("u4 and again: boxes are in the way"); click("E"); steps.append(["readu", "self"])
note("u5 the Habbo walks off and the tile is put back"); steps.append(["walk", 23, 5, 5000]); click("R"); steps.append(["readu", "self"])

json.dump({"name": "ctx13", "internal": INTERNAL, "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
