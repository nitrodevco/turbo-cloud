---
title: "Packs bring clothing, effects and pets, and name them where a hotel has its own number"
date: 2027-01-01
pr: turbo-cloud@f4c497684
breaks: no
who: "authors of packs with clothing, effects or pets, and plugins that implement IContentSection."
---

**What**: a pack's `content/bundles/` takes `clothing`, `effects` and `pets` beside furniture. `clothing.json` holds
the pieces, each by a key of its own and its parts by the numbers their bundle's file has (`docs/packs.md`,
*Clothing*). `effects.json` and `pets.json` hold what each is called and how it is set. The hotel gives them their
numbers, which a newer version of the pack keeps.

A pack never holds such a number. An outfit has `cc-{neon-jacket}-92`, and an effect or a pet is its bundle's name in
braces: in furni params, crackables, catalog offers, reward track prizes, and a room's bots, mannequins,
football gates, pets and wired (`docs/packs.md`, *Names in place of numbers*). An item that names what the hotel
lacks waits for it. A room file has the new optional field `effect` on a wired box for an effect of a hotel's own.

**Breaks plugins**: none. A section whose values hold a clothing, effect or pet number writes them through the new
`IContentNumbers`. An `IPruningContentSection` may say why its rows are never deleted (`WhyRowsStay`).

**Action**: run the migrations: `figure_sets` gets a `name` for the hotel's own pieces.
