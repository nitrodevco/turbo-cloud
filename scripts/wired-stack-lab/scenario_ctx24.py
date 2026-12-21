"""Which holder an operand is read on when its source has several: Change Variable Value sets A
to the variable of its second picks, five furni that hold it. The values, the order of the picks
and the order the furni were given the variable each change on their own."""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def click(button, wait=1500):
    steps.append(["click", button, wait])


def note(label):
    steps.append(["note", label])


H = ["H1", "H2", "H3", "H4", "H5"]
place = [[k, "lamp_armas", 16 + n, 2] for n, k in enumerate(H)]
place += [["A", "lamp_armas", 22, 2], ["VF", "wf_var_furni", 24, 2]]
BUTTONS = ["b1", "b2", "b3", "b4", "b5", "bA", "bR", "bS", "bP"]
place += [[k, "lamp_armas", 16 + n, 6] for n, k in enumerate(BUTTONS)]
STACKS = ["G1", "G2", "G3", "G4", "G5", "GA", "RM", "SET", "P"]
for n, k in enumerate(STACKS):
    place.append([k + "T", "wf_trg_click_furni", 16 + n, 4])
    if k == "SET":
        place += [[f"S{i + 1}", "wf_act_change_var_val", 16 + n, 4] for i in range(5)]
    elif k == "RM":
        place.append(["RME", "wf_act_remove_var", 16 + n, 4])
    elif k == "P":
        place.append(["PE", "wf_act_change_var_val", 16 + n, 4])
    else:
        place.append([k + "E", "wf_act_give_var", 16 + n, 4])

save("UpdateVariable", "VF", [1, 1], "lfv")
for k, b in zip(STACKS, BUTTONS):
    save("UpdateTrigger", k + "T", stuff=[b], fs=[100])
for i, k in enumerate(H):
    save("UpdateAction", f"G{i + 1}E", [0, 0, 1, 0, 0, -10, 0], stuff=[k], d=[0], fs=[100, 200], us=[0, 200], v=["=lfv", "0"])
save("UpdateAction", "GAE", [0, 0, 1, 0, 0, -10, 0], stuff=["A"], d=[0], fs=[100, 200], us=[0, 200], v=["=lfv", "0"])
save("UpdateAction", "RME", [0], stuff=H + ["A"], d=[0], fs=[100], us=[0], v=["=lfv"])


def values(vals):
    for i, (k, value) in enumerate(zip(H, vals)):
        save("UpdateAction", f"S{i + 1}", [0, 0, 0, 0, value, -10, 0], stuff=[k], d=[0], fs=[100, 200], us=[0, 200], v=["=lfv", "0"])


def operand(picks2):
    save("UpdateAction", "PE", [0, 0, 1, 0, 0, 0, 0], stuff=["A"], d=[0], fs=[100, 101], us=[0, 200], v=["=lfv", "=lfv"], stuff2=picks2)


def given(order):
    click("bR")
    for k in order:
        click("b" + k[1:])
    click("bA")
    click("bS")
    for k in H:
        steps.append(["readf", k])


def probe(label, n=4):
    for i in range(n):
        note(f"{label} ({i + 1})")
        click("bP")
        steps.append(["readf", "A"])


values([10, 20, 30, 40, 50]); operand(H)
note("g1 given in the order H1 to H5, holding 10 to 50"); given(H)
probe("r1 picks H1 to H5")
operand(list(reversed(H))); probe("r2 picks H5 to H1")
values([50, 40, 30, 20, 10]); operand(H); click("bS")
for k in H:
    steps.append(["readf", k])
probe("r3 picks H1 to H5, the values the other way round")
values([10, 20, 30, 40, 50])
note("g2 given in the order H5 to H1, holding 10 to 50"); given(list(reversed(H)))
probe("r4 picks H1 to H5")
note("g3 given in the order H3 H1 H5 H2 H4, holding 10 to 50"); given(["H3", "H1", "H5", "H2", "H4"])
probe("r5 picks H1 to H5")
operand(["H4", "H2"]); probe("r6 picks H4 H2 only")

json.dump({"name": "ctx24", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
