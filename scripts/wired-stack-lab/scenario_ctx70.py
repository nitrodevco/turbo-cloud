"""What a full chest and a chest with room for one say of a deposit, what a contract says of a coin it does not ask for, a donation of credits, and one credit paid past the capacity. One coin is spent; the others are only offered."""
from lab_coin import *
common_coin()
D, C, COIN = [179, 1], ["c", 1], 5  # the coins are numbered on from the five ducks
def offer(*n): steps.append(["offer", *n])
def cancel(): steps.append(["canceltrade"])
def ask(label, key, *offers):
    note(label); steps.append(["startput", key])
    for o in offers: offer(*o)
    cancel()
def tried(label, contract_, *offers, chests=("CC", "CH")):
    init(contract_, chests=chests); note(label); click("A", 900)
    for o in offers: offer(*o)
lock(False); lock(False, "CH")
steps.append(["capacity", "CH", 1]); ask("a1 furni chest with room for one: two ducks at once", "CH", (0, 1)); ask("a2 the same: one, then another", "CH", (0,), (1,))
steps.append(["capacity", "CH", 0]); ask("a3 furni chest with no room", "CH", (0,)); steps.append(["capacity", "CH", 1000])
steps.append(["capacity", "CC", 1]); ask("a4 credit chest with room for one: two coins at once", "CC", (COIN, COIN + 1))
steps.append(["capacity", "CC", 0]); ask("a5 credit chest with no room", "CC", (COIN,)); steps.append(["capacity", "CC", 5000])
pact("CP", PAYMENT, [[D]], 0); tried("b1 a payment of a duck: a coin offered", "CP", (COIN,), (0,), (COIN,)); cancel()
pact("CP", PAYMENT, [[[2064, 1], C]], 0); tried("b2 a payment of a bronze coin as furni and a credit: two coins offered", "CP", (COIN,), (COIN + 1,)); me(); cancel()
steps.append(["contract", "CP", PAYMENT, 0, 0, 0])
tried("b3 a donation, credit chest: a duck, a coin", "CP", (0,), (COIN,), chests=("CC",)); me(); cancel()
tried("b4 a donation, both chests: a duck, a coin", "CP", (0,), (COIN,)); me(); cancel()
tried("b5 a donation, furni chest: a coin", "CP", (COIN,), chests=("CH",)); cancel()
steps.append(["capacity", "CC", 0]); pact("CP", PAYMENT, [[C]], 0)
tried("c1 a credit paid into a chest with no room", "CP", (COIN,), chests=("CC",)); finish(); balance()
note("z0 as they were, locked"); steps.append(["capacity", "CC", 5000]); lock(True); lock(True, "CH"); steps.append(["readf", "CC"]); steps.append(["readf", "CH"]); balance()
write("ctx70", VARS, existing=CHESTS, goods={"CF_1_coin_bronze": 5})
