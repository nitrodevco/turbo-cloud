"""Whether an empty room's Trigger Periodically goes on: a room variable counts its seconds."""
import sys
from lab import *
X, Y = int(sys.argv[1]), int(sys.argv[2])
G = -10
place += [["VN", "wf_var_room", X, Y], ["A", "lamp_armas", X + 1, Y]]
place += [["TA", "wf_trg_click_furni", X, Y + 1], ["GA", "wf_act_give_var", X, Y + 1], ["TP", "wf_trg_periodically", X + 2, Y + 1], ["CP", "wf_act_change_var_val", X + 2, Y + 1]]
save("UpdateVariable", "VN", [10], "zqidle"); trg("TA", "A")
save("UpdateAction", "GA", [G, 0, 0, 0, 0, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=zqidle", "0"])
save("UpdateAction", "CP", [G, 1, 0, 0, 1, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=zqidle", "0"])
save("UpdateTrigger", "TP", [2]); click("A", 1500); steps.append(["readg"])
write("idle", [])
