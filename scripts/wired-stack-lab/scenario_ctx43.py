"""How many wired messages reach a player in half a minute: ten Show Message boxes in a stack, to that player and to everyone."""
from lab import *
place += [["A", "lamp_armas", 12, 11], ["B", "lamp_armas", 13, 11], ["TA", "wf_trg_click_furni", 12, 13], ["TB", "wf_trg_click_furni", 14, 13]]
trg("TA", "A"); trg("TB", "B")
for n in range(10):
    place.append([f"MA{n}", "wf_act_show_message", 12, 13]); place.append([f"MB{n}", "wf_act_show_message", 14, 13])
    save("UpdateAction", f"MA{n}", [0, 202, -1], f"a{n}", d=[0], us=[0])
    save("UpdateAction", f"MB{n}", [1, 202, -1], f"b{n}", d=[0], us=[0])
steps.append(["wait", 3000])
note("n1 fifty to me"); [click("A", 700) for _ in range(5)]
note("n2 seventy to everyone"); [click("B", 700) for _ in range(7)]
note("n3 to me again before the half minute is over"); click("A", 1500)
note("n4 as it ends"); [click("A", 1000) for _ in range(28)]
write("ctx43", [])
