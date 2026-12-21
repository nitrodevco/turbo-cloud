"""Which of two effects of different kinds runs first when they share a stack.

Six pairs, one stack each. A stack holds A, B and A again, bottom to top, one of the two A boxes
saved as a no-op, so a save decides whether A sits below or above B. Each pair is fired 20 times
without Execute In Order (10 with A below B, 10 with A above), then the one Execute In Order box is
moved onto its stack and it is fired 3 times each way, and moved back off. Every firing leaves a
result that says which of the two ran first:

  V  Change Variable (add 1 to lgv) and Show Message printing lgv: the whisper shows the value the
     room then holds if the change ran first, one less if the message did.
  C  Change Variable (set lgo to 3) and Change Variable (multiply lgo by 2): 6 if the set ran first.
  G  Change Variable (add 1 to F's lfo) and Give Variable (F's lfo = 5), lfo removed from F before
     each firing: 6 if the give ran first, 5 if the change found nothing to change. (A global
     variable will not do: the room always holds it, and Give and Remove leave it as it is.)
  T  Change Variable (lgo = L's @state) and Toggle State (L): lgo equals L's state afterwards if the
     toggle ran first.
  M  Change Variable (lgo = CH's @rotation) and Move And Rotate (CH clockwise): lgo equals CH's
     rotation afterwards if the move ran first.
  S  Toggle State (L2) and Match To Snapshot (L2's state as saved, 0): L2 ends in 0 if the toggle
     ran first, in 1 if the snapshot did.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []
GLOBAL = -10
INTERNAL = ["@state", "@rotation"]


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def change(key, var, op, value):
    save("UpdateAction", key, [GLOBAL, op, 0, 0 if value >= 0 else -1, value, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=" + var, "0"])


def change_to(key, var, ref, holder):
    """Set the global var to the value of a furni variable of the picked holder."""
    save("UpdateAction", key, [GLOBAL, 0, 1, 0, 0, 0, 0], d=[0], fs=[100, 101], us=[0, 200], v=["=" + var, "=" + ref], stuff2=[holder])


def change_furni(key, var, op, value, holder):
    save("UpdateAction", key, [0, op, 0, 0, value, -10, 0], stuff=[holder], d=[0], fs=[100, 200], us=[0, 200], v=["=" + var, "0"])


def give_furni(key, var, value, holder):
    save("UpdateAction", key, [0, 0, value, 0, 0, -10, 0], stuff=[holder], d=[0], fs=[100, 200], us=[0, 200], v=["=" + var, "0"])


def remove_furni(key, var, holder):
    save("UpdateAction", key, [0], stuff=[holder], d=[0], fs=[100], us=[0], v=["=" + var])


def toggle(key, picks):
    save("UpdateAction", key, [0], stuff=picks, d=[0], fs=[100])


def rotate(key, picks):
    save("UpdateAction", key, [0, 1], stuff=picks, d=[0], fs=[100])


def snapshot(key, picks):
    save("UpdateAction", key, [1, 0, 0, 0], stuff=picks, d=[0], fs=[100])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def text(key, var, name):
    save("UpdateAddon", key, [0, GLOBAL, 0], name, fs=[100], us=[0], v=["=" + var])


def noop(key):
    change(key, "lgo", 1, 0)


# key, A's class, A saved to act, A saved as a no-op, B's class, B saved, what to read afterwards
PAIRS = [
    ("V", "wf_act_change_var_val", lambda k: change(k, "lgv", 1, 1), lambda k: change(k, "lgv", 1, 0),
     "wf_act_show_message", lambda k: msg(k, "V=$(v)"), ["g"]),
    ("C", "wf_act_change_var_val", lambda k: change(k, "lgo", 0, 3), noop,
     "wf_act_change_var_val", lambda k: change(k, "lgo", 3, 2), ["g"]),
    ("G", "wf_act_change_var_val", lambda k: change_furni(k, "lfo", 1, 1, "F"), noop,
     "wf_act_give_var", lambda k: give_furni(k, "lfo", 5, "F"), ["F"]),
    ("T", "wf_act_change_var_val", lambda k: change_to(k, "lgo", "@state", "L"), noop,
     "wf_act_toggle_state", lambda k: toggle(k, ["L"]), ["g", "L"]),
    ("M", "wf_act_change_var_val", lambda k: change_to(k, "lgo", "@rotation", "CH"), noop,
     "wf_act_move_rotate", lambda k: rotate(k, ["CH"]), ["g", "CH"]),
    ("S", "wf_act_toggle_state", lambda k: toggle(k, ["L2"]), lambda k: toggle(k, []),
     "wf_act_match_to_sshot", lambda k: snapshot(k, ["L2"]), ["L2"]),
]
ROW_BUTTONS, ROW_STACKS, X0 = 2, 4, 16
PARK = (27, ROW_STACKS)

place = [["L", "lamp_armas", 25, ROW_BUTTONS], ["L2", "lamp_armas", 27, ROW_BUTTONS], ["CH", "chair_silo", 29, ROW_BUTTONS],
         ["F", "lamp_armas", 31, ROW_BUTTONS]]
place += [["VG", "wf_var_room", 24, ROW_STACKS], ["VV", "wf_var_room", 25, ROW_STACKS], ["VF", "wf_var_furni", 26, ROW_STACKS],
          ["XO", "wf_xtra_exec_in_order", *PARK]]
# Takes lfo off F: clicked before each firing of pair G.
place += [["BR", "lamp_armas", 23, ROW_BUTTONS], ["TR", "wf_trg_click_furni", 23, ROW_STACKS], ["RE", "wf_act_remove_var", 23, ROW_STACKS]]
for n, (p, a_cls, _, _, b_cls, _, _) in enumerate(PAIRS):
    x = X0 + n
    place.append(["B" + p, "lamp_armas", x, ROW_BUTTONS])
    place.append(["T" + p, "wf_trg_click_furni", x, ROW_STACKS])
    if p == "V":
        place.append(["XV", "wf_xtra_text_output_variable", x, ROW_STACKS])
    # Placed bottom to top: A1 below B below A2.
    place += [["A" + p + "1", a_cls, x, ROW_STACKS], ["B" + p + "x", b_cls, x, ROW_STACKS], ["A" + p + "2", a_cls, x, ROW_STACKS]]

# The variables (a room always holds its global ones); every trigger and B box saved once.
save("UpdateVariable", "VG", [1], "lgo")
save("UpdateVariable", "VV", [1], "lgv")
save("UpdateVariable", "VF", [1, 1], "lfo")
trg("TR", "BR"); remove_furni("RE", "lfo", "F")
text("XV", "lgv", "v")
for p, _, act, off, _, b_save, _ in PAIRS:
    trg("T" + p, "B" + p)
    b_save("B" + p + "x")
    act("A" + p + "1"); off("A" + p + "2")
steps.append(["note", "setup"]); steps.append(["readg"])
for k in ("L", "L2", "CH", "F"):
    steps.append(["readf", k])


def fire(p, label, reads):
    if p == "G":
        steps.append(["click", "BR", 1200])
    steps.append(["note", label]); steps.append(["click", "B" + p, 1500])
    for r in reads:
        steps.append(["readg"] if r == "g" else ["readf", r])


for n, (p, _, act, off, _, _, reads) in enumerate(PAIRS):
    x = X0 + n
    act("A" + p + "1"); off("A" + p + "2")
    for i in range(10):
        fire(p, f"{p} unordered A-below {i + 1}", reads)
    off("A" + p + "1"); act("A" + p + "2")
    for i in range(10):
        fire(p, f"{p} unordered A-above {i + 1}", reads)
    steps.append(["move", "XO", x, ROW_STACKS, 1500])
    act("A" + p + "1"); off("A" + p + "2")
    for i in range(3):
        fire(p, f"{p} in-order A-below {i + 1}", reads)
    off("A" + p + "1"); act("A" + p + "2")
    for i in range(3):
        fire(p, f"{p} in-order A-above {i + 1}", reads)
    steps.append(["move", "XO", *PARK, 1500])

json.dump({"name": "ctx21", "internal": INTERNAL, "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
