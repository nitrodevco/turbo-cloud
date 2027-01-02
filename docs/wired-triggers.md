# Wired Triggers

- [How this was checked](#how-this-was-checked)
- [What every trigger shares](#what-every-trigger-shares)
- [The triggers](#the-triggers)
- [Each trigger's options](#each-triggers-options)
- [Not in the checked room](#not-in-the-checked-room)
- [Where ours differs](#where-ours-differs)

What each wired trigger's editor offers, what it sends when it is saved, and the box that answers
it here. The wire shape of a box's editor is held by a test; this page says what the options mean.

## How this was checked

On 2026-12-13 every trigger box in a Habbo test room (23 of the 29 trigger codes, client build
WIN63-202611201617-120873662) was opened through QX, which reads the server's editor reply
(`GetWiredConfig`), and the editors were read in the official JavaScript client
(`habbo-js/com/sulake/habbo/roomevents/wired_setup/triggerconfs/`). Labels are the hotel's
`ExternalTexts`.

Every field of the 23 replies equals the recordings of 2026-10 (client WIN63-202610201032) that
`Turbo.Tests/Rooms/Fixtures/official-wired-editor-opens.json` was generated from, and
`WiredOfficialEditorContractTests` checks that a freshly placed box here opens with that reply:
the code, the furni limit, wall furni, advanced mode, the allowed and default sources of every
slot and the default ints. The fixture is regenerated from recordings, never edited by hand.

On 2026-12-14 the room held a box of every trigger code, the 23 and At Set Time (3), Bot reaches
Furni (13), Bot reaches user (14), Variable Changed (22), Transaction Completed (25) and
Transaction Failed (26), and all 32 boxes in it were read again the same way: every reply still
equals the fixture. User Performs Action was also set to each posture and sleep action in turn
while one user sat, stood, lay down and slept, and its flash showed what it fires on
([User Performs Action](#user-performs-action-16)).

## What every trigger shares

- **Furni limit 20** (`WiredConfig.SelectedItemsLimit`), and advanced mode on.
- **No user sources**, except the two bot triggers (13, 14): a bot by name (100, the default) or a
  selector's users (200).
- **Furni sources**, where a trigger has them, are one slot: picked furni (100, the default) or a
  selector's (200); Receive Signal adds the signal's furni (201). A trigger listens on the furni
  of its source, so with a selector it reads what the selectors picked once they have run
  ([Wired Rules](rules/wired.md#wired)).
- **Wall furni** may be picked by Furni Is Used, User Clicks Furni and Furni State Is Changed only.
- **Int params** are written by the editor in a fixed order, below. A box nobody saved opens with
  its default ints, which the server sends (`defaultIntParams`); the editor's own starting values
  (a slider at 1) are replaced by them as it opens.
- No trigger has a delay, a quantifier or selector switches. Only the dataframe trigger and
  Variable Changed send variable ids.

## The triggers

| Code | Furni | Habbo's name | Box here | Furni sources | Wall | Default ints |
|---|---|---|---|---|---|---|
| 0 | `wf_trg_says_something` | User Says Keyword | `WiredTriggerHabboSaysKeyword` | none | no | `[0, 0, 1]` |
| 1 | `wf_trg_walks_on_furni` | User Walks On Furni | `WiredTriggerWalkOnFurni` | picked, selector | no | `[0]` |
| 2 | `wf_trg_walks_off_furni` | Avatar walks off furni | `WiredTriggerWalksOffItem` | picked, selector | no | `[]` |
| 3 | `wf_trg_at_given_time` | At Set Time | `WiredTriggerAtTime` | none | no | `[1]` |
| 4 | `wf_trg_state_changed` | Furni Is Used | `WiredTriggerHabboChangesItemState` | picked, selector | yes | `[]` |
| 6 | `wf_trg_periodically` | Repeat Effect | `WiredTriggerPeriodically` | none | no | `[1]` |
| 7 | `wf_trg_enter_room` | User Enters Room | `WiredTriggerHabboJoinRoom` | none | no | `[]` |
| 8 | `wf_trg_game_starts` | Game Starts | `WiredTriggerGameStarts` | none | no | `[]` |
| 9 | `wf_trg_game_ends` | Game Ends | `WiredTriggerGameEnds` | none | no | `[]` |
| 10 | `wf_trg_score_achieved` | Score Is Achieved | `WiredTriggerScoreAchieved` | none | no | `[100, 0]` |
| 11 | `wf_trg_collision` | User Stuff Collision | `WiredTriggerHabboCollision` | none | no | `[]` |
| 12 | `wf_trg_period_long` | Periodically Long | `WiredTriggerLongPeriodically` | none | no | `[10]` |
| 13 | `wf_trg_bot_reached_stf` | Bot reaches Furni | `WiredTriggerBotReachesItem` | picked, selector | no | `[]` |
| 14 | `wf_trg_bot_reached_avtr` | Bot reaches user | `WiredTriggerBotReachesHabbo` | none | no | `[]` |
| 15 | `wf_trg_clock_counter` | Counter Reaches Set Time | `WiredTriggerCounterReachesTime` | picked, selector | no | `[0, 0, 0]` |
| 16 | `wf_trg_user_performs_action` | User Performs Action | `WiredTriggerHabboPerformsAction` | none | no | `[0]` |
| 17 | `wf_trg_recv_signal` | Receive Signal | `WiredTriggerReceiveSignal` | picked, selector, signal | no | `[]` |
| 18 | `wf_trg_click_furni` | User Clicks Furni | `WiredTriggerClickFurni` | picked, selector | yes | `[]` |
| 19 | `wf_trg_period_short` | Repeat Effect (Short) | `WiredTriggerShortPeriodically` | none | no | `[4]` |
| 20 | `wf_trg_stuff_state` | Furni State Is Changed | `WiredTriggerItemStateUpdated` | picked, selector | yes | `[1]` |
| 21 | `wf_trg_click_tile` | User Clicks Tile | `WiredTriggerClickTile` | picked, selector | no | `[]` |
| 22 | `wf_trg_var_changed` | Variable Changed | `WiredTriggerVariableChanged` | none | no | `[1, 1, 0, 7, -1, 0]` |
| 23 | `wf_trg_leave_room` | User leaves room | `WiredTriggerHabboLeaveRoom` | none | no | `[]` |
| 24 | `wf_trg_click_user` | User clicks User | `WiredTriggerClickUser` | none | no | `[1, 0]` |
| 25 | `wf_trg_transaction_complete` | Transaction Completed | `WiredTriggerTransactionCompleted` | picked, selector | no | `[]` |
| 26 | `wf_trg_transaction_fail` | Transaction Failed | `WiredTriggerTransactionFailed` | picked, selector | no | `[]` |
| 28 | `wf_trg_room_initializes` | Room Initialized | `WiredTriggerRoomInitialized` | none | no | `[]` |
| 29 | `wf_trg_receive_message` | Receive Link Message | `WiredTriggerReceiveMessage` | picked, selector | no | `[]` |
| 30 | `wf_trg_receive_dataframe` | Receive Link Dataframe | `WiredTriggerReceiveDataframe` | picked, selector | no | thirteen `0` |

User Walks On Furni has one int since build 140, "each step"; before it the box opened without. With
it on, the box fires for each tile of the furni stepped onto, the first included, straight or
diagonal; off, once on coming onto the furni (`qlab-ctx72`, 2026-12-27: a walk across a 3x3 pitch
fired 3 and 1 times). Coming from one furni straight onto another fires either way.
Codes 31 to 35 came with it and are in [Wired of Client Build 140](wired-build-140.md).

A box nobody saved opens with an empty text, except the dataframe trigger, whose twelve variable
slots open as `"0"`, and Variable Changed, whose one opens as `"0"`.

## Each trigger's options

A trigger not listed here has no options: its editor shows only its furni picker, or nothing.

### User Says Keyword (0)

| Int | Control | Values |
|---|---|---|
| 0 | "Only the room owner can trigger" | 0 off (default), 1 on |
| 1 | "Choose type:" | 0 Contains keyword (default), 1 Exact match, 2 Match all text |
| 2 | "Hide the triggerer's message" | 0 off, 1 on (default) |

The text is the keyword ("What is said:"), at most 1000 characters in the editor, and a longer
save is cut to that here. "Match all text" greys the keyword box out and fires on any line. The
two checkboxes are listed hide first, but the editor writes the owner box first and hide last.
With "Only the room owner can trigger" a bot's line does not fire it, and the owner's does
(`qlab-ctx73`, 2026-12-27, 2/2 each; another user, or one with rights, was not recorded).
Habbo fires a keyword of 191 characters and not one of 202, so here a keyword past
`WiredConfig.ChatTriggerPatternMaxLength` (200) never fires. A `#(name)` marker in the keyword
hands what was typed there to the Variable Capturer of that name on the stack.

### At Set Time (3)

One int from the "Set time:" slider: half seconds after the room's timer was last reset, 1 to
1200 (0.5 s to 10 minutes), default 1. Habbo's server keeps 0 and 1201 as sent (0 fires on the
first tick after a reset), and so does ours (`WiredTriggerAtTime`).

### Repeat Effect (6), Periodically Long (12), Repeat Effect (Short) (19)

One int, the interval, from a slider:

| Box | Slider | One step | Range in the editor | Default |
|---|---|---|---|---|
| Repeat Effect | "Set time (seconds):" | half a second | 1 to 120 (0.5 to 60 s) | 1 (0.5 s) |
| Periodically Long | "Set time (seconds):" | five seconds | 1 to 120 (5 to 600 s) | 10 (50 s) |
| Repeat Effect (Short) | "Set interval: %ms% milliseconds" | 50 ms | 1 to 10 (50 to 500 ms) | 4 (200 ms) |

Habbo's server stores 0 as 1 for all three, keeps a value past the slider for the first two (the
plain one at 121 ran every 60.5 s) and clamps the short one to 10; ours does the same
(`WiredTriggerPeriodically`).

### Score Is Achieved (10)

| Int | Control | Values |
|---|---|---|
| 0 | "Team has to score: N points" | 1 to 1000; default 100 |
| 1 | "Pick team" | 0 Any team (default), 1 Red, 2 Green, 3 Blue, 4 Yellow (`GameTeamType`) |

Here it fires when the team's score goes from below the points to at least the points, and
whoever scored is the triggering user.

### Bot reaches Furni (13), Bot reaches user (14)

The text is the bot's name, from the "Bot Name" box, which takes 32 characters. The user source,
titled "Select bots source:", is a bot by that name (100, the default) or a selector's bots
(200). Bot reaches Furni also picks the furni the bot is to reach (picked or a selector's);
in its stack the bot is the triggering user and the furni the triggering furni. In Bot reaches
user's stack the bot is the triggering user too, and the user it reached is "The reached user"
([Wired Stacks](wired-stacks.md#bots-and-pets)).

### Counter Reaches Set Time (15)

Two sliders, minutes elapsed (0 to 99) and seconds elapsed in half seconds (0 to 119). The editor
writes the seconds slider as two ints:

| Int | Meaning | Values |
|---|---|---|
| 0 | whole seconds | 0 to 59 |
| 1 | minutes | 0 to 99 |
| 2 | the half second | 0 or 1 |

Defaults `[0, 0, 0]`. A value out of range is pulled into it, not refused: seconds 60 was stored as
59, minutes 100 as 99, a half second of 2 as 1 and -1 as 0 (official client capture 2026-12-24); Adjust
Counter Time and Counter Time Matches hold their times the same way. Here it picks counters only,
one that counts down too: it fires as the counter counts to that time.

### User Performs Action (16)

Int 0 is the action from the "Action:" dropdown: 0 Wave (default), 1 Blow, 2 Laugh, 3 Thumbs
up, 4 Awake, 5 Idle, 6 Sit, 7 Stand, 8 Lay, 10 Signs, 11 Dance, and 67, which has no label in the
hotel's texts: the client's own "67" gesture (`WiredAvatarActionType.Expression67`), not the jump. Code 9 is not offered.

The text narrows a sign or a dance and is empty otherwise, which matches any:

- sign: "Filter by sign" and a sign 0 to 17, written as the number (`"5"`);
- dance: "Filter by dance" and a dance 1 to 4 (Dance, Pogo Mogo, Duck Funk, The Rollie), written
  as `"dance 2"`.

Choosing another action clears the filter.

When it fires, as measured with a box on each of these actions (2026-12-14, 1/1 each):

- **Sit**: sitting down, with the sit button or on a chair, and again on moving from one chair to
  the next;
- **Stand**: a sit or a lay ending, by the stand button, by walking away from the floor, a chair
  or a bed;
- **Lay**: lying down in a bed;
- **Idle**: falling asleep, asked for or after the room's idle time;
- **Awake**: waking up (a wave did it).

None fires for a button asking for what the user already does (sit while sitting, stand while
standing, sleep while asleep), and the stand button on a chair and the sit button in a bed
change nothing.

A pet fires none of them. With the box on Sit, Lay and then Stand, a dog sitting on command,
sitting and lying down of its own and standing up after each did not flash it, while the room
owner sitting down in the same run did (2026-12-14, 1/1 each). The dog, at 5 of 100 happiness,
sat when told "down", so its lay was caught when it lay down on its own.

A bot fires them as a user does. Walked by Bot Moves to Furni, a bot flashed the box on Sit as it
sat down on a chair, on Lay as it lay down in the bed, and on Stand at its first step out of the
bed and at its first step from one chair to the next (2026-12-14, 1/1 each).

### Furni State Is Changed (20)

| Int | Control | Values |
|---|---|---|
| 0 | "Select options:" | 1 Trigger for the current state (default), 0 Trigger for all states |

The box keeps the state of each picked furni as it was saved, which "the current state" compares
with; a furni of a selector compares with a picked furni of its type.

### Variable Changed (22)

Six ints and one variable id:

- int 5, "Choose variable by:": 0 One selected variable (the default), 1 Picked variable boxes,
  which watches the variable boxes picked as the box's furni and greys out the picker;
- the variable id, "Choose variable:", picked among the furni, user or global variables that
  can be watched (`"0"` for none);
- ints 0 to 2, "Trigger when variable is:": Created, Value changed and Deleted, each 1 or 0;
- int 3, the kinds of change "Value changed" counts: Increased 1, Decreased 2, Unchanged 4,
  added up;
- int 4, "Allow triggering from:": This room 1, Another room 2, Inspection 4 (the `:inspect`
  tool), External 8 (Variable Management or the Variable Web API), added up, and -1 when all
  four are ticked.

The default `[1, 1, 0, 7, -1, 0]` fires on a variable created or changed in any way, from
anywhere. The editor greys out the choices the chosen variable cannot have (Created and Deleted
when it cannot be created or deleted, Value changed when it holds no value, External when it is
not saved, Another room for most kinds of variable), and reads ints 4 and 5 only when they are
sent.

### User clicks User (24)

"When a user is clicked:", two checkboxes, in this order:

| Int | Control | Default |
|---|---|---|
| 0 | "Do not open avatar menu" | 1 |
| 1 | "Do not rotate" | 0 |

The clicked user is offered as a user source to the other boxes on the stack.

### Transaction Completed (25), Transaction Failed (26)

No options: the editor shows only Habbo's note that the box triggers when a user completes (or
fails to complete) a transaction, "select the contract". The furni source is the contract,
picked or a selector's. Transaction Failed adds a "View in Wired Menu" button, which opens the
variable overview at `@event.transaction_failed.reason`, the failure's reason. The reasons, and
what fires neither (a give from a chest, a deposit), are in
[Wired Stacks](wired-stacks.md#gives-and-transactions).

### Receive Link Message (29)

No options: the editor explains that the message received is in the text placeholder
`$(trigger_text)`. Its furni are the WIRED Links it receives from.

### Receive Link Dataframe (30)

Up to twelve rows, each an incoming key and where its value goes: a text placeholder or a
writable context variable. The editor writes all of it at once:

- int 0: how many rows (0 to 12), then twelve ints, one per row: 0 a text placeholder, 1 a
  context variable; unused rows are 0;
- the text: the used rows' `[key, placeholder]` pairs as JSON, at most 3000 bytes;
- the twelve variable ids: each row's context variable, by position, `"0"` where there is none.

A key is 1 to 40 word characters and appears once. Its editor is sent the room's variables as its
context.

It fires on every dataframe through its Links, one with no rows too, and each row fills its
destination: a placeholder the value as sent, and `null` for a key the dataframe does not carry;
a context variable a whole number of 64 bits, and -1 for anything else or a key not carried
([Wired Stacks at Runtime](wired-stacks.md#the-link)).

### Room Initialized (28)

No options. Habbo's text: it fires once when the room initializes, and first; a room initializes
when someone enters after it has been empty for more than 30 seconds, or when it is reloaded.
Here a room unloads 35 seconds after its last user left (`RoomGrain`, measured on Habbo), and the
first wired tick of a loaded room fires the trigger. Until then its wired runs on: a Trigger
Periodically of an empty room sent its Link message on every one of its five-second beats until
that time (official client capture 2026-12-25, [the Link](wired-stacks.md#the-link)).

## Not in the checked room

Every trigger code was. The one trigger furni that was not is `wf_trg_at_time_long`, which no
recording has either; ours answers it as Periodically Long (`WiredTriggerAtTimeLong`).

## Where ours differs

A box here does what Habbo's does and nothing more, with no option of our own, not even for an
imported room ([Wired Rules](rules/wired.md#wired)). User Enters Room used to keep a user name
that Morningstar rooms brought; it now fires for anyone, and the importer reports the name as
lost. User Performs Action fired Sit and Stand from the sit and stand buttons only, Idle on
every request to sleep and never Lay or Awake; it now fires as Habbo's does. The two bot
triggers kept a name of up to 2000 characters, and now keep the editor's 32. Bot reaches user
made the user it reached the triggering user; the bot is now, as on Habbo. Nothing else is
known to differ. A pet's posture fires nothing and a bot's fires it as a user's does, on Habbo
and here.
