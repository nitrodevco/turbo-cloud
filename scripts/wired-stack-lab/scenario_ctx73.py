"""User Says Keyword with "Only the room owner can trigger": the owner, and the room's bot.

A bot's line fires the trigger like a user's, so it stands in for someone who is not the owner.
Each trigger also toggles a lamp: a whisper to the one who triggered it reaches no bot.
"""
from lab import *

BOT_NAME = "Robbie"
place += [["LB", "lamp_armas", 15, 28], ["LW", "lamp_armas", 16, 28],
          ["TB", "wf_trg_click_furni", 15, 30], ["EB", "wf_act_bot_talk", 15, 30],
          ["TK", "wf_trg_says_something", 18, 30], ["MK", "wf_act_show_message", 18, 30],
          ["TA", "wf_trg_says_something", 20, 30], ["MA", "wf_act_show_message", 20, 30],
          ["ELW", "wf_act_toggle_state", 18, 30], ["LA", "lamp_armas", 17, 28],
          ["ELA", "wf_act_toggle_state", 20, 30]]
trg("TB", "LB")
save("UpdateAction", "EB", [0, -1, 0], BOT_NAME + "\tzq-own", d=[0], us=[100])
msg("MK", "heard by the first"); msg("MA", "heard by anyone")
save("UpdateTrigger", "TA", [0, 0, 0], "zq-own")
for effect, lamp in (("ELW", "LW"), ("ELA", "LA")):
    save("UpdateAction", effect, stuff=[lamp], d=[0], fs=[100])
for owner in (0, 1):
    save("UpdateTrigger", "TK", [owner, 0, 0], "zq-own")
    for n in range(2):
        note(f"o{owner} the owner says it"); steps.append(["say", "zq-own", 4500])
        note(f"o{owner} the bot says it"); click("LB", 4500)
write("ctx73", [], status=True)
