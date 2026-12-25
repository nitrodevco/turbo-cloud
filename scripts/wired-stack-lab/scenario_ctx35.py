"""Wired toggling, and writing @state of, every kind of game furni with no game on."""
from lab import *
W = "UpdateAction"
G = [("bb_patch1", 1), ("bb_gate_r", 1), ("bb_score_r", 1), ("bb_apparatus", 1), ("bb_pyramid", 1), ("bb_counter", 4), ("es_tile", 1), ("es_exit", 1), ("es_gate_r", 1), ("es_score_r", 1), ("es_box", 1), ("es_counter", 3), ("bb_rnd_tele", 1), ("fball_goal_r", 1), ("fball_score_r", 1), ("fball_gate", 1), ("lamp_armas", 1)]
offers = json.load(open(os.path.join(DIR, "offers.json")))
names = {o if isinstance(o, str) else o.get("cls") for o in offers} if isinstance(offers, list) else set(offers)
print("no offer:", [c for c, _ in G if c not in names])
G = [g for g in G if g[0] in names]
K = {}
for n, (c, l) in enumerate(G):
    K[c] = f"G{n}"; place.append([f"G{n}", c, 3 + 2 * (n % 8) + 8, 3 + 5 * (n // 8)])
place += [["A", "lamp_armas", 12, 20], ["B", "lamp_armas", 13, 20], ["TA", "wf_trg_click_furni", 12, 22], ["EA", "wf_act_toggle_state", 12, 22], ["TB", "wf_trg_click_furni", 13, 22], ["EB", "wf_act_change_var_val", 13, 22]]
trg("TA", "A"); trg("TB", "B")
for c, k in K.items():
    save(W, "EA", [0], stuff=[k], d=[0], fs=[100]); note(f"t {c} toggled twice"); click("A", 900); click("A", 900)
    save(W, "EB", [0, 0, 0, 0, 1, -10, 0], stuff=[k], d=[0], fs=[100, 200], us=[0, 200], v=["=@state", "0"]); note(f"s {c} @state set to 1, then 2"); click("B", 900)
    save(W, "EB", [0, 0, 0, 0, 2, -10, 0], stuff=[k], d=[0], fs=[100, 200], us=[0, 200], v=["=@state", "0"]); click("B", 900)
write("ctx35", ["@state"])
