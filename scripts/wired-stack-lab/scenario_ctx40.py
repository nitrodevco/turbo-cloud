"""Freeze's power-ups again, in a long corridor and with a life missing: the most range and snowballs, the mega snowball, and what a life brings."""
from lab import *
W = "UpdateAction"
X0, N, LANE = 11, 19, 6
F = {(x, y): f"F{x}_{y}" for x in range(X0, X0 + N) for y in (5, 6, 7)}
F[(X0 - 1, 5)] = "START"
place += [[k, "es_tile", x, y] for (x, y), k in F.items()]
BOX = {(x, y): f"X{x}_{y}" for x in range(X0, X0 + N) for y in (5, 7)}
place += [[k, "es_box", x, y] for (x, y), k in BOX.items()]
place += [["GR", "es_gate_r", 13, 9], ["FC", "es_counter", 16, 9], ["SR", "es_score_r", 20, 9], ["EX", "es_exit", 23, 9]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("AG")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(14, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(16, ["X1", "wf_trg_score_achieved"], ["S1", "wf_slc_users_bytype"], ["M1", "wf_act_show_message"])
for k in "AG": trg("T" + k, k)
save(W, "EA", [1, 2], d=[0], us=[0]); save(W, "EG", [0], stuff=["FC"], d=[0], fs=[100])
save("UpdateTrigger", "X1", [1, 0]); msg("M1", "score1", 200); save("UpdateSelector", "S1", [1], d=[False, False])
def lane(x): return F[(x, LANE)]
walk(X0 - 2, 5, 1500); walk(X0 - 1, 5, 9000); click("A")
for _ in range(5): use("FC", 2, 600)
note("p1 started"); click("G", 1100)
note("p1 hit twice at the start"); use("START", 0, 13000); use("START", 0, 13000)
for k in range(N):
    note(f"p1 throw {k + 1}"); use(lane(X0 + k), 0, 2700); walk(X0 + k, 5, 900)
note("p1 back over the other row"); walk(X0 + N - 1, 7, 2200); walk(X0 + 9, 7, 6500)
M = X0 + 9
AROUND = [F[(M + dx, y)] for y in (5, 6, 7) for dx in (0, 1, -1)]
# Every tile within reach at once: as many lie there as they have. From the lane's end the reach shows.
for n in range(2):
    note(f"p1 all the snowballs, {n + 1}")
    walk(M, 6, 900)
    for t in AROUND: use(t, 0, 200)
    steps.append(["wait", 14000])
note("p1 from the end of the lane"); walk(X0, 6, 5000); use(F[(X0, 6)], 0, 4000)
write("ctx40", ["@team.color", "@team.score", "@teams.red.score"])
