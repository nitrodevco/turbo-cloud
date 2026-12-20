---
title: "Furniture behaviours come from packs: content/furniture-behaviours.json replaces the compiled-in crackable, vending and crafting tables"
date: 2026-12-20
pr: turbo-cloud@18a9abe62
breaks: yes
who: "plugins that read FurnitureBehaviours' lookups or the Turbo.Database.Furniture.Defaults tables, and hotels that expect furni taken in from Habbo to arrive with Habbo's crackable contents, hand items and recipes."
---

**What**: what a crackable holds, which hand items a vending furni gives and a crafting table's
recipes reach a hotel as plugin content. A plugin's `content/furniture-behaviours.json` holds one
item per classname, with the `crackable`, `vending` or `crafting` section that furni's logic
reads (`docs/packs.md`, *Furniture behaviours*). Installing the plugin stores it on the furni's
definition and moves the furni to that logic, as one change set of the gamedata history. An item
whose furni the hotel lacks waits, and is given as soon as the furni is taken in from Habbo or
made on the Furniture page. Habbo's own are the `habbo-furniture` pack: 320 crackables, 453
vending furni and 53 crafting tables with 767 recipes. A crackable whose prize names a furni the
hotel lacks now keeps its box until the hotel has that furni; it was destroyed for nothing.

**Breaks plugins**: `FurnitureBehaviours.CrackablesByName`, `VendingByName`, `CraftingByName` and
`LogicOf` are gone, with the tables `FurnitureBehaviourDefaults`, `FurnitureVendingDefaults` and
`FurnitureCraftingDefaults`. Nothing of them is built into the server, so a furni taken in from
Habbo has no behaviour unless an installed pack lists its classname. A behaviour is for one
classname exactly: a colour (`fridge*2`) no longer takes its base item's. The Morningstar import
gives a crafting table only the recipes the source holds.

**Action**: `docs/upgrading.md`, *Furniture behaviours come from packs*. In short: a plugin that
gave its own furni a behaviour through the tables ships a `content/furniture-behaviours.json`
with one item per classname. A hotel keeps every behaviour its definitions hold, and installs
`habbo-furniture` from the Plugins page to keep getting Habbo's: the pack adopts the furni whose
section equals its own, keeps the ones that differ as the hotel's, gives the rest theirs and
refuses a furni that runs another logic than it says.
