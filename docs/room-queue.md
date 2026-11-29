# The room queue and spectators

- [Introduction](#introduction)
- [Who waits](#who-waits)
- [Waiting](#waiting)
- [A place frees](#a-place-frees)
- [Leaving the line](#leaving-the-line)
- [On the wire](#on-the-wire)
- [Settings](#settings)
- [How it is built](#how-it-is-built)
- [Evidence](#evidence)

## Introduction

A full room does not turn away a visitor it would otherwise let in: they wait in its line for a
place, either blind (a window with their place in it) or watching the room as a spectator, with no
avatar in it. This is the Flash client's room queue: `RoomQueueStatus`, `ChangeQueue`,
`YouAreSpectator` and `YouAreNotSpectator`, its queue window (`RoomQueueWidget`) and its spectator
mode (`RoomSession.isSpectatorMode`). The line is the room's (`RoomQueueModule`) and lives as long
as the room is loaded; nothing of it is stored.

## Who waits

- Only a player turned away because the room is full, once every other entry check has let them
  in: a ban, a room hidden by Builders Club, and the door (doorbell, password, friends only, new
  user lobby) still decide as they do, and in the same order. A full room whose door would not
  let them in turns them away as it always did (`CantConnect` 1, room full), without ringing a
  doorbell or asking a password. The access decision says which (`RoomEntryAccessType.Queue`
  against `Full`).
- Whoever a full room lets in now still walks in: the owner, staff with `room.enter.full`, a
  player reloading the room they stand in.
- The room's entry policies are asked before the player joins the line, as before an entry.
- A line as long as `Turbo:Rooms:QueueMaxLength` takes nobody more: `CantConnect` 3 with
  `queue_full`, which the client answers by going back to the hotel view.

## Waiting

- There is **one line per room, in arrival order**. Each waiter is blind or watching; changing
  how they wait keeps their place.
- Every waiter is told where they stand with their own `RoomQueueStatus`: both ways to wait, the
  one they wait in first, each with one lane `d` counting the players ahead of them, whichever way
  each of those waits. It is sent when they join, after each press of the window's change button,
  and to everyone behind whenever the line moves. With `QueueMaxSpectators` at 0 only the visitors'
  set is sent, and there is nothing to change to.
- **Watching.** The window's "Change to spectator view" (`ChangeQueue` 1) watches the room when
  one of its `QueueMaxSpectators` places is free (those walking in from watching still take one).
  The player is sent their chat styles, then `YouAreSpectator` ahead of the room, then the room
  as an entry draws it with its room info (`RoomEntryInfo`, the event card), then their place in
  the line; from then on the room's packets reach them as they reach anyone in it. The place is
  taken in the room's turn that takes that view, once their presence holds the room's stream, so
  a turn that comes as they press finds them still waiting blind and forwards them in, rather than
  finding them half way. The client builds the room without the me menu, the chat input and the
  avatar info, frames it, and ignores tile clicks. With no place free they keep waiting blind and
  are sent their place again: never a `CantConnect`, which would end their wait.
- **Back to the visitors' line.** Pressed while watching, the window sends `ChangeQueue` 2. The
  client has no message that ends a spectator's watch without giving them an avatar, so they keep
  watching, in the same place, and are sent their place again.
- **A spectator is not a visitor.** They have no avatar and no active room: the room's and the
  navigator's user counts leave them out, their friends see them nowhere, and every room request
  their client sends is refused as for someone outside the room. A plugin's watch of the room they
  spectate answers that they are in it.

## A place frees

- An avatar leaving (by any way out), a held place given back or run out, or the owner raising the
  room's visitor limit gives each free place to the head of the line, in order. The door is asked
  again for each first, with what they came to it with: one banned since, or whose password or
  door changed, is told `CantConnect` 3 with `generic` and the place goes to the next. A player
  banned while waiting leaves the line at once, told the same.
- The place is **held** for them for `QueueHeldPlaceMs`: it counts as taken for everyone else and
  lets its player past the full room and the door (bans still apply). Unused, it runs out, the
  player is told the room closed, and the place passes on.
- They arrive **the way they came to the door**: the entry their forward carried (a teleporter's
  far half, a plugin's linked pair and its data for the arrival policies) is kept with them in
  the line and sent with them at their turn.
- **A blind waiter** is forwarded into the room (`RoomForward`), and the client asks for it again:
  the held place opens it for them. One whose client asks for the room again just as their turn
  comes is sent in for their place, not put in the line a second time.
- **A spectator** walks in where they stand: `YouAreNotSpectator` (the client takes the frame and
  the queue window away and gives them the me menu and the chat input), then their own avatar and
  the rest of an entry, from the stream they already watch the room through. The room asks for the
  held place in the same turn it makes the avatar: banned, sent away or out of time since it told
  them, they stay out, as it told them. The entry is a room entry like any (`RoomEnteredEvent`,
  raised once, the room's poll); a spectator whose client asks for the room again instead enters
  as anyone does.
- **A reload of a full room** (asking again for the room one stands in, a forward to it) holds the
  place the player comes straight back to before their avatar leaves, so the line is not given
  it in between and the room never ends a visitor over.

## Leaving the line

- Quit (the window's exit and close buttons both send it), entering another room (following a
  forward included), the session ending and a new login each take the player out of the line and
  free their spectator place; everyone behind is sent their new place. Asking for the room they
  wait for again keeps their place, waiting blind (their client dropped what it showed), when
  they wait in it again or walk in; turned away from it this time (a door that shuts them out
  from where they ask now, a ban, the room hidden), they leave it, or their turn would send them
  in later for a wait their client no longer knows of.
- A room that unloads, is deleted, or is cleared for a floor plan or wired reload sends its line
  away as it sends its visitors: `CloseConnection`. Nobody in the line is given a place the
  visitors leave then. A room with a line, or a held place, does not unload on its own.

## On the wire

| Message | Shape | Notes |
| --- | --- | --- |
| `RoomQueueStatus` (1621) | `int flatId, int setCount`, each set `string name, int target, int laneCount`, each lane `string type, int count` | The first set is the one waited in; target 1 spectators, 2 visitors. The client never reads the name; it shows the lane's count plus one. |
| `ChangeQueue` (2435) | `int target` | 1 to watch, 2 from the spectator line. |
| `YouAreSpectator` (57) | `int flatId` | Before `FloorHeightMap`, which builds the room. |
| `YouAreNotSpectator` (2553) | `int flatId` | Only for the room the client is in, while it spectates. |
| `CantConnect` (2519) | `int reason`, `string parameter` for reason 3 | 3 with `queue_full` or `generic` (`room.queue.error.<parameter>`). After every reason the client sends Quit and goes to the hotel view. |

## Settings

Under `Turbo:Rooms` (`RoomConfig`):

| Option | Default | What |
| --- | --- | --- |
| `QueueEnabled` | `true` | Off, a full room turns its visitors away. |
| `QueueMaxLength` | `50` | The longest line. |
| `QueueMaxSpectators` | `20` | The most of the line who may watch. 0 offers no watching. |
| `QueueHeldPlaceMs` | `30000` | How long a freed place is held for the head of the line. |

## How it is built

- The room keeps the line (`RoomQueueModule`, `RoomLiveState.Queue` and `HeldPlaces`) and sends
  each waiter their place. The player's presence keeps which room they wait for (the pending
  entry, `RoomEntryState.Queued`) and, for a spectator, the room's stream
  (`PlayerPresenceGrain.Queue`). A spectator's first view is a watch's view
  (`IRoomGrain.StartSpectatingAsync`, which takes the spectator place in the same turn, sharing
  the watch's first-view gate), so nothing the room publishes while it is taken is lost or shown
  twice.
- `RoomService` puts a player in the line (`OpenRoomForPlayerIdAsync` with `Queue`), takes them
  out (`LeavePendingEntryAsync`, as it takes a doorbell ringer out) and answers the change button
  (`ChangeQueueAsync`), which starts a spectator's watch through the presence.
- A place frees inside the room's turn, which the presence of whoever left may be waiting on, so
  the room never awaits a waiter's presence: it tells it (`EnterQueuedRoomAsync`,
  `OnLeftRoomQueueAsync`, the forward). The spectator's presence then makes the entry itself and
  awaits the room for the avatar (`IRoomGrain.WalkInFromLineAsync`), which the room makes only if
  the place is still theirs, adding `YouAreNotSpectator` ahead of the entry it returns; only then
  does the presence take the room as its own.
- A reload holds its place (`IRoomGrain.HoldPlaceForReentryAsync`, asked by `RoomService` for
  every entry it lets in, a no-op unless the player stands there and the room is full).

## Evidence

The client's side, from the AS3 source: `RoomSessionHandler.onRoomQueueStatus` and
`onYouAreSpectator`, `RoomQueueStatusMessageParser`, `RoomQueueWidgetHandler` and
`RoomQueueWidget` (which lane is read, what the buttons send), `RoomMessageHandler.onYouAreNotSpectator`,
`RoomUI` (the widgets a spectator gets, and those `REE_ENTRANCE_AFTER_SPECTATE` adds),
`RoomDesktop` (the spectator frame) and `navigator/IncomingMessages.onCantConnect`. No official
capture of a queue was available: where Habbo answers differently (the set names, whether a
spectator is sent the room info), Turbo's choice is noted above.
