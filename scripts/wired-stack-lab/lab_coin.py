"""The furni of the credit chest scenarios: those of lab_tx, a lamp that gives credits and one that asks a chest condition."""
from lab_tx import *
place.extend([["D", "lamp_armas", 20, 11], ["TD", "wf_trg_click_furni", 22, 13], ["ED", "wf_act_give_currency", 22, 13], ["MD", "wf_act_show_message", 22, 13],
    ["F", "lamp_armas", 12, 9], ["TH", "wf_trg_click_furni", 14, 9], ["CA", "wf_cnd_chest_has_items", 14, 9], ["MH", "wf_act_show_message", 14, 9],
    ["CV", "wf_var_context", 16, 9]])
LESS, EQUAL, GREATER = 0, 1, 2
GAMES, AGENCY = 11, 13
def coins(n): return [["c", n]]
def common_coin():
    common(); trg("TD", "D"); trg("TH", "F"); save("UpdateVariable", "CV", [1], "zqs"); msg("MD", "after"); msg("MH", "has")
def pact(key, kind, give, get, category=GAMES): steps.append(["contract", key, kind, give, get, 1, True, category])
def give(label, n, all_=0, var=0, category=GAMES, popup=1, chests=("CC",), ms=1500):
    save("UpdateAction", "ED", [all_, n, var, -20, popup, category], "", chests, [0], [100, 200], [0, 200], ["=zqs" if var else "0"]); note(label); click("D", ms)
def has(label, n, cmp, chests=("CC",)):
    save("UpdateCondition", "CA", [n, 0, -20, cmp], stuff=chests, d=[0], fs=[100, 200], us=[200], v=["0"]); note(label); click("F", 1300)
def finish(): steps.append(["accept", 3300]); steps.append(["confirm", 1200])
def lock(on, key="CC"): steps.append(["lock", key, on])
def balance(): steps.append(["balance"])
CHESTS = {"CH": "<id of the furni chest>", "CC": "<id of the credit chest>"}
VARS = INTERNAL + ["~chest.capacity", "~chest.is_open", "~chest.is_donatable", "~chest.locked", "~chest.is_auto_lock", "@state"]
