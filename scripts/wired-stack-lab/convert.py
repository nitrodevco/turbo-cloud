"""Turns turbo-lab outputs (out-<name>.json) into recordings of the lab replay fixture format.

Usage: python convert.py <fixture.json> [<name> ...]
Writes (or replaces) the recordings named qlab-<name> in the fixture; the others stay. Every type
in the fixture is given the directions its furni can face, read from the asset files a furniture
import kept in the development database (habbo_furniture_assets); a type no file was read for has
none, and faces any way. Set MYSQL to the client when it is not MariaDB 11.8's in Program Files.
"""
import json
import os
import re
import struct
import subprocess
import sys

DIR = os.path.dirname(os.path.abspath(__file__))
BUILD = "WIN63 2026-12-13"
# The recordings made on another client (WIN63-202612181410 for ctx21, WIN63-202612211259 from ctx30).
BUILDS = {"ctx21": "WIN63 2026-12-20", **{f"ctx{n}": "WIN63 2026-12-21" for n in range(30, 52)}}
# How far into a half-second room pulse each recording began, read off its Execution Limit bursts.
PULSE_OFFSET = {"ctx3": 250}
# Probes whose answer Habbo draws at random, or orders in a way a replay cannot know (by its own
# furni ids): the window is recorded and not compared.
# Recordings where a bot is walked by a box: its steps are told to wired too.
WALKS = {"ctx12", "ctx13"}
# How many states a furni has that is written to past the second (its asset file).
STATES = {"es_icestar": 3}
# How long what the client sends is on its way.
SENT_MS = 25
# Furni that change by themselves when Habbo draws it.
UNTOLD = {"bb_pyramid"}
UNORDERED = {
    "ctx5": ("v16 ", "x3 ", "x4 "),
    # g4 lands on one of the room's boxes, whose height the replay does not carry.
    "ctx10": ("g4 ", "b4 ", "reset"),
    # Match To Snapshot puts its furni back in a random order.
    # d3 and d7 moved nothing there and did in ctx15 and ctx16: not known why.
    "ctx13": ("o", "q", "reset", "d3 ", "d7 "),
    # Furni To Furni draws which mover goes first and which target each gets.
    "ctx15": ("c", "e", "h"),
    "ctx16": ("a", "b", "d"),
    # A Link sends through its owner's networks, which the replay's room does not have.
    "ctx14": ("lk",),
    "ctx18": ("lk",),
    "ctx9": ("r1 ", "r2 ", "r4 ", "r5 ", "r6 ", "f1 ", "f2 ", "x1 "),
}


def directions_of(classes):
    """The room directions (0 to 7) each class's asset file gives, from its latest revision."""
    settings = json.load(open(os.path.join(DIR, "..", "..", "appsettings.Development.json"), encoding="utf-8-sig"))
    found = re.search(r"server=[^\"]+", json.dumps(settings), re.IGNORECASE)
    parts = dict(p.split("=", 1) for p in found.group(0).split(";") if "=" in p)
    parts = {k.strip().lower(): v for k, v in parts.items()}
    assets = sorted({c.split("*")[0] for c in classes})
    query = (
        "SELECT a.asset_name, JSON_EXTRACT(a.info, '$.directions') FROM habbo_furniture_assets a "
        "WHERE a.error IS NULL AND JSON_VALID(a.info) AND a.revision = (SELECT MAX(b.revision) "
        "FROM habbo_furniture_assets b WHERE b.asset_name = a.asset_name AND b.error IS NULL) "
        "AND a.asset_name IN (" + ",".join("'" + a.replace("'", "''") + "'" for a in assets) + ")"
    )
    client = os.environ.get("MYSQL", r"C:\Program Files\MariaDB 11.8\bin\mysql.exe")
    rows = subprocess.run(
        [client, "-h", parts["server"], "-P", parts.get("port", "3306"), "-u", parts.get("user") or parts.get("user id") or parts["uid"],
         "-p" + (parts.get("password") or parts["pwd"]), parts["database"], "-N", "-B", "-e", query],
        capture_output=True, text=True, check=True,
    ).stdout.splitlines()
    by_asset = {}
    for row in rows:
        asset, directions = row.split("\t")
        if directions != "NULL":
            by_asset[asset] = sorted(json.loads(directions))
    return {c: by_asset[c.split("*")[0]] for c in classes if by_asset.get(c.split("*")[0])}


def steps_begun(rows):
    """
    The "at" rows with the tile each step goes to, by row number. An update names the tile an
    avatar stands on as it sets off; Habbo has it on the next one from then on (a tile it walks to
    is coloured, and a wired trigger fires, with that same update), where the row after it stands.
    """
    begun, last = {}, {}
    for n, row in enumerate(rows):
        if row[1] != "at":
            continue
        before = last.get(row[2])
        if before is not None:
            t, x, y = rows[before][0], rows[before][3], rows[before][4]
            if row[0] - t <= 620 and max(abs(row[3] - x), abs(row[4] - y)) == 1:
                begun[before] = (row[3], row[4])
        last[row[2]] = n
    return begun


def pulse_offset(name, out):
    """How far into a room pulse the recording began: given, or read off when a counter counted."""
    if name in PULSE_OFFSET:
        return PULSE_OFFSET[name]
    counters = {str(i[0]) for i in out["items"] if i[2] in ("bb_counter", "es_counter")}
    last, beats = {}, []
    for row in out["rows"]:
        if row[1] == "state" and str(row[2]) in counters:
            state = int(row[9])
            if last.get(row[2]) == state + 1:
                beats.append(row[0] % 500)
            last[row[2]] = state
    if not beats:
        return None
    # The middle one, on the circle a half second is.
    first = beats[0]
    near = sorted((b - first + 250) % 500 - 250 for b in beats)
    return (-(first + near[len(near) // 2])) % 500


def heard_at(t, offset):
    """
    When the room heard what was sent at t: some 25 ms later, so what was sent just before a pulse
    is heard after it (qlab-ctx41: a hold sent 12 ms before one held the counter past it).
    """
    if offset is None or (t + offset) % 500 < 500 - SENT_MS:
        return t
    return t + 500 - (t + offset) % 500 + 1


def block_state(state):
    """An ice block's state as if it left nothing, in the replay's room too: what it leaves is drawn."""
    thousands, delay = divmod(int(state), 1000)
    return (1 if 1 < thousands < 10 else 11 if thousands > 11 else thousands) * 1000 + delay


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

    # A furni Habbo sends with state -1 has no states to toggle through; the others get two, or
    # as many as their file has.
    stateless = {i[2] for i in out["items"] if str(i[8]) == "-1"}
    for cls, kind, w, l, walk, sit, lay, stack in out["types"]:
        types[str(kind)] = [cls, w, l, int(walk), int(sit), int(lay), int(stack), 0 if cls in stateless else STATES.get(cls, 2)]

    alias = {u[4]: f"a{n + 1}" for n, u in enumerate(out["users"])}

    def anon(text):
        for real, a in alias.items():
            text = text.replace(real, a)
        return text

    cls_of = {}
    items = []
    for raw, kind, cls, x, y, z, d, h, state in out["items"]:
        cls_of[str(raw)] = cls
        # A plain furni keeps its state (none when Habbo sends -1); a box's is its flash, and a
        # counter's its clock.
        items.append([fid(raw), kind, x, y, z, d, h, "" if cls.startswith("wf_") or not str(state).isdigit() else int(state)])

    events = []
    said = set()
    # The avatars the recording knows: its users and bots, and the pets it places.
    known = {u[0] for u in out["users"]} | {b[0] for b in out.get("bots", [])}
    pending_unordered = False
    offset = pulse_offset(name, out)
    # The older recordings with walks are compared with the steps a pulse late, as converted then.
    begun = {} if name in WALKS else steps_begun(out["rows"])
    for n, row in enumerate(out["rows"]):
        t, op = row[0], row[1]
        if op in ("save", "refused", "timeout") or op.startswith("refused:"):
            kind, box, ints, s, stuff, d, fs, us, v, ts, stuff2 = row[2:13]
            events.append([t, "save" if op == "save" else "refused", kind, fid(box), ints, s,
                           [fid(i) for i in stuff], d, fs, us, v, ts, [fid(i) for i in stuff2]])
        elif op == "click":
            events.append([heard_at(t, offset), "click", fid(row[2])])
            if pending_unordered:
                events.append([t, "other", "Unordered"])
        elif op == "use":
            events.append([heard_at(t, offset), "use", fid(row[2]), row[3]])
        elif op == "clickuser":
            events.append([t, "clickuser", row[2]])
        elif op == "pet":
            known.add(row[2])
            events.append([t, "pet", row[2], row[3], row[4], row[5], row[6]])
        elif op == "leave":
            events.append([t, "leave", row[2]])
        elif op == "walk":
            events.append([t, "walk", row[2], row[3]])
        elif op == "say":
            said.add(row[2])
            events.append([t, "say", row[2]])
            if pending_unordered:
                events.append([t, "other", "Unordered"])
        elif op == "chat":
            index, kind, text = row[2], row[3], row[4]
            # What the script did not say is a box's whisper; a pet's own lines are in asterisks,
            # and an avatar the recording does not know talks for itself.
            if index in known and text not in said and not (text.startswith("*") and text.endswith("*")):
                events.append([t, "whisper", index, anon(text)])
        elif op == "state":
            if cls_of.get(str(row[2]), "").startswith("wf_") and not cls_of[str(row[2])].startswith(("wf_upcounter", "wf_antenna", "wf_game")):
                events.append([t, "flash", fid(row[2])])
            elif cls_of.get(str(row[2])) not in UNTOLD:
                events.append([t, "state", fid(row[2]), str(block_state(row[9])) if cls_of.get(str(row[2])) == "es_box" else row[9]])
        elif op == "set":
            if len(row) > 10:
                cls_of[str(row[2])] = row[10]
            events.append([t, "set", fid(row[2]), row[3], row[4], row[5], row[6], row[7], row[8], ""])
        elif op == "remove":
            events.append([t, "remove", fid(row[2])])
        elif op == "at":
            # An avatar it does not know is not the scenario's (ctx21: a pet loose in the room).
            if row[2] in known:
                events.append([t, "at", row[2], *begun.get(n, (row[3], row[4]))])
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

    # What was heard after a pulse comes after what the room did on it, a walk sent in the same
    # millisecond too; and on a pulse the avatars step first (a last tile locked on one ended the
    # game before its counter counted, qlab-ctx49 t2).
    events.sort(key=lambda e: (e[0], {"at": 0, "walk": 2}.get(e[1], 1)))
    extra = {} if offset is None else {"pulseOffset": offset}
    # The plain furni the scenario placed: what the replay compares the place and state of. The
    # room's other furni are not the scenario's (a geyser there goes off by itself).
    placed = [fid(raw) for raw in out["keys"].values() if not cls_of.get(str(raw), "wf_").startswith("wf_") and cls_of[str(raw)] not in UNTOLD]
    if placed:
        extra["furni"] = sorted(placed)
    # A recording whose avatars walk onto furni: the replay tells wired of each step.
    if any(r[1] in ("walk", "pet") for r in out["rows"]) or name in WALKS:
        extra["walks"] = True
    # The room's own variables the boxes name are read too, or a write to one would find none.
    named = {v[1:] for r in out["rows"] if r[1] == "save" for v in r[10] if v[:2] in ("=@", "=~")}
    if out.get("internal") or named:
        extra["internal"] = sorted({*out.get("internal", []), *named})
    return {
        **extra,
        "recording": name,
        "session": "qlab-" + name,
        "segment": 0,
        "build": BUILDS.get(name, BUILD),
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
    # A type's ninth field: the directions it can face.
    faces = directions_of([t[0] for t in fixture["types"].values()])
    for t in fixture["types"].values():
        del t[8:]
        if t[0] in faces:
            t.append(faces[t[0]])
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(fixture, f, separators=(",", ":"), ensure_ascii=True)
        f.write("\n")
    print(len(fixture["recordings"]), "recordings", len(fixture["types"]), "types")


main()
