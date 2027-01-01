"""Room A: sends a counted message and dataframe every 5 seconds, and one as somebody enters or leaves."""
import sys
from lab import *
X, Y = int(sys.argv[1]), int(sys.argv[2])
W, G, C = "UpdateAction", -10, -20
def at(dx, dy, *b):
    for k, c in b: place.append([k, c, X + dx, Y + dy])
at(0, 0, ["LK", "wf_link"]); at(1, 0, ["VN", "wf_var_room"]); at(2, 0, ["A", "lamp_armas"]); at(3, 0, ["B", "lamp_armas"])
at(0, 2, ["TP", "wf_trg_periodically"], ["XO", "wf_xtra_exec_in_order"], ["NP", "wf_xtra_text_output_variable"], ["CP", "wf_act_change_var_val"], ["EP", "wf_act_send_dataframe"], ["MP", "wf_act_send_message"])
at(2, 2, ["TE", "wf_trg_enter_room"], ["NE", "wf_xtra_text_output_username"], ["EE", "wf_act_send_message"])
at(4, 2, ["TL", "wf_trg_leave_room"], ["NL", "wf_xtra_text_output_username"], ["EL", "wf_act_send_message"])
at(6, 2, ["TA", "wf_trg_click_furni"], ["GA", "wf_act_give_var"]); at(7, 2, ["TB", "wf_trg_click_furni"], ["NB", "wf_xtra_text_output_username"], ["EB", "wf_act_send_message"])
save("UpdateVariable", "VN", [10], "zqn"); steps.append(["linkto", "LK", "zqtwo", False])
trg("TA", "A"); save(W, "GA", [G, 0, 0, 0, 0, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=zqn", "0"])
def send(key, text): save(W, key, [1], text, stuff=["LK"], d=[0], fs=[100])
def who(key): save("UpdateAddon", key, [0], "u", us=[0])
trg("TB", "B"); who("NB"); send("EB", "click $(u)")
save("UpdateTrigger", "TE", [], ""); who("NE"); send("EE", "enter $(u)")
save("UpdateTrigger", "TL"); who("NL"); send("EL", "leave $(u)")
note("the counter is given 0"); click("A", 1500)
save("UpdateAddon", "XO"); save("UpdateAddon", "NP", [0, G, 0], "n", fs=[100], us=[0], v=["=zqn"])
save(W, "CP", [G, 1, 0, 0, 1, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=zqn", "0"])
save(W, "EP", [1, 1, 0, G] + [0, 0, C] * 11, '[["n",""]]', stuff=["LK"], d=[0], fs=[100] + [200] * 12, us=[0] * 12, v=["=zqn"] + ["0"] * 11)
send("MP", "m$(n)"); save("UpdateTrigger", "TP", [10])
steps.append(["wait", 8000]); steps.append(["readg"])
write("linkA", [])
