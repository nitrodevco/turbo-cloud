"""Saves Habbo's editors never write: whether each is taken or refused, and what the box then
holds (its editor opened again).

Every probe saves one box and reads its configuration back. A control save the editor does
write comes first for each box, so a refusal is the value's and not the box's. A few probes
also run: Triggerer Matches with a user type of 3, 0 and 5, User Direction with no direction
ticked, Show Message with an emoji, and Give Variable with a high word of 5.
"""
import json, os, sys

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def probe(label, kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=()):
    steps.append(["note", label])
    save(kind, key, ints, s, stuff, d, fs, us, v)
    steps.append(["config", key])


def run(label, button, wait=1800):
    steps.append(["note", label]); steps.append(["click", button, wait])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


C, A, S, V, E = "UpdateCondition", "UpdateAddon", "UpdateSelector", "UpdateVariable", "UpdateAction"

place = [[k, "lamp_armas", 15 + n, 18] for n, k in enumerate(["BA", "BB", "BC", "BD", "BE"])]
place += [
    # Variables the probes name.
    ["VZF", "wf_var_furni", 15, 20], ["VZN", "wf_var_furni", 16, 20], ["VZU", "wf_var_user", 17, 20],
    ["VZG", "wf_var_room", 18, 20], ["VZC", "wf_var_context", 19, 20], ["VZP", "wf_var_pointer", 20, 20],
    ["VZE", "wf_var_echo", 21, 20], ["VZR", "wf_var_reference", 22, 20],
    ["NL", "wf_xtra_var_lvlup_system", 17, 20], ["NT", "wf_xtra_var_time_util", 17, 20],
    # Stacks that run.
    ["TA", "wf_trg_click_furni", 15, 22], ["CT", "wf_cnd_triggerer_match", 15, 22], ["MA", "wf_act_show_message", 15, 22],
    ["TB", "wf_trg_click_furni", 16, 22], ["CD", "wf_cnd_actor_dir", 16, 22], ["MB", "wf_act_show_message", 16, 22],
    ["TC", "wf_trg_click_furni", 17, 22], ["ME", "wf_act_show_message", 17, 22],
    ["TE", "wf_trg_click_furni", 18, 22], ["EG", "wf_act_give_var", 18, 22],
    ["TD", "wf_trg_click_furni", 19, 22], ["ER", "wf_act_remove_var", 19, 22],
    # Boxes saved alone.
    ["CA", "wf_cnd_var_age_match", 21, 22], ["CL", "wf_cnd_time_less_than", 22, 22], ["CM", "wf_cnd_time_more_than", 23, 22],
    ["CH", "wf_cnd_has_var", 24, 22], ["CV", "wf_cnd_var_val_match", 25, 22], ["CZ", "wf_cnd_match_time", 26, 22],
    ["CY", "wf_cnd_match_date", 27, 22],
    ["NU", "wf_xtra_text_output_username", 21, 23], ["NI", "wf_xtra_text_input_variable", 22, 23],
    ["NV", "wf_xtra_text_output_variable", 23, 23], ["NF", "wf_xtra_filter_users_by_var", 24, 23],
    ["SN", "wf_slc_furni_neighborhood", 21, 24], ["SA", "wf_slc_furni_area", 22, 24], ["SW", "wf_slc_furni_with_var", 23, 24],
    ["SU", "wf_slc_users_byname", 24, 24], ["SB", "wf_slc_users_byaction", 25, 24],
    ["EM", "wf_act_show_message", 21, 25], ["EP", "wf_act_give_score", 22, 25], ["EH", "wf_act_set_highlight", 23, 25],
    ["EL", "wf_act_log", 24, 25], ["ED", "wf_act_send_dataframe", 25, 25],
]

# The variables.
save(V, "VZF", [1, 1], "zf"); save(V, "VZN", [0, 1], "zn"); save(V, "VZU", [0, 1], "zu")
save(V, "VZG", [1], "zg"); save(V, "VZC", [1], "zc")

# Variables.
probe("v1 control: Pointer to the context variable zc", V, "VZP", [0], "zp", v=["=zc"])
probe("v2 control: Echo of zf", V, "VZE", [], "ze", v=["=zf"])
probe("v3 Echo of the pointer zp", V, "VZE", [], "ze2", v=["=zp"])
probe("v4 Pointer to the furni variable zf", V, "VZP", [0], "zp2", v=["=zf"])
probe("v5 From Another Room without a variable", V, "VZR", [1], "zr", v=["0"])
probe("v6 From Another Room with no variable id at all", V, "VZR", [1], "zr2")

# Conditions.
probe("c1 control: Variable Age higher than 5 s", C, "CA", [0, 2, 0, 0, 5, 1, 0, -10], stuff=["BA"], d=[0], fs=[100, 200], us=[0, 200], v=["=zf", "0"])
probe("c2 Variable Age equals 5 s", C, "CA", [0, 1, 0, 0, 5, 1, 0, -10], stuff=["BA"], d=[0], fs=[100, 200], us=[0, 200], v=["=zf", "0"])
for t in [1201, 1202, 5000, 1, 0]:
    probe(f"c3 Less Than x Secs {t}", C, "CL", [t])
for t in [0, 5000]:
    probe(f"c4 More Than x Secs {t}", C, "CM", [t])
probe("c5 control: Has Variable zf on BA", C, "CH", [0], stuff=["BA"], d=[0], fs=[100], us=[0], v=["=zf"])
probe("c6 Has Variable @class_id (always available) on BA", C, "CH", [0], stuff=["BA"], d=[0], fs=[100], us=[0], v=["=@class_id"])
probe("c7 control: Variable Value zf > 0", C, "CV", [0, 2, 0, 0, 0, -10, 0], stuff=["BA"], d=[0], fs=[100, 200], us=[0, 200], v=["=zf", "0"])
probe("c8 Variable Value zn (no value) > 0", C, "CV", [0, 2, 0, 0, 0, -10, 0], stuff=["BA"], d=[0], fs=[100, 200], us=[0, 200], v=["=zn", "0"])
probe("c9 control: Time Matches, no timezone", C, "CZ", [0] * 9, "")
probe("c10 Time Matches, timezone Mars/Olympus", C, "CZ", [0] * 9, "Mars/Olympus")
probe("c11 Time Matches, timezone Europe/Helsinki", C, "CZ", [0] * 9, "Europe/Helsinki")
probe("c12 Date Matches, timezone Mars/Olympus", C, "CY", [0, 0, 127, 1, 1, 4095, 0, 0], "Mars/Olympus")
for name in ["a" * 30, "a" * 31, "a" * 32, "a" * 33]:
    probe(f"c13 Triggerer Matches, a name of {len(name)}", C, "CT", [1], name, d=[0], us=[0, 101])

# Triggerer Matches and User Direction, run.
save("UpdateTrigger", "TA", stuff=["BA"], fs=[100]); msg("MA", "tm")
for t in [1, 2, 3, 0, 5, 8]:
    probe(f"r1 Triggerer Matches type {t}", C, "CT", [t], d=[0], us=[0, 101])
    run(f"r1 the Habbo clicks, type {t}", "BA")
save("UpdateTrigger", "TB", stuff=["BB"], fs=[100]); msg("MB", "dir")
for m in [255, 0, 256, 511]:
    probe(f"r2 User Direction mask {m}", C, "CD", [m], d=[0], us=[0])
    run(f"r2 the Habbo clicks, mask {m}", "BB")
save("UpdateTrigger", "TC", stuff=["BC"], fs=[100])
save("UpdateTrigger", "TE", stuff=["BE"], fs=[100]); save("UpdateTrigger", "TD", stuff=["BD"], fs=[100])
save(E, "ER", [0], stuff=["BA"], d=[0], fs=[100], us=[0], v=["=zf"])
for hi, lo in [(0, 7), (5, 7), (-1, 7), (-1, -7), (7, 0)]:
    probe(f"r4 Give Variable zf to BA, high word {hi}, value {lo}", E, "EG", [0, hi, lo, 0, 0, -10, 0], stuff=["BA"], d=[0], fs=[100, 200], us=[0, 200], v=["=zf", "0"])
    run(f"r4 give, high word {hi}", "BE"); steps.append(["readf", "BA"]); run("r4 remove", "BD", 1500)

# Add-ons.
for label, ints, s in [("control: one name", [0], "u"), ("upper case", [0], "ABC"), ("35 characters", [0], "a" * 35),
                       ("41 characters", [0], "a" * 41), ("empty", [0], ""), ("show all, empty delimiter", [1], "u\t"),
                       ("one name, a tab and more", [0], "u\tx")]:
    probe(f"a1 Username placeholder, {label}", A, "NU", ints, s, us=[0])
probe("a2 control: capturer of zc", A, "NI", [0], "cap", v=["=zc"])
probe("a2 capturer of zc, a tab and more", A, "NI", [0], "cap\tx", v=["=zc"])
probe("a2 capturer of the furni variable zf", A, "NI", [0], "cap", v=["=zf"])
probe("a3 control: Variable placeholder zf, show all", A, "NV", [1, 0, 0], "v\t,", stuff=["BA"], fs=[100], us=[0], v=["=zf"])
probe("a3 Variable placeholder zg (global), show all", A, "NV", [1, -10, 0], "v\t,", fs=[100], us=[0], v=["=zg"])
probe("a3 Variable placeholder zc (context), show all", A, "NV", [1, -20, 0], "v\t,", fs=[100], us=[0], v=["=zc"])
probe("a3 Variable placeholder zf, text mode, no connector", A, "NV", [0, 0, 1], "v", stuff=["BA"], fs=[100], us=[0], v=["=zf"])
probe("a4 control: filter users by zu", A, "NF", [10, 0, 0, 1], us=[0], fs=[100], v=["=zu", "0"])
probe("a4 filter users by the furni variable zf", A, "NF", [10, 0, 0, 1], us=[0], fs=[100], v=["=zf", "0"])
probe("a5 control: Level-up linear", A, "NL", [0, 1, 100, 50, 50])
probe("a5 Level-up linear, step 0", A, "NL", [0, 1, 0, 50, 50])
probe("a5 Level-up linear, step 200000", A, "NL", [0, 1, 200000, 50, 50])
probe("a5 Level-up linear with a table", A, "NL", [0, 1, 100, 50, 50], "1=10\n2=20")
probe("a5 Level-up mask 65535", A, "NL", [65535, 1, 100, 50, 50])
probe("a6 control: Time Utilities", A, "NT", [0, 1])
probe("a6 Time Utilities mask 65535", A, "NT", [65535, 1])
probe("a6 Time Utilities unit 5", A, "NT", [0, 5])

# Selectors.
NB = [1, 0, 0, 33554431] + [0] * 14
probe("s1 control: neighbourhood as fresh", S, "SN", NB, d=[False, False], fs=[100], us=[0])
probe("s1 neighbourhood of 16 ints", S, "SN", NB[:16], d=[False, False], fs=[100], us=[0])
probe("s1 neighbourhood of 3 ints", S, "SN", NB[:3], d=[False, False], fs=[100], us=[0])
probe("s1 neighbourhood, root at 100, 0", S, "SN", [1, 100, 0] + NB[3:], d=[False, False], fs=[100], us=[0])
probe("s1 neighbourhood, every bit set", S, "SN", NB[:3] + [-1] * 15, d=[False, False], fs=[100], us=[0])
for ints in [[5, 5, 2, 3], [5, 5, 0, 3], [0, 0, 0, 3], [0, 0, 0, 0]]:
    probe(f"s2 area {ints}", S, "SA", ints, d=[False, False])
probe("s3 control: with zf = 7", S, "SW", [1, 1, 0, 7, -10, 0], d=[False, False], fs=[100], us=[0], v=["=zf", "0"])
probe("s3 with zf = 5 * 2^32 + 7", S, "SW", [1, 1, 5, 7, -10, 0], d=[False, False], fs=[100], us=[0], v=["=zf", "0"])
probe("s3 with zf, same holder without a variable", S, "SW", [2, 0, 0, 0, -10, 1], d=[False, False], fs=[100], us=[0], v=["=zf", "0"])
probe("s3 with zf, five ints", S, "SW", [2, 0, 0, 0, -10], d=[False, False], fs=[100], us=[0], v=["=zf", "0"])
names = [f"n{i}" for i in range(1, 22)]
probe("s4 control: 20 names", S, "SU", [], "\t".join(names[:20]), d=[False, False])
probe("s4 21 names", S, "SU", [], "\t".join(names), d=[False, False])
probe("s4 20 names and 3 blank", S, "SU", [], "\t".join(names[:10] + ["", ""] + names[10:20] + [""]), d=[False, False])
probe("s4 a name of 31", S, "SU", [], "a" * 31, d=[False, False])
probe("s5 control: sign 5", S, "SB", [10], "5", d=[False, False])
probe("s5 wave with the text 5", S, "SB", [0], "5", d=[False, False])
probe("s5 wave with the text dance 2", S, "SB", [0], "dance 2", d=[False, False])

# Effects.
probe("e1 control: Show Message", E, "EM", [0, 202, -1], "x", d=[0], us=[0])
probe("e1 Show Message with a fourth int", E, "EM", [0, 202, -1, 99], "x", d=[0], us=[0])
probe("e2 control: Give Points 5", E, "EP", [5, 0], d=[0], us=[0])
probe("e2 Give Points 0", E, "EP", [0, 0], d=[0], us=[0])
probe("e2 Give Points -5", E, "EP", [-5, 0], d=[0], us=[0])
for label, ints in [("control: outline", [0, 0, 100, 16771584, 0, 4, 0]), ("steady brighten", [0, 4, 100, 16771584, 0, 4, 0]),
                    ("strength 250", [0, 0, 250, 16771584, 1, 4, 0]), ("colour past 24 bits", [0, 0, 100, 0x1FFFFFF, 1, 4, 0]),
                    ("type 9", [0, 9, 100, 16771584, 1, 4, 0]), ("darken at 37", [0, 2, 37, 16771584, 1, 4, 0])]:
    probe(f"e3 Set Highlight, {label}", E, "EH", ints, stuff=["BA"], d=[0], fs=[100], us=[0, 0])
probe("e4 control: Write to logs", E, "EL", [0], "L", d=[0])
probe("e4 Write to logs with a placeholder", E, "EL", [0], "L=$(u)", d=[0])
probe("e5 Send Link Dataframe of 4 ints", E, "ED", [0, 0, 0, -20], "", d=[0], fs=[100] + [200] * 12, us=[0] * 12, v=["0"] * 12)

# Habbo answered neither of these with five ints in the first run, and nothing for a while
# after; the editor sends two ints for a manual table.
probe("a5 control: Level-up manual table", A, "NL", [0, 0], "1=10\n2=20")
probe("a5 Level-up manual table with a blank line", A, "NL", [0, 0], "1=10\n\n2=20")
steps.append(["wait", 30000])

# Last: Habbo answered nothing to this save in the first run and then nothing for about a
# minute, so it comes after everything else, with a control save once it is over.
probe("r3 Show Message with an emoji", E, "ME", [0, 202, -1], "hi \U0001F600 there", d=[0], us=[0])
run("r3 the Habbo clicks", "BC")
steps.append(["wait", 60000])
probe("r3 control after the emoji: Show Message", E, "ME", [0, 202, -1], "after", d=[0], us=[0])
run("r3 the Habbo clicks after", "BC")

scenario = {"name": "ctx29", "place": place, "steps": steps}
# "python scenario_ctx29.py b <note>" goes on from that note into out-ctx29b.json.
if len(sys.argv) > 2:
    scenario["part"] = sys.argv[1]
    scenario["from"] = next(i for i, st in enumerate(steps) if st == ["note", sys.argv[2]]) + 1
json.dump(scenario, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
