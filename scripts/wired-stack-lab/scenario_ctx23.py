"""Furni To Furni: does it deal its targets out or draw one for each mover? The movers and the
targets are stackable boxes, so two movers sent to one target would both land there."""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def click(button, wait=1800):
    steps.append(["click", button, wait])


def note(label):
    steps.append(["note", label])


MOVERS = ["M1", "M2", "M3", "M4"]
place = [[k, "wf_slc_furni_picks", 16 + n, 2] for n, k in enumerate(MOVERS)]
place += [[k, "wf_slc_furni_area", 22 + 2 * n, 5] for n, k in enumerate(["T1", "T2", "T3"])]
place += [
    ["D", "lamp_armas", 31, 2], ["R", "lamp_armas", 32, 2],
    ["TD", "wf_trg_click_furni", 29, 2], ["ED", "wf_act_furni_to_furni", 29, 2],
    ["RT", "wf_trg_click_furni", 29, 3], ["RE", "wf_act_match_to_sshot", 29, 3],
]

save("UpdateTrigger", "TD", stuff=["D"], fs=[100])
save("UpdateTrigger", "RT", stuff=["R"], fs=[100])
save("UpdateAction", "RE", [1, 1, 1, 1], stuff=MOVERS, d=[0], fs=[100])


def case(prefix, movers, targets, n, label):
    save("UpdateAction", "ED", stuff=movers, d=[0], fs=[100, 101], stuff2=targets)
    for i in range(n):
        note(f"{prefix}{i + 1} {label}")
        click("D")
        click("R")
        click("R")


case("a", ["M1", "M2", "M3"], ["T1", "T2", "T3"], 24, "three movers onto three targets")
case("b", ["M1", "M2", "M3"], ["T1", "T2"], 10, "three movers onto two targets")
case("c", ["M1", "M2"], ["T1", "T2", "T3"], 8, "two movers onto three targets")
case("d", MOVERS, ["T1", "T2"], 8, "four movers onto two targets")

json.dump({"name": "ctx23", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
