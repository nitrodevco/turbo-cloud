"""Teams and scores: who is on which team, what a score moves, and what the boxes that ask see.

After every probe the Habbo's, the bot's and the room's variables are read, Habbo's own team
variables among them.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
SELF, BOT = "self", "bot"  # the recorder reads their indexes in the room
steps = []
INTERNAL = ["@team.color", "@team.score", "@team.type"] + [
    f"@teams.{c}.{w}" for c in ("red", "green", "blue", "yellow") for w in ("score", "size")
]


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[100])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def probe(label, button, wait=1500, times=1):
    steps.append(["note", label])
    for _ in range(times):
        steps.append(["click", button, wait])
    steps.append(["readu", SELF]); steps.append(["readu", BOT]); steps.append(["readg"])


def join(team, kind=0, us=0):
    save("UpdateAction", "EJ", [team, kind], d=[0], us=[us])


BUTTONS = ["A", "B", "C", "D", "E", "F", "G", "H", "I", "J"]
place = [[k, "lamp_armas", 1 + n, 26] for n, k in enumerate(BUTTONS)]
place += [
    ["GC", "wf_game_upcounter1", 12, 26],
    ["TJ", "wf_trg_click_furni", 2, 28], ["SJ", "wf_slc_users_bytype", 2, 28], ["EJ", "wf_act_join_team", 2, 28],
    ["TL", "wf_trg_click_furni", 4, 28], ["SL", "wf_slc_users_bytype", 4, 28], ["EL", "wf_act_leave_team", 4, 28],
    ["TC", "wf_trg_click_furni", 6, 28], ["SC", "wf_slc_users_bytype", 6, 28], ["CC", "wf_cnd_actor_in_team", 6, 28], ["CM", "wf_act_show_message", 6, 28],
    ["TS", "wf_trg_click_furni", 8, 28], ["SS", "wf_slc_users_team", 8, 28], ["SM", "wf_act_show_message", 8, 28], ["SN", "wf_xtra_text_output_username", 8, 28],
    ["TG", "wf_trg_click_furni", 10, 28], ["SG", "wf_slc_users_bytype", 10, 28], ["EG", "wf_act_give_score", 10, 28],
    ["TK", "wf_trg_click_furni", 12, 28], ["EK", "wf_act_give_score_tm", 12, 28],
    ["TX", "wf_trg_score_achieved", 14, 28], ["XM", "wf_act_show_message", 14, 28],
    ["TH", "wf_trg_click_furni", 16, 28], ["HC", "wf_cnd_team_has_score", 16, 28], ["HM", "wf_act_show_message", 16, 28],
    ["TW", "wf_trg_click_furni", 18, 28], ["WC", "wf_cnd_team_has_rank", 18, 28], ["WM", "wf_act_show_message", 18, 28],
    ["TI", "wf_trg_click_furni", 20, 28], ["EI", "wf_act_control_clock", 20, 28],
    ["TY", "wf_trg_game_starts", 22, 28], ["YM", "wf_act_show_message", 22, 28],
    ["TZ", "wf_trg_game_ends", 24, 28], ["ZM", "wf_act_show_message", 24, 28],
]

trg("TJ", "A"); save("UpdateSelector", "SJ", [4], d=[False, False]); join(1)
trg("TL", "B"); save("UpdateSelector", "SL", [4], d=[False, False]); save("UpdateAction", "EL", d=[0], us=[0])
trg("TC", "C"); save("UpdateSelector", "SC", [4], d=[False, False])
save("UpdateCondition", "CC", [0], d=[0], us=[0]); msg("CM", "on-team")
trg("TS", "D"); save("UpdateSelector", "SS", [0], d=[False, False]); msg("SM", "T=$(u)"); save("UpdateAddon", "SN", [1], "u\t,", us=[200])
trg("TG", "E"); save("UpdateSelector", "SG", [4], d=[False, False]); save("UpdateAction", "EG", [5, 0], d=[0], us=[0])
trg("TK", "F"); save("UpdateAction", "EK", [5, 0, 1], d=[0])
save("UpdateTrigger", "TX", [10, 0]); msg("XM", "achieved")
trg("TH", "G"); save("UpdateCondition", "HC", [1, 10, 2], d=[0], us=[0]); msg("HM", "has-score")
trg("TW", "H"); save("UpdateCondition", "WC", [1, 0], d=[0], us=[0]); msg("WM", "has-rank")
trg("TI", "I"); save("UpdateAction", "EI", [0], stuff=["GC"], d=[0], fs=[100])
save("UpdateTrigger", "TY"); msg("YM", "game-starts")
save("UpdateTrigger", "TZ"); msg("ZM", "game-ends")

steps.append(["note", "0 nobody is on a team"]); steps += [["readu", SELF], ["readu", BOT], ["readg"]]

# Joining and leaving.
probe("j1 the Habbo joins red", "A")
probe("j1b and joins red again", "A")
join(2); probe("j2 joins green while on red", "A")
join(3, 1); probe("j3 joins blue, team type 1", "A")
join(4, 2); probe("j4 joins yellow, team type 2", "A")
join(3, 0, 200); probe("j5 the selector's bots join blue", "A")
join(1); probe("j6 the Habbo joins red", "A")

# Who is on a team.
for label, team, us, q in [("c1 triggering user on any team", 0, 0, 0), ("c2 on red", 1, 0, 0), ("c3 on green", 2, 0, 0),
                           ("c4 the selector's bots on blue, all", 3, 200, 0), ("c5 the selector's bots on red, any", 1, 200, 1),
                           ("c6 the signal's users outside a signal on red, all", 1, 201, 0)]:
    save("UpdateCondition", "CC", [team], d=[q], us=[us]); probe(label, "C")
msg("CM", "off", 201)
for label, team in [("s1 Users On Team, any team", 0), ("s2 red", 1), ("s3 blue", 3), ("s4 yellow, which nobody is on", 4)]:
    save("UpdateSelector", "SS", [team], d=[False, False]); probe(label, "D")
msg("SM", "off", 201)

# Scores with no game running.
probe("g1 give the Habbo 5 points, no game running", "E")
probe("g2 and 5 more: 10 is the score Score Achieved waits for", "E")
probe("g3 and 5 more", "E")
save("UpdateAction", "EG", [5, 0], d=[0], us=[200]); probe("g4 give the selector's bots 5 points", "E")
save("UpdateAction", "EG", [-3, 0], d=[0], us=[0]); probe("g5 give the Habbo -3 points", "E")
save("UpdateAction", "EG", [5, 1], d=[0], us=[0]); probe("g6 5 points, once per game, three clicks", "E", times=3)
save("UpdateAction", "EG", [5, 2], d=[0], us=[0]); probe("g7 5 points, twice per game, three clicks", "E", times=3)
probe("k1 give team red 5 points", "F")
save("UpdateAction", "EK", [5, 0, 4], d=[0]); probe("k2 give team yellow 5 points, which nobody is on", "F")
save("UpdateAction", "EK", [5, 1, 2], d=[0]); probe("k3 give team green 5 points, once per game, twice", "F", times=2)
save("UpdateAction", "EK", [5, 0, 1], d=[0])

# What the team conditions see.
for label, ints in [("h1 red has more than 10", [1, 10, 2]), ("h2 red has less than 10", [1, 10, 0]), ("h3 the triggerer's team has more than 10", [0, 10, 2]),
                    ("h4 yellow equals 5", [4, 5, 1]), ("h5 green has more than 0", [2, 0, 2])]:
    save("UpdateCondition", "HC", ints, d=[0], us=[0]); probe(label, "G")
msg("HM", "off", 201)
for label, ints in [("w1 red is 1st", [1, 0]), ("w2 red is 2nd", [1, 1]), ("w3 the triggerer's team is 1st", [0, 0]), ("w4 blue is 2nd", [3, 1]),
                    ("w5 yellow is 4th", [4, 3]), ("w6 green is 3rd", [2, 2])]:
    save("UpdateCondition", "WC", ints, d=[0], us=[0]); probe(label, "H")
msg("WM", "off", 201)

# A game: start, score, stop, start again.
probe("p1 the game counter is started", "I", wait=2500)
save("UpdateAction", "EG", [5, 0], d=[0], us=[0]); probe("p2 5 points in a running game", "E")
save("UpdateAction", "EG", [5, 1], d=[0], us=[0]); probe("p3 5 points, once per game, three clicks", "E", times=3)
save("UpdateAction", "EI", [3], stuff=["GC"], d=[0], fs=[100]); probe("p4 the counter is paused", "I", wait=2500)
save("UpdateAction", "EG", [5, 0], d=[0], us=[0]); probe("p5 5 points in a paused game", "E")
save("UpdateAction", "EI", [4], stuff=["GC"], d=[0], fs=[100]); probe("p6 the counter is resumed", "I", wait=2500)
save("UpdateAction", "EI", [1], stuff=["GC"], d=[0], fs=[100]); probe("p7 the counter is stopped", "I", wait=2500)
probe("p8 5 points after the game", "E")
save("UpdateAction", "EI", [0], stuff=["GC"], d=[0], fs=[100]); probe("p9 the counter is started again", "I", wait=2500)
save("UpdateAction", "EG", [5, 1], d=[0], us=[0]); probe("p10 5 points, once per game, in the new game, twice", "E", times=2)
save("UpdateAction", "EI", [2], stuff=["GC"], d=[0], fs=[100]); probe("p11 the counter is reset", "I", wait=2500)

# Leaving.
probe("l1 the Habbo leaves", "B")
save("UpdateAction", "EL", d=[0], us=[200]); probe("l2 the selector's bots leave", "B")
probe("l3 the Habbo, on no team, is given 5 points", "E")
msg("XM", "off", 201); msg("YM", "off", 201); msg("ZM", "off", 201)

json.dump({"name": "ctx11", "internal": INTERNAL, "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
