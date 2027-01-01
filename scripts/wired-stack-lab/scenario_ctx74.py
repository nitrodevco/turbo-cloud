"""What Control User Camera leaves its user: clicking users, clicking furni and using furni, each alone.

Chat is left to the user throughout, so words take the camera and give it back. Under each box the
Habbo clicks a lamp, uses it, clicks the bot, waves, dances and shows a sign.
"""
from lab import *

place += [["L", "lamp_armas", 15, 28],
          ["TL", "wf_trg_click_furni", 15, 30], ["ML", "wf_act_show_message", 15, 30],
          ["TU", "wf_trg_click_user", 17, 30], ["MU", "wf_act_show_message", 17, 30],
          ["TC", "wf_trg_says_something", 19, 30], ["EC", "wf_act_cine_control_camera", 19, 30],
          ["TS", "wf_trg_says_something", 21, 30], ["ES", "wf_act_cine_stop_camera", 21, 30]]
trg("TL", "L"); msg("ML", "clicked the lamp")
save("UpdateTrigger", "TU", [1, 0]); msg("MU", "clicked a user")
save("UpdateTrigger", "TC", [0, 0, 1], "zq-take"); save("UpdateTrigger", "TS", [0, 0, 1], "zq-give")
save("UpdateAction", "ES", [800, 0], d=[0], us=[0])

def tries(name, all_of_it=False):
    note(name + ": clicks the lamp"); click("L", 1000)
    note(name + ": uses the lamp"); use("L", 0, 1000)
    note(name + ": clicks the bot"); steps.append(["clickuser", "bot", 1000])
    if all_of_it:
        note(name + ": waves"); steps.append(["expression", 1])
        note(name + ": dances"); steps.append(["dance", 1]); steps.append(["dance", 0])
        note(name + ": shows a sign"); steps.append(["sign", 5])

tries("free", True)
for name, uses, users, furni in (("nothing", 0, 0, 0), ("use", 1, 0, 0), ("users", 0, 1, 0), ("furni", 0, 0, 1), ("all", 1, 1, 1), ("nothing again", 0, 0, 0)):
    save("UpdateAction", "EC", [0, 1, 0, 200, 800, uses, 1, 1, users, furni], d=[0], us=[0])
    note(name + ": takes the camera"); steps.append(["say", "zq-take", 2500])
    tries(name, name.startswith("nothing"))
    note(name + ": gives it back"); steps.append(["say", "zq-give", 2500])
steps.append(["skip"])
tries("free again")
write("ctx74", [], status=True, watch=["CinematicWired", "Dance", "WiredClickUserResponse"])
