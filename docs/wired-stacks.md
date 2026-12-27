# Wired Stacks at Runtime

- [How this was checked](#how-this-was-checked)
- [Recording a new scenario](#recording-a-new-scenario)
- [Where a box's furni come from](#where-a-boxs-furni-come-from)
- [Where a box's users come from](#where-a-boxs-users-come-from)
- [Signals and called stacks](#signals-and-called-stacks)
- [Conditions](#conditions)
- [Selectors together](#selectors-together)
- [Add-ons](#add-ons)
- [Variables](#variables)
- [Effects on a furni's state](#effects-on-a-furnis-state)
- [Random, Unseen and Filter](#random-unseen-and-filter)
- [Effects of different kinds in one stack](#effects-of-different-kinds-in-one-stack)
- [Movement](#movement)
- [Teams and games](#teams-and-games)
- [Bots and pets](#bots-and-pets)
- [The Link](#the-link)
- [Chests](#chests)
- [Gives and transactions](#gives-and-transactions)
- [The room's log](#the-rooms-log)
- [Where ours differed](#where-ours-differed)
- [Not known](#not-known)
- [Not run yet](#not-run-yet)

What a stack of boxes does on Habbo when it runs: which furni and users each source hands a box,
what crosses a signal or a call, how selectors and add-ons combine. The pages for each kind of
box ([Wired Triggers](wired-triggers.md), [Wired Effects](wired-effects.md),
[Wired Conditions](wired-conditions.md), [Wired Selectors](wired-selectors.md),
[Wired Add-ons](wired-addons.md), [Wired Variables](wired-variables.md)) say what an editor
writes; this page says what the saved box then does beside others.

## How this was checked

On 2026-12-13, 2026-12-14 and 2026-12-20 stacks were built for the purpose in a Habbo test room
through the QX scripter, from Builders Club boxes on an empty row: five Up Counters to click
and to hold variables (A, B, C, D and a reset button), an antenna, a furni variable, a user
variable, and one small stack per question. A scenario saves one box of a stack again and
again, each save a different source, flag or option, clicks the furni that fires it, and reads
back what it could have reached: the variables of the furni and users involved, and the
whispers of a Show Message. The room held one Habbo and one bot (and, on 2026-12-20, a pet
the replay leaves out).

The game stacks (`qlab-ctx30` to `ctx51`), the Link between two rooms and the chest stacks
(`qlab-ctx52` to `ctx62`, `ctx67` to `ctx70`) were built the same way on 2026-12-24 and 25. What
the effects on a user do to one who is walking (`ctx71`, `ctx75` to `ctx87`), each step of User
Walks On Furni (`ctx72`), the owner-only keyword (`ctx73`) and what a controlled camera leaves its
user (`ctx74`) came on 2026-12-27.

Thirty-six scenarios are kept in `Turbo.Tests/Rooms/Fixtures/official-wired-stack-replay.json`,
with every save as it was sent and every answer:

| Recording | What it asks | Probes |
|---|---|---|
| `qlab-ctx1` | An effect's furni by source; what a signal forwards and what its receiver reads | 18 |
| `qlab-ctx2` | A receiver's and a called stack's triggering furni; a condition by source and quantifier | 18 |
| `qlab-ctx3` | Users by source; Username placeholder; condition evaluation; Execution Limit | 45 |
| `qlab-ctx4` | Selectors together, filter and invert; Users By Type with numbers its editor never writes | 23 |
| `qlab-ctx5` | Change Variable Value, Variable Value, Furni With Variable, highest/lowest, Variable placeholder | 60 |
| `qlab-ctx9` | Toggle State by source, Furni State Matches, Set Altitude, Unseen, Random, Filter To X, random state | 32 |
| `qlab-ctx10` | Move And Rotate, Relative Move, Move To Direction, Move Furni As Group, the movement add-ons | 46 |
| `qlab-ctx13` | Match To Snapshot's order, groups, Furni To Furni onto game tiles, turning, Carry Users | 38 |
| `qlab-ctx15`, `qlab-ctx16` | Furni To Furni with several movers and several targets | 24, 22 |
| `qlab-ctx17` | What Furni To Furni lands on what: game tiles, a floor switch, a lamp, boxes | 12 |
| `qlab-ctx14` | Global, context and echo variables; the Link | 21 |
| `qlab-ctx18` | The Link with and without local receipt; Has Variable on a global variable | 7 |
| `qlab-ctx19`, `qlab-ctx20` | What a stack run by Execute Stacks reads of its caller's context, and when it runs | 7, 9 |
| `qlab-ctx21` | Which of two effects of different kinds runs first, with and without Execute In Order | 157 |
| `qlab-ctx11` | Join and Leave Team, the team conditions and selector, scores with and without a game | 53 |
| `qlab-ctx12` | A bot and a pet as the triggerer of Walks On/Off, Bot Reaches Furni and Click User | 11 |
| `qlab-ctx30`, `ctx32`, `ctx33`, `ctx36` | Banzai under wired: the counters, the triggers, the teams, scores, when each change is sent | 24, 11, 29, 51 |
| `qlab-ctx31`, `ctx41`, `ctx42` | Freeze under wired: its start, throws, hits, a held game | 26, 13, 9 |
| `qlab-ctx35`, `ctx44`, `ctx48` | What Toggle Furni State and a write to `@state` change: gates, scoreboards, counters, antennas, states a furni does not have | 26, 12, 21 |
| `qlab-ctx38` | Freeze without an exit tile | 14 |
| `qlab-ctx43` | How many Show Message bubbles come through | 4 |
| `qlab-ctx45` to `ctx47` | The Banzai sphere: who leads, a tie, a held game, who won | 10, 13, 15 |
| `qlab-ctx49` to `ctx51` | How a Banzai game finishes, and one started while the last still does | 3, 3, 3 |

`WiredOfficialLabReplayTests.Stacks_do_what_Habbo_does` builds the recorded room, sends the
same saves and clicks at the same times, and compares every window (from one click to the next)
with Habbo's: the whispers, the variables read with their holder, whether each save was
taken, and, for every furni a window moved or changed, where it stands, how high, which way it
faces and its state. All match, but for the windows
`KnownDifferences` lists with their reasons. A probe Habbo answers by drawing lots is
recorded and not compared; it has a test of its own, and after it the replay puts its furni
where Habbo's ended, so the next window starts alike.

Three more scenarios (`ctx6` to `ctx8`) asked which of several holders a box takes when it takes
one. Their answers are random, so they are on this page and in unit tests, not in the fixture. So
are five of 2026-12-21: which furni lie on the bare floor only, how Furni To Furni deals its
targets out, and which holder an operand is read on (`ctx22` to `ctx24`), and what a dataframe
carries through the Link and what its receiver makes of it (`ctx25`, `ctx26`). Three more of that
day are kept as scripts only: a Habbo, a bot and a pet before Users By Type, User Count In Room,
Join Team and Bot Reaches User (`ctx27`, with a bot that walks and a pet that wanders), the order
of "show all" (`ctx28`), and saves the editors never write, each read back from the box (`ctx29`,
and `ctx63` to `ctx66` of 2026-12-25). So are the Freeze games whose blocks drew power-ups
(`ctx34`, `ctx37`, `ctx39`, `ctx40`), the Link's two rooms (`scenario_linkA.py`,
`scenario_linkB.py`) and the empty room (`scenario_idle.py`), and the chests (`ctx52` to `ctx62`):
the replay's furni hold nothing, so what they answered is in `WiredChestItemTypeScannerTests`,
`WiredChestRoomTests`, `WiredStateChangeTriggerTests`, `WiredSmartVariableTests`,
`WiredChestTests`, `WiredChestLabAnswersTests` and `WiredContractTests`. So are the walks of
2026-12-27 (`ctx71` to `ctx87`): the replay takes a user's steps from the recording, so what a box
does to a walk is in `WiredMoveUserToFurniTests`, `WiredWalkingUserTests`,
`WiredTeleportToFurniTests`, `WiredFreezeEffectTests` and `WiredCinematicTests`.

## Recording a new scenario

`scripts/wired-stack-lab/` holds what made the fixture:

- `recorder.csx`, a QX script. It reads the scenario `which.txt` names, or `scenario.json` (furni to
  place by Builders Club offer, then steps: `save`, `click`, `use`, `say`, `wait`, `walk`, `readf`,
  `readu`, `readg`, `clickuser`, `placepet`, `removepet`, `link`, `linkto`, `linklocal`, `unlink`,
  `pickup`, `move`, `config`, `placeduck`, `pickduck`, `deposit`, `withdraw`, `withdrawall`, `lock`,
  `open`, `close`, `put`, `startput`, `contract`, `offer`, `unoffer`, `offerfree`, `accept`,
  `confirm`, `canceltrade`, `walkto`, `clickon`, `expression`, `dance`, `sign`, `skip`, `note`),
  places what is not placed yet, runs the steps and writes `out-<name>.json`: the room, and every
  save result, chat line, furni update, avatar step, variable read and box configuration (`config`,
  the box as its editor would open it) with its time. A user is named by index or as `"self"`,
  `"bot"` or `"pet"`, the pet placed by `placepet` or else the room's first. The chest steps move up
  to five Rubber Ducks of the account's own, and a scenario with them stops when anyone else is in
  the room. `walkto` walks and waits for the arrival; `clickon` clicks a furni 150 ms after the
  walker is told to step onto a tile, which is how a box is fired at the same point of a step each
  time. `"status"` keeps every avatar update as sent and `"watch"` the bytes of the messages it
  names. A scenario's `"existing"` map names furni already in the room by id, which the keys file
  leaves out and `pickup.csx` leaves standing, and its `"internal"` list the variables of Habbo's
  own (`@team.color`) to read with the room's. Set `DIR` at its top, or keep a copy that sets it and
  run that with `#load`.
- `offers.json`, the Builders Club page and offer of each furni a scenario places. The ids
  change when Habbo rebuilds its catalogue; look them up again then.
- `scenario_*.py`, which write the scenario, those from `ctx30` on with the helpers of `lab.py`.
  Each saves every box it relies on first, so a recording replays from an empty room; a scenario
  that leans on an earlier run's saves replays wrong. `ctx55` to `ctx62` need a wired furni chest,
  and `ctx67` to `ctx70` a wired credit chest too; those with contracts share `lab_tx.py`, and
  those with credits `lab_coin.py`. QX's `UpgradeChest` buys capacity for credits and diamonds: the
  wired chest is a setting (`SetChestPreferences`).
- `convert.py <fixture> <name>...`, which writes the recordings into the fixture: furni ids
  renumbered, the account named `a1`. `show.py <name>` prints one run's answers by probe.

A variable is named in a save as `=name`. Reading a variable right after saving a variable box can
time out; the recorder waits and retries. Pick the furni up afterwards with `pickup.csx`, in the
room they were placed in: Builders Club furni are numbered per room, so one room's keys file can
name the owner's own furni in another. Habbo asks before a variable furni goes, in a popup in the
client; the script sends the pickup confirmed. The recorder keeps the furni it placed in
`keys-<name>.json` and places only what is missing on a second run.

A save Habbo's server cannot handle gets no answer, and Habbo then answers no save for half a
minute to a minute: Show Message with an emoji, and the Level-up manual table "1=10", a new line
and "2=20" (`ctx29`). The run then ends on a timeout the recorder cannot catch. The recorder
writes `out-<name><part>.json` after every step, so what came before is kept; put such a probe
last, wait a minute after it, and give a scenario `"from"` (the step to start at) and `"part"`
(the file's suffix) to run the rest again.

## Where a box's furni come from

Give Variable on a furni variable, fired by a click on A, with a Furni Picks selector of B and C
in its stack (`qlab-ctx1` p1 to p7):

| Source | Gets the variable |
|---|---|
| Triggering furni (0) | A, the furni clicked |
| Picked furni (100) | the box's picks; nothing when none is picked |
| Selector (200) | B and C; nothing when the selector picks nothing |
| Signal (201), in a stack no signal fired | nothing |
| Second picks (101), on a slot that has none | nothing; the save is taken |

## Where a box's users come from

Give Variable on a user variable, a Username placeholder and a Show Message, fired by a click,
with a Users By Type selector in the stack (`qlab-ctx3` u1 to u10):

- Triggering user (0): the Habbo who clicked.
- Selector (200): the selector's users, a bot among them: a bot holds a user variable and a
  Username placeholder prints its name. A selector of pets in a room with none gives nobody, and
  "show all" then prints nothing (`U=`); in a room with a pet it prints the pet's name
  (`qlab-ctx27` t2).
- Signal (201) in a stack no signal fired: nobody.
- A Show Message to the selector's users whispers to each Habbo of them; to bots, or to the
  signal's users outside a signal, nobody hears it.
- A user source the editor does not offer (100 on Give Variable) is refused:
  `wiredfurni.error.invalid_user_source`.
- Give Variable set to the furni target with a user variable picked is taken and gives nothing.

## Signals and called stacks

A click on B fires a Send Signal to an antenna; a Receive Signal on that antenna fires a Give
Variable (`qlab-ctx1` s1 to s10, `qlab-ctx2` t1 and t2, `qlab-ctx3` g1 to g5).

What the sender forwards, by its second furni slot:

| Forwarded furni source | The receiver's signal furni (201) |
|---|---|
| Second picks (101) | those picks |
| Triggering furni (0) | B, the furni clicked |
| Selector (200) | the sender's selector's furni |
| Picked furni (100) | nothing: the picks are the antennas, and they are not forwarded |
| Signal (201), in a stack no signal fired | nothing |

The antenna slot takes its antennas from the picks. With the triggering furni or the selector's
furni as its source, and none of those an antenna, no signal is sent.

Users are forwarded the same way: the triggering user reaches the receiver's signal users; the
selector's users with no user selector in the sender, and the signal's users outside a signal,
forward nobody.

In the receiving stack:

- **The triggering furni is the sender's triggering furni.** After a click on B sent the signal
  it was B; after a said word sent it, there was none. The antenna is not a triggering furni.
- The triggering user is the sender's.
- The selector's furni and users are the receiver's own selectors': with none in its stack,
  nothing. A box that picks its furni has its picks as anywhere.

A stack run by Execute Stacks has the caller's triggering furni (`qlab-ctx2` x1), and its
selector source is its own selectors' (x2). Execute Stacks told to take its stacks from the
triggering furni, on a tile with no boxes, runs nothing (x3).

**When the called stack runs** (`qlab-ctx20`). A stack added 1 to a global variable, called a
stack that prints it, and added 10 more, the boxes stacked in that order. With Execute In Order
the called stack printed 1, and 0 when the call stood lowest: it runs where the call stands.
Without the add-on it printed 11, four times of four: it runs after the caller's effects.

**Context variables** (`qlab-ctx14` cx, `qlab-ctx19`). A context variable given 7 reads 7 in
its own stack and in a stack its signal starts. A stack run by Execute Stacks does not read
what its caller gave: it printed `null`, with Execute In Order or without, thirteen times of
thirteen. It does read what its caller was started with: a sender gave 7 and signalled, the
receiver called a stack, and that stack printed 7.

## Conditions

Has Variable on a furni variable, over A and B that hold it and C and D that do not
(`qlab-ctx2` c1 to c13); Variable Value the same way (`qlab-ctx5` e1 to e13):

- "All" holds over every furni of the source, "any" over at least one. Over nothing at all (no
  picks, a selector that picks nothing, the signal's furni outside a signal) "all" holds and
  "any" does not.
- A holder without the variable fails Variable Value whatever the comparison, `≠` included: over
  D alone, `≠ 5` is false for "all" and for "any".

"At least one condition is true" over one true and one false condition (`qlab-ctx3` o):

| Ints | Passes |
|---|---|
| `[0, 0, 0]` | no |
| `[1, 0, 0]` | yes |
| `[2, 0, 0]` | yes |
| `[3, 0, 0]` | no |
| `[-1, 0, 1]` less than 1 | no |
| `[-1, 0, 2]` less than 2 | yes |
| `[-1, 1, 1]` exactly 1 | yes |
| `[-1, 1, 2]` exactly 2 | no |
| `[-1, 2, 0]` more than 0 | yes |
| `[-1, 2, 1]` more than 1 | no |

With the add-on picking one of the two conditions, its rule is asked of that one and the other
must still hold: over the false one alone, mode 2 and "exactly 0" pass (the true one holds);
over the true one alone nothing passes, because the false one is left to fail the stack.

## Selectors together

Two Furni Picks, a Furni By Type and a Furni In Area on one stack, a Give Variable below them
(`qlab-ctx4`):

- Plain selectors add up: A B C and B C D give A B C D.
- A **filter** keeps what the others selected and it selects too: B and C. Which of the two is
  the filter, and which lies lower in the stack, does not matter. Two filters and no plain
  selector select nothing.
- A filter that is **inverted** keeps what the others selected and it does not: A.
- **Inverted without filter** adds every furni of the room it does not select, the room's other
  furni and boxes included. Alone, it is every furni but its picks.
- Furni By Type takes the type of its picked furni or of the triggering furni, and selects every
  furni of that type in the room; from the signal's furni outside a signal, nothing. Its
  checkbox made no difference between furni in one state.
- Furni In Area selects the furni on its tiles, and filters and inverts as the others do.
- Furni With Variable (`qlab-ctx5` w1 to w9) selects the holders of the variable, or those whose
  value compares (`<`, `=`, `>`, `≤`, `≠`, `≥` with a number), and filters and inverts as the
  others do.

Users By Type holds one kind, not a mask of kinds. Its editor writes 1, 2 or 4; of the other
numbers 0 and -1 picked the Habbos, 5 to 8 the bots, and 3 nobody: the number is held within 1
to 4 and names one kind. 3 picked nobody in a room with a Habbo and a bot, and nobody in one with
a Habbo, a bot and a pet, where 2 picked the pet (`qlab-ctx27` t0 to t5).

## Add-ons

**Execution Limit** (`qlab-ctx3` l). Its windows lie one after the other on the room's clock;
a window does not start with the first firing. At 1 per pulse, six clicks 300 ms apart ran,
were dropped, ran, ran, were dropped, ran: two that ran were 314 ms apart. At 2 per 6 pulses,
of five clicks 500 ms apart the first two ran, and one 3.5 s later ran. At 3 per 20 pulses, of
five clicks a second apart the first three ran, and one 10 s later ran. The fixture's
`pulseOffset` says how far into a half-second pulse the recording began, read off these bursts;
the replay starts its clock there.

**Username placeholder and Variable placeholder, one value of several** (`ctx7`, `ctx8`). With
"show all" off and several holders in the source, Habbo prints one of them drawn anew each time
the stack runs. Over six furni holding 1 to 6, six clicks on one save printed 3, 6, 4, 3, 4, 1;
over a Habbo and a bot, twelve clicks printed each name six times. Nothing about the box (its
picks' order, the selector's order) decides it.

**Variable placeholder** (`qlab-ctx5` x). A holder without the variable prints `null`, in a
list too (`5,null`). With nobody to read and "show all" off the placeholder stays as written
(`V=$(v)`).

**Furni with Highest/Lowest Variable** (`qlab-ctx5` f). Of A, B (5), C (9) and D (none): the
highest 1 is C, the lowest 2 are A and B, and asking for more than hold the variable gives the
three that do. A furni without the variable is never one of them.

## Variables

Change Variable Value on furni holding 5, 5 and 9 (`qlab-ctx5` v1 to v16):

- It changes the holders among its source's furni and leaves a furni without the variable
  without it.
- Divide rounds toward zero (5 / 2 is 2, 9 / 2 is 4) and by 0 gives 2147483647. Operation 40
  raises a value to at least the operand, 41 lowers it to at most; 60 leaves 5 as 5.
- The operand read from a variable on "the same furni" is each holder's own value (5 becomes
  10). Read from another furni, it is that furni's value; from a furni that does not hold the
  variable, nothing is changed.
- Read from several furni that hold it, the operand is one of them, drawn each run (`ctx24`).
  Set to the variable of five furni holding 10 to 50, a furni read all five over 24 runs, and
  four runs of one save read 40, 10, 10 and 30. Nothing else decided it: the picks the other
  way round, the values the other way round, and the furni given the variable in another order
  read 50, 40, 30, 40, then 50, 30, 20, 20, then 20, 20, 50, 30. Of two holders it read either.
  The one probe of `qlab-ctx5` (v16) added 9 of B's 5 and C's 9, and three saves of `ctx6`
  read 2 of five furni holding 2 to 6, one run each: a chance of 1 in 125, which `ctx24` puts
  down to luck.
- Variable Changed as a fresh box has it, `[1, 1, 0, 7, -1, 0]` with a variable picked, did not
  fire on an add, a set or the removal and giving of the variable.

A global variable (`qlab-ctx14` gl, `qlab-ctx18` h1) is held from the start and reads 0. Give
Variable, Remove Variable and Has Variable do not offer the global target in their editors, and
a save that names it (-10) is taken: Give Variable with 5, and with 9 overriding, left the
value as it was, Remove Variable left it too, and Has Variable was true. Change Variable Value
changes it, also through an Echo variable of it; an Echo reads what its global or furni
variable reads.

## Effects on a furni's state

Toggle State on lamps of two states (`qlab-ctx9` t, c, a, x):

- It toggles its picks, the triggering furni, or the selector's furni; the signal's furni
  outside a signal, nothing. Among a lamp, a chair without states and two boxes only the lamp
  changed.
- Backwards on a lamp of two states is a toggle. With a delay it toggles after the delay.
- Two Toggle States in one stack, one lamp in both: that lamp ended where it began, the other
  toggled.
- A Habbo using the lamp fires Furni State Changed as a wired toggle does.
- Furni State Matches takes its snapshot when it is saved. "All" needs every furni as saved,
  "any" one of them.
- Set Furni Altitude raises, lowers and sets; lowering below the floor leaves the furni at 0. A
  Battle Banzai and a Freeze tile stay on the floor (`ctx84`).
- Toggle To Random State on four lamps changed one, two or three of them a click: each lamp
  draws its own state, which may be the one it has.

## Random, Unseen and Filter

Three Toggle States in a stack with the add-on (`qlab-ctx9` n, r, f):

- **Unseen** runs one effect a click, the same round again and again: L1, L2, L3, L1, ...
- **Random**, pick 1, drew the same effect twice running; pick 2 ran two different ones; pick 3
  of 3 ran all. "Avoid the last 1" never repeated the effect before; "avoid the last 2" of three
  effects left one choice each time, so the round repeated; "avoid the last 3" of three ran as
  "avoid the last 2".
- **Filter To X** on a selector of four lamps kept 1, 3 or 4 of them, drawn anew each click.

## Effects of different kinds in one stack

Six pairs of effects, each pair in a stack of its own as A, B and A again, one of the two A
boxes saved as a no-op so that a save puts A below or above B (`qlab-ctx21`). Each pair was
fired 20 times without Execute In Order, 10 with A below and 10 above, then 3 times each way
with the add-on moved onto the stack. The whole run was made three times; the fixture holds the
third, which started from fresh furni and variables.

| Pair | Without Execute In Order, either box below |
|---|---|
| Toggle State, and Change Variable reading the lamp's `@state` | the toggle first, 60 of 60 |
| Move And Rotate, and Change Variable reading the chair's `@rotation` | the move first, 60 of 60: the change reads the turned chair |
| Give Variable, and Change Variable adding 1, on one furni variable | the give first, 40 of 40 |
| Change Variable, and Show Message printing the variable | the change first, 60 of 60: the message prints the new value |
| Toggle State, and Match To Snapshot of the lamp's state | the toggle first, 60 of 60: the lamp ends as in the snapshot |
| Change Variable setting 3, and Change Variable multiplying by 2 | the set first, 60 of 60: 6 |

- **Without the add-on the kind decides, not the height.** No pair ran the other way once.
  This is the order ours runs effects of different kinds in (`IWiredAction.RunOrder`, the
  effect's wired code: Toggle State 0, Move And Rotate 4, Give Variable 39, Change Variable 41;
  Show Message just after Change Variable, Match To Snapshot and Set Furni Altitude last).
- **Change Variable boxes on one variable are one change**, made in a fixed order of operations
  (`WiredVariableChangeBatch`): the set came before the multiplication wherever the boxes stood.
- **With Execute In Order every pair ran from the bottom box up**, 18 of 18 (Give Variable 12
  of 12), each effect reading what the one below left: a Show Message below the change printed
  the old value, a Match To Snapshot below the toggle left the lamp toggled.
- Effects of one kind run in a random order: six Move And Rotate boxes on one sofa among gates
  ended in eight places, as often as a random order predicts (`WiredMoveRotateThroughGatesTests`).
- Give Variable on a global variable does nothing (as in `qlab-ctx14`), so the first run's
  Give pair, on a global, answered nothing. The pair uses a furni variable, taken off its furni
  before each firing.

## Movement

Lamps, a chair, game tiles and a floor switch moved by the movement effects (`qlab-ctx10`,
`qlab-ctx13`, `qlab-ctx15` to `qlab-ctx17`):

- **Match To Snapshot puts its furni back in a random order.** Two lamps saved on each other's
  tiles and then swapped: sixteen runs brought both back ten times and one of them six.
- **Furni To Furni** takes its movers in a random order and deals them one target each: two
  movers onto one tile, either may be the one that lands; two movers and two tiles, each takes
  one. One mover with two targets takes either. It is a deal, not a draw for each mover
  (`ctx23`, boxes that take furni on top): three onto three put one on each 24 times of 24,
  three onto two moved all three with two on one target 10 of 10, four onto two put two on
  each 8 of 8, and two onto three took two different targets 8 of 8.
- **A Battle Banzai tile and a Freeze tile are moved only onto bare floor.** Neither was moved
  onto another game tile, a floor switch, a lamp, a chair or a stack of boxes. A lamp, a chair
  and a floor switch were moved onto a game tile, and onto boxes (a floor switch on two boxes stood
  at 1.3). A lamp was not moved onto a floor switch. The two tiles are the only ones (`ctx22`):
  Move And Rotate put every other furni tried onto a box beside it, the games' gates, exits,
  blocks, scoreboards, pyramids, geysers and ice stars, wired colour, team, number and ring
  tiles, arrow plates, blobs and fire gates, a ski jump and a cone. Nor does a Habbo put a game
  tile on a box: one moved there by hand was sent back, and one placed there from Builders Club
  was refused (`${room.error.cant_set_item}`). In `qlab-ctx13` d3 and d7 a lamp sent onto a
  game tile stayed put for another reason: d2 had sent the lamp clicked, which the reset does
  not put back, onto that tile, and a lamp takes nothing on top.
- **A furni with one direction does not turn.** Move And Rotate turned a chair 0, 2, 4, 6 and
  left a lamp and a game tile facing as they were.
- **A walking user is moved as a walk, a standing one slides.** Every box that moves a user sends a
  walker's move as type 0 from the tile the step began on, whether or not the walk goes on after it
  (`ctx71` x, `ctx75` w, `ctx79` to `ctx87`);
  [Wired Effects](wired-effects.md#a-user-who-is-walking) has the rest.
- **Carry Users** moves the Habbo on the furni with it, standing there or stepping onto it; without
  the add-on the Habbo stays.
- Relative Move, Move To Direction (it turns back on a block and keeps a heading per furni),
  Move Furni As Group, Movement Physics and the altitude a moved furni takes matched ours.

## Teams and games

Join Team, Leave Team, the team conditions and Users On Team, with a Habbo and a bot, and a
game counter (`qlab-ctx11`):

- A user is on one team: joining green while on red leaves red. Joining the team one is on
  changes nothing. A bot joins and leaves as a Habbo does, and holds `@team.color`,
  `@team.type` and `@team.score` while on one; a user on no team holds none of them.
- `@team.type` is 4 for a wired team, 0 for Battle Banzai (the editor's type 1) and 1 for
  Freeze (type 2).
- User Is On Team with no team picked is true on any team; over the signal's users outside a
  signal "all" holds. Users On Team picks a team's Habbos and bots, or everyone on any team.
- **Scores count only while a game runs.** Give Score and Give Score To Team with no counter
  running gave nothing; with the counter started 5 points made 5. "Once per game" gave once in
  three clicks, and again after the counter was started anew, which also put the scores at 0.
  In a paused game and after the game nothing was given; the score stays until the next start.
- Team Has Score and Team Has Rank read the scores as they stand. With every team at 0, red
  was 1st and yellow 4th, and blue was not 2nd nor green 3rd: teams level on points rank by
  colour, red, green, blue, yellow.
- A team's score stays when its last member leaves, and a user on no team is given nothing.
- **A pet joins no team.** Join Team handed a pet by Users By Type 2 left the red team's size at
  0 and the pet holding no team variable; handed the bot, it put the bot on red (`qlab-ctx27`
  j1, j2).

## Bots and pets

A bot sent to a chair by Bot Move, a pet put down beside it (`qlab-ctx12`), and a bot told to
follow the Habbo by Bot Follows User in a room with a pet (`qlab-ctx27`):

- A bot and a pet fire Walks On Furni and Walks Off Furni, and they are the triggering user:
  a Give Variable gave them the stack's user variable.
- **Bot Reaches Furni has the bot as its triggering user**, and the furni as its triggering
  furni.
- **Bot Reaches User has the bot as its triggering user too.** It reached the Habbo twice, and
  both times a Username placeholder on the triggering user printed the bot's name and a Give
  Variable on the triggering user gave the bot the variable (`qlab-ctx27` r1, r2). The Habbo it
  reached is what "The reached user" hands on.
- User Count In Room counts the Habbos alone: with a Habbo, a bot and a pet in the room, 1 to 1
  and 1 to 3 held, and 2 to 2 and 3 to 3 did not (`qlab-ctx27` c).
- Triggering User Is Of Type passes for the kind it asks and fails for another: with a bot
  walking on and a Habbo asked for, its stack did not run, nor with a Habbo walking on and a bot
  asked for.
- Click User fires for a click on a bot, a pet and on oneself; the clicker is the triggering
  user, and the clicked user is what the Clicked User source hands on.

## The Link

A Send Link Message and a Receive Link Message in one room, on a network the room made
(`qlab-ctx14` lk, `qlab-ctx18`):

- With "receive local" on, the room's own message fires its Receive Link Message at once; with
  it off, nothing is received.
- The message is the box's text; with "trigger's text" a said word is sent, and after a click
  the text is `null`. A placeholder nothing fills is sent as written.
- A received message has no triggering user. A Send Link Message with no network sends nothing
  and the stack's other effects run.

A Send Link Dataframe and a Receive Link Dataframe on one Link with "receive local" on, a Link
Speaker saying each dataframe that went through (`ctx25`, `ctx26`). The receiver mapped a and b to
placeholders and c to a context variable:

- A number row sends its number; a variable row its value, or its text through the variable's
  text connectors (7 with "_=many" sent `many`, 1 with "1=one" sent `one`, 4 without connectors
  sent `4`). A custom message is sent with the sending stack's placeholders filled and the
  others as written (`g=2 t=$(trigger_text) x=$(px)`).
- A variable several holders hold is read on one of them, each row drawing its own: three rows
  on furni holding 10, 20 and 30 sent all three values, and two rows of one run differed.
- A variable nobody holds is sent all the same: its value as `-1`, its text as `null`, whatever
  its text connectors say (a fallback "_=fb" sent `fb` for a holder with 10 and `null` without
  one). So is a context variable the sending stack never gave.
- The receiver fires whatever arrives: a dataframe with no rows (which the speaker does not
  say), and one whose only key nothing maps. Each of its rows fills its destination every time:
  a placeholder takes the value as sent, an empty one too, and `null` for a key the dataframe
  does not carry; a context variable takes a whole number of 64 bits with digits and an
  optional sign (`+6` is 6, `-0` is 0, 9999999999 fits) and `-1` for anything else (`abc`,
  `3.5`, ` 7`, an empty text, twenty digits) or a key not carried. `$(trigger_text)` is left as
  written. A dataframe does not fire a Receive Link Message on the same Link.
- Two or three sends in one run each fire the receiver once, in the same tick. They are sent in
  a random order, as effects of one kind run, and received in another: of six runs of two, the
  speaker said a, b four times and the receiver took b, a in two of them; of three runs of
  three, the receiver's order differed from the speaker's every time. Ours receives them in the
  order it sent them.

Between two rooms, one Link in each on one network with "receive local" off, the first room
sending a dataframe and a message on every five-second beat (2026-12-25):

- What was sent arrived in the same moment the other room's boxes fired: the Link Speaker's two
  bubbles, then the dataframe's receiver, then the message's (8 of 8). `$(src)`, the network's
  source room, read the sending room's id, and Username stayed as written.
- Both rooms went on with nobody in them, until they unloaded. The sending room's last send came
  33 seconds after its last user left. The receiving room, entered again after 38 seconds, had
  received what was sent up to 26 seconds after it was left, and not what was sent after 31 and 36
  seconds: that was lost, not kept for the next visitor.
- A room's timers go on with nobody in it: a counter that a Trigger Periodically of a second
  raised read 10 as the user left and 34 when they came back 24 seconds later. Ours stopped them
  in an empty room.

## Chests

A furni chest with four Rubber Ducks in it, and an empty credit chest, neither of them a wired
chest (`qlab-ctx52` to `ctx54`). Nothing below asks for the chest to be unlocked or to be a wired
one; Give Furni and Initiate Transaction do, and refuse the save with
`wiredfurni.error.require_furni_chests` and `wiredfurni.error.require_chests`.

- **Chest Has X Items** compares each chest alone. With the ducks in one chest and none in the
  other, "> 3" passed under "any" and not under "all", and "= 0" passed under "any".
- **Chest Contains Furni Type** counts each picked type alone: ducks and lamps "> 0" passed under
  "any" and not under "all", and lamps "= 0" passed. A credit chest among its chests is refused
  (`wiredfurni.error.require_furni_chests`).
- **Chest Furni of Type** adds its types up: ducks and lamps gave 4, lamps 0, no type 0, no chest 0
  and an empty chest 0. "Previewed items only" gave 4 while the chest stood open and 0 while it
  was closed.
- **A chest stands open** (state 1) while a player has its window open, and after Toggle Furni State
  opened it. `~chest.is_open` was held then and not while it was closed, though "everyone can open
  the chest" was on throughout. The update that opens it carries the items it shows (`visuals`), and
  the one that closes it an empty list. The toggle closes it under a player who is looking inside,
  too.
- **Furni State Is Changed** fires as the chest opens and closes, by its window or the toggle, "for
  the current state" (saved closed) as it closes; not on a deposit, a withdrawal or an unlock.
  **Furni Is Used** fires on a double-click alone.
- An unlock of a chest that is no wired chest is answered with the chest as it was, `~chest.locked`
  still held. Its owner puts furni in and takes them out all the same.

## Gives and transactions

The furni chest as a wired chest, with Rubber Ducks, Corner Plinths and no credits (`qlab-ctx55`
to `ctx62`, 2026-12-25), and a credit chest as one, empty (`ctx67`, `ctx68`) and with bronze coins
(`ctx69`, `ctx70`).

What a failure says is a number: 0 the user cancelled, 1 the offer does not do, 2 timed out, 3
wired cancelled it, 4 the user is trading already, 6 not enough in the chest, 7 the funds are gone,
8 the user may not trade, 10 the chest is empty, 15 no chest or a locked one, 16 everything asked
for several users, 19 a deposit into a full chest. The room counts a "transaction failure" and
shows its error for 6, 7, 10 and 15 (here for 16 too), and not for the others. It counts one per 20
seconds, and writes each in its log ([The room's log](#the-rooms-log)).

**Give Furni From Chest**

- A locked chest answers 15. More than the chest holds (ten of two, one of none) answers 6 and
  gives nothing. Everything of an empty chest answers 10, and so does an amount in a variable
  nobody holds. The stack's other effects run all the same.
- Two gives in one stack both give, and so do two clicks 60 ms apart.
- First in first out and last in first out go by deposit. **Of one deposit, the furni with the
  newest id counts as the first in**, whichever way round they were offered.
- A give is no transaction: Transaction Completed and Failed do not fire for it.
- Give Currency From Chest answers the same: 15 locked, 6 for a credit of none or five of one, 10
  for everything of none and for an amount in a variable nobody holds.
- **Credits a give or a reward contract hands out wait in the user's earnings**, under the box's or
  the contract's category, one entry for each give. The purse is as it was until they claim them.
  The reward window tells them so; there is no "new earnings" notice as well.

**Initiate Transaction**

- With only locked chests the user is told 15, and Transaction Failed fires with it. A reward the
  chest cannot cover fails with 6.
- **A contract needs a usable chest of each kind it uses**, in any of its options and on either
  side, or it answers 15 the same way. With only the credit chest "a credit or a duck", "a duck for
  a credit" and a reward of a duck did, and with only the furni chest "a credit or a duck" and a
  reward of a credit. With both, "a credit and a duck" opened its window.
- A trade the chest cannot cover opens its window and closes it at once with 6.
- **A coin counts as a credit and as nothing else.** A payment of a duck, or of a bronze coin as
  furni, answers one with 5, as one credit too many, and with 4 once the duck is in. A contract that
  asks for a bronze coin as furni can be saved and never met.
- The credits a trade gives go to the purse at once, not to the earnings.
- **An open trade sets aside what it gives.** The window lists the very furni from the start. A
  give passes over them, and answers 6 or 10 when nothing else is left; `~chest.available_amount`
  still counts them. The chest's owner may withdraw them, which cancels the trade with 7. An
  auto-multiplier sets aside as much as the offer has earned so far, so nothing at first.
- The offer takes only what the contract still needs: a third furni where two are asked for stays
  in the inventory ("requirements are already met"). While they are not met, a furni of which the
  offer has as many as the option asking for most of it, times the multiplier, is refused as too
  many. Offering what is refused, or taking back what is not in the offer, sends no new window.
- **What several options are met by adds up.** With two ducks or one plinth asked for, up to three
  times, two ducks and a plinth meet it twice. The options take from the offer in their order, each
  as often as it can, without looking for a better split.
- **All of the offer has to be used.** Two ducks and a plinth, up to once, meet it and cannot be
  accepted: the plinth is left over. What is confirmed goes into the chest whole, and the reward
  comes as often as the options were met.
- An auto-multiplier offered more than the chest can pay back keeps the offer, says the chest is
  out of funds, and does not do until something is taken back.
- **Accept is always taken**, whatever is offered, and from then on nothing is added to the offer or
  taken back. The last confirm of an offer that does not do closes the window with 1, and
  Transaction Failed fires with 1; a deposit with nothing in it closes with 1 too.
- A chest locked while the window is open changes nothing until the last confirm, which then fails
  with 15.
- A second transaction, or a deposit into a chest, asked for while a trade or a deposit is open is
  refused with 4, and the open one stays. Transaction Failed fires for the transaction alone.
- **A user who leaves the room** with a contract or a deposit open has it cancelled with 0 (a
  deposit three times of three, about 30 ms after they left), and keeps what they offered.
- A deposit has the `@transaction` variables of a trade: `in_trade`, `state` and `can_accept`, and
  no `contract_id`.
- A donation asks a furni chest's user for "any furni" and completes as x1. With the credit chest it
  takes credits alone, with both chests both, and what it does not take answers 0. A deposit and a
  donation never count as met, so `@transaction.current_multiplier` stays 0.
- `@transaction.can_accept` has no value until the offer can be accepted.
- The user hears of the success before the window closes.

**A full chest**

- A deposit by hand into a chest with no room answers 19 at once and opens no window. With room for
  one, a second furni or credit is refused with 9 and the first stays in the offer.
- **A payment goes in all the same**, and what the chest then holds past its capacity goes to its
  owner with the notice "You received some credits/items from a full Wired Chest!": furni to the
  inventory, credits to the earnings under Wired chests. Two credits paid into a chest holding one
  of one left one in it and two in the earnings; one paid at a capacity of 0 went there too.

**Cancel Transaction** closes the window about 30 ms after the click, with 3. With an Initiate
Transaction in the same stack the window stays and shows the new contract, and Transaction Failed
fires with 3 for the old one.

A timeout of 30 seconds closed the window after 31.7, with 2.

**A withdrawal by hand** of more than the chest holds gives all of it: five of two gave two. From an
empty chest it answers 10, and the room counts the failure. None asked for answers 10 as well, of a
chest that holds a duck too. Fifty credits of one gave the one, into the purse at once.

## The room's log

"View full logs" has the lines of Write To Logs under "Wired", and under "System" lines of the
room's own. A room's 144 lines, read on 2026-12-25:

- A counted error of the monitor: `Wired error: TRANSACTION_FAILURE. (usage=0, users=1)` as an
  error, `Wired warning: CAMERA_NOT_CONTROLLED. (usage=0, users=1)` as a warning. There were as
  many as the monitor counted (17), at most one per 20 seconds.
- A failed transaction, each time: `Transaction failure: EMPTY_TRANSACTION. (userId=…, userName=…)`
  as debug, after the error's line. The names seen are `MISCONFIG_TOO_MANY_OR_NO_CONTRACTS` (5, with
  user -1 and `null`), `NO_SUFFICIENT_FUNDS` (6), `FUNDS_NO_LONGER_AVAILABLE` (7),
  `EMPTY_TRANSACTION` (10) and `NO_WIRED_CHESTS_OR_LOCKED` (15).
- "Only the most recent 200 logs are stored per type", says the window: 200 of each of the two.

## Where ours differed

- **A receiver's triggering furni was the antenna.** It is the sender's triggering furni now
  (`WiredSignalEvent.TriggerFurniIds`), and the antenna is not one.
- **Users By Type read its number as a mask**, so 5 picked Habbos and bots, and 7 and 8 were
  refused. It holds the number within 1 to 4 and picks one kind.
- **Execution Limit started its window at the first firing**, so at 1 per pulse two clicks less
  than 500 ms apart never both ran. The windows lie on the room's clock.
- **A single name or value of several was always the first.** Username, Furni Name and Variable
  placeholder draw one each run. For Furni Name that is inferred from the other two. An operand
  read on several holders draws one too, and so does each Send Link Dataframe row.
- **A dataframe row nobody holds was left out.** It is sent as `-1` or `null`.
- **A received dataframe left a key it did not carry as it was**: its placeholder printed as
  written and its context variable was not given, and a value that was no whole number was
  skipped. The placeholder prints `null` now and the variable holds `-1`.
- **Match To Snapshot put its furni back in pick order**, so the same one always lost a tile
  two wanted. The order is drawn each run.
- **Furni To Furni gave every mover the same drawn target** and moved them in pick order. The
  movers are shuffled and dealt one target each.
- **A game tile was moved onto other furni.** A Battle Banzai or Freeze tile now moves only
  onto a tile where it would be the furni on the floor. A Habbo still placed one on a box, from
  the inventory or by hand; neither does now.
- **A stack called with Execute In Order ran after its caller's effects.** It runs where the
  call stands. Without the add-on it runs after them, as before.
- **A called stack read the context variables its caller gave.** It reads only what its caller
  was started with.
- **Give Variable, Remove Variable and Has Variable refused the global target.** The save is
  taken; the first two do nothing and the condition is true.
- **A bot on a team held no team variables.**
- **Bot Reaches Furni had no triggering user.** It is the bot.
- **Bot Reaches User had the Habbo it reached as its triggering user.** It is the bot, and the
  Habbo is "The reached user".
- **A furni's `@rotation` read its direction.** Habbo counts the furni's place among its own
  directions, from 0: the chair (0, 2, 4 and 6) facing 2, 4 and 6 read 1, 2 and 3 (`qlab-ctx21`,
  pair M), a floor switch (2 and 6) facing 6 read 1, a greenhouse corner (1, 3, 5 and 7) facing
  5 read 2, a stage screen (2, 4 and 7) facing 7 read 2, and a football facing 5 read 5
  (official client capture 2026-12-21, twelve furni turned through all their directions). Ours
  counts the same, and so does the rotation `@occupation` carries. A number written to
  `@rotation` turns the furni to its direction at that place (a floor switch written 1 turned
  to 6), and one past its last leaves it as it stands (written 2 it stayed, and a chair ignored
  4, QX notes of 2026-10-15); an `@occupation` that is negative, past 24 bits or turned past
  the furni's last direction moves nothing. A furni whose directions are not known counts
  quarter turns. A wall item reads 0 on either wall, and 0 or 1 written leaves it on its wall.
  Habbo read 1 from a poster written 1, though it hung where it was; ours keeps no such number
  and reads 0.
- **Ours read a furni's directions from its file's logic.** Habbo's server goes by what the
  file's visualization draws. A football's logic gives 0 to 7 and 45, 90 and 135, which ours
  read as 0 to 3; Habbo turned one through all eight ways under Move And Rotate, moved one to
  4, 5 and 6, placed one facing 4 and 6, and read its `@rotation` as its direction. A bell's logic gives
  0 and its visualization 0 and 2; Habbo placed one facing 2, moved one to 2, turned one between
  0 and 2, and refused 4 (official client capture 2026-12-21). Ours reads the visualization's,
  and the logic's only for a file whose visualization draws none (`docs/gamedata.md`).
- **Ours turned a furni that has one direction.** The server did not know which directions a
  furni has. A definition holds them now, read from its asset file at import
  (`docs/gamedata.md`). Move And Rotate turns a furni to the next of its own directions,
  clockwise or back, wrapping round, as the client's turn button does: a floor switch (2 and 6)
  faced 6, then 2, whichever way it was turned, an upcounter (2 and 4) 4 then 2, a lamp (0)
  never turned, and random turned a chair one step either way (official client capture
  2026-12-21, five clicks each way and 30 random). The move is made either way (`qlab-ctx10`,
  `qlab-ctx13`). Another wired turn to a direction the furni does not have (the projectile
  add-on, Match To Snapshot) leaves it facing as it was, and `@rotation` and `@occupation`
  refuse the write whole, as Habbo did (QX notes of 2026-10-14). A definition whose file was
  not read faces any way and turns a quarter.
- **A Habbo's own move or placement took any direction.** The client never sends one the furni
  does not have (its turn steps through them, `RoomObjectEventHandler`,
  `FURNITURE_ALLOWED_DIRECTIONS`), but Habbo answers one (official client capture 2026-12-21):
  a move is made and turns the furni to its furnidata default (a wired box facing 0 and 2,
  default 2, moved from 0 to 4 or 6 faced 2); a placement, from the inventory or Builders
  Club, is refused with `${room.error.cant_set_item}`, except at 0, which places it at its
  default (a carpet facing 2 and 4, default 4, asked for 0 went in at 4).

- **An empty chest was scanned as nothing.** Chest Furni of Type left its variable without a value;
  it is 0. The recording behind it had saved the variable without a value.
- **A closed chest showed its items.** "Previewed items only" counted them, and the furni carried
  them, whether the chest stood open or not.
- **`~chest.is_open` was the owner's "everyone can open the chest".** It is whether it stands open.
- **A deposit, a withdrawal and a changed setting fired Furni State Is Changed** for a chest.
- **A give of more than the chest held gave what there was.** It gives nothing and answers 6. An
  empty chest asked for everything, and an amount without a value, answer 10.
- **Everything went to the first of several users.** Each is told 16 and nobody gets anything.
- **Furni of one deposit left by the oldest id.** The newest id counts as the first in.
- **A trade took its furni from the chest at the last confirm.** Any give could empty the chest
  under it, the window showed no furni, and a trade the chest could not cover opened and failed at
  the end with 7. What it gives is set aside now.
- **An offer took more than the contract asked for**, and the rest went back at the end.
- **A deposit closed the trade that was open**, a contract's too. It is refused with 4.
- **Transaction Failed did not fire for a locked chest**, a reward the chest could not cover said 7,
  and the room's error was missing for a transaction that failed on its chests.
- **A cancelled trade could be confirmed** for the half second its window still stood. It takes no
  confirm, and closes after 100 ms.
- **A contract went by the one option its offer met most often** and gave the rest back; what the
  options are met by adds up, and an offer with something left over cannot go through.
- **A contract started without the chest one of its sides needs.** Only a payment whose every option
  asks for credits was refused without a credit chest.
- **A withdrawal of nothing got no answer.**
- **Accept was not heard** while the offer did not do, and adding or taking back a furni undid it.
- **A deposit had no `@transaction` variables.**
- **A withdrawal of more than the chest holds was refused** with 6, and one from an empty chest
  counted no error.
- **The room's log had no lines of its own**, kept 200 lines of both kinds together, and every
  error but the execution cap was counted each time it happened.
- **A deposit and a donation counted as met once**, a donation asked for "anything", a trade carried
  a payment's layout, and the window closed before the success was told.

## Not known

- **The order of "show all".** A Variable placeholder over the same six furni printed
  `3,2,1,5,4,6` whatever order they were picked in, as picks and as a selector's. Six lamps of
  consecutive ids, F1 to F6, printed as F2, F4, F5, F1, F3, F6 in every round of `ctx28`: given
  the variable in the order F1 to F6, F6 to F1 or at random, with F1 holding the lowest value
  or the highest, picked F1 to F6 or F6 to F1. The order is fixed for a set of furni and follows
  neither the values, the order the variable was given, the picks nor the ids, and no hash
  table we tried (Java's `HashMap`, fastutil's, Scala's) gives it. Ours prints them in the order
  the source lists them. (Furni Name printed its picks in pick order in the lab of 2026-10.)
- Why an earnings status nobody asked for followed one of the two payments into a full credit chest
  (`ctx69`, 150 ms after it) and not the other (`ctx70`). Ours sends none.
- Whether the windows of an Execution Limit of several pulses start on a multiple of their
  length on the room's clock, as here. The bursts recorded fit it and do not prove it.
- Where Move And Rotate turns a furni that faces a direction it does not have, which Habbo's
  own moves and placements never leave it facing. Ours steps from where that direction sorts
  in, as the client's turn does.

## Not run yet

Stacks of these have not been run on Habbo for this page: gives and transactions with credits
(they need a wired credit chest, and making a chest one cannot be undone), a give to several
users, a game with more than one player, and the room's own boxes, which
are left as they are.
