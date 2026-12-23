# Wired Selectors

- [How this was checked](#how-this-was-checked)
- [What every selector shares](#what-every-selector-shares)
- [The selectors](#the-selectors)
- [Each selector's options](#each-selectors-options)
- [Where ours differs](#where-ours-differs)

What each wired selector's editor offers, what it sends when it is saved, and the box that
answers it here. The wire shape of a box's editor is held by a test; this page says what the
options mean. The other kinds have pages of their own: [Wired Triggers](wired-triggers.md),
[Wired Effects](wired-effects.md), [Wired Conditions](wired-conditions.md),
[Wired Add-ons](wired-addons.md) and [Wired Variables](wired-variables.md).

## How this was checked

On 2026-12-13 every selector box in a Habbo test room (20 boxes, 20 furni, the 20 selector codes
0 to 19; client build WIN63-202611201617-120873662) was opened through QX, which reads the
server's editor reply (`GetWiredConfig`). The editors were read in the official JavaScript
client (`habbo-js/com/sulake/habbo/roomevents/wired_setup/selectors/`). Names are the hotel's
furnidata.

Every field of the 20 replies equals the recordings of 2026-10 that
`Turbo.Tests/Rooms/Fixtures/official-wired-editor-opens.json` was generated from, and
`WiredOfficialEditorContractTests` checks that a freshly placed box here opens with that reply:
the code, the furni limit, wall furni, the allowed and default sources of every slot, the default
ints and the variable ids. The fixture is regenerated from recordings, never edited by hand.

No box was saved or run on Habbo for this page: every box in the room was a fresh one, and a
save cannot be undone to that. What a selector selects was measured in the wired lab sessions of
2026-10, and each box's class says which of them its rule stands on ("official client
capture"). Eleven selectors were also saved there with the values in
`Turbo.Tests/Rooms/Fixtures/official-wired-lab-replay.json`, replayed by
`WiredOfficialLabReplayTests`. Where neither says what Habbo's server does with a value its
editor never sends, this page says it is not known.

## What every selector shares

- **Furni limit 20** (`WiredConfig.SelectedItemsLimit`), and advanced mode on. No selector has a
  delay.
- **Filter and invert**, two checkboxes every selector's editor has and sends beside its ints.
  A fresh box has neither (`FurnitureWiredSelectorLogic`).
- **Int params** are written by the editor in a fixed order, below. A box nobody saved opens
  with its default ints, which the server sends.
- **Text.** Three editors write a text: Users By Name its names, Users By Action a sign or a
  dance, Users In Group a group's id. The others write an empty one, and here a selector without
  one keeps none (`FurnitureWiredSelectorLogic.GetStringParamMaxLength`).
- **Variable ids** are sent by the two variable selectors alone, two by position, `"0"` in a box
  nobody saved.

## The selectors

The default source of a slot is in bold; slots are separated by a semicolon. No selector takes
another selector's selection as a source.

| Code | Furni | Habbo's name | Box here | Furni sources | User sources | Wall | Default ints |
|---|---|---|---|---|---|---|---|
| 0 | `wf_slc_furni_bytype` | Furni By Type | `WiredSelectorItemsByType` | triggering, **picked**, signal | none | yes | `[0]` |
| 1 | `wf_slc_furni_picks` | Furni Picks | `WiredSelectorSelectedItems` | none | none | yes | `[]` |
| 2 | `wf_slc_users_bytype` | Users By Type | `WiredSelectorEntitiesByType` | none | none | no | `[1]` |
| 3 | `wf_slc_users_team` | Users In Team | `WiredSelectorEntitiesInTeam` | none | none | no | `[0]` |
| 4 | `wf_slc_furni_onfurni` | Furni On Furni | `WiredSelectorItemsOnItem` | triggering, **picked**, signal | none | no | `[0]` |
| 5 | `wf_slc_furni_signal` | Furni From Signal | `WiredSelectorItemsFromSignal` | none | none | no | `[]` |
| 6 | `wf_slc_furni_neighborhood` | Furni In Neighborhood | `WiredSelectorItemsInNeighborhood` | triggering, **picked**, signal | **triggering**, signal | no | 18 ints, below |
| 7 | `wf_slc_furni_area` | Furni In Area | `WiredSelectorItemsInArea` | none | none | no | `[0, 0, 0, 0]` |
| 8 | `wf_slc_users_onfurni` | Users On Furni | `WiredSelectorEntitiesOnItem` | triggering, **picked**, signal | none | no | `[]` |
| 9 | `wf_slc_users_byaction` | Users By Action | `WiredSelectorEntitiesByAction` | none | none | no | `[0]` |
| 10 | `wf_slc_users_signal` | Users From Signal | `WiredSelectorEntitiesFromSignal` | none | none | no | `[]` |
| 11 | `wf_slc_users_byname` | Users By Name | `WiredSelectorEntitiesByName` | none | none | no | `[]` |
| 12 | `wf_slc_users_neighborhood` | Users In Neighborhood | `WiredSelectorEntitiesInNeighborhood` | triggering, **picked**, signal | **triggering**, signal | no | 18 ints, below |
| 13 | `wf_slc_users_area` | Users In Area | `WiredSelectorEntitiesInArea` | none | none | no | `[0, 0, 0, 0]` |
| 14 | `wf_slc_users_handitem` | Users With Handitem | `WiredSelectorEntitiesWithHanditem` | none | none | no | `[2]` |
| 15 | `wf_slc_users_group` | Users In Group | `WiredSelectorEntitiesInGroup` | none | none | no | `[]` |
| 16 | `wf_slc_furni_altitude` | Furni With Altitude | `WiredSelectorItemsWithAltitude` | none | none | no | `[0, 0]` |
| 17 | `wf_slc_furni_with_var` | Furni With Variable | `WiredSelectorItemsWithVariable` | triggering, **picked**, signal | **triggering**, signal | yes | `[2, 0, 0, 0, -10, 0]` |
| 18 | `wf_slc_users_with_var` | Users With Variable | `WiredSelectorEntitiesWithVariable` | triggering, **picked**, signal | **triggering**, signal | yes | `[2, 0, 0, 0, -10, 0]` |
| 19 | `wf_slc_remote` | Remote selection | `WiredSelectorRemoteSelection` | triggering, **picked**, signal | none | no | `[0, 0]` |

## Each selector's options

### Furni

- **Furni By Type (0):** one checkbox, `[0/1]`.
- **Furni Picks (1), Furni From Signal (5):** no options.
- **Furni On Furni (4):** one radio, `[0]` to `[3]`.
- **Furni In Neighborhood (6):** `[0/1, x, y, mask…]`: a radio, the root's offset (-64 to 64
  each) and the tiles ticked around it as bits, a square of radius 10 (441 tiles) in 14 ints.
  Habbo's server stores and sends 15, so a fresh box opens with 18 ints, the nearest 25 tiles
  ticked (`FurnitureWiredNeighborhoodSelectorLogic`).
- **Furni In Area (7):** `[x, y, width, height]` from the room's area picker, or four zeros when
  it is cleared.
- **Furni With Altitude (16):** `[altitude, comparison]`: a slider of 0 to 8000 and
  the three-way comparison, 0 to 2.
- **Furni With Variable (17):** six ints: the comparison (0 to 5); what it is compared with (0
  nothing, 1 a number, 2 a variable); the number as two ints; the target the other variable is
  read on (furni 0, user 1, global -10, context -20); and 0/1 for reading it on the same holder.
  Two variable ids by position: the variable asked about, then the one compared with.

### Users

- **Users By Type (2):** one radio, `[1]` Habbos, `[2]` pets or `[4]` bots. Habbo's server
  holds any other number within 1 to 4 and picks the one kind it then names, and 3 names none:
  it picked nobody in a room with a Habbo, a bot and a pet
  ([Wired Stacks at Runtime](wired-stacks.md#selectors-together)).
- **Users In Team (3):** one radio, `[0]` to `[4]`.
- **Users On Furni (8), Users From Signal (10):** no options.
- **Users By Action (9):** `[action]`, one of 0 to 8, 10, 11 and 67. For a sign (10) the text may
  be its number, "0" to "17"; for a dance (11), "dance 1" to "dance 4"; otherwise it is empty.
- **Users By Name (11):** no ints. A text area of 1000 characters on 20 lines, a name on each,
  written joined by tabs. Habbo's server refuses a name of more than 30 characters and more than
  20 entries, a blank line counting as one, and so does the box here.
- **Users In Neighborhood (12), Users In Area (13), Users With Variable (18):** as their furni
  twins.
- **Users With Handitem (14):** `[hand item]`: 0, 2, 5, 7, 8, 9, 10 or 27 from the list, or the
  item the player is holding.
- **Users In Group (15):** no ints. The text is empty for the room's group, or the id of a group
  from the list, stored as the Group Member condition's. It picks every user who is in the group,
  worn or not (official client capture 2026-12-23).

### Remote selection

- **Remote selection (19):** `[type, stacks]`: 0 every user and furni any of the picked
  selectors selects, 1 only those all of them select; and 0 for every picked stack or a number
  for that many of them at random.

## Where ours differs

A box here does what Habbo's does and nothing more, with no option of our own
([Wired Rules](rules/wired.md#wired)). This check changed:

- Every selector kept up to 2000 characters of text, even one whose editor writes none. A
  selector now keeps only what its editor writes: none in 17 of them, 1000 characters of names,
  a sign or dance, or a group's id.
- The neighbourhood selectors kept every bit of their mask. Habbo stored a save with every bit
  set as -1 up to the int holding the 441st tile, that int's 25 tiles (33554431) and 0 after
  (`qlab-ctx29` s1), and so does ours. It stored a root of 100 as 64, as ours does.
- Users By Name counted only the names towards the 20. Habbo refused 20 names with three blank
  lines among them with `usernames_count` (`qlab-ctx29` s4), and so does ours.

Saves Habbo took as sent, as ours does (`qlab-ctx29`, official client capture 2026-12-21): an
area of no width away from the corner and one of all zeros; a variable selector's number with a
high word (5 · 2^32 + 7), its same-holder flag without a variable, and five ints, the sixth
stored as 0; Users By Action on a wave with the text "5" or "dance 2".

Not known, because the editor never sends it and no such save was made on Habbo:

- What a neighbourhood keeps of fewer than 17 ints. With 16 ints, or 3, Habbo's editor opened the
  box with the 5×5 square ticked, which it held before; whether a save without a mask keeps what
  the box held or takes the fresh box's square is not known. Here 3 to 18 ints are taken, and
  a mask left out is empty.
