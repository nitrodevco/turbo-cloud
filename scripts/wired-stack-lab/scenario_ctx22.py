"""Which furni wired moves only onto bare floor: each candidate is moved one tile east onto a box
by Move And Rotate, then moved there by hand."""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


ROWS = {
    2: ["bb_patch1", "es_tile", "lamp_armas", "bb_gate_b", "es_gate_b", "es_exit", "es_box", "bb_score_b", "es_score_b"],
    6: ["fball_score_b", "bb_pyramid", "es_geysir", "es_icestar", "wf_colortile", "wf_teamcolortile", "wf_numbertile1", "wf_ringplate", "wf_arrowplate"],
    4: ["wf_blob", "wf_tile1", "wf_pyramid", "wf_firegate", "snowb_jump", "fball_c26_trainingcone"],
}
place = []
cands = {}
for y, names in ROWS.items():
    for n, cls in enumerate(names):
        x = 15 + 2 * n
        key = f"C{y}_{n}"
        place.append([key, cls, x, y])
        place.append([f"B{y}_{n}", "wf_slc_furni_area", x + 1, y])
        cands[key] = (cls, x, y)
place += [["BTN", "lamp_armas", 19, 3]]
for n, y in enumerate(ROWS):
    place += [[f"T{y}", "wf_trg_click_furni", 15 + n, 3], [f"E{y}", "wf_act_move_rotate", 15 + n, 3]]

for y in ROWS:
    save("UpdateTrigger", f"T{y}", stuff=["BTN"], fs=[100])
    save("UpdateAction", f"E{y}", [5, 0], stuff=[k for k in cands if cands[k][2] == y], d=[0], fs=[100])

steps.append(["note", "w1 every candidate is moved one tile east, onto a box"])
steps.append(["click", "BTN", 3000])
steps.append(["note", "m1 each is moved there by hand"])
for k, (cls, x, y) in cands.items():
    steps.append(["move", k, x + 1, y])

json.dump({"name": "ctx22", "place": place, "steps": steps, "cands": cands}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
