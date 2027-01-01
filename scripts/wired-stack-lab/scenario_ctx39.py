"""Freeze's power-ups: a corridor of ice blocks, broken two at a time and every power-up taken, so that the next throws show what it did."""
from lab import *
W = "UpdateAction"
X0, N, LANE = 14, 12, 6
F = {(x, y): f"F{x}_{y}" for x in range(X0, X0 + N) for y in (5, 6, 7)}
F[(13, 5)] = "F13_5"
place += [[k, "es_tile", x, y] for (x, y), k in F.items()]
BOX = {(x, y): f"X{x}_{y}" for x in range(X0, X0 + N) for y in (5, 7)}
place += [[k, "es_box", x, y] for (x, y), k in BOX.items()]
place += [["GR", "es_gate_r", 13, 9], ["FC", "es_counter", 16, 9], ["SR", "es_score_r", 20, 9], ["EX", "es_exit", 23, 9]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("ABG")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(13, ["TB", "wf_trg_click_furni"], ["EB", "wf_act_leave_team"])
stack(14, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
stack(16, ["X1", "wf_trg_score_achieved"], ["S1", "wf_slc_users_bytype"], ["M1", "wf_act_show_message"])
for k in "ABG": trg("T" + k, k)
save(W, "EA", [1, 2], d=[0], us=[0]); save(W, "EB", d=[0], us=[0]); save(W, "EG", [0], stuff=["FC"], d=[0], fs=[100])
save("UpdateTrigger", "X1", [1, 0]); msg("M1", "score1", 200); save("UpdateSelector", "S1", [1], d=[False, False])
def lane(x): return F[(x, LANE)]
def game(n, hit_first):
    walk(12, 5, 1500); walk(13, 5, 2500 if n > 1 else 9000)
    if n == 1:
        click("A")
        for _ in range(5): use("FC", 2, 600)
    note(f"p{n} started"); click("G", 1100)
    if hit_first:
        note(f"p{n} hit at the start"); use("F13_5", 0, 3000); steps.append(["wait", 9500])
    for k in range(N):
        note(f"p{n} throw {k + 1}")
        use(lane(X0 + k), 0, 250)
        if k >= 2: use(lane(X0 + k - 2), 0, 250)
        steps.append(["wait", 2450 if k < 2 else 2200])
        walk(X0 + k, 5, 900)
    note(f"p{n} back over the other row"); walk(X0 + N - 1, 7, 2200); walk(X0, 7, 8000); walk(X0 + 4, 7, 3000)
    for i in range(2):
        note(f"p{n} three throws at once, {i + 1}")
        use(lane(X0 + 5), 0, 250); use(lane(X0 + 3), 0, 250); use(F[(X0 + 5, 7)], 0, 3000)
    note(f"p{n} hit"); steps.append(["wait", 6000]); use(lane(X0 + 4), 0, 3000); steps.append(["wait", 9500])
    note(f"p{n} three throws after the hit"); use(lane(X0 + 5), 0, 250); use(lane(X0 + 3), 0, 250); use(F[(X0 + 5, 7)], 0, 3000)
game(1, False); game(2, True)
note("p3 leaves the team"); click("B", 2500)
write("ctx39", ["@team.color", "@team.score", "@teams.red.score"])
