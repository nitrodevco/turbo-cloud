"""What of a chest's day Furni State Is Changed fires on: a deposit, its window, Toggle Furni State, an unlock that is not taken and a withdrawal; and ~chest.is_open while a toggle holds it open."""
from lab import *
place.extend([["G", "lamp_armas", 12, 11], ["TT", "wf_trg_click_furni", 14, 13], ["ET", "wf_act_toggle_state", 14, 13],
    ["TC", "wf_trg_stuff_state", 16, 13], ["MC", "wf_act_show_message", 16, 13],
    ["TN", "wf_trg_stuff_state", 18, 13], ["MN", "wf_act_show_message", 18, 13]])
trg("TT", "G"); save("UpdateAction", "ET", [0], "", ["CH"], [0], [100], [], [], [])
save("UpdateTrigger", "TC", [0], stuff=["CH"], fs=[100]); msg("MC", "any state")
save("UpdateTrigger", "TN", [1], stuff=["CH"], fs=[100]); msg("MN", "the closed state")
note("a1 four ducks put in"); steps.append(["deposit", "CH", 4])
note("a2 opened"); steps.append(["open", "CH", 1500]); note("a3 closed"); steps.append(["close", "CH", 1500])
note("b1 toggled open"); click("G", 1800); steps.append(["readf", "CH"]); note("b2 toggled closed"); click("G", 1800)
note("c1 unlocked"); steps.append(["lock", "CH", False])
note("d1 one duck taken out"); steps.append(["withdraw", "CH", 1]); note("d2 emptied"); steps.append(["withdrawall", "CH"])
note("e1 locked"); steps.append(["lock", "CH", True])
write("ctx54", ["~chest.available_amount", "~chest.is_open", "@state"], existing={"CH": "<id of the furni chest>"})
