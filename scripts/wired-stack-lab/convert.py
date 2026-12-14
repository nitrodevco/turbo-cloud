"""Turns turbo-lab outputs (out-<name>.json) into recordings of the lab replay fixture format.

Usage: python convert.py <fixture.json> <name> [<name> ...]
Writes (or replaces) the recordings named qlab-<name> in the fixture; the others stay.
"""
import json
import os
import struct
import sys

DIR = os.path.dirname(os.path.abspath(__file__))
BUILD = "WIN63 2026-12-13"
# How far into a half-second room pulse each recording began, read off its Execution Limit bursts.
PULSE_OFFSET = {"ctx3": 250}
# Probes whose answer Habbo draws at random, or orders in a way a replay cannot know (by its own
# furni ids): the window is recorded and not compared.
UNORDERED = {"ctx5": ("v16 ", "x3 ", "x4 ")}


def model_of(plan):
    # FloorPlan as QX serializes it: find the rows of tile characters.
    if isinstance(plan, dict):
        for key in ("OriginalString", "Map", "Text", "Raw"):
            if isinstance(plan.get(key), str):
                return plan[key].replace("\n", "\r")
    raise SystemExit("floor plan shape: " + json.dumps(plan)[:600])


def convert(name):
    out = json.load(open(os.path.join(DIR, f"out-{name}.json"), encoding="utf-8"))
    ids = {}
    types = {}

    def fid(raw):
        return ids.setdefault(str(raw), len(ids) + 1)

    for cls, kind, w, l, walk, sit, lay, stack in out["types"]:
        types[str(kind)] = [cls, w, l, int(walk), int(sit), int(lay), int(stack)]

    alias = {u[4]: f"a{n + 1}" for n, u in enumerate(out["users"])}

    def anon(text):
        for real, a in alias.items():
            text = text.replace(real, a)
        return text

    cls_of = {}
    items = []
    for raw, kind, cls, x, y, z, d, h, state in out["items"]:
        cls_of[str(raw)] = cls
        items.append([fid(raw), kind, x, y, z, d, h, ""])

    events = []
    said = set()
    pending_unordered = False
    for row in out["rows"]:
        t, op = row[0], row[1]
        if op in ("save", "refused", "timeout") or op.startswith("refused:"):
            kind, box, ints, s, stuff, d, fs, us, v, ts, stuff2 = row[2:13]
            events.append([t, "save" if op == "save" else "refused", kind, fid(box), ints, s,
                           [fid(i) for i in stuff], d, fs, us, v, ts, [fid(i) for i in stuff2]])
        elif op == "click":
            events.append([t, "click", fid(row[2])])
            if pending_unordered:
                events.append([t, "other", "Unordered"])
                pending_unordered = False
        elif op == "use":
            events.append([t, "use", fid(row[2]), row[3]])
        elif op == "say":
            said.add(row[2])
            events.append([t, "say", row[2]])
        elif op == "chat":
            index, kind, text = row[2], row[3], row[4]
            if text not in said:  # what was not said by the script is a box's whisper
                events.append([t, "whisper", index, anon(text)])
        elif op == "state":
            if cls_of.get(str(row[2]), "").startswith("wf_") and not cls_of[str(row[2])].startswith(("wf_upcounter", "wf_antenna", "wf_game")):
                events.append([t, "flash", fid(row[2])])
            else:
                events.append([t, "state", fid(row[2]), row[9]])
        elif op == "set":
            if len(row) > 10:
                cls_of[str(row[2])] = row[10]
            events.append([t, "set", fid(row[2]), row[3], row[4], row[5], row[6], row[7], row[8], ""])
        elif op == "remove":
            events.append([t, "remove", fid(row[2])])
        elif op == "at":
            events.append([t, "at", row[2], row[3], row[4]])
        elif op == "read":
            target, label = row[2], row[3]
            events.append([t, "read", target, fid(label) if target == 0 else int(label)])
        elif op == "values":
            target, label, values = row[2], row[3], row[4]
            events.append([t, "values", target, values])
        elif op == "note":
            events.append([t, "note", row[2]])
            pending_unordered = row[2].startswith(UNORDERED.get(name, ("\0",)))
        elif op == "error":
            raise SystemExit(f"{name}: step error {row}")

    hm = out["hm"]
    values = [(v if isinstance(v, int) else v.get("Value", v.get("Raw"))) for v in hm]
    height_map = struct.pack(">ii", out["hmWidth"], len(values)) + b"".join(struct.pack(">h", v) for v in values)
    entry = out["entry"]

    extra = {"pulseOffset": PULSE_OFFSET[name]} if name in PULSE_OFFSET else {}
    return {
        **extra,
        "recording": name,
        "session": "qlab-" + name,
        "segment": 0,
        "build": BUILD,
        "self": out["self"],
        "model": model_of(out["floorPlan"]),
        "door": [entry.get("X", 0), entry.get("Y", 0), entry.get("Direction", entry.get("Dir", 0))],
        "heightMap": height_map.hex().upper(),
        "areaHide": [],
        "users": [[u[0], u[1], u[2], u[3], alias[u[4]]] for u in out["users"]],
        "bots": [[u[0], u[1], u[2], u[3], u[4]] for u in out.get("bots", [])],
        "unknownBoxes": 0,
        "items": items,
        "setup": [],
        "events": events,
    }, types


def main():
    path = sys.argv[1]
    fixture = json.load(open(path, encoding="utf-8")) if os.path.exists(path) else {"types": {}, "recordings": []}
    for name in sys.argv[2:]:
        recording, types = convert(name)
        fixture["types"].update(types)
        fixture["recordings"] = [r for r in fixture["recordings"] if r["session"] != recording["session"]] + [recording]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(fixture, f, separators=(",", ":"), ensure_ascii=True)
        f.write("\n")
    print(len(fixture["recordings"]), "recordings", len(fixture["types"]), "types")


main()
