"""What the scenarios share: one line per kind of save."""
import json, os
DIR = os.path.dirname(os.path.abspath(__file__))
steps, place = [], []
def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])
def trg(key, *picks): save("UpdateTrigger", key, stuff=picks, fs=[100])
def msg(key, text, us=0): save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])
def note(t): steps.append(["note", t])
def click(k, ms=1500): steps.append(["click", k, ms])
def use(k, n, ms=1200): steps.append(["use", k, n, ms])
def walk(x, y, ms): steps.append(["walk", x, y, ms])
def reads(): steps.extend([["readu", "self"], ["readg"]])
def write(name, internal, **more):
    json.dump({"name": name, "internal": internal, "place": place, "steps": steps, **more}, open(os.path.join(DIR, f"scenario-{name}.json"), "w"))
    open(os.path.join(DIR, "which.txt"), "w").write(f"scenario-{name}.json")
    print(name, len(place), "furni", len(steps), "steps")
