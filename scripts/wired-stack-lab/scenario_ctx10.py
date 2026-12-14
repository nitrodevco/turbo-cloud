"""Movement effects beside each other and beside their add-ons.

Lamps M1, M2 and M3 are moved over the field x15..24, y1..4; O is a lamp in the way. A click on R
puts everything back (Match To Snapshot: state, direction, position, altitude).
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def picks(key, *p, f=False, inv=False):
    save("UpdateSelector", key, stuff=p, d=[f, inv])


def move(key, src, p=(), how=5, turn=0, delay=0):
    save("UpdateAction", key, [how, turn], stuff=p, d=[delay], fs=[src])


def rel(key, src, dx, dy, p=()):
    save("UpdateAction", key, [dx, dy], stuff=p, d=[0], fs=[src])


def toggle(key, src, p=()):
    save("UpdateAction", key, [0], stuff=p, d=[0], fs=[src])


def probe(label, button, wait=1800, times=1, reset=True):
    steps.append(["note", label])
    for _ in range(times):
        steps.append(["click", button, wait])
    if reset:
        steps.append(["note", "reset"])
        steps.append(["click", "R", 1800])


EAST, SOUTH, WEST, NORTH = 5, 6, 7, 4
place = [
    ["M1", "lamp_armas", 17, 2], ["M2", "lamp_armas", 19, 2], ["M3", "lamp_armas", 17, 4], ["O", "lamp_armas", 21, 2],
    ["CH", "chair_silo", 23, 4],
]
place += [[k, "lamp_armas", 26 + n, 1] for n, k in enumerate(["A", "B", "C", "D", "E", "F", "G"])]
place += [["R", "lamp_armas", 32, 2]]
place += [
    ["RT", "wf_trg_click_furni", 26, 3], ["RE", "wf_act_match_to_sshot", 26, 3],
    # A: one Move And Rotate, by source.
    ["TA", "wf_trg_click_furni", 26, 4], ["SA", "wf_slc_furni_picks", 26, 4], ["EA", "wf_act_move_rotate", 26, 4],
    # B: two movers in one stack.
    ["TB", "wf_trg_click_furni", 27, 4], ["EB1", "wf_act_move_rotate", 27, 4], ["EB2", "wf_act_move_rotate", 27, 4],
    # C: a mover, a Toggle State, a Match To Snapshot and a Set Altitude in one stack.
    ["TC", "wf_trg_click_furni", 28, 4], ["EC1", "wf_act_move_rotate", 28, 4], ["EC2", "wf_act_toggle_state", 28, 4],
    ["EC3", "wf_act_rel_mov", 28, 4], ["EC4", "wf_act_set_altitude", 28, 4],
    # D: Furni To Furni by source.
    ["TD", "wf_trg_click_furni", 29, 4], ["SD", "wf_slc_furni_picks", 29, 4], ["ED", "wf_act_furni_to_furni", 29, 4],
    # E: a mover with Movement Physics and with No Animation / Animation Time.
    ["TE", "wf_trg_click_furni", 30, 4], ["EE", "wf_act_move_rotate", 30, 4], ["XE", "wf_xtra_mov_physics", 30, 4],
    # F: Move To Direction and Move Furni As Group.
    ["TF", "wf_trg_click_furni", 31, 4], ["EF", "wf_act_move_to_dir", 31, 4],
    ["TG", "wf_trg_click_furni", 32, 4], ["EG", "wf_act_move_furni_as_group", 32, 4],
    # A furni's own move as a trigger for another stack: does a wired move fire "state changed"?
    ["TH", "wf_trg_stuff_state", 27, 3], ["EH", "wf_act_toggle_state", 27, 3],
]

ALL = ["M1", "M2", "M3", "O", "CH"]
trg("RT", "R"); save("UpdateAction", "RE", [1, 1, 1, 1], stuff=ALL, d=[0], fs=[100])
trg("TA", "A"); picks("SA", "M2", "M3"); move("EA", 100, ["M1"])
trg("TB", "B"); move("EB1", 100, ["M1"], EAST); move("EB2", 100, ["M1"], EAST)
trg("TC", "C"); move("EC1", 100, [], 0); toggle("EC2", 100, []); rel("EC3", 100, 0, 0, []); save("UpdateAction", "EC4", [0, 0], d=[0], fs=[100])
trg("TD", "D"); picks("SD", "M2", "M3")
save("UpdateAction", "ED", stuff=["M1"], d=[0], fs=[100, 101], stuff2=["CH"])
trg("TE", "E"); move("EE", 100, ["M2"], EAST); save("UpdateAddon", "XE", [1, 0, 0, 0], fs=[900, 900], us=[900])
trg("TF", "F"); save("UpdateAction", "EF", [2, 0, 1], stuff=["M1"], d=[0], fs=[100])
trg("TG", "G"); save("UpdateAction", "EG", [0, 0, 0], stuff=["M1", "M3"], d=[0], fs=[100, 101], us=[0], stuff2=["CH"])
save("UpdateTrigger", "TH", [0], stuff=["M3"], fs=[100]); toggle("EH", 100, [])
steps.append(["click", "R", 1800])

# One Move And Rotate by source.
probe("m1 move the picked M1 east", "A")
move("EA", 200, [], EAST); probe("m2 move the selector's M2 M3 east", "A")
move("EA", 0, [], SOUTH); probe("m3 move the triggering furni south, the lamp clicked", "A", reset=False)
move("EA", 0, [], NORTH); probe("m3b and back north", "A")
move("EA", 201, [], EAST); probe("m4 move the signal's furni outside a signal", "A")
move("EA", 100, ["M1", "M2"], EAST, turn=1); probe("m5 move M1 M2 east and turn them clockwise", "A")
move("EA", 100, ["M2"], EAST); probe("m6 move M2 east twice: the second step is onto O's tile", "A", times=2)
move("EA", 100, ["M1"], EAST); probe("m7 move M1 east twice: the second step is onto M2's tile", "A", times=2)
move("EA", 100, ["M1"], NORTH); probe("m8 move M1 north twice: the second step is off the room", "A", times=2)
move("EA", 100, ["M1"], 9); probe("m9 move M1 south-east", "A")
move("EA", 100, ["M1"], EAST, delay=2); probe("m10 move M1 east after a delay of 2", "A", wait=3000)
move("EA", 100, [], 0)

# Two movers in one stack.
probe("b1 two Move And Rotate east on M1", "B")
move("EB2", 100, ["M1"], SOUTH); probe("b2 east and south on M1", "B")
move("EB2", 100, ["M1"], WEST); probe("b3 east and west on M1", "B")
move("EB1", 100, ["M1"], EAST); move("EB2", 100, ["M2"], WEST); probe("b4 M1 east and M2 west: both want the tile between them", "B")
move("EB1", 100, ["M2"], EAST); move("EB2", 100, ["M1"], EAST); probe("b5 M2 east and M1 east twice: M1 follows onto the tile M2 left", "B", times=2)
move("EB1", 100, [], 0); move("EB2", 100, [], 0)

# A mover beside effects of other kinds.
move("EC1", 100, ["M1"], EAST); toggle("EC2", 100, ["M1"]); probe("c1 move M1 east and toggle it", "C")
rel("EC3", 100, 2, 2, ["M1"]); probe("c2 move M1 east, toggle it, and move it by 2,2", "C")
move("EC1", 100, [], 0); toggle("EC2", 100, []); probe("c3 move M1 by 2,2 alone", "C")
rel("EC3", 100, 4, 0, ["M1"]); probe("c4 move M1 by 4,0: over M2, onto O's tile", "C")
rel("EC3", 100, 6, 0, ["M1"]); probe("c5 move M1 by 6,0: over M2 and O", "C")
rel("EC3", 100, 0, -5, ["M1"]); probe("c6 move M1 by 0,-5: off the room", "C")
rel("EC3", 200, 1, 1, []); probe("c7 move the selector's furni by 1,1 with no selector in the stack", "C")
rel("EC3", 100, 2, 0, ["M1"]); save("UpdateAction", "EC4", [150, 0], stuff=["M1"], d=[0], fs=[100])
probe("c8 move M1 by 2,0 and raise it by 1.50", "C")
rel("EC3", 100, 0, 0, []); move("EC1", 100, ["M1"], EAST); probe("c9 move M1 east and raise it by 1.50", "C", times=2)
move("EC1", 100, [], 0); save("UpdateAction", "EC4", [0, 0], d=[0], fs=[100])

# Furni To Furni: movers and targets by source.
probe("d1 the picked M1 onto the second pick, a chair", "D")
save("UpdateAction", "ED", stuff=[], d=[0], fs=[200, 101], stuff2=["CH"]); probe("d2 the selector's M2 M3 onto the chair", "D")
save("UpdateAction", "ED", stuff=["M1"], d=[0], fs=[100, 0], stuff2=[]); probe("d3 the picked M1 onto the triggering furni, the lamp clicked", "D")
save("UpdateAction", "ED", stuff=[], d=[0], fs=[0, 101], stuff2=["CH"]); probe("d4 the triggering furni onto the chair", "D")
save("UpdateAction", "ED", stuff=["M1"], d=[0], fs=[100, 200], stuff2=[]); probe("d5 the picked M1 onto the selector's M2 or M3", "D")
save("UpdateAction", "ED", stuff=["M1"], d=[0], fs=[100, 101], stuff2=["O"]); probe("d6 the picked M1 onto a lamp nothing stands on", "D")
save("UpdateAction", "ED", stuff=["M1"], d=[0], fs=[100, 201], stuff2=[]); probe("d7 the picked M1 onto the signal's furni outside a signal", "D")
save("UpdateAction", "ED", stuff=[], d=[0], fs=[100, 101], stuff2=[])

# Movement Physics.
probe("e1 physics as a fresh box has it: M2 east twice, the second onto O", "E", times=2)
save("UpdateAddon", "XE", [1, 1, 0, 0], fs=[900, 900], us=[900]); probe("e2 move through furni: M2 east twice, the second onto O", "E", times=2)
save("UpdateAddon", "XE", [0, 1, 0, 0], fs=[900, 900], us=[900]); probe("e3 move through furni without keep altitude", "E", times=2)
save("UpdateAddon", "XE", [1, 1, 0, 0], stuff=["CH"], fs=[100, 900], us=[900]); probe("e4 move through the picked chair only: O still blocks", "E", times=2)
save("UpdateAddon", "XE", [1, 0, 0, 1], fs=[900, 900], us=[900]); move("EE", 100, ["M1"], 9)
probe("e5 blocked by furni, all of them: M1 south-east to a free tile", "E")
save("UpdateAddon", "XE", [1, 0, 0, 0], fs=[900, 900], us=[900]); move("EE", 100, [], 0)

# Move To Direction: the heading is kept per furni.
probe("f1 move to direction east, M1, three times: free, free onto M2", "F", times=3)
save("UpdateAction", "EF", [2, 4, 1], stuff=["M1"], d=[0], fs=[100]); probe("f2 move to direction east, turn back on a block, four times", "F", times=4)
save("UpdateAction", "EF", [4, 0, 1], stuff=["M1", "M3"], d=[0], fs=[100]); probe("f3 move to direction south, M1 and M3, twice", "F", times=2)
save("UpdateAction", "EF", [2, 0, 1], d=[0], fs=[100])

# Move Furni As Group.
probe("g1 M1 and M3 as a group onto the chair", "G")
save("UpdateAction", "EG", [0, 1, 0], stuff=["M1", "M3"], d=[0], fs=[100, 101], us=[0], stuff2=["M2"]); probe("g2 the group to M2, one tile east of it", "G")
save("UpdateAction", "EG", [0, 0, 0], stuff=["M1", "M3"], d=[0], fs=[100, 0], us=[0]); probe("g3 the group to the triggering furni", "G")
save("UpdateAction", "EG", [1, 0, 0], stuff=["M1", "M3"], d=[0], fs=[100, 101], us=[0]); probe("g4 the group to the triggering user", "G")
save("UpdateAction", "EG", [0, 0, 0], d=[0], fs=[100, 101], us=[0])

# Does a wired move, or a wired toggle, fire Furni State Is Changed on the moved furni?
toggle("EH", 100, ["M2"]); move("EA", 100, ["M3"], EAST)
probe("h1 M3 is moved: does Furni State Is Changed on M3 toggle M2", "A")
toggle("EC2", 100, ["M3"]); probe("h2 M3 is toggled by wired: does Furni State Is Changed on M3 toggle M2", "C")
toggle("EH", 100, []); move("EA", 100, [], 0); toggle("EC2", 100, [])

json.dump({"name": "ctx10", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
