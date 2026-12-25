"""A number written to @state that is past the furni's last state, or negative; four furni at once."""
from lab import *
W = "UpdateAction"
F = [("L", "lamp_armas"), ("C", "wf_colortile"), ("Q", "wf_antenna1"), ("I", "es_icestar"), ("N", "wf_numbertile1")]
place += [[k, c, 13 + 2 * n, 4] for n, (k, c) in enumerate(F)]
place += [["K", "lamp_armas", 12, 11], ["M", "lamp_armas", 13, 11]]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TK", "wf_trg_click_furni"], ["EK", "wf_act_change_var_val"])
stack(14, ["TM", "wf_trg_click_furni"], ["EM", "wf_act_toggle_state"])
trg("TK", "K"); trg("TM", "M")
A = [k for k, _ in F]
save(W, "EM", [0], stuff=A, d=[0], fs=[100])
def state(n):
    save(W, "EK", [0, 0, 0, 0, n, -10, 0], stuff=A, d=[0], fs=[100, 200], us=[0, 200], v=["=@state", "0"]); note(f"v @state set to {n}"); click("K", 700)
for n in (1, -1, 1, 2, 1, 3, 1, 6, 7, 6, 8, 6, 10, 6, 100): state(n)
note("w toggled after 100"); click("M", 700)
state(1); state(1000); note("w toggled after 1000"); click("M", 700)
state(1); state(-1000)
write("ctx48", [])
