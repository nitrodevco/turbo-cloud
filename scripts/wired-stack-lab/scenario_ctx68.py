"""An empty credit chest again: which contracts start without a chest of each kind they use, nothing withdrawn, and a reward contract with a category that is not offered."""
from lab_coin import *
common_coin()
D, C = [179, 1], ["c", 1]
def pay(label, options, chests):
    pact("CP", PAYMENT, options, 0); init("CP", chests=chests); note(label); click("A", 900); steps.append(["canceltrade"])
def reward(label, elements, chests=("CC",)):
    pact("CR", REWARD, 0, elements); init("CR", chests=chests); note(label); click("A", 1300)
note("a0 unlocked, both"); lock(False); lock(False, "CH")
pay("a1 a credit or a duck, credit chest", [[C], [D]], ("CC",)); pay("a2 a duck or a credit, credit chest", [[D], [C]], ("CC",))
pay("a3 a credit or a duck, furni chest", [[C], [D]], ("CH",)); pay("a4 a credit and a duck, credit chest", [[C, D]], ("CC",))
pay("a5 a credit and a duck, both", [[C, D]], ("CC", "CH"))
reward("b1 a credit and a duck, credit chest", [C, D]); reward("b2 a credit and a duck, both", [C, D], ("CC", "CH"))
pact("CT", TRADE, [[D]], [C]); init("CT", chests=("CC", "CH")); note("b3 a duck for a credit, both"); click("A", 900); steps.append(["canceltrade"])
pact("CT", TRADE, [[C]], [D]); init("CT", chests=("CC", "CH")); note("b4 a credit for a duck, both"); click("A", 900); steps.append(["canceltrade"])
note("b5 the same, the furni chest locked"); lock(True, "CH"); click("A", 900); steps.append(["canceltrade"])
note("c1 no credits withdrawn"); steps.append(["withdrawcoins", "CC", 0])
note("c2 no ducks withdrawn, empty"); steps.append(["withdraw", "CH", 0])
note("c3 one duck put in, none withdrawn"); steps.append(["put", "CH", 0]); steps.append(["withdraw", "CH", 0]); steps.append(["withdraw", "CH", 1])
note("d1 a reward of one, category 5"); pact("CR", REWARD, 0, [C], 5); note("d2 category 11"); pact("CR", REWARD, 0, [C], GAMES)
note("d3 a payment, category 5"); pact("CP", PAYMENT, [[C]], 0, 5)
note("z0 locked"); lock(True); balance(); steps.append(["logs", 60])
write("ctx68", VARS, existing=CHESTS)
