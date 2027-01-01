# Wired Variables

- [How this was checked](#how-this-was-checked)
- [What every variable box shares](#what-every-variable-box-shares)
- [The variable boxes](#the-variable-boxes)
- [Each variable box's options](#each-variable-boxs-options)
- [Not in the checked room](#not-in-the-checked-room)
- [Where ours differs](#where-ours-differs)

What each wired variable box's editor offers, what it sends when it is saved, and the box that
answers it here. The wire shape of a box's editor is held by a test; this page says what the
options mean. The boxes that read and write variables are on the pages of their kind:
[Wired Triggers](wired-triggers.md), [Wired Effects](wired-effects.md),
[Wired Conditions](wired-conditions.md), [Wired Selectors](wired-selectors.md) and
[Wired Add-ons](wired-addons.md), which also has the add-ons that stand on a variable box.

## How this was checked

On 2026-12-13 every variable box in a Habbo test room (7 boxes, 7 furni, 7 of the 10 variable
codes; client build WIN63-202611201617-120873662) was opened through QX, which reads the
server's editor reply (`GetWiredConfig`). The editors were read in the official JavaScript
client (`habbo-js/com/sulake/habbo/roomevents/wired_setup/variables/`). Names are the hotel's
furnidata.

Every field of the 7 replies equals the recordings of 2026-10 that
`Turbo.Tests/Rooms/Fixtures/official-wired-editor-opens.json` was generated from, and
`WiredOfficialEditorContractTests` checks that a freshly placed box here opens with that reply.
The fixture is regenerated from recordings, never edited by hand.

No box was saved or run on Habbo for this page: every box in the room was a fresh one, and a
save cannot be undone to that. How a variable behaves was measured in the wired lab sessions of
2026-10, and each box's class says which of them its rule stands on ("official client
capture"). Five variable boxes were also saved there with the values in
`Turbo.Tests/Rooms/Fixtures/official-wired-lab-replay.json`, replayed by
`WiredOfficialLabReplayTests`.

## What every variable box shares

- **A name** is the box's text: an input of 40 characters, which the editor writes in lower
  case with a space as "_". Habbo's server stores it trimmed and refuses one that is empty,
  longer than 40, not letters, digits and "_", or taken in the room, and so does the box here
  (`WiredNameRules`, `FurnitureWiredVariableLogic`).
- **No furni, no sources, no delay.** A variable box picks nothing.
- **Int params** are written by the editor in a fixed order, below. A box nobody saved opens
  with its default ints and an empty name.

## The variable boxes

The last column is how many variable ids the box sends.

| Code | Furni | Habbo's name | Box here | Default ints | Variables |
|---|---|---|---|---|---|
| 0 | `wf_var_furni` | Furni Variable | `WiredVariableFurni` | `[0, 1]` | 0 |
| 1 | `wf_var_user` | User Variable | `WiredVariableUser` | `[0, 0]` | 0 |
| 2 | `wf_var_room` | Global Variable | `WiredVariableRoom` | `[1]` | 0 |
| 3 | `wf_var_context` | Context Variable | `WiredVariableContext` | `[0]` | 0 |
| 4 | `wf_var_reference` | From Another Room | `WiredVariableReference` | `[1]` | 1 |
| 7 | `wf_var_echo` | Echo | `WiredVariableEcho` | `[]` | 1 |
| 9 | `wf_var_pointer` | Pointer Variable | `WiredVariablePointer` | `[1]` | 1 |

## Each variable box's options

- **Furni Variable (0):** `[has value, availability]`: a checkbox, and 1 while the room is
  active or 10 permanent.
- **User Variable (1):** `[availability, has value]`: 0 while the user is in the room, 10
  permanent or 11 shared with the owner's other rooms; then the checkbox.
- **Global Variable (2):** `[availability]`: 1, 10 or 11.
- **Context Variable (3):** `[has value]`.
- **From Another Room (4):** `[read only]`, and one variable id: a variable one of the owner's
  other rooms shares. A save with no id, or with "0", is refused with
  `wiredfurni.error.variables.reference.valid`, on Habbo (`qlab-ctx29` v5, v6) and here, and here
  so is one that is not on that list.
- **Echo (7):** no ints, and one variable id: the variable it repeats, of any target but a
  pointer. An Echo of a pointer is refused with
  `wiredfurni.error.variables.requires_execution_context` (`qlab-ctx29` v3).
- **Pointer Variable (9):** `[target]`, the target it points at (furni 0, user 1, global -10 or
  context -20), and one variable id: the context variable that holds what it points at. A
  Pointer on another kind of variable is refused with `wiredfurni.error.variables.missing_variable`
  (`qlab-ctx29` v4), a key the hotel's texts file under
  `wiredfurni.error.variables.variables.variables.missing_variable`.

## Not in the checked room

Quest (5, `wf_var_quest`), Quest Chain (6, `wf_var_quest_chain`) and Daily Task (8,
`wf_var_dailytask`) are in the hotel's furnidata but were not in the room, and no recording has
them. Their options are read from the editors alone: no ints, and a text of the name, a tab and
a code. The code's input takes 500 characters for a quest and a quest chain and 100 for a daily
task.

## Where ours differs

A box here does what Habbo's does and nothing more, with no option of our own
([Wired Rules](rules/wired.md#wired)). This check changed:

- Quest, Quest Chain and Daily Task cut the name and the code as one total, so a short name
  let a code run past its input, to 539 or 139 characters. The code is now cut to its own 500
  or 100.
- An Echo of a pointer, and a Pointer on a variable that is not a context one, were saved. Both
  are refused now, as on Habbo.

Not known, because the editor never sends it and no such save was made on Habbo:

- What a Quest, Quest Chain or Daily Task saved without the tab keeps; here it is the name, with
  no code.
