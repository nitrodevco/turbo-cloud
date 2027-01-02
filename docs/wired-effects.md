# Wired Effects

- [How this was checked](#how-this-was-checked)
- [What every effect shares](#what-every-effect-shares)
- [The effects](#the-effects)
- [Each effect's options](#each-effects-options)
- [Not in the checked room](#not-in-the-checked-room)
- [Where ours differs](#where-ours-differs)

What each wired effect's editor offers, what it sends when it is saved, and the box that answers
it here. The wire shape of a box's editor is held by a test; this page says what the options
mean. The triggers have a page of their own, [Wired Triggers](wired-triggers.md).

## How this was checked

On 2026-12-14 every effect box in a Habbo test room (58 boxes, 54 furni, 50 of the effect codes;
client build WIN63-202611201617-120873662) was opened through QX, which reads the server's
editor reply (`GetWiredConfig`). The editors were read in the official JavaScript client
(`habbo-js/com/sulake/habbo/roomevents/wired_setup/actiontypes/`, the chest editors in
`actiontypes/chests/`, codes 61 to 64 in `habbo-js/_unmatched/`). Labels are the hotel's
`ExternalTexts`.

Every field of the 54 replies equals the recordings of 2026-10 (client WIN63-202610201032) that
`Turbo.Tests/Rooms/Fixtures/official-wired-editor-opens.json` was generated from, and
`WiredOfficialEditorContractTests` checks that a freshly placed box here opens with that reply:
the code, the furni limit, wall furni, advanced mode, the allowed and default sources of every
slot and the default ints. The fixture is regenerated from recordings, never edited by hand.

No box was saved or run on Habbo for this page: every box in the room was a fresh one, and a
save cannot be undone to that. Earlier wired lab sessions did save and run boxes on Habbo
(`Turbo.Tests/Rooms/Fixtures/official-wired-lab-replay.json`, replayed by
`WiredOfficialLabReplayTests`), and where one of them meets an option, it decides: Change
Variable takes an operand high word other than the 0 or -1 its editor writes (session wlab8/0
saved 1, 2147483647, -2147483648 and 1073741824), and leaves a variable made without a value
alone (wlab6/4). The replay stands chests, counters and antennas as plain furni, so it compares
no chest effect: a save that picks one is refused there. Where neither says what Habbo's server
does with a value its editor never sends, this page says it is not known.

## What every effect shares

- **Furni limit 20** (`WiredConfig.SelectedItemsLimit`), and advanced mode on.
- **A delay**, "Delay (seconds):", in one of two modes. Standard counts half-second pulses, 0 to
  120 (60 s), and is sent as the count. Precise counts 0.05 s steps, 0 to 1200, and is sent as
  minus the milliseconds, -50 to -60000. Here both are held to
  `WiredConfig.ActionDelayMaxPulses` (120) and a precise delay to whole 50 ms steps
  (`WiredPulses.ActionDelayToMs`). A box nobody saved opens with no delay.
- **Int params** are written by the editor in a fixed order, below. A box nobody saved opens with
  its default ints, which the server sends.
- **Text.** An editor with no text input writes an empty text, and here an effect without one
  keeps none (`FurnitureWiredActionLogic.GetStringParamMaxLength`). An editor with several
  inputs joins them with a tab, and each is cut to its own length here, so a long bot name
  cannot push the message after it out. A text area is cut to its own lines as well
  (`FurnitureWiredLogic.GetTextFields`). Every box nobody saved opens with an empty text.
- **Variable ids** are sent by the variable, chest and Place Furni boxes, one per slot, `"0"` in
  a box nobody saved. Those boxes and the dataframe also send the room's variables as their
  editor's context; Show Message, the two bot talk boxes and the two Link boxes send the
  placeholders.

## The effects

The default source of a slot is in bold. "Second pick" is the furni picked with the editor's
second picker (101), "snapshot" the furni Place Furni copied (110).

| Code | Furni | Habbo's name | Box here | Furni sources | User sources | Wall | Default ints |
|---|---|---|---|---|---|---|---|
| 0 | `wf_act_toggle_state` | Toggle Furni State | `WiredActionToggleItemState` | triggering, **picked**, selector, signal | none | yes | `[0]` |
| 1 | `wf_act_reset_timers` | Timer Reset | `WiredActionResetTimers` | none | none | no | `[]` |
| 3 | `wf_act_match_to_sshot` | Match Furni to Position & State | `WiredActionMatchToSnapshot` | triggering, **picked**, selector, signal | none | yes | `[0, 0, 0, 0, 1]` |
| 4 | `wf_act_move_rotate` | Move And Rotate Furni | `WiredActionMoveRotateFurni` | triggering, **picked**, selector, signal | none | yes | `[0, 0, 1]` |
| 6 | `wf_act_give_score` | Give Points | `WiredActionGiveScore` | none | **triggering**, selector, signal | no | `[5, 0]` |
| 7 | `wf_act_show_message` | Show Message | `WiredActionShowMessage` | none | **triggering**, selector, signal | no | `[0, 202, -1]` |
| 8 | `wf_act_teleport_to` | Teleport To Furni | `WiredActionTeleportTo` | triggering, **picked**, selector, signal | **triggering**, selector, signal | no | `[0]` |
| 9 | `wf_act_join_team` | Join team | `WiredActionJoinTeam` | none | **triggering**, selector, signal | no | `[1, 0]` |
| 10 | `wf_act_leave_team` | Leave Team | `WiredActionLeaveTeam` | none | **triggering**, selector, signal | no | `[]` |
| 11 | `wf_act_chase` | Move Furni towards nearest user | `WiredActionChaseHabbo` | triggering, **picked**, selector, signal | none | no | `[]` |
| 12 | `wf_act_flee` | Move Furni away from nearest user | `WiredActionFleeHabbo` | triggering, **picked**, selector, signal | none | no | `[]` |
| 13 | `wf_act_move_to_dir` | Change Furni Direction | `WiredActionMoveToDirection` | triggering, **picked**, selector, signal | none | no | `[0, 0, 1]` |
| 14 | `wf_act_give_score_tm` | Give score to a predefined team | `WiredActionGiveScoreToTeam` | none | none | no | `[5, 0, 1]` |
| 15 | `wf_act_toggle_to_rnd` | Toggle Furni to Random State | `WiredActionToggleToRandomState` | triggering, **picked**, selector, signal | none | yes | `[]` |
| 18 | `wf_act_call_stacks` | Execute Wired Stacks | `WiredActionCallStacks` | triggering, **picked**, selector, signal | none | no | `[]` |
| 19 | `wf_act_kick_user` | Kick User | `WiredActionKickUser` | none | **triggering**, selector, signal | no | `[]` |
| 21 | `wf_act_bot_teleport` | Teleport Bot to Furni | `WiredActionBotTeleport` | triggering, **picked**, selector, signal | triggering, **bot by name**, selector, signal | no | `[]` |
| 22 | `wf_act_bot_move` | Bot moves to Furni | `WiredActionBotMove` | triggering, **picked**, selector, signal | triggering, **bot by name**, selector, signal | no | `[]` |
| 23 | `wf_act_bot_talk` | Bot talks to all users | `WiredActionBotTalk` | none | triggering, **bot by name**, selector, signal | no | `[0, -1, 0]` |
| 24 | `wf_act_bot_give_handitem` | Give Handitem | `WiredActionBotGiveHandItem` | none | 1: triggering, **bot by name**, selector, signal; 2: **triggering**, selector, signal | no | `[2]` |
| 25 | `wf_act_bot_follow_avatar` | Bot follows user | `WiredActionBotFollowAvatar` | none | 1: triggering, **bot by name**, selector, signal; 2: **triggering**, selector, signal | no | `[1]` |
| 26 | `wf_act_bot_clothes` | Bot changes clothes | `WiredActionBotChangeFigure` | none | triggering, **bot by name**, selector, signal | no | `[]` |
| 27 | `wf_act_bot_talk_to_avatar` | Bot talks or whispers to user | `WiredActionBotTalkToAvatar` | none | 1: triggering, **bot by name**, selector, signal; 2: **triggering**, selector, signal | no | `[0, -1, 0]` |
| 28 | `wf_act_control_clock` | Control counter | `WiredActionControlClock` | triggering, **picked**, selector, signal | none | no | `[0]` |
| 29 | `wf_act_set_altitude` | Set Furni Altitude | `WiredActionSetAltitude` | triggering, **picked**, selector, signal | none | yes | `[0, 0]` |
| 30 | `wf_act_send_signal` | Send Signal | `WiredActionSendSignal` | 2 slots, each triggering, picked, second pick, selector, signal; defaults **picked**, **selector** | triggering, **selector**, signal | no | `[0, 0]` |
| 31 | `wf_act_freeze` | Freeze User | `WiredActionFreezeUser` | none | **triggering**, selector, signal | no | `[0, 0]` |
| 32 | `wf_act_unfreeze` | Unfreeze User | `WiredActionUnfreezeUser` | none | **triggering**, selector, signal | no | `[]` |
| 33 | `wf_act_rel_mov` | Relative Furni Movement | `WiredActionRelativeMove` | triggering, **picked**, selector, signal | none | yes | `[0, 0]` |
| 34 | `wf_act_furni_to_furni` | Move Furni To Furni | `WiredActionFurniToFurni` | 1: **triggering**, picked, second pick, selector, signal; 2: triggering, **picked**, second pick, selector, signal | none | yes | `[]` |
| 35 | `wf_act_furni_to_user` | Move Furni To User | `WiredActionFurniToUser` | triggering, **picked**, selector, signal | **triggering**, selector, signal | no | `[]` |
| 36 | `wf_act_neg_call_stacks` | Execute stacks (negative) | `WiredActionNegativeCallStacks` | triggering, **picked**, selector, signal | none | no | `[]` |
| 37 | `wf_act_neg_send_signal` | Send Signal (negative) | `WiredActionNegativeSendSignal` | 2 slots, each triggering, picked, second pick, selector, signal; defaults **picked**, **selector** | triggering, **selector**, signal | no | `[0, 0]` |
| 38 | `wf_act_adjust_clock` | Adjust Counter Time | `WiredActionAdjustClock` | triggering, **picked**, selector, signal | none | no | `[0, 0, 0, 0]` |
| 39 | `wf_act_give_var` | Give Variable | `WiredActionGiveVariable` | 2 slots, each triggering, picked, second pick, selector, signal; defaults **triggering**, **selector** | 2 slots, each triggering, selector, signal; defaults **triggering**, **selector** | yes | `[1, 0, 0, 0, 0, -10, 0]` |
| 40 | `wf_act_remove_var` | Remove Variable | `WiredActionRemoveVariable` | triggering, **picked**, selector, signal | **triggering**, selector, signal | yes | `[1]` |
| 41 | `wf_act_change_var_val` | Change Variable Value | `WiredActionChangeVariable` | 2 slots, each triggering, picked, second pick, selector, signal; defaults **triggering**, **selector** | 2 slots, each triggering, selector, signal; defaults **triggering**, **selector** | yes | `[1, 0, 0, 0, 0, -10, 0]` |
| 42 | `wf_act_move_rotate_user` | Move And Rotate User | `WiredActionMoveRotateUser` | none | **triggering**, selector, signal | no | `[-1, -1]` |
| 43 | `wf_act_user_to_furni` | Move User to Furni | `WiredActionUserToFurni` | triggering, **picked**, selector, signal | **triggering**, selector, signal | no | `[0]` |
| 44 | `wf_act_teleport_to_room` | Teleport to Room | `WiredActionTeleportToRoom` | triggering, **picked**, selector, signal | **triggering**, selector, signal | no | `[]` |
| 45 | `wf_act_give_currency` | Give Currency From Chest | `WiredActionGiveCurrencyFromChest` | 2 slots, each triggering, picked, second pick, selector, signal; defaults **picked**, **selector** | 2 slots, each triggering, selector, signal; defaults **triggering**, **selector** | yes | `[0, 1, 0, -20, 1, 11]` |
| 46 | `wf_act_give_furni` | Give Furni From Chest | `WiredActionGiveFurniFromChest` | 2 slots, each triggering, picked, second pick, selector, signal; defaults **picked**, **selector** | 2 slots, each triggering, selector, signal; defaults **triggering**, **selector** | yes | `[0, 1, 0, -20, 1, 0]` |
| 47 | `wf_act_init_transaction` | Initiate Transaction | `WiredActionInitiateTransaction` | 3 slots, each triggering, picked, second pick, selector, signal; defaults **picked**, **second pick**, **selector** | 2 slots, each triggering, selector, signal; defaults **triggering**, **selector** | yes | `[0, 10, 0, -20, 0, 300]` |
| 48 | `wf_act_cancel_transaction` | Cancel Transaction | `WiredActionCancelTransaction` | triggering, **picked**, selector, signal | **triggering**, selector, signal | no | `[0]` |
| 49 | `wf_act_log` | Write to logs | `WiredActionWriteToLogs` | none | none | no | `[0]` |
| 50 | `wf_act_neg_log` | Write to logs (negative) | `WiredActionNegativeWriteToLogs` | none | none | no | `[0]` |
| 54 | `wf_act_click_conf` | Set Clicking Configurations | `WiredActionClickSettings` | none | **triggering**, selector, signal | no | `[0, 0]` |
| 55 | `wf_act_place_furni` | Place Temporary Furni | `WiredActionPlaceFurni` | 1: triggering, picked, second pick, **snapshot**, selector, signal; 2: **triggering**, picked, second pick, selector, signal; 3: triggering, picked, second pick, **selector**, signal | 2 slots, each triggering, selector, signal; defaults **triggering**, **selector** | yes | `[0, 0, 0, 0, 0, 0, 0, 0, 0, -20]` |
| 56 | `wf_act_remove_furni` | Remove Temporary Furni | `WiredActionRemoveFurni` | triggering, **selector**, signal | none | no | `[]` |
| 57 | `wf_act_move_furni_as_group` | Move Furni As Group | `WiredActionMoveAsGroup` | 1: triggering, **picked**, second pick, selector, signal; 2: **triggering**, picked, second pick, selector, signal | **triggering**, selector, signal | yes | `[1, 0, 0]` |
| 61 | `wf_act_set_visibility` | Set Visibility | `WiredActionSetFurniTransparency` | triggering, **picked**, selector, signal | 2 slots, each **triggering**, selector, signal | yes | `[0, 100, 0, 4, 0]` |
| 62 | `wf_act_set_highlight` | Set Highlight | `WiredActionSetHighlight` | triggering, **picked**, selector, signal | 2 slots, each **triggering**, selector, signal | yes | `[0, 0, 100, 16771584, 0, 4, 0]` |
| 63 | `wf_act_send_message` | Send Link Message | `WiredActionSendMessage` | triggering, **picked**, selector, signal | none | no | `[0]` |
| 64 | `wf_act_send_dataframe` | Send Link Dataframe | `WiredActionSendDataframe` | 13 slots, each triggering, picked, second pick, selector, signal; defaults **picked**, then **selector** | 12 slots, each **triggering**, selector, signal | yes | 37 ints |

Codes 65 to 86 came later and are in [Wired of Client Build 140](wired-build-140.md).

The room held two boxes each of codes 18, 36, 63 and 64; each pair answered alike.

## Each effect's options

An effect not listed here has no options: its editor shows only its pickers and the delay. They
are Timer Reset (1), Leave Team (10), Chase (11), Flee (12), Toggle to Random State (15), Execute
Wired Stacks and its negative (18, 36), Unfreeze User (32), Move Furni To Furni (34), Move Furni
To User (35), Teleport to Room (44) and Remove Temporary Furni (56). None of them keeps a text.

### Furni

| Code | Int | Control | Values |
|---|---|---|---|
| 0 | 0 | "Choose toggle type:" | 0 next state (default), 1 previous state |
| 3 | 0-3 | "Select Furni criteria that have to be matched:" | current state, direction, position, altitude; each 0 or 1 |
| 4 | 0 | "Move furni:" | 0 no movement, 1 random, 2 east or west, 3 north or south, 4 to 7 north, east, south, west, 8 to 11 north-east, south-east, south-west, north-west |
| 4 | 1 | "Rotate furni:" | 0 none, 1 clockwise, 2 counter clockwise, 3 one of the two at random; each to the next direction the furni has (`docs/wired-stacks.md`) |
| 13 | 0 | start direction | 0 to 7 |
| 13 | 1 | "When move is blocked" | 0 wait, 1 right 45°, 2 right 90°, 3 left 45°, 4 left 90°, 5 turn back, 6 random |
| 13 | 2 | "When colliding with user" | 0 off, 1 "Block furni movements" (default) |
| 29 | 0 | "Select altitude:" | 0 to 8000 hundredths of a tile |
| 29 | 1 | "Choose type:" | 0 increase, 1 decrease, 2 set |
| 33 | 0, 1 | "X axis", "Y axis" | -20 to 20 tiles |
| 57 | 0 | the target picker | 0 a furni, 1 a user (default) |
| 57 | 1, 2 | "Offsets:" X, Y | -64 to 64 |

Match to Snapshot (3) and Move and Rotate (4) open with a hidden last int of 1 that their editors
neither show nor write; a save stores it as 0, as Habbo's does. Set Furni Altitude clamps an
altitude past 8000, as Habbo's does. It leaves a Battle Banzai and a Freeze tile on the floor
(`qlab-ctx84`).

Toggle Furni State starts a counter that does not run and leaves one that runs alone. It does
nothing to an antenna or to the furni of the room's game
([Room Games](room-games.md#banzais-pyramid-and-sphere)).

### Users

| Code | Int | Control | Values |
|---|---|---|---|
| 6, 14 | 0 | "Set the points:" with "Add points" / "Remove points" | 1 to 1000, removed points written negative |
| 6, 14 | 1 | "Amount of times per game" | 1 to 10, or 0 for ∞; the slider shows only on a box already holding 1 to 10 |
| 14 | 2 | "Pick team" | 1 red, 2 green, 3 blue, 4 yellow |
| 7 | 0 | "Message visibility:" | 0 only the user, 1 everyone |
| 7 | 1 | "Notification style:" | 34, 200 to 202, 210 to 212, 220 to 229, 250 to 252 (default 202) |
| 7 | 2 | "Chat bubble width:" | -1 the user's preference (default), 0 wide, 1 normal, 2 thin |
| 8 | 0 | "Fast teleportation" | 0 off, 1 on |
| 9 | 0 | "Pick team" | 1 red (default) to 4 yellow |
| 9 | 1 | "Choose type:" | 0 Wired, 1 Battle Banzai, 2 Freeze |
| 20 | 0 | "Length: N minutes" | 0 to 10 (default 1) |
| 31 | 0 | "Pick an effect:" | 0 to 4: effects 218, 12, 11, 53, 163 (`WiredConfig.FreezeEffectIds`) |
| 31 | 1 | "Unfreeze when teleporting" | 0 or 1 |
| 42 | 0 | "Move user:" | -1 none, 0 to 7 a direction |
| 42 | 1 | "Rotate user:" | -1 none, 0 to 7 a direction, 9 clockwise, 10 counter clockwise |
| 43 | 0 | "If the user was walking:" | 0 keep walking if moved closer, 1 keep walking, 2 stop |
| 54 | 0 | "When clicking a user:" | 0 default, 1 walk behind the user, 2 click passes through |
| 54 | 1 | "When clicking a furni:" | 0 default, 1 click passes through |

Show Message's text is "Message:", a text area of 400 characters on 8 lines with the
placeholders of the stack. No more than 10 of its bubbles come over one player in 5 seconds, nor
40 in 30; what is past that is dropped, and the box flashes all the same (`qlab-ctx43`,
`WiredConfig.MessagesPerBurst`). Kick User's and Mute User's is "Message:", a line of 100 characters.

#### A user who is walking

Recorded on 2026-12-27 (`qlab-ctx71`, `ctx75` to `ctx87`), a click firing the box while the user was
between two tiles. Most cases were run two to four times; those only one run of a scenario covers are
the distances of `ctx83`, `ctx86` and `ctx87`, which all fit the one rule below.

- **A user in the middle of a step is on the tile they are stepping onto**, to every box that asks:
  Carry Users, the area and neighbourhood selectors, and `@position` with its parts, read or written.
- **A move sends a walker as a walk**, from the tile the step began on, and slides a standing user.
- **The walk goes on when the move took them "closer"** and ends where they are put when it did not.
  "Closer" is measured along the way to where the walk was going, around what is in it, a diagonal
  step counting one and a half. The way from the new tile may be up to one straight step longer than
  what is left after the step under way. Moved on its last step a walk always ends.
- **Freeze and Control User Camera** without "Allow walking" end the walk on the tile the user is
  stepping onto.
- **Move User To Furni** follows its option: walk on if closer, walk on, or stop. A user stepping
  onto the furni's tile is not moved, and walks on with any option.
- **Move/Rotate User and a write to `@position`, `@position.x` or `@position.y`** always go by
  "closer". The part of the position not written is that of the tile being stepped onto, and writing
  that tile itself moves nobody. A write to `@direction` turns them and the walk goes on.
- **Carry Users** takes along whoever is stepping onto the furni and leaves whoever is stepping off
  it. The walk takes one step from where they were carried before it is asked whether they are
  "closer", and ends after that step when they are not.
- **Set Furni Altitude** under a user stepping onto the furni takes the step to its new height, with
  or without Carry Users, and the walk goes on.
- **Teleport To** shows the user standing where they are on the cycle before they land. Until then
  they walk on, or set out; the walk ends there and does not go on after the landing. A walk asked for
  just before that cycle is dropped, and one asked for after it starts where they land. With "Fast
  teleportation" that cycle is the next one, so the walk ends as the box fires.

Not recorded on a walker: a furni raised on the walk's last step onto it, and `@altitude` read in the
middle of a step.

### Bots

Every bot box has "Bot Name:", 32 characters, and its first user slot picks the bots.

- **Talk (23), talk or whisper to user (27):** the name, a tab and the message, a text area of
  400 characters on 8 lines, the one Show Message has. Int 0 is "Talk" (0) or "Shout" (23) /
  "Whisper" (27) (1), int 1 the bubble width as Show Message's, int 2 "Hide the bot's name in
  chat".
- **Give Handitem (24):** int 0 is the hand item: the list's (0, 2, 5, 7, 8, 9, 10, 27, 1126,
  1127, 1128, default 2) or one copied from your own hand. Unticking "Give hand item using bot"
  writes an empty name.
- **Follows user (25):** int 0 is 1 start (default) or 0 stop following.
- **Changes clothes (26):** the name, a tab and the figure "Copy My Looks" copied; the figure is
  kept as the bot may wear it.
- **Teleport (21) and moves to (22):** the name only.

### Logic and variables

| Code | Int | Control | Values |
|---|---|---|---|
| 28 | 0 | "Select option" | 0 start, 1 stop, 2 reset, 3 pause, 4 resume |
| 30, 37 | 0, 1 | "Send signal for each furni", "... for each user" | 0 or 1 each |
| 38 | 0-3 | seconds, minutes, half second, "Choose type:" | 0 to 59, 0 to 99, 0 or 1, 0 increase, 1 decrease, 2 set |
| 49, 50 | 0 | "Log level:" | 0 info, 1 warn, 2 error, 3 debug |
| 63 | 0 | "Message source" | 0 from the trigger, 1 custom |

Give Variable (39) writes the target (furni, user or context; a global one is taken when sent and
gives nothing, see [Wired Stacks](wired-stacks.md#variables)), the initial value as a 64-bit number
in two ints (the editor writes a high word of 0 or -1, then the value), "Override existing
variable", then the value's source: 0 the number, 1 a variable, its holder (furni, user, global or
context) and "Use the same furni or user as the target variable". Change Variable (41) writes the
target (any of the four), the operation (0 to 6, 40, 41, 50, 60, 100 to 105, 110 to 122), then the
operand the same way. Remove Variable (40) writes the target only (furni, user or context). Their
pickers offer only a variable that can be created and deleted (39, 40) or written (41). A two-int
number is read whole, high word and all, as Habbo reads it. A value is 64-bit and wraps past its
ends (2^62 × 4 is 0), and the client is shown it held within 32 bits
(`WiredVariableValue.ToClient`). A variable made without a value holds -1 once given, whatever the
box gave it.

Write to logs takes a line of 400 characters; Send Link Message a text area of 1000 characters
with the placeholders, refused past 1000 UTF-8 bytes.
Send Link Dataframe has 0 to 12 rows, each a 40-character key, a mode (0 number, 1 variable, 2
variable text, 3 custom message), the value and its holder, written as 37 ints and a JSON text
(`WiredActionSendDataframe`). A variable row reads one of its holders, drawn for each row, and
one nobody holds sends -1 as a value and `null` as text
([Wired Stacks at Runtime](wired-stacks.md#the-link)).

### Chests and visuals

- **Give Currency (45), Give Furni (46) from chest:** int 0 "Give specified amount" (0) or
  "Give all" (1); int 1 the amount, 1 and up; ints 2 and 3 the amount's number or variable and
  its holder; int 4 "Show pop-up by default"; int 5 the earnings category (11 games, 13
  agencies) or the order furni are taken in (0 random, 1 first in first out, 2 last in first
  out). The text is "Reward text:", a text area of 200 characters on 3 lines. What they answer
  when the chest cannot give is in [Wired Stacks](wired-stacks.md#gives-and-transactions).
- **Initiate Transaction (47):** int 0 mode (0 normal, 1 multiplier, 2 auto-multiplier), int 1
  the multiplier, 1 to 500, ints 2 and 3 its number or variable, int 4 "Automatically cancel
  trade after timeout", int 5 the timeout, 30 to 3600 seconds.
- **Cancel Transaction (48):** int 0 the picked contract (0) or any ongoing transaction (1).
- **Place Temporary Furni (55):** the custom target's kind, "Target location:", "Target
  altitude:", the offsets (X, Y -64 to 64, altitude -8000 to 8000), "Spawn with variable:"
  and its value.
- **Set Visibility (61):** who sees it (selected users or everyone), visible (0) or invisible
  (100), "Allow clicks to pass through the target", the easing (0 instant to 4 ease in-out,
  default 4), and whether the target is users.
- **Set Highlight (62):** who sees it, the type (0 outline, 1 soft glow, 2 darken, 3 color tint,
  4 brighten, 5 neon aura), the strength, the colour, the animation (0 steady, 1 pulse), the
  easing and whether the target is users. Darken is offered only at the levels of the hotel's
  `wired.furni_highlight.darken_levels` (`WiredConfig.FurniHighlightDarkenLevels`).

## Not in the checked room

Move Furni To (16), Give Reward (17), Mute User (20), Progress Achievement (51), Give Effect
(52), Override Height (53), Progress Reward Track (58) and Reset Reward Track (59) were not in
the room, and no recording has them either. Their options are read from the editors alone:

- **Move Furni To (16):** a direction radio of 0, 2, 4, 6 and "Space placed Furnis N tiles
  apart", 1 to 5. Only `movefurni.0` has a text ("No movement"), so what 2, 4 and 6 are called
  and whether the slider spaces the furni apart is not known; here they are north, east, south
  and west, and the furni land on one tile that far from the target.
- **Give Reward (17):** how often (once, or once per N days, hours or minutes), unique
  rewards, a total limit of 1 to 1000 (0 none) and N, 1 to 9999. The text is up to 20 prizes,
  each "type,code,probability" (0 a badge, 1 a product; a code of 100 characters; 1 to 100),
  joined by semicolons: 2139 characters at most, all kept here. Only staff may save it here.
- **Mute User (20):** "Message:", 100 characters, and "Length: N minutes", 0 to 10.
- **Progress Achievement (51):** "Progression mode:" add (1) or set (0), the progress as a number
  or a variable, and the achievement, picked from those the room's enablers enable.
- **Give Effect (52):** an effect id 0 to 10000 (default 13), a priority 0 to 2 (default 1, as build 140's editor starts it) and a type 0 or
  1; the hotel has no text for any of them, and here only the effect id is used. Of the ids the
  editor takes, a save keeps 0 (none) or an effect the hotel has (`docs/gamedata.md`, *Effect and
  pet numbers*); what Habbo's server does with an id it has no effect for is not known.
- **Override Height (53):** a height 0 to 8000 and a type 0 or 1; no text and no recording, and
  here the box does nothing.
- **Progress Reward Track (58):** "Add to existing score", the score (1 and up) as a number or a
  variable, and the text "Track id:", a tab and "Task id:", each 100 letters, digits or `_`. Only staff may save it here.
- **Reset Reward Track (59):** the text "Track id:", 100 characters. Only staff may save it here.

## Where ours differs

A box here does what Habbo's does and nothing more, with no option of our own
([Wired Rules](rules/wired.md#wired)). This check changed:

- Every effect kept up to 2000 characters of text, even one whose editor has no text input, and
  such a text could ask for the trigger's text. An effect now keeps only what its editor writes.
- The bot boxes kept a name of up to 2000 characters, and now keep the editor's 32. The talk
  boxes cut their name and message as one string; each is now cut to its own length, and the
  message to 8 lines. Show Message is cut to 8 lines, and the chest pop-up to 3.
- Give Reward cut a full save at 2000 characters and lost its last prize; it now keeps 2139. The
  reward track ids are cut to 100 characters each.
- Remove Variable accepted a global target, which its editor does not offer, and could empty
  a room variable. Habbo takes that save and removes nothing (seen 2026-12-14), and so does
  ours; Give Variable is the same. Change Variable wrote a number into a variable made
  without a value; it now changes only a variable whose value can be written, as Habbo's does.
- A number written as two ints (Change Variable's operand, Give Variable's initial value, the
  variable conditions' and variable fx's numbers) was read from its second int alone; it is now
  read whole, as Habbo reads it. The editor writes the first int as the second's sign, so a box
  saved in the editor holds what it did; a save made outside it did not: wlab8/0's Set with
  2147483647 and -1 held 2^63 − 1 on Habbo and -1 here.
- Give Variable gave a variable made without a value the number in the box, and the Web API
  gave it 1; such a variable now holds -1, as on Habbo, where it read -1 after Give Variable
  gave it 1 and 0 (wlab6/1, wlab6/4).
- A box refused a save with more ints than its editor writes, with server error 1. Habbo took
  Show Message with a fourth int and opened it with three (`qlab-ctx29` e1), as it took a room
  variable's two ints where its editor writes one (wlab7/2); every box now takes them and drops
  the ones past its own, up to 16 (`WiredConfig.MaxIntParams`).
- Set Highlight refused a type past 5, a strength past 100 and a colour past 24 bits with server
  error 1. Habbo refused them with `wiredfurni.error.set_furni_highlight.invalid_type`,
  `invalid_strength` and `invalid_color` (`qlab-ctx29` e3), and so does ours.
- Set Highlight took Brighten at any strength and steady. It is off or on, 0 or 38, and pulsates:
  Habbo refused 37, 39 and 100 with `invalid_strength`, and 0 and 38 when steady with
  `wiredfurni.error.set_furni_highlight.pulse_only`, "Brighten only supports the Pulsating
  animation." (`qlab-ctx64` to `ctx66`, 2026-12-25), and so does ours.
- Give Currency From Chest refused an earnings category it does not offer. Habbo stored 5 as 11
  (`qlab-ctx67`), and so does ours.
- Give Variable refused an initial value with a high word other than 0 or -1. Habbo gave
  5 · 2^32 + 7 for 5 and 7 (`qlab-ctx63`, `ctx64`), and so does ours.
- Send Link Dataframe saved with no rows and no text kept the text empty; Habbo stored `[]`,
  and so does ours. Both pad the rows to 37 ints, each `[0, 0, -20]` (`qlab-ctx29` e5).
- Move User To Furni slid a walker too, counted a diagonal step as one when it asked what is closer,
  and did nothing to a walker sent back onto the tile they were leaving. A normal Teleport To left
  the user walking until they landed, and a fast one landed up to half a second late (2026-12-27).

Saves Habbo took as sent, as ours does (`qlab-ctx29`, official client capture 2026-12-21): Give
Points of 0 and of -5; Write to logs with a placeholder in its text, which it fills
(`qlab-ctx63`). Habbo refused a Darken strength of 37 with `invalid_strength`, as ours does.

Not known, because the editor never sends it and no box was saved on Habbo:

- What Give Points of 0 does when it runs; the save is taken, there and here.
- What Habbo's server does with emoji (the editor strips them from a text area; here they are
  kept). Show Message with "hi 😀 there" got no answer, and Habbo then answered no save for about
  a minute; the text was not stored.
- What Mute User does for 0 minutes, which its editor offers; here it mutes nobody.
- Whether Habbo fills placeholders in Kick User's and Mute User's text, which their editors do not
  offer, as it does in Write to logs'; here they are filled.
- Who is told that "Give all" from a chest cannot go to several users. The client has the text
  (failure 16); here each of them is told and nobody gets anything.
- The default variable holder of Progress Achievement and Progress Reward Track, user here;
  every value box in the checked room opened with context.
- A few limits are hotel settings that ship with Habbo's value: the delay (120 pulses), the
  transaction multiplier (500, `WiredChestConfig.MaxTransactionMultiplier`), Show Message's 400,
  Kick User's 100, Write to logs' 400 and Send Link Message's 1000 bytes.
