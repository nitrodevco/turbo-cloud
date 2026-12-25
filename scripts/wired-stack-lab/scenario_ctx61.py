"""When a contract's offer can be accepted: more of an element than its option asks for, several furni offered at once where one is enough, an offer that only fits one way round, one that fits twice with a furni left over and once without, and an offer confirmed that could not be accepted."""
from lab_tx import *
DUCK, PLINTH = 179, 245
P0, P1, P2 = 5, 6, 7
def options(label, *rules): note(label); steps.append(["contract", "CP", PAYMENT, [[list(e) for e in rule] for rule in rules], 0, 1])
def offer(*these): steps.append(["offer", *these]); me()
def back(*these): steps.append(["unoffer", *these]); me()
def finish(): steps.append(["accept", 3300]); steps.append(["confirm", 1000]); steps.append(["withdrawall", "CH"])
def stop(): steps.append(["canceltrade"])
contract("CP", PAYMENT, 1, 0); contract("CT", TRADE, 1, 1)
common(); steps.append(["lock", "CH", False])
init("CP")
options("e1 two ducks and a plinth: a plinth, another, two ducks, the second plinth taken back", [(DUCK, 2), (PLINTH, 1)]); click("A", 700); offer(P0); offer(P1); offer(0, 1); back(P1); finish()
options("e2 a duck or three: three at once", [(DUCK, 1)], [(DUCK, 3)]); click("A", 700); offer(0, 1, 2); stop()
options("e3 two ducks or a plinth: a plinth, then a duck", [(DUCK, 2)], [(PLINTH, 1)]); click("A", 700); offer(P0); offer(0); stop()
init("CP", mode=2, n=3)
options("f1 two ducks, up to three times: three, one taken back", [(DUCK, 2)]); click("A", 700); offer(0, 1, 2); back(2); stop()
options("f2 two ducks or three, up to three times: three, then five", [(DUCK, 2)], [(DUCK, 3)]); click("A", 700); offer(0, 1, 2); offer(3, 4); finish()
options("f3 two ducks or five, up to three times: five", [(DUCK, 2)], [(DUCK, 5)]); click("A", 700); offer(0, 1, 2, 3); offer(4); finish()
options("f4 a duck, or a duck and a plinth, up to three times: a plinth, a duck, a duck", [(DUCK, 1)], [(DUCK, 1), (PLINTH, 1)]); click("A", 700); offer(P0); offer(0); offer(1); finish()
init("CP", mode=1, n=2)
options("g1 two ducks or a plinth, twice over: a duck and two plinths, accepted alone", [(DUCK, 2)], [(PLINTH, 1)]); click("A", 700); offer(0); offer(P0, P1); steps.append(["accept", 1500]); me(); back(0); stop()
note("z0 emptied and locked"); steps.append(["withdrawall", "CH"]); steps.append(["lock", "CH", True])
write("ctx61", INTERNAL, existing=CHEST, goods={"divider_arm1": 3})
