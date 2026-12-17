# What the room system is still missing

- [Introduction](#introduction)
- [How this was measured](#how-this-was-measured)
- [1. Missing because the system behind them does not exist](#1-missing-because-the-system-behind-them-does-not-exist)
    - [Talent shows](#talent-shows)
    - [Rented furni](#rented-furni)
    - [Games](#games)
    - [NFT](#nft)
- [2. Complete on the wire, but nothing known causes them](#2-complete-on-the-wire-but-nothing-known-causes-them)
- [3. Missing and needing a decision on what it means](#3-missing-and-needing-a-decision-on-what-it-means)
- [4. Rules written but not enforced](#4-rules-written-but-not-enforced)
- [5. Wired](#5-wired)
    - [Known wired bugs](#known-wired-bugs)
    - [Wired work left undone on purpose](#wired-work-left-undone-on-purpose)
- [Closed since the first survey](#closed-since-the-first-survey)
- [What is *not* missing](#what-is-not-missing)

## Introduction

A survey of the room system against the client, last taken on 2026-11-22 (first taken
2026-09-20, then 2026-10-11). It is here so the next person does not have to re-derive it, and so
a gap can be argued with rather than rediscovered.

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
the HC gate's (see *Closed* below).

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

## 2. Complete on the wire, but nothing known causes them

Each of these has a composer and serializer that match the client byte for byte. What is
missing is a reason to send one: the client never asks for any of them, and no text, furni or
wired box points at what the real server sends them for. Wiring one to an invented trigger would
be a guess, so each waits for a decision.

| What | Shape | What the client does |
| --- | --- | --- |
| `UseObjectMessage` | `roomIndex:int, flag:int` | Plays the avatar's "use" animation of whatever it carries while the flag is above 0 (`AvatarVisualization`). The client already loops that animation itself for drinks (hand items 999 and below), so it would only change things for hand items of 1000 and up. |
| `BotSkillListUpdateMessage` | `botId:int`, then `{id:int, data:string}` pairs | Replaces the bot menu's whole skill list. Only skills 7 (link), 8 (NUX step) and 14 (navigator search) read their data, so it belongs to hotel-run guide bots. A player's bot keeps `BotConfig.Skills` for life and never needs it. |
| `ShowEnforceRoomCategoryDialogMessage` | — | Asks the owner to pick a room category. Nothing on the server forces a category. |

## 3. Missing and needing a decision on what it means

- `RoomMessageNotificationMessage` — composer has no payload. The client reads
  `roomId:int, roomName:string, messageCount:int` and shows a bubble from
  `notifications.text.room.messages.posted`, a text the hotel's `ExternalTexts.json` does not
  have, so with today's texts it draws nothing at all. The packet sits beside the post-it
  messages, which suggests "N notes were left in your room", but nothing confirms it.
- `SpecialSystemChatMessage` — no composer; nitro-next listens for it.

## 4. Rules written but not enforced

Found by reading rather than by the tool. None of these is a packet.

- **`GetOccupiedTilesAsync` counts floor items only.** `RoomTileFlags.FurnitureOccupied` is set
  from the floor stack, so a tile whose only furniture is on its wall reads as free and the floor
  plan editor will let it be deleted. The save path handles it safely — the wall item falls
  outside the new plan and goes home to its owner — so this is a missing warning, not lost furni.
- **Free furni movement** (the third flag of `ConfigurationItemStates`) always goes out off. No
  configuration furni switches it; the only candidate, `free_placement_room`, is an internal
  "extras" item whose purpose is unproven.
- **No photos here** (the last flag of `ConfigurationItemStates`, client build 140) always goes out
  off as well: which furni or setting of Habbo's switches it is not known.

## 5. Wired

`wiredgap.py` finds a box for every code the client has an editor for: triggers, actions,
conditions, selectors, addons and variable boxes alike, and no code claimed by two boxes.

Self-donation (the client's `selfdonation/open` tool) is answered: it is `:giveitem` aimed at
oneself, so `SelfDonationService` asks `command.giveitem` and `MaxGiveItemCount`
(`SelfDonationTests`). The client opens the tool only when its `environment.id` is one of Habbo's
sandbox ids (`s1`, `s2`, `d63`, `dev`, `local`).

Chests, contracts and the transaction wired are done ([Wired Rules](rules/wired.md#wired-chests)).

### Known wired bugs

A read-through of the whole wired tree on 2026-11-26 found ten, and none is open now. Nine were
fixed on 2026-12-11, each held by a test; the tenth (a user's store made on the first read of a
variable) had already been fixed, and stores take a `create` flag. Add a line here when one is
found and not fixed, naming where it is.

| What was wrong | Held by |
|---|---|
| A sub-variable add-on or an echo kept describing itself from a variable box that had been renamed, moved or picked up | `WiredVariableTimeUtilTests.The_sub_variables_follow_the_variable_box_they_hang_on` |
| State Updated and Furni Matches kept no snapshot of a picked wall furni | `WiredStateChangeTriggerTests`, `WiredStatesMatchSourcesTests`. A box saved before the fix has no wall snapshot until it is saved again |
| A give through "From Another Room" skipped the per-holder cap and announced a replaced value as `Updated` | `WiredSharedVariableTests` |
| Bots (and, in the selector and the two actions, pets) dropped where the rule is any avatar | `WiredBotBoxesTests` |
| The keyword capturer and the chest scanner wrote a variable without asking its flags | `WiredKeywordCaptureTests.A_variable_without_a_value_takes_no_number`. That a capture into `@position` now tells the room has no test of its own |
| A written value cast from long to int without a bound | `WiredSmartVariableTests.A_value_past_an_int_is_not_cut_down_to_another_one` |
| Says Keyword checked its `#(name)` markers with two patterns | `WiredCaptureSaveErrorsTests` |
| Toggle State answered "done" with nothing toggled | `WiredBotBoxesTests` |
| A leaderboard kept an absent player's name and figure for as long as the room was loaded | `WiredVariableLeaderboardTests.A_holder_who_is_not_in_the_room_is_read_again_after_a_while` |

Against the rules rather than against players:

- Sends awaited from the tick where a box's sends go out with `LogAndForget`: `WiredActionPlaceFurni`
  (the failure notice, once per avatar), `WiredActionGiveReward`, `FurnitureWiredGiveFromChestLogic`,
  `WiredAddonLinkSpeaker` (one awaited send per viewer).
- `_state` read from outside its module: `WiredActionPlaceFurni` (`WiredPlacementFailureNotifiedMs`,
  `Model`), `FurnitureWiredActionLogic` (`NextAvatarBoundaryMs`), `UserIsGroupAdminVariable`
  (`GroupLevelByPlayerId`).
- Limits written as literals: `RoomVariableLeaderboardSystem.MAX_OVERLAYS`,
  `WiredAddonVariableLeaderboard.MAX_CHOICES`.
- `WiredActionSendDataframe` reads a variable target by hand instead of through `GetTargetType`.
- Copies: Set Highlight and Set Furni Transparency are one box around two snapshots; the three
  `@team.*` variables carry one gate; the counter time formula and its rules are in a condition and
  a trigger (and have drifted: one clamps minutes, the other refuses them); the area rectangle
  block is in two selectors; "a literal, or the variable read on furni slot A and user slot B" is
  written out in four effects; the user-type mask and the group lookup are each in a condition and
  a selector; Bot Reaches Habbo and Bot Reaches Item share their sources and their bot check.

### Wired work left undone on purpose

Looked at in the same pass and left, with why, so it is not measured again for nothing:

- **Variable fx statuses** allocate a sorted dictionary and a signature per holder per flush. The
  flush is paced by `VariableFxFlushMs`, capped by `VariableFxMaxStatusesPerViewer`, and the team
  lookups it makes are dictionary reads; nothing there is per tick.
- **Initiate Transaction and Give From Chest** ask per player in turn. They draw on one chest, so
  the order is the point; the reward track and achievement effects, which do not, ask side by side.
- **Send Signal** resolves its placeholders once per batch. Each batch is delivered inside the
  execution before the next is sent, so what a receiver changes must show in the next one.
- Not measured: `KeyValueStore` builds its key string two or three times per call,
  `WiredData.GetIntParam<T>` boxes each read, Says Keyword builds its marker pattern per chat line,
  Give Reward parses its prize list per run and writes its claims per player, Send Dataframe
  decodes its rows per run, and the smart variables' presence is worked out on each read of the
  variable list. Each is real and small; none was changed without a number to show for it.

## Closed since the first survey

Recorded so nobody goes looking:

- **The room queue and spectators** ([The room queue and spectators](room-queue.md)). A full room
  keeps a line of the visitors it would otherwise let in (`RoomQueueModule`): `RoomQueueStatus`
  carries each waiter's place, `ChangeQueue` its target, and a waiter may watch the room as a
  spectator (`YouAreSpectator`) and walk in where they stand when a place frees
  (`YouAreNotSpectator`), or is forwarded in when waiting blind. Only the hotel's single lane `d`
  is used: no HC lane (`c`) is kept, and the window's "back to the visitors' line" keeps a
  spectator watching, since the client has no message that ends a watch without an avatar.
- **Chat styles granted in play.** `IPlayerSettingsGrain.GrantChatStyleAsync` and
  `RevokeChatStyleAsync` save the ownership and tell the client at once
  (`UserPurchasableChatStyleChanged` for a purchasable style, the whole `UserNftChatStyles` list
  for an NFT one); `:givechatstyle` and `:takechatstyle` call them (`ChatStyleGrantTests`). The
  catalogue does not sell a style yet: the client's `chat_style` product type has no
  `ProductType` here.
- **Guilds** exist (`docs/groups.md`): group rooms, group rights and decoration, the guild furni
  menu and `FavoriteMembershipUpdate` all work.
- **Staff rank reaches a room.** `RoomPlayerAvatar.IsModerator` comes from the player's
  permissions, so the Builders Club trial rule no longer counts staff as visitors, and stealing
  furni is the `FURNI_STEAL` permission (`FurniturePickupType.SendToCtx`).
- **`ConfigurationItemStates`** carries the Invisible Furni Controller, the Handitem blocker
  (`handitem_block`, which also refuses a hand item passed between players) and the `:chooser`
  disabler (`chooser_disable`), told to the room on every change and to each player walking in.
- **`ObjectRemoveConfirm`**: picking up a wired variable box asks first
  (`wiredfurni.variables.pickup.*`) and goes through only on the client's confirmed resend
  (`IFurnitureLogic.GetPickupConfirmation`).
- **`WiredClickUser`** and `WiredEnvironment` are answered and sent.
- **Placing is a rule of its own.** `RoomSecurityModule.CanPlaceFurniAsync` lets a rights holder
  place furni only when `RoomConfig.RightsHoldersCanPlaceFurni` says so; it no longer just
  defers to moving.
- **A door that is no tile of its model.** The floor plan editor refuses one, but a model row
  written by hand or brought in by the import can put its door off the map or on a hole. People
  then come in on the open tile nearest it (`RoomMapModule.EntryX` / `EntryY`), and the client
  is told that tile as the entry tile; they used to land on the hole, or on `0,0`.
- **Purchasable clothing.** `CustomizeAvatarWithFurni` binds a clothing furni's figure sets to
  its owner (`FurniturePurchasableClothingLogic`, a `BindClothingInteraction`) and uses the furni
  up. A limited one's number and series size are kept with those sets and shown on whoever
  wears them ([avatar_collectibles](client-features.md#avatar_collectibles)).
- **Chat styles on entry.** Every entry opens with the player's NFT chat styles (an empty list for
  an account without any), and an owner of purchasable styles is sent those too
  (`UserPurchasableChatStyles`), both from `RoomService`.
- **Habbicons** exist (`PlayerHabbiconGrain`); the room shows one through
  `RoomAvatarModule.ShowHabbiconAsync` (`RoomUseHabbicon`).
- **The wired menu.** User permanent variables are read and set
  (`WiredGetUserPermanentVariables`, `WiredSetUserPermanentVariable`), `WiredUpdateRoom` reloads
  the room's wired, the web API key is made (`WiredGenerateWebApiKey` /
  `WiredWebApiKeyResult`), and `WiredMenuError` is sent when the variables asked for belong to
  something no longer there.
- **Every wired code has a box**, among them give effect (52), override height (53), the reward
  track actions (58, 59), the level condition (44), the achievement enabler and action, the
  global placeholder (2000), the web API addon (2002) and the chest item type scanner (addon 18).
- **Wired link networks** are answered (see *How this was measured*).
- **Hoppers and the HC gate** have logics, each registered under its classname, and send
  `CustomUserNotificationMessage` 1 to 3. The HC Gate (`vip_gate`) lets only Habbo Club members
  through and stops anyone else's walk in front of it with 3; the HC Room Hopper
  (`vip_hopper`, 2) and the Costume Hopper (`hween12_costume_hopper`, 1) send a player who
  meets their requirement to a random other room with a hopper of the same kind whose door
  would let them in ([Room Object Logic Rules](rules/room-objects.md#hoppers-gates-and-plates)).
  The Costume Gate (`costume_gate`) lets through only players wearing a costume, and stops the
  rest without a word, as the client has no window for it. Not done: Morningstar's plain `hopper`; the room network hoppers (`val12_hopper*`, `horse_hopper`,
  whose custom params name a network); and the Freak Out achievement
  (`ACH_CostumeHopper`), which Morningstar counts on a costume hopper arrival.
- **The group gate** (`gld_gate`) lets only members of the group it was bought for through, and
  **the pressure, ring and arrow plates** (`wf_pressureplate`, `wf_ringplate`, `wf_arrowplate`,
  `wf_arrowplate_8dir`) are down while a user, pet or bot stands on them. The gate was a plain gate anyone
  could walk through once opened, the plates plain furniture. Not done: Morningstar's
  `pressureplate_group`, down only while every one of its tiles is taken.
- **The totems** (`totem_leg`, `totem_head`, `totem_planet`, and the Jungle Totem's
  `lt_r26_totem1` to `3`) colour the head as the legs under it and give the planet's owner the
  avatar effect of a right combination, and **the Vote Counter** (`vote_count_add`) adds up the
  number signs held up in the room ([Room Object Logic Rules](rules/room-objects.md#totems-and-vote-counters)).
  All were plain furniture. Not done: the two other voting furni, `vote_majority` and
  `vote_machine`.
- **`SpecialRoomEffect`** is the staff room command `:roomeffect rotate|shake|flip|disco`
  (`command.roomeffect`). The effect is the client's: a few seconds of play, nothing kept. It is
  not a snowstorm, as this page once said.

## What is *not* missing

The map and heightmap, furni placement, movement and stacking, room settings and their
moderation rules (`WhoCanMute` / `WhoCanKick` / `WhoCanBan` are all read by
`RoomModerationModule`), bans, mutes, the doorbell, ratings, room events, the navigator and its
cached listings, trading, pets, bots, entry logs, the floor plan editor, the wired boxes
themselves, wired link networks, rollers, and the configuration furni above. The `Navigator`
domain reports no gaps.
