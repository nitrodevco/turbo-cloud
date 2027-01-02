# What the room system is still missing

- [Introduction](#introduction)
- [How this was measured](#how-this-was-measured)
- [1. Missing because the system behind them does not exist](#1-missing-because-the-system-behind-them-does-not-exist)
    - [Talent shows](#talent-shows)
    - [Rented furni](#rented-furni)
    - [Games](#games)
    - [NFT](#nft)
    - [Furni and products](#furni-and-products)
- [2. Complete on the wire, but nothing known causes them](#2-complete-on-the-wire-but-nothing-known-causes-them)
- [3. Sent for a reason we inferred](#3-sent-for-a-reason-we-inferred)
- [4. Rules written but not enforced](#4-rules-written-but-not-enforced)
- [5. Wired](#5-wired)
    - [Known wired bugs](#known-wired-bugs)
    - [Wired work left undone on purpose](#wired-work-left-undone-on-purpose)
- [What is *not* missing](#what-is-not-missing)

## Introduction

A survey of the room system against the client, last taken on 2026-12-21 (first taken
2026-09-20, then 2026-10-11 and 2026-11-22). It is here so the next person does not have to
re-derive it, and so a gap can be argued with rather than rediscovered.

## How this was measured

Three passes, because no one of them sees everything:

1. `python scripts/packetgap.py Room Roomsettings Navigator Userdefinedroomevents` — what
   nitro-next uses that this server does not answer, and `python scripts/wiredgap.py` — the wired
   codes the client has an editor for that no box returns. The packet report only reaches what
   the port itself implements, and its `STUB` / `UNSENT` / `MISSING` verdicts are heuristics.
2. The server's own room domains, read directly: handlers whose body is
   `await ValueTask.CompletedTask`, and composers still carrying
   `TODO: add properties if/when identified`.
3. The rules inside the room grain that are written but not enforced, found by reading
   `RoomSecurityModule` and its neighbours.

**Every line below was opened and read.** The report's heuristics are wrong often enough to
matter. On this pass it still lists, and none of these is a gap:

- the six wired `Update*Composer` handlers as stubs: each is a one-line subclass of
  `UpdateWiredMessageHandler<T>` that does the work in the base;
- the six `WiredLink*Composer` packets (create, rename, delete a network; get and save the
  configuration; get the connections) as missing: the revision parses all six into one
  `WiredLinkRequestMessage`, which `WiredLinkRequestMessageHandler` answers by operation;
- `SlideObjectBundle` (`RoomRollerSystem`), `FlatControllerRemoved` (`RoomSecurityModule`),
  `WiredTradeItemsUpdate` (`WiredTradeGrain`), `WiredEnvironment` (`RoomWiredSystem.ClickUser`),
  `FurnitureLabelsAndRegions` (`RoomWiredSystem.Labels`, sent with the room entry) and the two
  `VariableLeaderboard*` messages (`RoomVariableLeaderboardSystem`) as unsent: each is built in
  a grain or system the report does not follow.

## 1. Missing because the system behind them does not exist

Nothing here is a packet that wants writing. Each waits on a feature, and writing the packet
alone would leave a handler that lies.

### Talent shows

`CustomUserNotificationMessage` codes 4 and 5 are never sent: the client opens them when a
talent show respect vote finds no stage or no audience, and gives the respect back
(`AvatarInfoWidgetHandler`), and there are no talent shows. Codes 1 to 3 are the hoppers' and
the HC gate's ([Room Object Logic Rules](rules/room-objects.md#hoppers-gates-and-plates)).

### Rented furni

`GetRentOrBuyoutOffer`, `ExtendRentOrBuyoutFurni` and `ExtendRentOrBuyoutStripItem` are all
no-op handlers, and `FurniRentOrBuyoutOfferMessage` is never sent. The info stand already draws
the rent and buyout buttons from `FurnitureData`, so the client asks; nothing answers. Distinct
from rentable *spaces*, which are built.

### Games

`GamePlayerValueMessage` carries a Freeze player's lives ([Room games](room-games.md)). Nothing
else sends it: there are no game rooms.

### NFT

The collectibles hub's read requests are answered as Habbo answers an account with no wallets,
and a player's NFT chat styles go out on every entry. Minting, claiming a bonus or reward item,
transferring assets and buying mint tokens (`MintItem`, `NftCollectiblesClaimBonusItem`,
`NftCollectiblesClaimRewardItem`, `NftTransferAssets`, `PurchaseMintToken`) are no-op handlers.
Out of scope for a private hotel unless somebody wants a collectibles system.

### Furni and products

Arcturus Morningstar has these and this server does not: the plain `hopper`, which asks nothing;
the room network hoppers (`val12_hopper*`, `horse_hopper`, whose custom params name a network);
the Freak Out achievement (`ACH_CostumeHopper`), counted on a costume hopper arrival;
`pressureplate_group`, down only while every one of its tiles is taken; and the two other voting
furni, `vote_majority` and `vote_machine`. The catalogue does not sell a chat style: the client's
`chat_style` product type has no `ProductType` here.

## 2. Complete on the wire, but nothing known causes them

Each of these has a composer and serializer that match the client byte for byte. What is
missing is a reason to send one: the client never asks for any of them, and no text, furni or
wired box points at what the real server sends them for. Turbo sends none of them by itself: the
first two go out when a plugin asks through the hotel API, the last waits for a decision.

| What | Shape | What the client does | Sent for |
| --- | --- | --- | --- |
| `UseObjectMessage` | `roomIndex:int, flag:int` | Plays the avatar's "use" animation of whatever it carries while the flag is above 0 (`AvatarVisualization`). The client already loops that animation itself for drinks (hand items 999 and below), a second in every ten from five seconds after the item is taken, and undoes one sent within that loop. Hand items of 1000 and up have no use pose: it would draw the first drink. | `IHotelRooms.UseHandItemAsync`: the item is carried anew, which restarts the client's loop, then used for a second. Refused above 999 (`HandItems`). |
| `BotSkillListUpdateMessage` | `botId:int`, then `{id:int, data:string}` pairs | Replaces the bot menu's whole skill list. Only skills 7 (link), 8 (NUX step) and 14 (navigator search) read their data, so it belongs to hotel-run guide bots. A player's bot keeps `BotConfig.Skills` for life and never needs it. | `IHotelBots.SetMenuAsync`, for links and navigator searches: the bot's own skills and then the commands, to the room and to everyone who enters. Skill 8 is not offered, as nothing answers its step. |
| `ShowEnforceRoomCategoryDialogMessage` | — | Asks the owner to pick a room category. Nothing on the server forces a category. | Nothing. |

## 3. Sent for a reason we inferred

What these are sent for was read off the client, not recorded on Habbo. A recording that shows
otherwise wins.

- `RoomMessageNotificationMessage` (`roomId:int, roomName:string, messageCount:int`) — sent to a
  room's owner who is online and not in the room when someone else leaves a note on its post-it
  wall, with the notes left since the owner was last in (or the room loaded). The packet sits
  beside the post-it messages and its fields read "N notes were left in your room". The client
  shows a bubble from `notifications.text.room.messages.posted`, **a text neither Habbo's served
  texts nor ours have**, so it draws nothing until the hotel adds one (Gamedata > Texts), with
  `%room_name%` and `%messages_count%` in it.
- `SpecialSystemChatMessage` (`roomIndex:int, type:int`) — sent with avatar expression 67. The
  client knows one type, 67, which it names after that expression, and writes the bubble itself.
  That every 67 gets one is inferred.

## 4. Rules written but not enforced

Found by reading rather than by the tool. None of these is a packet.

- **`GetOccupiedTilesAsync` counts floor items only.** `RoomTileFlags.FurnitureOccupied` is set
  from the floor stack, so a tile whose only furniture is on its wall reads as free and the floor
  plan editor will let it be deleted. The save path handles it safely — the wall item falls
  outside the new plan and goes home to its owner — so this is a missing warning, not lost furni.
- **Free furni movement** (the third flag of `ConfigurationItemStates`) always goes out off. No
  configuration furni switches it; the only candidate, `free_placement_room`, is an internal
  "extras" item whose purpose is unproven.

## 5. Wired

`wiredgap.py` finds a box for every code the client has an editor for: triggers, actions,
conditions, selectors, addons and variable boxes alike, and no code claimed by two boxes.

Self-donation (the client's `selfdonation/open` tool) is answered: it is `:giveitem` aimed at
oneself, so `SelfDonationService` asks `command.giveitem` and `MaxGiveItemCount`
(`SelfDonationTests`). The client opens the tool only when its `environment.id` is one of Habbo's
sandbox ids (`s1`, `s2`, `d63`, `dev`, `local`).

Chests, contracts and the transaction wired are done ([Wired Rules](rules/wired.md#wired-chests)).

### Known wired bugs

None is open: a read-through of the whole wired tree on 2026-11-26 found ten, each fixed and
held by a test. Add a line here when one is found and not fixed, naming where it is.

### Wired work left undone on purpose

Looked at in the same pass and left, with why, so it is not measured again for nothing:

- **Variable fx statuses** allocate a sorted dictionary and a signature per holder per flush. The
  flush is paced by `VariableFxFlushMs`, capped by `VariableFxMaxStatusesPerViewer`, and the team
  lookups it makes are dictionary reads; nothing there is per tick.
- **Initiate Transaction and Give From Chest** ask per player in turn. They draw on one chest, so
  the order is the point; the reward track and achievement effects, which do not, ask side by side.
- **Send Signal** resolves its placeholders once per batch. Each batch is delivered inside the
  execution before the next is sent, so what a receiver changes must show in the next one.
- Not measured: `WiredData.GetIntParam<T>` boxes each read, Says Keyword builds its marker pattern
  per chat line, Give Reward parses its prize list per run and writes its claims per player, Send
  Dataframe decodes its rows per run, and the smart variables' presence is worked out on each read
  of the variable list. Each is real and small; none was changed without a number to show for it.

## What is *not* missing

The map and heightmap, furni placement, movement and stacking, room settings and their
moderation rules (`WhoCanMute` / `WhoCanKick` / `WhoCanBan` are all read by
`RoomModerationModule`), bans, mutes, the doorbell, ratings, room events, the navigator and its
cached listings, trading, pets, bots, entry logs, the floor plan editor, the wired boxes
themselves, wired link networks, rollers, the configuration furni (`ConfigurationItemStates`),
the room queue and its spectators ([The room queue and spectators](room-queue.md)), the hoppers,
gates, plates, totems and the Vote Counter
([Room Object Logic Rules](rules/room-objects.md#hoppers-gates-and-plates)), and
`SpecialRoomEffect`, which is the staff command `:roomeffect`. The `Navigator` domain reports no
gaps.
