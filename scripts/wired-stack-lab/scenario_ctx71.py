"""What becomes of a walk when wired freezes, moves, teleports or takes the camera of the walker.

The Habbo walks along row 5 towards (26, 5) and a lamp is clicked about 2.3 seconds in, which
does not end a walk by itself (the first probe). Every status the hotel sends is kept, so each
probe shows the tile the walker was stepping onto, where they stopped or were put, and whether
they went on. Nothing is asked twice at one moment: the click falls on another part of a step.
"""
from lab import *

LANE, GOAL, HOME = 5, 26, 6
STACKS = ["M", "F", "U", "C", "D", "S", "X", "T"]
place += [["L" + k, "lamp_armas", 15 + n, 28] for n, k in enumerate(STACKS)]
place += [["T" + k, "wf_trg_click_furni", 15 + n, 30] for n, k in enumerate(STACKS)]
place += [["E" + k, box, 15 + n, 30] for n, (k, box) in enumerate(zip(STACKS, [
    "wf_act_show_message", "wf_act_freeze", "wf_act_unfreeze", "wf_act_cine_control_camera",
    "wf_act_cine_control_camera", "wf_act_cine_stop_camera", "wf_act_user_to_furni", "wf_act_teleport_to"]))]
# Tiles a wired move or teleport can put the walker on: nearer the goal, and further from it.
place += [["NEAR", "es_tile", 18, 7], ["FAR", "es_tile", 5, 7]]

for k in STACKS:
    trg("T" + k, "L" + k)
msg("EM", "clicked")
save("UpdateAction", "EF", [0, 0], d=[0], us=[0])
save("UpdateAction", "EU", d=[0], us=[0])
# Clicking furni and skipping are left to the user, so the lamps still work.
save("UpdateAction", "EC", [0, 0, 0, 200, 800, 0, 1, 0, 0, 1], d=[0], us=[0])
save("UpdateAction", "ED", [1, 0, 0, 200, 800, 0, 1, 0, 0, 1], d=[0], us=[0])
save("UpdateAction", "ES", [800, 0], d=[0], us=[0])

def home(): steps.append(["walkto", HOME, LANE])
def walking(text, after=2300):
    home(); note(text); walk(GOAL, LANE, after)

for n in range(2):
    walking(f"m{n} a click while walking", 2300 + 150 * n); click("LM", 2500)
for n in range(4):
    walking(f"f{n} frozen while walking", 2200 + 130 * n); click("LF", 2500)
    note(f"f{n} unfrozen"); click("LU", 2500)
for n in range(4):
    walking(f"c{n} the camera taken, no walking", 2200 + 130 * n); click("LC", 2500)
    note(f"c{n} asks to walk"); walk(GOAL, LANE, 1700)
    note(f"c{n} the camera given back"); click("LS", 2500)
for n in range(2):
    walking(f"d{n} the camera taken, walking left", 2200 + 200 * n); click("LD", 2500)
    note(f"d{n} taken again, no walking"); click("LC", 2500)
    note(f"d{n} the camera given back"); click("LS", 1500)
for mode in (0, 1, 2):
    for where in ("NEAR", "FAR"):
        save("UpdateAction", "EX", [mode], stuff=[where], d=[0], fs=[100], us=[0])
        for n in range(2):
            walking(f"x{mode}{where}{n} moved to furni", 2200 + 200 * n); click("LX", 4000)
for fast in (0, 1):
    save("UpdateAction", "ET", [fast], stuff=["NEAR"], d=[0], fs=[100], us=[0])
    for n in range(3):
        walking(f"t{fast}{n} teleported", 2200 + 170 * n); click("LT", 6500)
home()
write("ctx71", [], status=True, watch=["WiredMovements", "CinematicWired"])
