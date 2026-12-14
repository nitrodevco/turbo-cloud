"""Effects whose result is a furni's state, and the add-ons that draw lots among effects or furni.

Four lamps (L1 to L4) and a chair are what the effects reach; nine more lamps are the buttons.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def toggle(key, src, picks=(), rev=0, delay=0):
    save("UpdateAction", key, [rev], stuff=picks, d=[delay], fs=[src])


def probe(label, button, wait=1500, times=1):
    steps.append(["note", label])
    for _ in range(times):
        steps.append(["click", button, wait])


def reset():
    steps.append(["note", "reset"])
    steps.append(["click", "R", 1500])


LAMPS = ["L1", "L2", "L3", "L4"]
place = [[k, "lamp_armas", 16 + n, 1] for n, k in enumerate(LAMPS)]
place += [["CH", "chair_silo", 20, 1]]
place += [[k, "lamp_armas", 22 + n, 1] for n, k in enumerate(["A", "B", "C", "D", "E", "F", "G", "R", "H"])]
place += [
    ["T1", "wf_trg_click_furni", 16, 4], ["S1", "wf_slc_furni_picks", 16, 4], ["E1", "wf_act_toggle_state", 16, 4],
    ["RT", "wf_trg_click_furni", 18, 4], ["RE", "wf_act_match_to_sshot", 18, 4],
    ["ST", "wf_trg_state_changed", 20, 4], ["SM", "wf_act_show_message", 20, 4],
    ["UT", "wf_trg_stuff_state", 22, 4], ["UM", "wf_act_show_message", 22, 4],
    ["T5", "wf_trg_click_furni", 24, 4], ["C5", "wf_cnd_match_snapshot", 24, 4], ["M5", "wf_act_show_message", 24, 4],
    ["T6", "wf_trg_click_furni", 26, 4], ["X6", "wf_xtra_unseen", 26, 4],
    ["E6a", "wf_act_toggle_state", 26, 4], ["E6b", "wf_act_toggle_state", 26, 4], ["E6c", "wf_act_toggle_state", 26, 4],
    ["T7", "wf_trg_click_furni", 28, 4], ["X7", "wf_xtra_random", 28, 4],
    ["E7a", "wf_act_toggle_state", 28, 4], ["E7b", "wf_act_toggle_state", 28, 4], ["E7c", "wf_act_toggle_state", 28, 4],
    ["T8", "wf_trg_click_furni", 30, 4], ["S8", "wf_slc_furni_picks", 30, 4], ["F8", "wf_xtra_filter_furni", 30, 4],
    ["E8", "wf_act_toggle_state", 30, 4],
    ["T9", "wf_trg_click_furni", 17, 3], ["E9", "wf_act_toggle_to_rnd", 17, 3],
    ["T10", "wf_trg_click_furni", 19, 3], ["E10", "wf_act_set_altitude", 19, 3],
    ["T11", "wf_trg_click_furni", 21, 3], ["E11a", "wf_act_toggle_state", 21, 3], ["E11b", "wf_act_toggle_state", 21, 3],
]

# Everything at rest. The lamps are all in state 0 when the snapshots below are taken.
trg("T1", "A"); save("UpdateSelector", "S1", stuff=["L3", "L4"], d=[False, False]); toggle("E1", 100, ["L1", "L2"])
trg("RT", "R"); save("UpdateAction", "RE", [1, 0, 0, 1], stuff=LAMPS + ["CH"], d=[0], fs=[100])
trg("ST", "L1"); msg("SM", "habbo-changed")
save("UpdateTrigger", "UT", [0], stuff=["L1"], fs=[100]); msg("UM", "state-changed")
trg("T5", "B"); save("UpdateCondition", "C5", [1, 0, 0, 0], stuff=["L1", "L2"], d=[0], fs=[100]); msg("M5", "matches")
trg("T6", "C"); save("UpdateAddon", "X6")
toggle("E6a", 100, ["L1"]); toggle("E6b", 100, ["L2"]); toggle("E6c", 100, ["L3"])
trg("T7", "D"); save("UpdateAddon", "X7", [0, 1])
toggle("E7a", 100, ["L1"]); toggle("E7b", 100, ["L2"]); toggle("E7c", 100, ["L3"])
trg("T8", "E"); save("UpdateSelector", "S8", stuff=LAMPS, d=[False, False])
save("UpdateAddon", "F8", [1000, 0, 1], fs=[100], us=[0]); toggle("E8", 200)
trg("T9", "F"); save("UpdateAction", "E9", stuff=LAMPS, d=[0], fs=[100])
trg("T10", "G"); save("UpdateAction", "E10", [0, 0], stuff=["L4"], d=[0], fs=[100])
trg("T11", "H"); toggle("E11a", 100, ["L1"]); toggle("E11b", 100, ["L1", "L2"])

# Toggle State by source.
probe("t1 toggle the picked L1 L2", "A")
probe("t2 toggle the picked L1 L2 back", "A")
toggle("E1", 0); probe("t3 toggle the triggering furni, the lamp clicked", "A"); probe("t3b and back", "A")
toggle("E1", 200); probe("t4 toggle the selector's L3 L4", "A")
toggle("E1", 201); probe("t5 toggle the signal's furni outside a signal", "A")
toggle("E1", 100, ["L1"], rev=1); probe("t6 toggle L1 backwards", "A")
toggle("E1", 100, ["L2", "CH", "E1", "T1"]); probe("t7 toggle L2, a chair without states and two boxes", "A")
toggle("E1", 100, ["L3"], delay=2); probe("t8 toggle L3 after a delay of 2", "A", wait=3000)
reset()
toggle("E1", 100, [])
probe("t9 two Toggle States in one stack, L1 in both and L2 in one", "H")
reset()
steps.append(["note", "t10 the Habbo uses L1 itself"]); steps.append(["use", "L1", 0, 1500])
reset()

# Furni Matches Snapshot (state) over L1 L2, both as saved, then L1 toggled.
probe("c1 state matches, all, both as saved", "B")
toggle("E1", 100, ["L1"]); steps.append(["click", "A", 1500])
probe("c2 state matches, all, L1 toggled", "B")
save("UpdateCondition", "C5", [1, 0, 0, 0], stuff=["L1", "L2"], d=[1], fs=[100])
probe("c3 state matches, any, L1 toggled (the save took a new snapshot)", "B")
toggle("E1", 100, ["L2"]); steps.append(["click", "A", 1500])
probe("c4 state matches, any, L2 toggled since the save", "B")
toggle("E1", 100, ["L1"]); steps.append(["click", "A", 1500])
probe("c5 state matches, any, both toggled since the save", "B")
toggle("E1", 100, []); msg("M5", "off", 201)
reset()

# Set Altitude on L4.
for label, ints in [("a1 raise L4 by 1.50", [150, 0]), ("a2 raise L4 by 1.50 again", [150, 0]), ("a3 lower L4 by 1.00", [100, 1]),
                    ("a4 set L4 to 0.25", [25, 2]), ("a5 lower L4 by 1.00, below the floor", [100, 1])]:
    save("UpdateAction", "E10", ints, stuff=["L4"], d=[0], fs=[100]); probe(label, "G")
reset()

# Unseen: three Toggle States (L1, L2, L3), one per click.
probe("n1 unseen, nine clicks", "C", times=9)
reset()

# Random: how many to pick, and how many of its last runs to keep away from.
probe("r1 random, pick 1, twelve clicks", "D", times=12)
reset()
save("UpdateAddon", "X7", [0, 2]); probe("r2 random, pick 2, six clicks", "D", times=6)
reset()
save("UpdateAddon", "X7", [0, 3]); probe("r3 random, pick 3 of 3", "D", times=2)
reset()
save("UpdateAddon", "X7", [1, 1]); probe("r4 random, pick 1 and avoid the last 1, twelve clicks", "D", times=12)
reset()
save("UpdateAddon", "X7", [2, 1]); probe("r5 random, pick 1 and avoid the last 2, twelve clicks", "D", times=12)
reset()
save("UpdateAddon", "X7", [3, 1]); probe("r6 random, pick 1 and avoid the last 3 of 3 effects, six clicks", "D", times=6)
reset()
save("UpdateAddon", "X7", [0, 1])

# Filter To X Furni over the selector's four lamps.
save("UpdateAddon", "F8", [1, 0, 1], fs=[100], us=[0]); probe("f1 filter to 1 of 4, eight clicks", "E", times=8)
reset()
save("UpdateAddon", "F8", [3, 0, 1], fs=[100], us=[0]); probe("f2 filter to 3 of 4, four clicks", "E", times=4)
reset()
save("UpdateAddon", "F8", [4, 0, 1], fs=[100], us=[0]); probe("f3 filter to 4 of 4", "E")
reset()
save("UpdateAddon", "F8", [1000, 0, 1], fs=[100], us=[0])

# Toggle To Random State over the four lamps.
probe("x1 toggle to a random state, eight clicks", "F", times=8)
reset()

json.dump({"name": "ctx9", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
