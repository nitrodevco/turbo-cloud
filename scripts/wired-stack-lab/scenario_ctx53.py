"""The same chest while its window is open: what the scanner counts as previewed, its variables, and what Furni State Changed and Toggle Furni State make of it."""
from lab import *
LAMPS = {"A": 12, "B": 14, "C": 16}
place.extend([[k, "lamp_armas", x, 11] for k, x in LAMPS.items()])
place.extend([["CV", "wf_var_context", 22, 13],
    ["TA", "wf_trg_click_furni", 12, 13], ["CA", "wf_cnd_chest_has_items", 12, 13], ["MA", "wf_act_show_message", 12, 13],
    ["TB", "wf_trg_click_furni", 14, 13], ["CB", "wf_cnd_chest_has_item_type", 14, 13], ["MB", "wf_act_show_message", 14, 13],
    ["TC", "wf_trg_click_furni", 16, 13], ["XC", "wf_xtra_scan_chest_furni_by_type", 16, 13], ["XN", "wf_xtra_text_output_variable", 16, 13], ["MC", "wf_act_show_message", 16, 13],
    ["TS", "wf_trg_state_changed", 18, 13], ["MS", "wf_act_show_message", 18, 13],
    ["EF", "wf_act_give_furni", 20, 13], ["EI", "wf_act_init_transaction", 20, 11], ["RC", "wf_contract_reward", 22, 11],
    ["G", "lamp_armas", 18, 11], ["TT", "wf_trg_click_furni", 24, 13], ["ET", "wf_act_toggle_state", 24, 13]])
LESS, EQUAL, GREATER = 0, 1, 2
ALL, ANY = 0, 1
save("UpdateVariable", "CV", [1], "zqs")
trg("TA", "A"); trg("TB", "B"); trg("TC", "C"); trg("TS", "CH")
msg("MA", "has"); msg("MB", "type"); msg("MC", "S=$(s)"); msg("MS", "changed")
save("UpdateAddon", "XN", [0, -20, 0], "s", fs=[100], us=[0], v=["=zqs"])
def has(label, n, cmp, chests=("CH",), q=ALL):
    save("UpdateCondition", "CA", [n, 0, -20, cmp], stuff=chests, d=[q], fs=[100, 200], us=[200], v=["0"]); note(label); click("A", 1300)
def typ(label, n, cmp, types=("DK",), chests=("CH",), q=ALL):
    save("UpdateCondition", "CB", [n, 0, -20, cmp], stuff=types, stuff2=chests, d=[q], fs=[100, 101, 0], us=[0], v=["0"]); note(label); click("B", 1300)
def scan(label, types=("DK",), mode=0, src=101, chests=("CH",)):
    save("UpdateAddon", "XC", [mode], stuff=chests, stuff2=types, fs=[src, 100], v=["=zqs"]); note(label); click("C", 1300)
trg("TT", "G"); save("UpdateAction", "ET", [0], "", ["CH"], [0], [100], [], [], [])
steps.append(["placeduck", "DK", 24, 11]); steps.append(["deposit", "CH", 4])
scan("a1 previewed ducks, closed", mode=1)
note("b0 opened"); steps.append(["open", "CH", 1500])
scan("b1 previewed ducks, open", mode=1); scan("b2 previewed lamps, open", ("A",), 1); scan("b3 all ducks, open")
note("b4 its variables, open and locked"); steps.append(["readf", "CH"])
note("b5 closed"); steps.append(["close", "CH", 1500])
scan("b6 previewed ducks, closed again", mode=1)
note("c0 unlocked, its variables"); steps.append(["lock", "CH", False]); steps.append(["readf", "CH"])
note("d1 toggled by wired"); click("G", 1800); note("d2 toggled again"); click("G", 1800)
scan("d3 previewed ducks after it", mode=1)
note("e0 used by hand"); use("CH", 0, 1500); scan("e1 previewed ducks, open by hand", mode=1); note("e2 toggled while open"); click("G", 1800); steps.append(["close", "CH", 1500])
note("f0 emptied and locked"); steps.append(["withdrawall", "CH"]); steps.append(["lock", "CH", True])
steps.append(["open", "CH", 1200]); scan("f1 scan it empty and open"); scan("f2 previewed, empty and open", mode=1); steps.append(["close", "CH", 1200])
steps.append(["pickduck", "DK"])
write("ctx53", ["~chest.available_amount", "~chest.capacity", "~chest.is_open", "~chest.is_donatable", "~chest.locked", "~chest.is_auto_lock", "@state"], existing={"CH": "<id of the furni chest>", "CC": "<id of the credit chest>"})
