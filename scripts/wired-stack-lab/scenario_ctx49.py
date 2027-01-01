"""How a field with every tile locked ends: with the sphere and a Freeze counter in the room, without the counter, without the sphere, and by the counter's time."""
from lab import *
W = "UpdateAction"
place += [["AP", "bb_apparatus", 19, 4], ["BC", "bb_counter", 21, 4], ["FC", "es_counter", 23, 4], ["P1", "bb_patch1", 16, 4], ["SR", "bb_score_r", 25, 4]]
place += [[k, "lamp_armas", 12 + n, 11] for n, k in enumerate("AG")]
def stack(x, *boxes):
    for k, c in boxes: place.append([k, c, x, 13])
stack(12, ["TA", "wf_trg_click_furni"], ["EA", "wf_act_join_team"])
stack(14, ["TG", "wf_trg_click_furni"], ["EG", "wf_act_control_clock"])
for k in "AG": trg("T" + k, k)
save(W, "EA", [1, 1], d=[0], us=[0]); save(W, "EG", [0], stuff=["BC"], d=[0], fs=[100])
walk(15, 4, 5000); click("A")
def lock(what):
    note(what); click("G", 1200)
    for _ in range(2): walk(16, 4, 1100); walk(15, 4, 1100)
    walk(16, 4, 7000); walk(15, 4, 1100)
lock("t1 the tile locked, sphere and Freeze counter there")
steps.append(["pickup", "FC"]); lock("t2 without the Freeze counter")
steps.append(["pickup", "AP"]); lock("t3 without the sphere")
write("ctx49", ["@team.color"])
