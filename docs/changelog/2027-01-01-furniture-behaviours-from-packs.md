---
title: "A pack can say what furni do: content/furniture-behaviours.json"
date: 2027-01-01
pr: turbo-cloud@18a9abe62
breaks: no
who: "plugins and packs with crackables, vending furni or crafting tables of their own, and hotels that want one of Habbo's to do something else."
---

**What**: what a crackable holds, which hand items a vending furni gives and a crafting table's
recipes can come in a plugin's `content/furniture-behaviours.json`: one item per classname, with
the `crackable`, `vending` or `crafting` section that furni's logic reads (`docs/packs.md`,
*Furniture behaviours*). Installing the plugin stores it on the furni's definition and moves the
furni to that logic, as one change set of the gamedata history. An item whose furni the hotel
lacks waits, and is given as soon as the furni is taken in from Habbo or made on the Furniture
page. What Habbo's own furni do stays built into the server, and a pack comes before it: an
install replaces what the server gave a furni, keeps what staff changed, and the server's comes
back when the plugin's data is deleted. A crackable whose prize names a furni the hotel lacks now
keeps its box until the hotel has that furni; it was destroyed for nothing.

**Action**: none for a hotel. A plugin that ships furni of its own can add a
`content/furniture-behaviours.json`, with an item for each colour it has: an item is for one
classname exactly.
