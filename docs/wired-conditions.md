# Wired Conditions

- [How this was checked](#how-this-was-checked)
- [What every condition shares](#what-every-condition-shares)
- [The conditions](#the-conditions)
- [Each condition's options](#each-conditions-options)
- [Not in the checked room](#not-in-the-checked-room)
- [Where ours differs](#where-ours-differs)

What each wired condition's editor offers, what it sends when it is saved, and the box that
answers it here, the "not" boxes included. The wire shape of a box's editor is held by a test;
this page says what the options mean. The triggers and the effects have pages of their own,
[Wired Triggers](wired-triggers.md), [Wired Effects](wired-effects.md) and
[Wired Add-ons](wired-addons.md).

## How this was checked

On 2026-12-14 every condition box in a Habbo test room (40 boxes, 40 furni, 40 of the 45
condition codes; client build WIN63-202611201617-120873662) was opened through QX, which reads
the server's editor reply (`GetWiredConfig`). The editors were read in the official JavaScript
client (`habbo-js/com/sulake/habbo/roomevents/wired_setup/conditions/`, the chest editors in
`conditions/chests/`). Labels are the hotel's `ExternalTexts`.

Every field of the 40 replies equals the recordings of 2026-10 (client WIN63-202610201032) that
`Turbo.Tests/Rooms/Fixtures/official-wired-editor-opens.json` was generated from, and
`WiredOfficialEditorContractTests` checks that a freshly placed box here opens with that reply:
the code, the furni limit, wall furni, advanced mode, the allowed and default sources of every
slot, the default ints, what the quantifier counts and whether it is worded as a "not". The
fixture is regenerated from recordings, never edited by hand.

No box was saved or run on Habbo for this page: every box in the room was a fresh one, and a
save cannot be undone to that. What a condition answers was measured in the wired lab sessions
of 2026-10, and each box's class says which of them its rule stands on ("official client
capture", with the case and how often it held). Twelve conditions were also saved there with
the values in `Turbo.Tests/Rooms/Fixtures/official-wired-lab-replay.json`, replayed by
`WiredOfficialLabReplayTests`. Where neither says what Habbo's server does with a value its
editor never sends, this page says it is not known.

## What every condition shares

- **Furni limit 20** (`WiredConfig.SelectedItemsLimit`), and advanced mode on. No condition has
  a delay.
- **A quantifier**, "Match condition if:", on the boxes that ask something of each furni, each
  user or each variable holder. The server says what the radio counts (furni, users or
  variables, or nothing, which hides it) and the editor sends back the choice alone: 0 "All of
  the … match" (every fresh box) or 1 "Any of the … match". Over nothing at all, "all" holds
  and "any" does not (`FurnitureWiredConditionLogic.Quantify`).
- **A "not" box** is its positive twin with the answer turned round
  (`FurnitureWiredConditionLogic.IsNegative`), and the same editor under a code of its own. The
  server marks it so the radio reads "Any of the … does not match" (0) and "None of the …
  match" (1). Two "not" boxes have an editor of their own instead, Furnis have NO avatars (14)
  and Has NO Furni On (18); the server marks the first and not the second. The other conditions have no
  "not" box: the time, date, counter, altitude, direction, team rank and score, quantity,
  movement, variable value and age, level and chest boxes.
- **Int params** are written by the editor in a fixed order, below. A box nobody saved opens with
  its default ints, which the server sends.
- **Text.** An editor with no text input writes an empty text, and here a condition without one
  keeps none (`FurnitureWiredConditionLogic.GetStringParamMaxLength`). Every box nobody saved
  opens with an empty text.
- **Variable ids** are sent by the variable and chest boxes, one per slot, `"0"` in a box nobody
  saved. Those boxes also send the room's variables as their editor's context.

## The conditions

The default source of a slot is in bold; slots are separated by a semicolon. "Second pick" is
the furni picked with the editor's second picker (101), "by name" the user named in the box
(101). The last column is what the quantifier counts.

| Code | Furni | Habbo's name | Box here | Furni sources | User sources | Wall | Default ints | Quantifier |
|---|---|---|---|---|---|---|---|---|
| 0 | `wf_cnd_match_snapshot` | Furni States And Positions Match | `WiredConditionItemMatches` | triggering, **picked**, selector, signal | none | yes | `[0, 0, 0, 0]` | furni |
| 1 | `wf_cnd_furnis_hv_avtrs` | Furni has users | `WiredConditionItemHasHabbo` | triggering, **picked**, selector, signal | none | no | `[1]` | none |
| 2 | `wf_cnd_trggrer_on_frn` | Triggering User Is On Furni | `WiredConditionExecutorOnItem` | triggering, **picked**, selector, signal | **triggering**, selector, signal | no | `[]` | users |
| 3 | `wf_cnd_time_more_than` | More Than x Secs Elapsed Since Timer Reset | `WiredConditionTimerMoreThan` | none | none | no | `[20]` | none |
| 4 | `wf_cnd_time_less_than` | Less Than x Secs Elapsed Since Timer Reset | `WiredConditionTimerLessThan` | none | none | no | `[20]` | none |
| 5 | `wf_cnd_user_count_in` | User count in Room | `WiredConditionRoomHabboCount` | none | none | no | `[1, 50]` | none |
| 6 | `wf_cnd_actor_in_team` | User Is on Team x | `WiredConditionHabboInTeam` | none | **triggering**, selector, signal | no | `[0]` | users |
| 7 | `wf_cnd_has_furni_on` | Has Furni On | `WiredConditionItemHasItems` | triggering, **picked**, selector, signal | none | no | `[0]` | none |
| 8 | `wf_cnd_stuff_is` | Furni Matches | `WiredConditionItemPerType` | **triggering**, picked, second pick, selector, signal; triggering, **picked**, second pick, selector, signal | none | yes | `[]` | furni |
| 10 | `wf_cnd_actor_in_group` | Group Member | `WiredConditionGroupMember` | none | **triggering**, selector, signal | no | `[]` | users |
| 13 | `wf_cnd_not_match_snap` | Furni states DOESN'T match | `WiredNegativeConditionItemMatches` | triggering, **picked**, selector, signal | none | yes | `[0, 0, 0, 0]` | furni, as a "not" |
| 14 | `wf_cnd_not_hv_avtrs` | Furnis have NO avatars | `WiredNegativeConditionItemHasHabbo` | triggering, **picked**, selector, signal | none | no | `[0]` | none, as a "not" |
| 15 | `wf_cnd_not_trggrer_on` | Triggerer is NOT on furni | `WiredNegativeConditionExecutorOnItem` | triggering, **picked**, selector, signal | **triggering**, selector, signal | no | `[]` | users, as a "not" |
| 16 | `wf_cnd_not_user_count` | User DOESN'T count in Room | `WiredNegativeConditionRoomHabboCount` | none | none | no | `[1, 50]` | none, as a "not" |
| 17 | `wf_cnd_not_in_team` | NOT Team Member | `WiredNegativeConditionHabboInTeam` | none | **triggering**, selector, signal | no | `[0]` | users, as a "not" |
| 18 | `wf_cnd_not_furni_on` | Has NO Furni On | `WiredNegativeConditionItemHasItems` | triggering, **picked**, selector, signal | none | no | `[0]` | none |
| 19 | `wf_cnd_not_stuff_is` | Furni DOESN'T Match | `WiredNegativeConditionItemPerType` | **triggering**, picked, second pick, selector, signal; triggering, **picked**, second pick, selector, signal | none | yes | `[]` | furni, as a "not" |
| 21 | `wf_cnd_not_in_group` | NOT Group Member | `WiredNegativeConditionGroupMember` | none | **triggering**, selector, signal | no | `[]` | users, as a "not" |
| 24 | `wf_cnd_date_rng_active` | Date and Time | `WiredConditionDateRangeActive` | none | none | no | `[0, 0]` | none |
| 25 | `wf_cnd_has_handitem` | User has handitem | `WiredConditionHabboHasHanditem` | none | **triggering**, selector, signal | no | `[2]` | users |
| 26 | `wf_cnd_triggerer_match` | Triggerer Matches | `WiredConditionExecutorMatches` | none | **triggering**, selector, signal; triggering, **by name**, selector, signal | no | `[1]` | users |
| 27 | `wf_cnd_not_triggerer_match` | Triggerer DOESN'T Match | `WiredNegativeConditionExecutorMatches` | none | **triggering**, selector, signal; triggering, **by name**, selector, signal | no | `[1]` | users, as a "not" |
| 28 | `wf_cnd_match_time` | Time Matches | `WiredConditionTimeMatches` | none | none | no | `[0, 0, 0, 0, 0, 0, 0, 0, 0]` | none |
| 29 | `wf_cnd_match_date` | Date Matches | `WiredConditionDateMatches` | none | none | no | `[0, 0, 127, 1, 1, 4095, 0, 0]` | none |
| 30 | `wf_cnd_not_has_handitem` | User DOESN'T Have Handitem | `WiredNegativeConditionHabboHasHanditem` | none | **triggering**, selector, signal | no | `[2]` | users, as a "not" |
| 31 | `wf_cnd_team_has_rank` | Team Is Winning | `WiredConditionTeamHasRank` | none | **triggering**, selector, signal | no | `[0, 0]` | users |
| 32 | `wf_cnd_user_performs_action` | User Is Performing Action | `WiredConditionHabboPerformsAction` | none | **triggering**, selector, signal | no | `[0]` | users |
| 33 | `wf_cnd_not_user_performs_action` | User Is NOT Performing Action | `WiredNegativeConditionHabboPerformsAction` | none | **triggering**, selector, signal | no | `[0]` | users, as a "not" |
| 34 | `wf_cnd_team_has_score` | Team Has Score | `WiredConditionTeamHasScore` | none | **triggering**, selector, signal | no | `[0, 0, 0]` | users |
| 35 | `wf_cnd_counter_time_matches` | Counter Time Matches | `WiredConditionCounterTimeMatch` | triggering, **picked**, selector, signal | none | no | `[0, 0, 0, 0]` | furni |
| 36 | `wf_cnd_has_altitude` | Furni Altitude Matches | `WiredConditionItemHeightMatch` | triggering, **picked**, selector, signal | none | yes | `[0, 0]` | furni |
| 37 | `wf_cnd_actor_dir` | User Direction | `WiredConditionEntityDirection` | none | **triggering**, selector, signal | no | `[0]` | users |
| 38 | `wf_cnd_slc_quantity` | Selector Quantity | `WiredConditionSelectQuantity` | triggering, **selector**, signal | triggering, **selector**, signal | no | `[0, 5, 0]` | none |
| 39 | `wf_cnd_valid_moves` | Can Perform Movements | `WiredConditionValidMoves` | none | none | no | `[]` | none |
| 40 | `wf_cnd_has_var` | Has Variable | `WiredConditionHasVariable` | triggering, **picked**, selector, signal | **triggering**, selector, signal | yes | `[1]` | variables |
| 41 | `wf_cnd_neg_has_var` | DOESN’t Have Variable | `WiredNegativeConditionHasVariable` | triggering, **picked**, selector, signal | **triggering**, selector, signal | yes | `[1]` | variables, as a "not" |
| 42 | `wf_cnd_var_val_match` | Variable Value | `WiredConditionVariableValueMatch` | **triggering**, picked, second pick, selector, signal; triggering, picked, second pick, **selector**, signal | **triggering**, selector, signal; triggering, **selector**, signal | yes | `[1, 2, 0, 0, 0, -10, 0]` | variables |
| 43 | `wf_cnd_var_age_match` | Variable Age | `WiredConditionVariableAgeMatch` | **triggering**, picked, second pick, selector, signal; triggering, picked, second pick, **selector**, signal | **triggering**, selector, signal; triggering, **selector**, signal | yes | `[1, 0, 0, 0, 0, 1, 0, -10]` | variables |
| 45 | `wf_cnd_chest_has_items` | Chest Has X Items | `WiredConditionChestHasItems` | triggering, **picked**, selector, signal; triggering, picked, **selector**, signal | triggering, **selector**, signal | yes | `[0, 0, -20, 2]` | furni |
| 46 | `wf_cnd_chest_has_item_type` | Chest Contains Furni Type | `WiredConditionChestHasItemTypes` | triggering, **picked**, second pick, selector, signal; triggering, picked, **second pick**, selector, signal; **triggering**, picked, second pick, selector, signal | **triggering**, selector, signal | yes | `[0, 0, -20, 2]` | furni |

Codes 47 to 52 came later and are in [Wired of Client Build 140](wired-build-140.md).

## Each condition's options

### Furni

| Code | Int | Control | Values |
|---|---|---|---|
| 0, 13 | 0-3 | "Select Furni criteria that have to be matched:" | four checkboxes, 0 or 1 each: state, direction, position in room, altitude |
| 1 | 0 | "Allow triggering if:" | 0 one of the selected furni has an avatar on it, 1 all of them have (default) |
| 14 | 0 | "Allow triggering if:" | 1 one of the selected furni has no avatar on it, 0 all of them have none (default) |
| 7 | 0 | "Allow triggering if:" | 0 one of the selected furni has a furni on it (default), 1 all of them have |
| 18 | 0 | "Trigger condition if:" | 0 one or more of the selected furni has no furni on it (default), 1 all of them have none |
| 35 | 0-2 | "%minutes% minutes elapsed", "%seconds% seconds elapsed" | seconds 0 to 59, minutes 0 to 99, half second 0 or 1 |
| 35 | 3 | "Choose type:" | 0 lower than, 1 equals, 2 higher than |
| 36 | 0 | "Select altitude:" | 0 to 8000 hundredths of a tile |
| 36 | 1 | "Choose type:" | 0 lower than, 1 equals, 2 higher than |

States Match (0, 13) keeps how the picked furni stood when it was saved, and the server sends
that back as the editor's text. Furni Matches (8, 19) has no options: the furni to match (slot
0) must be among the furni to compare with (slot 1), the furni themselves and not their kind.
Counter Time Matches takes counters only. Can Perform Movements (39) has no options and no
sources.

### Users

| Code | Int | Control | Values |
|---|---|---|---|
| 5, 16 | 0, 1 | "At least %value% users", "No more than %value% users" | 0 to 125 each (default 1 and 50) |
| 6, 17 | 0 | "Pick team" | 0 any team (default), 1 red, 2 green, 3 blue, 4 yellow |
| 25, 30 | 0 | "Hand Item" | the list's (0, 2, 5, 7, 8, 9, 10, 27, default 2) or one copied from your own hand; 0 is an empty hand |
| 26, 27 | 0 | "User type:" | 1 Habbo (default), 2 pet, 4 bot |
| 31 | 0 | "Pick team" | 0 the triggerer's team (default), 1 to 4 a team |
| 31 | 1 | "Placement:" | 0 1st to 3 4th |
| 34 | 0 | "Pick team" | as 31 |
| 34 | 1 | "Team has to score:" | 0 to 1000 |
| 34 | 2 | "Choose type:" | 0 lower than, 1 equals, 2 higher than |
| 32, 33 | 0 | "Action:" | 0 Wave (default), 1 Blow, 2 Laugh, 3 Thumbs up, 4 Awake, 5 Idle, 6 Sit, 7 Stand, 8 Lay, 10 Signs, 11 Dance, and 67, which has no label |
| 37 | 0 | "Select direction:" | eight checkboxes, bit N for direction N: 0 to 255 |
| 38 | 0 | the source picker | 0 count the furni (default), 1 count the users |
| 38 | 1 | "Compare with:" | 0 to 100 (default 5) |
| 38 | 2 | "Choose type:" | 0 lower than, 1 equals, 2 higher than |

- **Group Member (10, 21):** the text is empty for "Current group", the room's own, or the id of
  a group picked from the list of the groups you are in. A user passes for any group they are in,
  worn or not (official client capture 2026-12-23: a member of one group wearing another's badge
  passed for both, and not for a group they are not in). The text is stored as a 64-bit number, or
  as nothing when it is none.
- **Triggerer Matches (26, 27):** the text is the name typed under "Specific user", 32
  characters, and empty for "Any user". The second user slot is who to compare with: the user
  named in the box by default.
- **User Is Performing Action (32, 33):** the text narrows a sign or a dance as the trigger's
  does ([User Performs Action](wired-triggers.md#user-performs-action-16)): `"5"` for a sign 0
  to 17, `"dance 2"` for a dance 1 to 4, and empty otherwise.

### Time

| Code | Int | Control | Values |
|---|---|---|---|
| 3 | 0 | "Active after:" | the slider's 1 to 1200 half seconds, written plus one: 2 to 1201 (default 20) |
| 4 | 0 | "Active before:" | as 3 |
| 28 | 0-2 | "Do not use filter" / "Exact" / "Range" for seconds, minutes, hours | 0 or 1 each: whether that part is compared |
| 28 | 3-8 | the ranges | seconds, minutes (0 to 59) and hours (0 to 23), a low and a high end each; "Exact" writes both ends alike |
| 29 | 0, 1 | whether the day and the year are compared | 0 or 1 each |
| 29 | 2 | the weekday checkboxes | bit 0 Monday to bit 6 Sunday (default 127, all) |
| 29 | 3, 4 | the day's range | 1 to 31 |
| 29 | 5 | the month checkboxes | bit 0 January to bit 11 December (default 4095, all) |
| 29 | 6, 7 | the year's range | 0 to 9999 |

- **Time Matches (28), Date Matches (29):** the text is the timezone picked under "Select
  timezone", one of the hotel's `wired.timezones`; the dropdown shows only when the hotel
  offers more than one. An old name (`US/Central`, `EET`) works on every host, also where the
  system no longer has it (Ubuntu's `tzdata-legacy`). A range whose low end is past its high end wraps round (hours 22 to 2,
  days 30 to 26), a year range like that never holds.
- **Date and Time (24):** "Start date:" and "End date:", typed as `YYYY/MM/DD HH:MM` and written
  as unix seconds. The editor writes no int for a date it cannot read and never an end without
  a start, so a save holds two ints, one or none. It is active from the start to the end, both
  included, and never without an end.
- **The timer conditions (3, 4):** the pulse the time is reached passes both.

### Variables and chests

Has Variable (40, 41) writes the target: furni (0), user (1, the default) or context (-20).
Its editor never writes global; Habbo takes a save that does, and the condition is then true
([Wired Stacks](wired-stacks.md#variables)). Its picker offers only a variable that is not always available.

Variable Value (42) writes the target (furni, user, global -10 or context), the comparison (0
`<`, 1 `=`, 2 `>` the default, 3 `≤`, 4 `≠`, 5 `≥`), then the reference: 0 a number or 1 a
variable, the number as a 64-bit value in two ints (a high word of 0 or -1, then the value), the
reference variable's holder (global by default) and "Use the same furni or user as the target
variable". Its picker offers only a variable that has a value. A two-int number is read whole.

Variable Age (43) writes the target, the comparison (0 lower than or 2 higher than; the editor
has no "equals"), "Compare value:" (0 creation time, 1 last update time), the duration in two
ints, its unit (0 milliseconds, 1 seconds the default, 2 minutes, 3 hours, 4 days, 5 weeks, 6
months, 7 years), then whether the duration is a variable's value (1) and that variable's
holder. Its picker offers only a variable whose creation or update time can be read.

Chest Has X Items (45) and Chest Contains Furni Type (46) write the number, 0 to 1000000, the
number-or-variable switch, the variable's holder (context by default) and the comparison (the
six of Variable Value, `>` by default). Code 45 compares what each picked chest holds, furni or
credits; code 46 counts each furni type of its first slot over the picked chests together, and
takes furni chests only. Neither asks for the chest to be unlocked or a wired chest
([Wired Stacks at Runtime](wired-stacks.md#chests)).

## Not in the checked room

User Is Wearing Badge (11), User Is Wearing Effect (12) and their "not" boxes (22, 23:
`wf_cnd_wearing_badge`, `wf_cnd_wearing_effect`, `wf_cnd_not_wearing_b`,
`wf_cnd_not_wearing_fx`) are in the hotel's furnidata but were not in the room, and no recording
has them either. Their options are read from the editors alone:

- **Wearing Badge (11, 22):** "Badge code:", a line of 1000 characters. Here a user matches when
  one of the badges they wear has that code, letter case ignored, and a bot wears none.
- **Wearing Effect (12, 23):** "Effect ID:", a number input over the whole int range. Here 0
  matches any effect.

What their quantifier counts is not known. Every other condition that asks something of each
user counts users; here these two show no radio and ask every user.

User Level (44) has an editor in the client (a level 1 to 30 and the three-way comparison) and
no furni in the hotel's furnidata. Here it is `wf_cnd_user_level`, a name of our own, and reads
the room's `@level`.

## Where ours differs

A box here does what Habbo's does and nothing more, with no option of our own
([Wired Rules](rules/wired.md#wired)). This check changed:

- Every condition kept up to 2000 characters of text, even one whose editor has no text input.
  A condition now keeps only what its editor writes: none, or a badge code of 1000 characters,
  a user name of 32, a timezone's name, a group's id, or a sign or dance filter.
- Has Variable and its "not" box accepted a global target, which their editor does not offer,
  and looked for the variable on no holder. The save is taken, as Habbo takes it, and a global
  variable is always held.
- Triggerer Matches read its user type as a mask, so 3 matched a Habbo or a pet. It is one kind
  held within 1 to 4, as on Users By Type: Habbo stored 0 as 1 and 5 and 8 as 4, and with a
  Habbo clicking, 1 and 0 held and 2, 3, 5 and 8 did not (`qlab-ctx29` r1).
- Less Than x Secs refused a time below 1 or past 1201, and More Than one of 0. Habbo stores 0,
  1202 and 5000 as sent on both (`qlab-ctx29` c3, c4), and so does ours.
- User Direction refused a mask past 255. Habbo stored 256 and 511 as 255 (`qlab-ctx29` r2), and
  so does ours; with no direction ticked it never holds, there and here.
- Time Matches and Date Matches kept a timezone the server does not know, and read the room's.
  Habbo stores it as none (`Mars/Olympus`), and so does ours; it kept `Europe/Helsinki`, which
  its list does not offer (`qlab-ctx29` c10 to c12).

Saves Habbo took as sent, as ours does (`qlab-ctx29`, official client capture 2026-12-21): a
Variable Age comparison of 1 (equals), which its editor does not offer; Has Variable picking an
always-available variable (`@class_id`); Variable Value picking one without a value.

Not known, because the editor never sends it and no such save was made on Habbo:

- How long a user name Triggerer Matches keeps. Habbo kept 31, 32 and 33 characters, where
  Users By Name refuses one of 31 (`wiredfurni.error.username_length`); here it is cut to the
  input's 32.
