"""A Habbo, a bot and a pet: what Users By Type picks, whom User count in Room counts, whether a
pet joins a team, and who the triggering user of Bot reaches user is.

The room holds the Habbo, the bot Robbie and the pet George, who wanders. A Username placeholder
prints every name a Users By Type selector picks; User count in Room is asked for 1, 2 and 3; a
Users By Type selector hands a pet, then the bot, to Join Team; and Robbie, told to follow the
Habbo, reaches them, with a user variable given to the stack's triggering user.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
BOT_NAME = "Robbie"
ARROWPLATE = "2147418333"  # where Robbie stood, sent back there at the end
INTERNAL = ["@team.color", "@team.score", "@team.type", "@teams.red.size"]
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def bytype(key, kind):
    save("UpdateSelector", key, [kind], d=[False, False])


def reads():
    steps.append(["readu", "self"]); steps.append(["readu", "bot"]); steps.append(["readu", "pet"]); steps.append(["readg"])


def reset():
    steps.append(["note", "reset"]); steps.append(["click", "RB", 1500])


place = [[k, "lamp_armas", 15 + n, 28] for n, k in enumerate(["A", "B", "C", "D", "RB"])]
place += [
    ["TA", "wf_trg_click_furni", 15, 30], ["SA", "wf_slc_users_bytype", 15, 30], ["MA", "wf_act_show_message", 15, 30],
    ["NA", "wf_xtra_text_output_username", 15, 30],
    ["TB", "wf_trg_click_furni", 17, 30], ["CB", "wf_cnd_user_count_in", 17, 30], ["MB", "wf_act_show_message", 17, 30],
    ["TC", "wf_trg_click_furni", 19, 30], ["SC", "wf_slc_users_bytype", 19, 30], ["EC", "wf_act_join_team", 19, 30],
    ["TD", "wf_trg_click_furni", 21, 30], ["R1", "wf_slc_users_bytype", 21, 30], ["R2", "wf_slc_users_bytype", 21, 30],
    ["R3", "wf_slc_users_bytype", 21, 30], ["ED", "wf_act_leave_team", 21, 30], ["RV", "wf_act_remove_var", 21, 30],
    ["TF", "wf_trg_says_something", 23, 30], ["EF", "wf_act_bot_follow_avatar", 23, 30],
    ["TS", "wf_trg_says_something", 24, 30], ["ES", "wf_act_bot_follow_avatar", 24, 30],
    ["TH", "wf_trg_says_something", 25, 30], ["EH", "wf_act_bot_move", 25, 30],
    ["TR", "wf_trg_bot_reached_avtr", 27, 30], ["SR", "wf_slc_users_bytype", 27, 30], ["GR", "wf_act_give_var", 27, 30],
    ["MR", "wf_act_show_message", 27, 30], ["NR", "wf_xtra_text_output_username", 27, 30],
    ["VR", "wf_var_user", 29, 30],
]

# Everything the rig relies on, at rest.
save("UpdateVariable", "VR", [0, 1], "brc")
trg("TA", "A"); bytype("SA", 1); msg("MA", "T=$(u)"); save("UpdateAddon", "NA", [1], "u\t,", us=[200])
trg("TB", "B"); save("UpdateCondition", "CB", [1, 50], d=[0]); msg("MB", "cnt")
trg("TC", "C"); bytype("SC", 2); save("UpdateAction", "EC", [1, 0], d=[0], us=[200])
trg("TD", "RB"); bytype("R1", 1); bytype("R2", 2); bytype("R3", 4)
save("UpdateAction", "ED", d=[0], us=[200])
save("UpdateAction", "RV", [1], d=[0], fs=[100], us=[200], v=["=brc"])
save("UpdateTrigger", "TF", [0, 0, 1], "zq-follow"); save("UpdateAction", "EF", [1], BOT_NAME, d=[0], us=[100, 0])
save("UpdateTrigger", "TS", [0, 0, 1], "zq-stop"); save("UpdateAction", "ES", [0], BOT_NAME, d=[0], us=[100, 0])
save("UpdateTrigger", "TH", [0, 0, 1], "zq-home"); save("UpdateAction", "EH", s=BOT_NAME, stuff=["AP"], d=[0], fs=[100], us=[100])
save("UpdateTrigger", "TR", s=BOT_NAME, us=[100]); bytype("SR", 1)
save("UpdateAction", "GR", [1, 0, 1, 0, 0, -10, 0], d=[0], fs=[0, 200], us=[0, 200], v=["=brc", "0"])
msg("MR", "R=$(u)", 200); save("UpdateAddon", "NR", [0], "u", us=[0])
for k in ["SA", "CB", "SC", "EC", "EF", "TR", "GR", "MR", "NR"]:
    steps.append(["config", k])
reset()
steps.append(["note", "0 at rest"]); reads()

# Users By Type with a Habbo, a bot and a pet in the room.
for n in [1, 2, 3, 4, 0, 5]:
    bytype("SA", n); steps.append(["note", f"t{n} Users By Type {n}"]); steps.append(["click", "A", 1800])

# User count in Room.
for lo, hi in [(1, 1), (2, 2), (3, 3), (1, 3)]:
    save("UpdateCondition", "CB", [lo, hi], d=[0]); steps.append(["note", f"c{lo}{hi} User count in Room {lo} to {hi}"])
    steps.append(["click", "B", 1800])

# A pet, then the bot, joins red.
steps.append(["note", "j1 Users By Type 2 joins red"]); steps.append(["click", "C", 1800]); reads()
reset(); reads()
bytype("SC", 4)
steps.append(["note", "j2 Users By Type 4 joins red"]); steps.append(["click", "C", 1800]); reads()
reset(); reads()

# Robbie follows the Habbo and reaches them, twice.
steps.append(["walk", 22, 24, 6000])
steps.append(["note", "r1 Robbie is told to follow the Habbo at 22,24"]); steps.append(["say", "zq-follow", 16000]); reads()
steps.append(["note", "r2 the Habbo walks to 15,22"]); steps.append(["walk", 15, 22, 12000]); reads()
steps.append(["say", "zq-stop", 2000]); steps.append(["say", "zq-home", 15000])
reset(); reads()

json.dump({"name": "ctx27", "internal": INTERNAL, "existing": {"AP": ARROWPLATE}, "place": place, "steps": steps},
          open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
