"""Follow-up to ctx25, with its furni and saves: the order of several dataframes sent in one run,
a variable's text where no furni holds it and its text connector has a fallback, an empty
message, a context variable read where nobody gave it, and a number past 64 bits.

ctx25: what Send Link Dataframe sends and what Receive Link Dataframe makes of it, in one room.

One Link on a network the room made, receiving its own room's messages. A Link Speaker beside it
says every dataframe that goes through, row by row, so each probe shows what was sent. A receive
stack maps three keys: a and b to the placeholders pa and pb, c to the context variable dcv, and
prints them with $(trigger_text). A Receive Link Message stack on the same Link prints whether a
dataframe fires it too.

The rows read globals with and without text connectors (dgv has "1=one", "2=two" and "_=many",
dhv none), a furni variable that three furni hold with 10, 20 and 30 (several holders), the same
variable on a furni that does not hold it, a user variable of the user who clicked, and custom
messages, some of them numbers, some not, into the context variable.
"""
import json, os

DIR = os.path.dirname(os.path.abspath(__file__))
steps = []
FURNI, USER, GLOBAL, CONTEXT = 0, 1, -10, -20
NUMBER, VALUE, TEXT, MESSAGE = 0, 1, 2, 3
TRIGGERING, PICKED, SECOND, SELECTOR = 0, 100, 101, 200


def save(kind, key, ints=(), s="", stuff=(), d=(), fs=(), us=(), v=(), stuff2=()):
    steps.append(["save", kind, key, list(ints), s, list(stuff), list(d), list(fs), list(us), list(v), [], list(stuff2)])


def click(button, wait=2500):
    steps.append(["click", button, wait])


def note(label):
    steps.append(["note", label])


def trg(key, *picks):
    save("UpdateTrigger", key, stuff=picks, fs=[PICKED])


def msg(key, text, us=0):
    save("UpdateAction", key, [0, 202, -1], text, d=[0], us=[us])


def setg(key, var, value):
    save("UpdateAction", key, [GLOBAL, 0, 0, 0 if value >= 0 else -1, value, -10, 0], d=[0], fs=[100, 200], us=[0, 200], v=["=" + var, "0"])


def setf(key, holder, value):
    save("UpdateAction", key, [FURNI, 0, 0, 0, value, -10, 0], stuff=[holder], d=[0], fs=[100, 200], us=[0, 200], v=["=dfv", "0"])


def send(key, rows, picks2=()):
    """rows: (key, mode, literal, target, variable or None, text, furni source, user source)."""
    ints, text, ids, fs, us = [len(rows)], [], [], [PICKED], []
    for k, mode, literal, target, var, message, f, u in rows:
        ints += [mode, literal, target]
        text.append([k, message])
        ids.append("=" + var if var else "0")
        fs.append(f)
        us.append(u)
    for _ in range(12 - len(rows)):
        ints += [0, 0, CONTEXT]
        ids.append("0")
        fs.append(SELECTOR)
        us.append(TRIGGERING)
    body = json.dumps(text, separators=(",", ":")) if rows else ""
    save("UpdateAction", key, ints, body, stuff=["LK"], d=[0], fs=fs, us=us, v=ids, stuff2=picks2)


def num(k, value):
    return (k, NUMBER, value, CONTEXT, None, "", SELECTOR, TRIGGERING)


def var(k, mode, target, name, f=SELECTOR, u=TRIGGERING):
    return (k, mode, 0, target, name, "", f, u)


def text(k, message):
    return (k, MESSAGE, 0, CONTEXT, None, message, SELECTOR, TRIGGERING)


def probe(label, rows, picks2=(), times=1):
    send("SD", rows, picks2)
    for n in range(times):
        note(label if times == 1 else f"{label} ({n + 1})")
        click("bS")


H = ["H1", "H2", "H3"]
place = [[k, "lamp_armas", 16 + n, 2] for n, k in enumerate(H)]
place += [
    ["VF", "wf_var_furni", 19, 2], ["VG", "wf_var_room", 20, 2], ["TC", "wf_xtra_var_text_connector", 20, 2],
    ["VH", "wf_var_room", 21, 2], ["VC", "wf_var_context", 22, 2], ["VU", "wf_var_user", 23, 2],
    ["LK", "wf_link", 24, 2], ["SPK", "wf_xtra_link_speaker", 25, 2],
    ["TF", "wf_xtra_var_text_connector", 19, 2],
]
BUTTONS = {"bS": 16, "b2": 17, "bV": 20, "bF": 21, "bH": 22, "bU": 23}
place += [[k, "lamp_armas", x, 6] for k, x in BUTTONS.items()]
place += [
    ["STT", "wf_trg_click_furni", 16, 4], ["SD", "wf_act_send_dataframe", 16, 4], ["SO", "wf_xtra_text_output_variable", 16, 4],
    ["S2T", "wf_trg_click_furni", 17, 4], ["SDA", "wf_act_send_dataframe", 17, 4], ["SDB", "wf_act_send_dataframe", 17, 4],
    ["SDC", "wf_act_send_dataframe", 17, 4],
    ["RT", "wf_trg_receive_dataframe", 18, 4], ["RSU", "wf_slc_users_bytype", 18, 4], ["RO", "wf_xtra_text_output_variable", 18, 4],
    ["RM", "wf_act_show_message", 18, 4],
    ["MT", "wf_trg_receive_message", 19, 4], ["MSU", "wf_slc_users_bytype", 19, 4], ["MM", "wf_act_show_message", 19, 4],
    ["VT", "wf_trg_click_furni", 20, 4], ["CG", "wf_act_change_var_val", 20, 4], ["CH", "wf_act_change_var_val", 20, 4],
    ["FT", "wf_trg_click_furni", 21, 4], ["FG", "wf_act_give_var", 21, 4],
    ["HT", "wf_trg_click_furni", 22, 4], ["S1", "wf_act_change_var_val", 22, 4], ["S2", "wf_act_change_var_val", 22, 4],
    ["S3", "wf_act_change_var_val", 22, 4],
    ["UT", "wf_trg_click_furni", 23, 4], ["UG", "wf_act_give_var", 23, 4],
]

save("UpdateVariable", "VF", [1, 1], "dfv")
save("UpdateVariable", "VG", [1], "dgv")
save("UpdateAddon", "TC", s="1=one\n2=two\n_=many")
save("UpdateVariable", "VH", [1], "dhv")
save("UpdateVariable", "VC", [1], "dcv")
save("UpdateVariable", "VU", [0, 1], "duv")
save("UpdateAddon", "SPK", [1, 1], stuff=["LK"])

trg("STT", "bS")
save("UpdateAddon", "SO", [0, GLOBAL, 0], "g", fs=[100], us=[0], v=["=dgv"])
trg("S2T", "b2")
send("SDA", [num("a", 1)])
send("SDB", [num("b", 2)])
save("UpdateTrigger", "RT", [3, 0, 0, 1] + [0] * 9, json.dumps([["a", "pa"], ["b", "pb"], ["c", ""]], separators=(",", ":")),
     stuff=["LK"], fs=[PICKED], v=["0", "0", "=dcv"] + ["0"] * 9)
save("UpdateSelector", "RSU", [1], d=[False, False])
save("UpdateAddon", "RO", [0, CONTEXT, 0], "cv", fs=[100], us=[0], v=["=dcv"])
msg("RM", "R a=$(pa) b=$(pb) cv=$(cv) t=$(trigger_text)", 200)
save("UpdateTrigger", "MT", stuff=["LK"], fs=[PICKED])
save("UpdateSelector", "MSU", [1], d=[False, False])
msg("MM", "M=$(trigger_text)", 200)
trg("VT", "bV"); setg("CG", "dgv", 7); setg("CH", "dhv", 4)
trg("FT", "bF"); save("UpdateAction", "FG", [FURNI, 0, 0, 0, 0, -10, 0], stuff=H, d=[0], fs=[100, 200], us=[0, 200], v=["=dfv", "0"])
trg("HT", "bH"); setf("S1", "H1", 10); setf("S2", "H2", 20); setf("S3", "H3", 30)
trg("UT", "bU"); save("UpdateAction", "UG", [USER, 0, 5, 0, 0, -10, 0], d=[0], fs=[0, 200], us=[0, 200], v=["=duv", "0"])

steps.append(["link", "LK", "zqdf"]); steps.append(["wait", 3000])
note("setup: dgv 7, dhv 4, dfv on H1 H2 H3 with 10 20 30, duv 5 on the clicking user")
click("bV"); click("bF"); click("bH"); click("bU")

for n in range(5):
    note(f"e1 two sends in one run, a (lower) then b ({n + 1})"); click("b2")
send("SDC", [num("c", 3)])
for n in range(3):
    note(f"e2 three sends in one run, a b c bottom to top ({n + 1})"); click("b2")
send("SDA", []); send("SDB", []); send("SDC", [])

save("UpdateAddon", "TF", s="_=fb")
probe("e3 dfv (connector _=fb) as text on the clicked button, which holds none, and on H1 (10); as value on the button",
      [var("a", TEXT, FURNI, "dfv", TRIGGERING), var("b", TEXT, FURNI, "dfv", SECOND), var("c", VALUE, FURNI, "dfv", TRIGGERING)], picks2=["H1"])
save("UpdateAddon", "TF", s="")
probe("e4 the context variable dcv, which the sending stack never gave: value, text", [var("a", VALUE, CONTEXT, "dcv"), var("b", TEXT, CONTEXT, "dcv")])
probe("e5 an empty message into a and into c", [text("a", ""), text("c", "")])
probe("e6 99999999999999999999 into c", [text("c", "99999999999999999999")])
probe("e7 -0 into c, and 007 into a", [text("c", "-0"), text("a", "007")])

msg("RM", "off", 201); msg("MM", "off", 201)
steps.append(["unlink", "LK"])

json.dump({"name": "ctx26", "place": place, "steps": steps}, open(os.path.join(DIR, "scenario.json"), "w"))
print(len(place), len(steps))
