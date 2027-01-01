"""The order in which a Variable placeholder with "show all" lists its holders.

Six lamps, F1 to F6, placed in that order, are given a furni variable one at a time, in a
different order each round, each with a value that names it (F3 holds 30), and then printed
with "show all", picked F1 to F6 and picked F6 to F1. The last round gives F1 the highest value
and F6 the lowest, to tell an order by value from an order by furni.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []
F = [f"F{n}" for n in range(1, 7)]


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def give(furni, value):
    save("UpdateAction", "GE", [0, 0, value, 0, 0, -10, 0], stuff=[furni], d=[0], fs=[100, 200], us=[0, 200], v=["=ord", "0"])
    steps.append(["click", "G", 1500])


def show(label, picks):
    save("UpdateAddon", "PN", [1, 0, 0], "v\t,", stuff=picks, fs=[100], us=[0], v=["=ord"])
    for n in range(2):
        steps.append(["note", f"{label} picked {' '.join(picks)}, print {n + 1}"]); steps.append(["click", "P", 1800])


def round_(label, order, value):
    steps.append(["note", f"{label} remove ord, give it in the order {' '.join(order)}"])
    steps.append(["click", "RB", 1500])
    for k in order:
        give(k, value(k))
    for k in F:
        steps.append(["readf", k])
    show(label, F)
    show(label, list(reversed(F)))


place = [[k, "lamp_armas", 15 + n, 24] for n, k in enumerate(F)]
place += [
    ["G", "lamp_armas", 23, 24], ["P", "lamp_armas", 24, 24], ["RB", "lamp_armas", 25, 24],
    ["VF", "wf_var_furni", 15, 26],
    ["GT", "wf_trg_click_furni", 17, 26], ["GE", "wf_act_give_var", 17, 26],
    ["PT", "wf_trg_click_furni", 19, 26], ["PN", "wf_xtra_text_output_variable", 19, 26], ["PM", "wf_act_show_message", 19, 26],
    ["RT", "wf_trg_click_furni", 21, 26], ["RE", "wf_act_remove_var", 21, 26],
]

save("UpdateVariable", "VF", [1, 1], "ord")
trg("GT", "G"); trg("PT", "P"); trg("RT", "RB")
msg("PM", "V=$(v)")
save("UpdateAction", "RE", [0], stuff=F, d=[0], fs=[100], us=[0], v=["=ord"])

tens = lambda k: int(k[1:]) * 10
round_("o1", F, tens)
round_("o2", list(reversed(F)), tens)
round_("o3", ["F3", "F1", "F5", "F2", "F6", "F4"], tens)
round_("o4", F, lambda k: (7 - int(k[1:])) * 10)
steps.append(["click", "RB", 1500])

json.dump({"name": "ctx28", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
