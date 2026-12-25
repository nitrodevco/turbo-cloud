"""The chest conditions and the chest scanner beside a furni chest with four of the owner's ducks in it: full, one taken out, emptied; what a chest that is not a wired chest is refused for, and that its unlock is not taken."""
from lab import *
LAMPS = {"A": 12, "B": 14, "C": 16}
place.extend([[k, "lamp_armas", x, 11] for k, x in LAMPS.items()])
place.extend([["CV", "wf_var_context", 22, 13],
    ["TA", "wf_trg_click_furni", 12, 13], ["CA", "wf_cnd_chest_has_items", 12, 13], ["MA", "wf_act_show_message", 12, 13],
    ["TB", "wf_trg_click_furni", 14, 13], ["CB", "wf_cnd_chest_has_item_type", 14, 13], ["MB", "wf_act_show_message", 14, 13],
    ["TC", "wf_trg_click_furni", 16, 13], ["XC", "wf_xtra_scan_chest_furni_by_type", 16, 13], ["XN", "wf_xtra_text_output_variable", 16, 13], ["MC", "wf_act_show_message", 16, 13],
    ["TS", "wf_trg_state_changed", 18, 13], ["MS", "wf_act_show_message", 18, 13],
    ["EF", "wf_act_give_furni", 20, 13], ["EI", "wf_act_init_transaction", 20, 11], ["RC", "wf_contract_reward", 22, 11]])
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
steps.append(["placeduck", "DK", 24, 11])
scan("a1 scan an empty chest"); has("a2 empty = 0", 0, EQUAL)
note("b0 four ducks put in while locked"); steps.append(["deposit", "CH", 4])
has("b1 = 4 locked", 4, EQUAL); has("b2 > 3 locked", 3, GREATER)
has("b3 > 3 all, with the empty credit chest", 3, GREATER, ("CH", "CC")); has("b4 > 3 any, with it", 3, GREATER, ("CH", "CC"), ANY)
has("b5 = 0 any, with it", 0, EQUAL, ("CH", "CC"), ANY)
typ("c1 ducks = 4 locked", 4, EQUAL); typ("c2 lamps = 0", 0, EQUAL, ("A",)); typ("c3 ducks and lamps > 0 all", 0, GREATER, ("DK", "A")); typ("c4 ducks and lamps > 0 any", 0, GREATER, ("DK", "A"), q=ANY)
note("c5 a credit chest among the furni chests"); save("UpdateCondition", "CB", [0, 0, -20, GREATER], stuff=["DK"], stuff2=["CC"], d=[0], fs=[100, 101, 0], us=[0], v=["0"])
scan("d1 scan ducks locked"); scan("d2 scan lamps", ("A",)); scan("d3 scan ducks and lamps", ("DK", "A")); scan("d4 previewed ducks", mode=1); scan("d5 previewed lamps", ("A",), 1)
note("e1 give furni from a chest that is no wired chest"); save("UpdateAction", "EF", [0, 1, 0, -20, 1, 1], "", ["CH"], [0], [100, 200], [0, 200], ["0"])
note("e2 a transaction with it"); save("UpdateAction", "EI", [0, 10, 0, -20, 0, 300], "", ["CH"], [0], [100, 101, 200], [0, 200], ["0", "0", "0"], ["RC"])
scan("d6 the lamp clicked", (), src=0); scan("d7 no furni type", ()); scan("d8 no chest", chests=())
note("d9 its variables"); steps.append(["readf", "CH"])
note("f0 unlocked"); steps.append(["lock", "CH", False])
has("f1 = 4 unlocked", 4, EQUAL); typ("f2 ducks = 4 unlocked", 4, EQUAL); scan("f3 scan ducks unlocked")
note("g0 looked into"); steps.append(["open", "CH", 2500]); steps.append(["close", "CH", 2000])
note("g1 used by hand"); use("CH", 0, 2500); steps.append(["close", "CH", 1500])
note("h0 one duck taken out"); steps.append(["withdraw", "CH", 1])
has("h1 = 3", 3, EQUAL); typ("h2 ducks = 3", 3, EQUAL); scan("h3 scan three ducks"); scan("h4 previewed, three ducks", mode=1)
note("i0 emptied and locked"); steps.append(["withdrawall", "CH"]); steps.append(["lock", "CH", True])
has("i1 = 0", 0, EQUAL); typ("i2 ducks = 0", 0, EQUAL); scan("i3 scan it empty again"); scan("i4 the lamp clicked, empty", (), src=0); note("i5 its variables, empty"); steps.append(["readf", "CH"])
steps.append(["pickduck", "DK"])
write("ctx52", ["~chest.available_amount", "~chest.capacity", "~chest.is_open", "~chest.is_donatable", "~chest.locked", "~chest.is_auto_lock", "@state"], existing={"CH": "<id of the furni chest>", "CC": "<id of the credit chest>"})
