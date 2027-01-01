# Wired Add-ons

- [How this was checked](#how-this-was-checked)
- [What every add-on shares](#what-every-add-on-shares)
- [The add-ons](#the-add-ons)
- [Each add-on's options](#each-add-ons-options)
- [Not in the checked room](#not-in-the-checked-room)
- [Where ours differs](#where-ours-differs)

What each wired add-on's editor offers, what it sends when it is saved, and the box that answers
it here: the add-ons of a stack, the filters, the text add-ons, the add-ons of a variable and the
variable fx. The wire shape of a box's editor is held by a test; this page says what the options
mean. The other kinds have pages of their own: [Wired Triggers](wired-triggers.md),
[Wired Effects](wired-effects.md) and [Wired Conditions](wired-conditions.md).

## How this was checked

On 2026-12-13 every add-on box in a Habbo test room (34 boxes, 34 furni, 34 add-on codes; client
build WIN63-202611201617-120873662) was opened through QX, which reads the server's editor reply
(`GetWiredConfig`). The editors were read in the official JavaScript client
(`habbo-js/com/sulake/habbo/roomevents/wired_setup/addons/`, with `addons/chests/`,
`addons/levelupper/` and `addons/variablefx/`). Names are the hotel's furnidata.

Every field of the 34 replies equals the recordings of 2026-10 that
`Turbo.Tests/Rooms/Fixtures/official-wired-editor-opens.json` was generated from, and
`WiredOfficialEditorContractTests` checks that a freshly placed box here opens with that reply:
the code, the furni limit, wall furni, the allowed and default sources of every slot, the default
ints and the variable ids. The fixture is regenerated from recordings, never edited by hand.

No box was saved or run on Habbo for this page: every box in the room was a fresh one, and a
save cannot be undone to that. What an add-on does to its stack was measured in the wired lab
sessions of 2026-10, and each box's class says which of them its rule stands on ("official
client capture"). Eleven add-ons were also saved there with the values in
`Turbo.Tests/Rooms/Fixtures/official-wired-lab-replay.json`, replayed by
`WiredOfficialLabReplayTests`. Where neither says what Habbo's server does with a value its
editor never sends, this page says it is not known.

## What every add-on shares

- **Furni limit 20** (`WiredConfig.SelectedItemsLimit`). No add-on has a delay or a quantifier.
- **Int params** are written by the editor in a fixed order, below. A box nobody saved opens
  with its default ints, which the server sends.
- **A number or a variable.** Several add-ons take a number that a variable may supply instead.
  The editor writes three ints for it, in an order of the box's own: the option (0 the number,
  1 the variable), the number, and the target the variable is read on: furni 0, user 1, global
  -10 or context -20 (`WiredRules.VariableTarget`). The variable's id goes in the box's variable
  ids, `"0"` when none is picked.
- **Text.** An editor with no text input writes an empty text, and here an add-on without one
  keeps none (`FurnitureWiredAddonLogic.GetStringParamMaxLength`). The others keep each input
  cut to its own length (`GetTextFields`). Every box nobody saved opens with an empty text.
- **Variable ids** have a slot each. An add-on whose slots mean different things reads them by
  position, so one variable may fill two slots.

## The add-ons

The default source of a slot is in bold; slots are separated by a semicolon. "Second pick" is
the furni picked with the editor's second picker (101), "all in room" source 900 and "moved"
the furni the stack moved (901). The last column is how many variable ids the box sends.

| Code | Furni | Habbo's name | Box here | Furni sources | User sources | Wall | Default ints | Variables |
|---|---|---|---|---|---|---|---|---|
| 0 | `wf_xtra_or_eval` | At least one condition is true | `WiredAddonConditionsEval` | triggering, **picked**, selector, signal | none | no | `[1, 0, 0]` | 0 |
| 1 | `wf_xtra_random` | Random Effect | `WiredAddonRandomActions` | none | none | no | `[0, 1]` | 0 |
| 2 | `wf_xtra_unseen` | Unseen Effect | `WiredAddonUnseenActions` | none | none | no | `[]` | 0 |
| 5 | `wf_xtra_execution_limit` | Execution Limit | `WiredAddonExecutionLimit` | none | none | no | `[100, 1]` | 0 |
| 6 | `wf_xtra_mov_no_animation` | Cancel Move Animation | `WiredAddonCancelAnimationTime` | none | none | no | `[]` | 0 |
| 7 | `wf_xtra_mov_physics` | Movement Physics | `WiredAddonMovementPhysics` | triggering, picked, second pick, selector, signal, **all in room**; triggering, picked, second pick, selector, signal, **all in room** | triggering, selector, signal, **all in room** | no | `[1, 0, 0, 0]` | 0 |
| 8 | `wf_xtra_mov_carry_users` | Carry Users | `WiredAddonCarryUsers` | none | triggering, selector, signal, **all in room** | no | `[0]` | 0 |
| 9 | `wf_xtra_anim_time` | Animation Time | `WiredAddonAnimationTime` | none | none | no | `[500]` | 0 |
| 10 | `wf_xtra_filter_furni` | Filter To X Furni | `WiredAddonFurniSelectorFilter` | triggering, **picked**, signal | **triggering**, signal | no | `[10, 0, 1]` | 1 |
| 11 | `wf_xtra_filter_users` | Filter To X Users | `WiredAddonUserSelectorFilter` | triggering, **picked**, signal | **triggering**, signal | no | `[10, 0, 1]` | 1 |
| 12 | `wf_xtra_filter_furni_by_var` | Furni with Highest/Lowest Variable | `WiredAddonFilterFurniByVariable` | triggering, **picked**, signal | **triggering**, signal | no | `[10, 0, 0, 1]` | 2 |
| 13 | `wf_xtra_filter_users_by_var` | Users with Highest/Lowest Variable | `WiredAddonFilterUsersByVariable` | triggering, **picked**, signal | **triggering**, signal | no | `[10, 0, 0, 1]` | 2 |
| 14 | `wf_xtra_text_output_username` | Username placeholder | `WiredAddonUsernamePlaceholder` | none | **triggering**, selector, signal | no | `[0]` | 0 |
| 15 | `wf_xtra_text_output_variable` | Variable placeholder | `WiredAddonVariablePlaceholder` | triggering, **picked**, selector, signal | **triggering**, selector, signal | yes | `[0, 1, 0]` | 1 |
| 16 | `wf_xtra_text_input_variable` | Variable capturer | `WiredAddonVariableCapturer` | none | none | no | `[0]` | 1 |
| 17 | `wf_xtra_exec_in_order` | Execute In Order | `WiredAddonExecuteInOrder` | none | none | no | `[]` | 0 |
| 18 | `wf_xtra_scan_chest_furni_by_type` | Chest Furni of Type | `WiredAddonChestItemTypeScanner` | **triggering**, picked, second pick, selector, signal; triggering, **picked**, second pick, selector, signal | none | yes | `[0]` | 1 |
| 19 | `wf_xtra_text_output_furni_name` | Furni name placeholder | `WiredAddonFurniNamePlaceholder` | **triggering**, picked, selector, signal | none | yes | `[0]` | 0 |
| 20 | `wf_xtra_custom_contract` | Custom Contract | `WiredAddonCustomContract` | **triggering**, picked, second pick, selector, signal; **triggering**, picked, second pick, selector, signal; triggering, picked, second pick, **selector**, signal; triggering, picked, second pick, **selector**, signal | triggering, **selector**, signal; triggering, **selector**, signal | yes | `[0, 0, 0, 1, -20, 0, 0, 0, 1, -20]` | 2 |
| 21 | `wf_xtra_rotate_to_dir` | Projectile | `WiredAddonProjectile` | triggering, picked, selector, signal, **moved**; **triggering**, picked, selector, signal; **triggering**, picked, selector, signal | **triggering**, selector, signal; **triggering**, selector, signal; **triggering**, selector, signal | no | 19 ints, below | 2 |
| 22 | `wf_xtra_mov_curve` | Movement Curve | `WiredAddonJumpStrength` | triggering, **picked**, selector, signal | **triggering**, selector, signal | no | `[0, 160, -20]` | 1 |
| 1000 | `wf_xtra_var_text_connector` | Text Connector | `WiredAddonVariableTextConnector` | none | none | no | `[]` | 0 |
| 1001 | `wf_xtra_var_lvlup_system` | Level-up System | `WiredAddonVariableLevelUp` | none | none | no | `[0, 1, 100, 50, 50]` | 0 |
| 1002 | `wf_xtra_var_time_util` | Time Utilities | `WiredAddonVariableTimeUtil` | none | none | no | `[0, 1]` | 0 |
| 1003 | `wf_xtra_var_share` | Share | `WiredAddonVariableShare` | none | none | no | `[1, 1, 1]` | 0 |
| 1004 | `wf_xtra_var_import` | Import | `WiredAddonVariableImport` | none | none | no | `[1, 1, 1]` | 0 |
| 1005 | `wf_xtra_var_leaderboard` | Leaderboard | `WiredAddonVariableLeaderboard` | none | none | no | 19 ints, below | 12 |
| 1200 | `wf_xtra_varfx_hp` | Variable FX: Health Points | `WiredAddonVariableFxHealthPoints` | none | none | no | 23 ints, below | 3 |
| 1201 | `wf_xtra_varfx_prog` | Variable FX: Progress Bar | `WiredAddonVariableFxProgressBar` | none | none | no | 23 ints, below | 3 |
| 1202 | `wf_xtra_varfx_levelling` | Variable FX: Levelling Progress | `WiredAddonVariableFxLevellingProgress` | none | none | no | 23 ints, below | 3 |
| 1203 | `wf_xtra_varfx_status` | Variable FX: Status Bar | `WiredAddonVariableFxStatusBar` | none | none | no | 23 ints, below | 3 |
| 1204 | `wf_xtra_varfx_boss` | Variable FX: Boss Health Bar | `WiredAddonVariableFxBossBar` | none | none | no | 23 ints, below | 3 |
| 1205 | `wf_xtra_varfx_number` | Variable FX: Number Display | `WiredAddonVariableFxNumberDisplay` | none | none | no | 23 ints, below | 3 |
| 2003 | `wf_xtra_link_speaker` | WIRED Link Speaker | `WiredAddonLinkSpeaker` | none | none | no | `[1, 1]` | 0 |

Context Menu Item (2004) came later and is in
[Wired of Client Build 140](wired-build-140.md#context-menus).

## Each add-on's options

### The stack

- **At least one condition is true (0):** one radio of seven. "All", "at least one", "none" and
  "not all" write `[mode, 0, 0]` with mode 0 to 3. "Less than", "exactly" and "more than" x
  conditions write `[-1, 0 to 2, x]`, x from 0 to 1000. Here the mode is brought into -1..3 and
  the other two are kept as sent, which is what Habbo's server did in the lab
  (`WiredAddonConditionsEval`).
- **Random Effect (1):** `[skip, pick]`, sliders of 0 to 100 and 1 to 100.
- **Unseen Effect (2), Cancel Move Animation (6), Execute In Order (17):** no options.
- **Execution Limit (5):** `[times, pulses]`, sliders of 1 to 100 and 1 to 20. Its windows lie
  one after the other on the room's clock ([Wired Stacks at Runtime](wired-stacks.md#add-ons)).
- **Link Speaker (2003):** two checkboxes, `[0/1, 0/1]`.

### Movement

- **Movement Physics (7):** four checkboxes, `[0/1, 0/1, 0/1, 0/1]`.
- **Carry Users (8):** one radio, `[0]` or `[1]`.
- **Animation Time (9):** `[milliseconds]`, a slider of 50 to 2000 in steps of 50 with a number
  input that takes any value between.
- **Projectile (21):** 19 ints: new direction (0/1), directional system (0 to 3), override
  animation time (0/1), time per tile as a number or a variable (option, 1 to 100000, target),
  distance on x, y and z (0/1 each), speed increase (0 to 100000), rotation offset (0 to 7), a
  mask of sub-variables (0 to 127), change the shooter's direction (0/1), bunny hop (0/1),
  distance mode (0 to 2), distance as a number or a variable (option, -64 to 64, target) and the
  curve (-1000 to 1000, 0 when off). Two variable ids by position: the time, then the distance.
- **Movement Curve (22):** `[option, strength, target]`, a number or a variable of -1000 to
  1000, and one variable id.

### Filters

- **Filter To X Furni (10), Filter To X Users (11):** `[amount, option, target]`, a number or a
  variable of 1 to 1000, and one variable id.
- **Furni / Users with Highest/Lowest Variable (12, 13):** `[amount, sort, option, target]`: the
  amount 1 to 1000, the sort 0 "Highest value", 1 "Lowest value", then 2 to 5 by when the
  variable was created or last updated, oldest or newest first. Two variable ids by position:
  the variable sorted by, then the amount's. The editor may write the same variable in both.

### Text

- **Username placeholder (14), Furni name placeholder (19):** `[0]` prints one name, drawn
  anew each time the stack runs when there are several ([Wired Stacks at Runtime](wired-stacks.md#add-ons)),
  `[1]` all of them. The text is the name, and with `[1]` a tab and the delimiter. The name's
  input takes 32 characters, lower case letters, digits and "_" (it writes a space as "_"); the
  delimiter's takes 5. Habbo's server took a name of 35 and refused one of 41, stores it in lower
  case, and without `[1]` drops a tab and what follows; here a name of up to 40 is taken, and the
  Variable placeholder's name is stored the same way.
- **Variable placeholder (15):** `[show all, target, text mode]`, the same text, and one
  variable id. The editor turns "show all" off for a global or a context variable, and text mode
  off for a variable without a text connector.
- **Variable capturer (16):** `[text mode]`, the name alone as its text, and one variable id; the
  editor lists context variables only. A tab in the name is refused with
  `wiredfurni.error.placeholder.name_syntax`.
- **Chest Furni of Type (18):** `[0]` or `[1]`, how it scans, and one variable id, a context
  variable. `[1]` counts what the chests show, which is nothing while they are closed
  ([Wired Stacks at Runtime](wired-stacks.md#chests)).
- **Custom Contract (20):** five ints for the payment and five for the reward: enabled (0/1),
  type (0/1), then the amount as a number or a variable (option, 1 to 100000, target). Two
  variable ids by position: the payment's, then the reward's.

### Variables

These stand on a variable box's tile and belong to it.

- **Text Connector (1000):** no ints. One text area of 1000 characters on 30 lines, a
  "value=text" on each.
- **Level-up System (1001):** `[sub-variables, mode, …]`: a mask of the eight sub-variables it
  makes, then 0 manual (two ints, and the table of "level=xp" lines as its text, 1000
  characters), 1 linear (`step, max level`) or 2 exponential (`first level xp, factor, max
  level`); the amounts are 1 to 100000 and a max level 2 to 100000. The editor writes no text
  outside manual mode, and Habbo's server keeps none there. Here a factor below 1 and a max level
  below 2 are raised, and a step held within 1 to 100000, as Habbo's server did.
- **Time Utilities (1002):** `[mask, unit]`: which calendar and duration sub-variables it makes,
  and a dropdown of 0 to 2; a unit past 2 is stored as 2.
- **Share (1003), Import (1004):** three checkboxes: text connectors, sub-variable creators and
  variable fx.
- **Leaderboard (1005):** 19 ints: the sort (0 to 5), the number of columns (1 to 4), the four
  column types (0 to 5, the first 0, an unused one -1), filter on, comparison on, the operand's
  kind, the number of display names (0 to 10), the tile and offset it is drawn at, the four
  column widths (0 to 3) and the page size (0 to 2). Twelve variable ids by position: the
  filter's, the operand's and ten display names'. The text is 17 fields joined by tabs (title,
  description, four labels, the number compared with, ten display names), 1000 bytes at most.
  `VariableLeaderboardConfig` checks a save as the client's own codec does and refuses what it
  refuses. The filter is a permanent user variable, of its own stack or another.

### Variable fx

Health Points (1200), Progress Bar (1201), Levelling Progress (1202), Status Bar (1203), Boss
Health Bar (1204) and Number Display (1205) share one editor and 23 ints: the source (0 furni, 1
user), who sees it (0 to 4), when it shows (0 to 2), the changes that show it (a mask, 0 to 15),
on hover (0/1), how long (1500 to 20000 ms), the style with its colour, width and renderer (-1
for the style's own), the lowest and the highest value (two ints each), whether a variable
overrides each (0/1 twice) and the target those are read on (twice), the audience's value (two
ints), the segments (0 to 100), one int of the fx's own and the stack order. Three variable ids
by position: the lowest value's, the highest's and the audience's.

The int of its own is the sub-renderer of Levelling Progress and the icon's alignment (0 to 2)
of Number Display, and 0 in the others. Number Display's text is the id of its icon, one of the
63 the editor lists; the others have no text. `VariableFxStyles` holds the client's styles with
their colours and widths; a style outside them is stored as the first one, and a colour, width or
renderer the style does not have as the style's own.

## Not in the checked room

- **Achievement Enabler (2001, `wf_xtra_achievement_enabler`)** is in the hotel's furnidata but
  was not in the room. Its editor has no ints and one text area of 2000 characters, an
  achievement's name on each line.
- **Variables Web API (2002, `wf_xtra_var_web_api`)** likewise. Its editor writes one int (bulk
  delete, 0/1) and shows a read key and a write key the server issues, joined by a tab.
- **Global placeholder (2000)** has an editor in the client and no furni in the hotel's
  furnidata. Here it is `wf_xtra_global_placeholder`, a name of our own: `[type, 0, room]`, with
  the name (32 characters) and its value (100) joined by a tab.

## Where ours differs

A box here does what Habbo's does and nothing more, with no option of our own
([Wired Rules](rules/wired.md#wired)). This check changed:

- Every add-on kept up to 2000 characters of text, even one whose editor has no text input. An
  add-on now keeps only what its editor writes: none in 26 of them, and in the others each input
  cut to its own length.
- A placeholder's delimiter was not cut on its own; it is now cut to the input's 5 characters.
  The global placeholder's name and value are cut to 32 and 100 when they are saved, not only
  when they are read.
- The Text Connector kept any number of lines; it now keeps 30. The Level-up System's table
  was kept up to 2000 characters; it is now cut at 1000.
- The highest/lowest filters dropped the amount's variable when it was the variable sorted by,
  so the filter kept one. The two are now read by position.
- A placeholder's name was kept as sent; it is now stored in lower case ("ABC" opened as "abc"
  on Habbo), and without "show all" a tab and what follows are dropped ("u", a tab and "x"
  opened as "u"). A capturer's name with a tab was saved; Habbo refused it with `name_syntax`,
  and so does ours (`qlab-ctx29` a1, a2).
- The Level-up System kept any step from 0 up and a table in any mode. Habbo stored a step of 0
  as 1 and 200000 as 100000, and dropped a table sent with linear mode (`qlab-ctx29` a5); so does
  ours, for the exponential first level's xp too (inference).
- Time Utilities refused a unit past 2. Habbo stored 5 as 2 (`qlab-ctx29` a6), and so does ours.
- A variable fx refused a style past the last and kept the rest as sent. Habbo refuses none of it
  and stores what the box can use, and so does ours (`qlab-ctx63` to `ctx65`, 2026-12-25): the look
  as above; an override read on the other kind of holder as one read on the fx's own (the room, -10,
  stays); an override without a variable as off; an audience's value only for "has variable with
  value"; and -1 for the lowest and highest value of a Levelling Progress, whose level has its own.
  A Number Display keeps those two as sent.
- A leaderboard kept what a setting that is off leaves behind, and took any variable as its filter.
  Habbo emptied the filter's ints and number and the type, width and label of the unused columns,
  kept the variable ids, and refused a filter that is no permanent user variable with
  `variable_leaderboard.invalid_configuration` (`qlab-ctx63` to `ctx66`); so does ours. That the
  number goes when only the comparison is off is inferred.

Saves Habbo took as sent, as ours does (`qlab-ctx29`, official client capture 2026-12-21): a
placeholder's name of 35 characters; a capturer of a furni variable; Filter Users by a furni
variable; the chest scanner with a user's, a furni's or a context variable (`qlab-ctx63`); "show
all" with a global or a context variable and text mode for a variable without a text connector in
the Variable placeholder; a Level-up or Time Utilities mask of 65535. Habbo refused an empty name
with `name_length`, a name of 41 the same, and "show all" with an empty delimiter with
`delimiter_empty`, as ours does.

Not known, because the editor never sends it and no such save was made on Habbo:

- What the Level-up System does with the manual table "1=10", a new line and "2=20". Habbo
  answered neither save of it (two ints, and five), and then answered no save for about half a
  minute; it took "5=100", a new line and "10=500" (2026-10-22). Here it is kept.
- Whether the global placeholder's "from another room" without a room (-1) is taken; here it is
  refused, and no shared placeholder list is sent that would offer the choice.
