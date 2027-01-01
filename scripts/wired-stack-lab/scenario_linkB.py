"""Room B: receives. X0, Y0 is the corner of a free 8 by 4 patch."""
import sys
from lab import *
X, Y = int(sys.argv[1]), int(sys.argv[2])
W, G, C = "UpdateAction", -10, -20
def at(dx, dy, *b):
    for k, c in b: place.append([k, c, X + dx, Y + dy])
at(0, 0, ["LK", "wf_link"]); at(1, 0, ["SPK", "wf_xtra_link_speaker"]); at(2, 0, ["VM", "wf_var_room"]); at(3, 0, ["VD", "wf_var_room"]); at(4, 0, ["VL", "wf_var_room"]); at(5, 0, ["VC", "wf_var_context"]); at(6, 0, ["A", "lamp_armas"])
at(0, 2, ["TM", "wf_trg_receive_message"], ["SM", "wf_slc_users_bytype"], ["NM", "wf_xtra_text_output_variable"], ["NU", "wf_xtra_text_output_username"], ["MM", "wf_act_show_message"], ["CM", "wf_act_change_var_val"])
at(2, 2, ["TD", "wf_trg_receive_dataframe"], ["SD", "wf_slc_users_bytype"], ["ND", "wf_xtra_text_output_variable"], ["MD", "wf_act_show_message"], ["CD", "wf_act_change_var_val"], ["CL", "wf_act_change_var_val"])
at(6, 2, ["TA", "wf_trg_click_furni"], ["G1", "wf_act_give_var"], ["G2", "wf_act_give_var"], ["G3", "wf_act_give_var"])
def change(key, var, op, value=0, src=None):
    save(W, key, [G, op, 1 if src else 0, 0, value, C if src else -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=" + var, "=" + src if src else "0"])
def setvar(key, var): save(W, key, [G, 0, 0, 0, 0, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=" + var, "0"])
def out(key, name, var): save("UpdateAddon", key, [0, C, 0], name, fs=[100], us=[0], v=["=" + var])
save("UpdateVariable", "VM", [10], "zqmsgs"); save("UpdateVariable", "VD", [10], "zqdfs"); save("UpdateVariable", "VL", [10], "zqlast"); save("UpdateVariable", "VC", [1], "zqc")
steps.append(["link", "LK", "zqtwo"]); steps.append(["linklocal", "LK", False])
save("UpdateAddon", "SPK", [1, 1], stuff=["LK"])
save("UpdateTrigger", "TM", stuff=["LK"], fs=[100]); save("UpdateSelector", "SM", [1], d=[False, False]); out("NM", "src", "@event.link.source_room_id"); save("UpdateAddon", "NU", [0], "u", us=[0])
save(W, "MM", [0, 202, -1], "msg=$(trigger_text) src=$(src) user=$(u)", d=[0], us=[200]); change("CM", "zqmsgs", 1, 1)
save("UpdateTrigger", "TD", [1, 1] + [0] * 11, '[["n",""]]', stuff=["LK"], fs=[100], v=["=zqc"] + ["0"] * 11); save("UpdateSelector", "SD", [1], d=[False, False]); out("ND", "c", "zqc")
save(W, "MD", [0, 202, -1], "df=$(c)", d=[0], us=[200]); change("CD", "zqdfs", 1, 1); change("CL", "zqlast", 0, src="zqc")
trg("TA", "A"); setvar("G1", "zqmsgs"); setvar("G2", "zqdfs"); setvar("G3", "zqlast")
note("the variables are given 0"); click("A", 2000); steps.append(["readg"])
write("linkB", ["@event.link.source_room_id"])
