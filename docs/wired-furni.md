# Wired Furni

- [How this was checked](#how-this-was-checked)
- [Link](#link)
- [Label](#label)
- [Antenna](#antenna)
- [Counters](#counters)
- [Chests](#chests)
- [Contracts](#contracts)
- [Where ours differs](#where-ours-differs)

The wired furni that are not boxes: the Link, the Label, the antennas, the counters, the chests
and the contracts. What the client sends for each, what it expects back and what the furni here
does with it. The boxes have pages of their own: [Wired Triggers](wired-triggers.md),
[Wired Effects](wired-effects.md), [Wired Conditions](wired-conditions.md),
[Wired Selectors](wired-selectors.md), [Wired Add-ons](wired-addons.md) and
[Wired Variables](wired-variables.md).

## How this was checked

On 2026-12-13 the messages each of these furni sends and reads were followed through the
official JavaScript client (`habbo-js`: `roomevents/wired_trading`, the link and label windows,
the counter's logic and visualization) and compared with the parsers, serializers, handlers and
logic here, with the hotel's `ExternalTexts` and `ExternalVariables` for the rules and numbers
the windows state. The window layouts are not in the client's scripts, so the length of an input
that only its layout sets (the label's text, a chest's capacity) is not read from there.

A Habbo test room held a Link, a Label, the small antenna, the four counters, a credit chest, a
furni chest and the three contracts. The big antenna was placed there from the Builders Club
catalogue, and beside it a stack of clock boxes picking the Hourglass Counter, which were saved,
run and picked up again. The other chests (`wf_storage_coins1`, `wf_storage_furni2`,
`wf_storage_furni_starter`) are in neither that catalogue nor the inventory, so none was
opened.

## Link

`wf_link`, `FurnitureWiredLinkLogic` and `WiredLinkOwnerGrain`. Only its owner opens it.

- The client asks for the configuration, saves a network and whether local messages are
  received, creates, renames and deletes a network, and asks for a network's connections. Each
  reply here has the fields the client reads, in its order, and the operation codes are the
  client's (1 save, 2 create, 3 rename, 4 delete, 5 connections).
- A network's name is 1 to 255 characters and not blank, checked by the client before it sends
  and again here (result 3). One Link per network in a room (5).
- The link boxes hold what the client's own codec holds (`WiredLinkDataframe`): 12 rows, a key
  or a placeholder of 1 to 40 letters, digits and "_", a row's message of 200 bytes, a text of
  3000 bytes; Send Link Message takes 1000.

## Label

`wf_label`, `FurnitureLabelLogic`. A player who may modify wired writes it.

- The text is sent when the input loses focus and cut at 1000 characters, as Habbo cut one of 1200
  (`WiredConfig.FurnitureLabelMaxLength`; `qlab-ctx64`, 2026-12-25).
- The settings are a colour, one of the eight the window offers
  (`FurnitureLabelData.COLORS`), who sees the label (0 everyone, 1 wired inspectors) and
  "always open", which the window sends only for a label everyone sees. Habbo drops it for one that
  wired inspectors see, and ignores a save with another colour.
- Every label goes to everyone who enters, and the client hides the ones it should.

## Antenna

`wf_antenna1`, `wf_antenna2`. The client has nothing of its own for an antenna: it is a furni
Send Signal and Receive Signal pick, and a click turns either from 0 to 1 and back (official
client capture 2026-12-13). Here a pick that is not one is refused with the hotel's
"Can only select antenna furni." (`WiredConfig.AntennaLogicNames`). Toggle Furni State and a write
to `@state` do nothing to one (`qlab-ctx48`).

## Counters

| Furni | To the client | State | A click sends |
|---|---|---|---|
| `wf_upcounter1` Small Wired Counter | `furniture_counter_clock` | seconds, shown MM:SS | 1 on its body, 2 on its reset button |
| `wf_game_upcounter1`, `wf_game_upcounter2` Wired Game Counter | `furniture_counter_clock` | seconds, shown MM:SS | the same |
| `wf_upcounter2` Hourglass Counter | `furniture_multistate`, animated | 0 at rest, 1 running, 2 held | 0 |

The clock counters draw the state as minutes and seconds and wrap the picture at 100 minutes;
here they are `FurnitureCounterClockLogic` and send whole seconds. What starting, stopping,
holding, resetting and toggling a counter does is the same for every kind, one that counts down
too, and is in [Room Games](room-games.md#counters-and-the-game-they-own).

The Hourglass Counter has no digits, and it is a counter all the same
(`FurnitureHourglassCounterLogic`; official client capture 2026-12-13):

- Control Clock, Clock Reaches Time and Clock Time Matches all save with it picked. Its state is
  where its clock is: start and resume showed 1, pause and stop 2, reset 0.
- It keeps a time nobody sees. Clock Reaches Time 0:03 fired 2.6 to 2.9 s after each start, and
  Clock Time Matches "over 0:02" passed on a running, a held and a stopped one and failed after a
  reset.
- A click starts it, or runs it on from the time it holds: clicked while held and while stopped
  it was over two seconds 1.3 s later. A click while it runs puts it back to rest at 0, where
  the other counters hold: after five seconds running it was not over two, and the next click
  counted from 0. The click's parameter does not matter (0, 1 and 2, two each).
- It comes back at rest when its room loads again: one left running and one held both showed 0
  once a Room Initialized stack had run (official client capture 2026-12-21).
- Its state changing does not fire Furni State Changes (7 changes, none); a click fires Furni
  Is Used, as on any furni.

## Chests

`wf_storage_coins1`, `wf_storage_coins2`, `wf_storage_furni1`, `wf_storage_furni2` and
`wf_storage_furni_starter`; `FurnitureWiredChestLogic` and `IWiredChestGrain`
([Wired Rules](rules/wired.md#wired-chests)).

- Every message of the chest window has a handler here and every reply the fields the client
  reads, in its order: opening and closing, depositing, withdrawing coins, items or all,
  options, preferences, notification preferences, upgrading, locking every chest and the
  transaction log.
- The numbers are the hotel's (`WiredChestConfig`): a furni chest holds 1000 and 1000 more for
  each of 9 upgrades, a credit chest 5000 and 5000 more for each of 19, a starter 100 or 500
  with no upgrade; an upgrade costs 10 credits and 10 diamonds. The two chests of a kind differ
  in looks alone.
- A name is 30 characters and a description 200. The appearance is a state of 0 to 3, a
  preview of 0 to 7 and 1 to 4 items.
- The chest's owner locks and unlocks it and sets auto-lock and the capacity; the room's owner
  may lock it; nobody else does either. A chest that is no wired chest stays locked, whoever asks,
  and keeps its capacity, and takes the auto-lock (`qlab-ctx66`).
- Withdrawing more than it holds gives all it holds; from an empty one, or for none, the answer is
  10.
- A wired chest's capacity goes from 0 to what its upgrades allow, and a higher one is cut to that
  (5001 to 5000, `qlab-ctx67`).
- It shows the items of its preview while it stands open, and none while it is closed.
- Making a chest a wired chest is free and cannot be undone. It changes nothing else.
- What it gives, and what an open trade sets aside in it, is in
  [Wired Stacks](wired-stacks.md#gives-and-transactions).

## Contracts

`wf_contract_payment`, `wf_contract_trade` and `wf_contract_reward`;
`FurnitureWiredContractLogic`. A player who may read wired opens one and one who may modify it
saves.

- A contract is what the user gives (up to 3 options) and what they get, each a rule of 1 to 5
  elements: credits, 1 to 100000, or a tradeable furni, 1 to 500. A payment has only the first
  and a reward only the second.
- A payment adds its mode, the text shown on receipt (60 characters) and a layout ("generic" or
  "games"); a reward its category (11 or 13), whether a dialog shows and its text (200).
- A save the window could not make is answered with `invalid_rules`, "Invalid or empty
  requirements", and a reward with another category with `invalid_earning_category`, for which the
  hotel has no text. A payment keeps its save whatever its category says.

## Where ours differs

A furni here does what Habbo's does and nothing more
([Wired Rules](rules/wired.md#wired)). This check changed:

- A player the owner lets modify wired could lock someone else's wired chest. Only the chest's
  owner and the room's owner lock one now, as the hotel's own text says.
- A label took any colour; it now takes the eight its settings window offers.
- A link placeholder ending in a line break passed the name check; it is refused now, as the
  client refuses it.
- The Hourglass Counter ran as a Small Wired Counter: its state was the seconds counted, so the
  sand ran for the first second and stood still, and a click while it ran held it. It has its
  own logic now (`hourglass_counter`).

- The owner could unlock a chest that is no wired chest and change its capacity, and a closed chest
  carried its preview ([Wired Stacks at Runtime](wired-stacks.md#chests)).
- A withdrawal of more than a chest holds failed. Habbo gave the two there were for five.
- A contract asking for credit furni as furni was refused. Habbo saved one for a bronze coin and
  opened its window (`qlab-ctx64`).
- A reward contract with a category that is not offered was saved as Games, and a withdrawal of 0
  got no answer (`qlab-ctx68`).
- A payment of credits into a full credit chest failed, where a furni chest passed the overflow to
  its owner; a deposit into a full chest opened a window that took nothing; and a coin offered to a
  contract that asks for no credits was an invalid item (`qlab-ctx69`, `ctx70`).
- Credits wired gave came with a "new earnings" notice beside the reward window (`qlab-ctx69`,
  `ctx70`).

Not known, because the client never sends it or the answer is the server's alone:

- How many networks one player may have; here 500 (`WiredConfig.LinkNetworkLimit`), and Habbo's
  is above 264.
- Whether the wired menu's "lock mine" needs the right to modify wired; here it is taken from the
  chest's owner.
- How many furni one chest trade may offer; the client stops at 1500 and here it is 500.
- Whether a link dataframe with fewer ints or ids than the editor always sends, or with a key
  not yet in its stored form, is taken; here it is.
