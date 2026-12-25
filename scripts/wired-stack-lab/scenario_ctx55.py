"""Give Furni From Chest with a wired chest: locked and unlocked, in and out in both orders, for more than the chest holds, everything, by a variable nobody holds, twice at once, twice in one stack, and what runs after a give that failed."""
from lab import *
place.extend([["A", "lamp_armas", 12, 11], ["B", "lamp_armas", 14, 11], ["CV", "wf_var_context", 22, 13],
    ["TA", "wf_trg_click_furni", 12, 13], ["EA", "wf_act_give_furni", 12, 13], ["MA", "wf_act_show_message", 12, 13],
    ["TB", "wf_trg_click_furni", 14, 13], ["EB", "wf_act_give_furni", 14, 13], ["E2", "wf_act_give_furni", 14, 13],
    ["TC", "wf_trg_stuff_state", 16, 13], ["MC", "wf_act_show_message", 16, 13]])
RANDOM, FIFO, LIFO = 0, 1, 2
save("UpdateVariable", "CV", [1], "zqs")
trg("TA", "A"); trg("TB", "B"); msg("MA", "after")
save("UpdateTrigger", "TC", [0], stuff=["CH"], fs=[100]); msg("MC", "any state")
def give(label, n, order=FIFO, all_=0, var=0, key="EA", lamp="A", ms=1500):
    save("UpdateAction", key, [all_, n, var, -20, 0, order], "", ["CH"], [0], [100, 200], [0, 200], ["=zqs" if var else "0"]); note(label); click(lamp, ms)
note("p0 three deposits: 0 and 1, then 2, then 3"); steps.append(["put", "CH", 0, 1]); steps.append(["put", "CH", 2]); steps.append(["put", "CH", 3])
give("a1 one, locked", 1)
note("a2 unlocked"); steps.append(["lock", "CH", False]); steps.append(["readf", "CH"])
give("a3 one, first in first out", 1); give("a4 one, last in first out", 1, LIFO)
give("a5 ten of two", 10)
give("a6 an amount nobody holds", 1, var=1)
save("UpdateAction", "EA", [0, 1, 0, -20, 0, FIFO], "", ["CH"], [0], [100, 200], [0, 200], ["0"])
note("a7 clicked twice at once"); click("A", 60); click("A", 1800)
note("p1 put back what came out"); steps.append(["withdrawall", "CH"]); steps.append(["put", "CH", 0, 1, 2, 3])
save("UpdateAction", "E2", [0, 1, 0, -20, 0, LIFO], "", ["CH"], [0], [100, 200], [0, 200], ["0"])
give("b1 two gives in one stack", 1, key="EB", lamp="B")
give("b2 everything", 1, all_=1); give("b3 everything, empty", 1, all_=1); give("b4 one, empty", 1)
note("c0 locked"); steps.append(["withdrawall", "CH"]); steps.append(["lock", "CH", True])
write("ctx55", ["~chest.available_amount", "~chest.locked", "~chest.is_auto_lock", "@state"], existing={"CH": "<id of the furni chest>"})
