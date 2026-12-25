"""ctx65's leaderboard filters again, by variables that are kept when the user leaves; and a Brighten switched off that does not move."""
from lab_tx import *
place.extend([["UV", "wf_var_user", 16, 16], ["FV", "wf_var_furni", 18, 16], ["LE", "wf_xtra_var_leaderboard", 22, 18], ["UT", "wf_var_user", 22, 18], ["HL", "wf_act_set_highlight", 18, 20], ["D", "lamp_armas", 12, 16]])
def box(key, label, kind, ints, s="", **more): note(label); save(kind, key, ints, s, **more); steps.append(["box", key])
save("UpdateVariable", "UT", [10, 1], "zqt"); save("UpdateVariable", "FV", [10, 1], "zqf")
def board(label, var, compare, literal=""): box("LE", label, "UpdateAddon", [0, 2, 0, 1, -1, -1, 1, compare, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0], "\t".join(["t", "", "aa", "bb", "", "", literal] + [""] * 10), v=[var] + ["0"] * 11)
board("l1 a kept user variable beside it, compared with 0", "=zqt", 1, "0")
board("l2 the same, not compared", "=zqt", 0)
board("l3 one of another stack, not kept", "=zqu", 1, "0")
board("l4 a kept furni variable", "=zqf", 1, "0")
save("UpdateVariable", "UV", [10, 1], "zqu")
board("l5 a kept one of another stack", "=zqu", 1, "0")
box("HL", "e1 Brighten 0, steady", "UpdateAction", [0, 4, 0, 16771584, 0, 4, 0], stuff=["D"], d=[0], fs=[100], us=[0, 0])
write("ctx66", INTERNAL, existing=CHEST)
