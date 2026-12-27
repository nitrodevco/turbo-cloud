"""User Walks On Furni with and without "Also trigger on each step across the same furni".

Two football pitches of 3x3 lie side by side in the way of row 5. Each has a Walks On of its own,
and a Walks Off, which whispers its furni's name. The Habbo walks across both, stops on one and
takes single steps on it, straight and diagonal.
"""
from lab import *

place += [["P", "fball_ptch0", 10, 4], ["Q", "fball_ptch0", 13, 4]]
place += [["TP", "wf_trg_walks_on_furni", 15, 30], ["MP", "wf_act_show_message", 15, 30],
          ["TQ", "wf_trg_walks_on_furni", 17, 30], ["MQ", "wf_act_show_message", 17, 30],
          ["TO", "wf_trg_walks_off_furni", 19, 30], ["MO", "wf_act_show_message", 19, 30],
          ["TR", "wf_trg_walks_off_furni", 21, 30], ["MR", "wf_act_show_message", 21, 30]]
msg("MP", "on P"); msg("MQ", "on Q"); msg("MO", "off P"); msg("MR", "off Q")
trg("TO", "P"); trg("TR", "Q")

def to(text, x, y): note(text); steps.append(["walkto", x, y])

for each in (0, 1):
    for key, furni in (("TP", "P"), ("TQ", "Q")):
        save("UpdateTrigger", key, [each], stuff=[furni], fs=[100])
    for n in range(2):
        to(f"e{each}{n} to the start", 7, 5); steps.append(["wait", 300])
        to(f"e{each}{n} across both", 18, 5); steps.append(["wait", 300])
    to(f"e{each} back onto the middle of P", 11, 5); steps.append(["wait", 300])
    to(f"e{each} one step on P", 12, 5); steps.append(["wait", 300])
    to(f"e{each} one diagonal step on P", 11, 4); steps.append(["wait", 300])
    to(f"e{each} from P off to the side", 11, 2); steps.append(["wait", 300])
write("ctx72", [], status=True)
