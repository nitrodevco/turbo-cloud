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

On 2026-12-13 and 2026-12-14 stacks were built for the purpose in a Habbo test room through the
QX scripter, from Builders Club boxes on an empty row: five Up Counters to click and to hold
variables (A, B, C, D and a reset button), an antenna, a furni variable, a user variable, and
one small stack per question. A scenario saves one box of a stack again and again, each save a
different source, flag or option, clicks the furni that fires it, and reads back what it could
have reached: the variables of the furni and users involved, and the whispers of a Show Message.
The room held one Habbo and one bot.

Five scenarios are kept in `Turbo.Tests/Rooms/Fixtures/official-wired-stack-replay.json`, with
every save as it was sent and every answer:

| Recording | What it asks | Probes |
|---|---|---|
| `qlab-ctx1` | An effect's furni by source; what a signal forwards and what its receiver reads | 18 |
| `qlab-ctx2` | A receiver's and a called stack's triggering furni; a condition by source and quantifier | 18 |
| `qlab-ctx3` | Users by source; Username placeholder; condition evaluation; Execution Limit | 45 |
| `qlab-ctx4` | Selectors together, filter and invert; Users By Type with numbers its editor never writes | 23 |
| `qlab-ctx5` | Change Variable Value, Variable Value, Furni With Variable, highest/lowest, Variable placeholder | 60 |

`WiredOfficialLabReplayTests.Stacks_do_what_Habbo_does` builds the recorded room, sends the
same saves and clicks at the same times, and compares every window (from one click to the next)
with Habbo's: the whispers, the variables read with their holder, and whether each save was
taken. All five match. A probe Habbo answers by drawing lots is recorded and not compared; it
has a test of its own.

Three more scenarios (`ctx6` to `ctx8`) asked which of several holders a box takes when it
takes one. Their answers are random, so they are on this page and in unit tests, not in the
fixture.

## Recording a new scenario

`scripts/wired-stack-lab/` holds what made the fixture:

- `recorder.csx`, a QX script. It reads `scenario.json` (furni to place by Builders Club offer,
  then steps: `save`, `click`, `use`, `say`, `wait`, `readf`, `readu`, `readg`, `note`), places
  what is not placed yet, runs the steps and writes `out-<name>.json`: the room, and every save
  result, chat line, furni update and variable read with its time. Set `DIR` at its top.
- `scenario_ctx*.py`, which write `scenario.json`. Each saves every box it relies on first, so
  a recording replays from an empty room; a scenario that leans on an earlier run's saves
  replays wrong.
- `convert.py <fixture> <name>...`, which writes the recordings into the fixture: furni ids
  renumbered, the account named `a1`. `show.py <name>` prints one run's answers by probe.

A variable is named in a save as `=name`. Reading a variable right after saving a variable box
can time out; the recorder waits and retries. Pick the furni up afterwards.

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
  "show all" then prints nothing (`U=`).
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
numbers 0 and -1 picked the Habbos, 5 to 8 the bots, and 3 nobody in a room with a Habbo and a
bot: the number is held within 1 to 4 and names one kind.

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
- Variable Changed as a fresh box has it, `[1, 1, 0, 7, -1, 0]` with a variable picked, did not
  fire on an add, a set or the removal and giving of the variable.

## Where ours differed

- **A receiver's triggering furni was the antenna.** It is the sender's triggering furni now
  (`WiredSignalEvent.TriggerFurniIds`), and the antenna is not one.
- **Users By Type read its number as a mask**, so 5 picked Habbos and bots, and 7 and 8 were
  refused. It holds the number within 1 to 4 and picks one kind.
- **Execution Limit started its window at the first firing**, so at 1 per pulse two clicks less
  than 500 ms apart never both ran. The windows lie on the room's clock.
- **A single name or value of several was always the first.** Username, Furni Name and Variable
  placeholder draw one each run. For Furni Name that is inferred from the other two.

## Not known

- **The order of "show all".** A Variable placeholder over the same six furni printed
  `3,2,1,5,4,6` whatever order they were picked in, as picks and as a selector's: Habbo's order
  is its own, and neither the picks', the ids' nor the tiles'. Ours prints them in the order
  the source lists them. (Furni Name printed its picks in pick order in the lab of 2026-10.)
- **Which holder an operand is read on when its source has several.** With B (5) and C (9) as
  second picks Habbo added 9; with five furni holding 2 to 6, three saves each read 2. Ours
  reads the first that holds it. `qlab-ctx5` v16 and x3, x4 are recorded and not compared.
- What Users By Type 3 picks in a room with a pet: nobody here, where there was none.
- Whether the windows of an Execution Limit of several pulses start on a multiple of their
  length on the room's clock, as here. The bursts recorded fit it and do not prove it.

## Not run yet

Stacks of these have not been run on Habbo for this page: the movement effects and their
add-ons (the movement recordings of 2026-10 cover single boxes), Toggle State and the other
effects whose result is a furni's state, bots and pets as triggerers, teams and games, chests
and transactions (the lab recordings cover them), Random and Unseen effects, Filter To X (it
draws lots), the Link, and the variable boxes other than furni and user variables. The
recorder reads furni states already; the replay does not compare them yet.
