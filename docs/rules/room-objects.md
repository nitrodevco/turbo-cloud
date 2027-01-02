# Room Object Logic Rules

- [Logic classes](#logic-classes)
- [Furni that gives, rents or plays something](#furni-that-gives-rents-or-plays-something)
- [Teleporters](#teleporters)
- [Hoppers, gates and plates](#hoppers-gates-and-plates)
- [Totems and vote counters](#totems-and-vote-counters)
- [Temporary furni](#temporary-furni)
- [Avatar effects](#avatar-effects)
- [Pets and bots](#pets-and-bots)
- [Room runtime](#room-runtime)

Rules for furni logic under `Turbo.Rooms/Object/Logic/`, the furni that give, rent or play
something, teleporters, gates, totems, temporary furni, avatar effects, pets and bots, and the room's
runtime.
Wired has [a page of its own](wired.md); inventory, badges and trading are in
[Inventory Rules](inventory.md). [Furni Logic & Room Turns](../furni-logic.md) is the tour for
plugin authors.

## Logic classes

- Behaviour lives in a `[RoomObjectLogic("<type>")]` class under `Turbo.Rooms/Object/Logic/`; the
  type name must equal the `furniture_definitions.logic` value, or the provider falls back to
  plain furniture of the item's kind (`default_floor`, `default_wall`) and logs a warning. Never
  special-case a furniture type in a handler or module.
- **A logic is for one kind of object, the one whose context its constructor takes**
  (`IRoomFloorItemContext`, `IRoomWallItemContext`), and a furni of the other kind that names it
  is plain furniture. Look up which kind Habbo's furni is before choosing the folder, and ask
  `IRoomObjectLogicProvider.LogicTypesFor(ProductType)`, never `LogicTypes`, when picking a logic
  for a definition. The fallback was `default_floor` for a wall item too, which threw and stopped
  its room's whole furni load; the one furni that met it was the wheel of fortune, a wall furni
  whose logic had been written for the floor.
- **A room runs the logic a definition's `logic` column names, as it is.** What a classname
  stands for is the furni library's to know: `StockFurnitureLogics` (Turbo.Database) names each
  stock furni whose logic has another name than its classname (the pet products, the wired
  chests and contracts, the badge displays, the Ancient boxes, the effect furni), by `LIKE`
  patterns, and says what the rest of its rule decides (a negative step, the clothing and song
  disc categories). The gamedata import and the Morningstar import give a definition they make
  that logic, and the furni library tags one left on the default (`LogicMismatch`) for its fix,
  which also gives the definition what its logic reads (`FurnitureBehaviourApplier`). A new
  mapping is a line in the table and nothing else: never a data migration, which reaches only the
  rows a hotel has when it runs (on a new hotel none: a chest imported after `AddWiredChests` was
  plain furni), and never a classname list the room reads. The logic migrations the emulator had
  are retired (`CoreRetiredMigrations`); a hotel that ran them keeps what they did.
- **A furni Habbo's server turns other than its asset file says is a line in
  `StockFurnitureDirections`**, beside the logic table and for the same reasons: never a data
  migration and never a hand edit each hotel must make. The import and Use Habbo's values give
  a definition those directions in place of its file's. The letter E draws 0, 2 and 3 and Habbo
  lets it face 0 and 2; a mismatch shows only on Habbo, never in a file.
- A logic that does nothing without its definition's custom params says so
  (`[RoomObjectLogic(..., NeedsCustomParams = true)]`), and the furni library tags a definition on
  it with none (`CustomParamsMissing`). It refuses no save: a hotel's own furni may be mid-edit.
- A client action with its own packet (dice, dimmer preset, mannequin outfit, love-lock answer)
  is a `FurnitureInteraction` record under `Turbo.Primitives/Furniture/Interactions/` carrying
  that packet's payload, routed through the single `IRoomGrain.InteractWithItemAsync`; the logic
  pattern-matches it in `OnInteractAsync` and checks its own permissions with `HasRightsAsync`,
  `IsItemOwner` (the item's owner only — for turning an item into value: exchange, present, pet
  package, seed) or `IsItemOrRoomOwnerAsync` (for changing how it stands: mannequin, trophy),
  refusing through `Reject(...)` so the refusal is logged with ids. A plain
  double-click stays on `OnUseAsync`. Do not add a grain method per furniture type.
- Replies that go to one player (a preset list, an unwrapped gift) are sent by the logic via
  `SendComposerToPlayerAsync` (the grain factory extension); room-wide changes go through
  `SetLegacyDataAsync` / `SetNumberDataAsync` /
  `SetStringDataAsync` / `SetMapDataAsync`, which persist and refresh in one step.
- The exact data shape each widget needs (dimmer `state,preset,effect,#RRGGBB,brightness` and an
  optional `,true`, toner `[state,h,s,l]`, love lock string array, trophy tab-separated) comes
  from the client's logic classes (habbo-js); the constants next to each logic record the
  format, so verify against the client before changing one.
- Delayed item work (a dice landing, a door closing) is scheduled on `RoomTimerSystem`, keyed by
  the item, and cancelled in `OnPickupAsync`. Never `Task.Delay` inside a grain turn.
- A table of protocol state values the client interprets lives as a static class under
  `Turbo.Primitives/Furniture/` (`DiceStates`, `WheelStates`, `DimmerStates`, `StickieColors`,
  `RentableSpaceStates`, `GateStates`, `SwitchStates`, `ScoreboardStates`, `AreaHideValues`),
  never as `private const int STATE_*` in the logic class.
  What makes it a table rather than a local constant is that a second reader exists or could:
  `GateStates` was two private copies of the same `CLOSED = 0 / OPEN = 1` in the gate and the
  one-way gate, which is how a table announces itself. A single logic's own field offsets and
  ranges (`STATE_INDEX`, `MIN_CHANNEL`, a wired box's `PARAM_*`) stay beside the class that
  reads them, because there is nothing to share and the doc comment above them records the
  format. Limits and the server's own timeouts are `RoomConfig` options, each listed with its
  kind in `Turbo.Tests/Architecture/config-allowlist.txt`. One of Habbo's own timings is not a
  setting: it is hard-wired beside its state table as a `TimeSpan`
  (`TeleportStates.STEP_DURATION`, `GateStates.CLOSE_DELAY`), and a `legacy` setting the list
  still holds is hard-wired so the next time its code is touched, as `TeleportStepMs` and
  `OneWayDoorCloseMs` were when the hoppers and the HC gate came to share them. A timing the
  furni data gives is read from the definition's `customparams`, not set beside the class and
  not made a setting: the Banzai pyramid had `BanzaiPyramidMinMs` / `MaxMs` (Arcturus's 1 to 18
  seconds) while its own `10,8,20,12` said how long it stays open and closed. Before giving a
  furni a number, time the furni on Habbo and look for that number in its `customparams`.
- Validate client data in the action module before the logic sees it: colour must be in the
  palette, text within `StickieTextMaxLength`, map entries within the `ObjectData*` limits.
  Reject with a `LogWarning` naming the item, room and player.
- **Furni the client knows as one thing share a logic, named in the definition's `logic`
  column.** Nine of the ten counters are one `furniture_counter_clock` to the client and three logics
  here (`up_counter`, `game_up_counter`, `game_timer`); the hourglass (`wf_upcounter2`) is a
  multistate furni to the client and a subclass of the first here (`hourglass_counter`:
  [Wired Furni](../wired-furni.md#counters)); they had been eight classes, four of
  them empty subclasses registered under a classname, plus two classname lists in
  `RoomObjectLogics`. The Glass Door and the Wall Of Flame are `gate` (they were a class of
  their own that did what a gate does), and the two floor switches one `wf_floor_switch`. A new
  furni of a kind is a line in `StockFurnitureLogics`, not a class and not a list of classnames
  in a config class: the water furni were a `RoomConfig` list, which held four of the fifteen.
  What differs
  between furni of one logic comes from the definition (a timer's times are its custom params),
  not from a constant. Name a logic after the
  client's only when every furni of the client's logic runs it: the gamedata import gives a
  definition the logic registered under its client logic's name, so a `counter_clock` would
  have made every counter the one that runs no game, while `pushable` is given to every
  `furniture_pushable` and is meant to be.
- **A furni whose height follows its state is the one `furniture_multiheight` logic
  (`FurnitureMultiHeightLogic`)**, a building block that goes down and a stage that goes up
  alike: its height is the definition's stack height and a step per state, and the step is the
  first number of its custom params. Only a negative one says what the furni is. A positive one is
  an avatar effect, a team or a trap's time on other furni, so one that rises is named in
  `StockFurnitureLogics`, or known at import by the client's `furniture_multiheight`; the client
  has about half of them as plain multistate. Before adding a name, check that its art is drawn
  that step higher in each state. The elevation blocks, the stages and the stairs kept the height
  of their first state, since the rule read a negative step only.
- **A furni that floats is the one `floating` logic (`FurnitureFloatingLogic`)**: the boats,
  lilos, gondolas, rafts and lilies, whose custom params are `1,<sink>`. Its state is the water's,
  never a player's or a box's: state 1 while every tile under it holds a water area it stands on
  (`RoomWaterAreaSystem.IsOnWater`), state 0 otherwise, and afloat its stack height is lower by
  the sink, as the beach line's art is drawn. A water area that comes, goes or moves settles the
  floats over its old and new tiles; a float settles as it comes in and as it moves (not yet when
  a roller moves it, which reaches no `OnMoveAsync`, as water a roller moves keeps its shores
  where they were). The state is `RoomActive`: picked up, it keeps none. The client has the floats
  and the water furni (every furni whose visualization is `furniture_water_area`) as plain
  multistate, so both are named in `StockFurnitureLogics`. The floats were plain furniture,
  switched to their ripples by hand on dry ground.
- **A water area's state is which tiles around it it joins, and it joins a tile with no floor**
  (`RoomWaterAreaSystem.JoinsAt`): the same water at the same height, a wall, a hole in the model
  or the map's edge. The client draws the shore toward every other tile, and the shore bitmap
  reaches past the tile, so a shore toward a wall climbed it; Habbo draws water against a wall or
  the floor's edge with no shore. A corner (a tile only diagonal to it) joins the same water only:
  it says how the shore beside it ends, and joined it cuts that shore square through the water's
  corner, which a wall there did at the foot of the wall. Water is an effect area too
  (`FurnitureWaterAreaLogic` builds on `FurnitureEffectAreaLogic`): whoever stands in it wears
  the first of its custom params, Wade (30) in the shallow patches, Splash (28) in the deep ones.
  It gave none.
- **A furni a kick rolls is the one `pushable` logic (`FurniturePushableLogic`).** The
  footballs, the two pucks, the beach ball and the footballs under another look were three
  classes, a base class and three classname checks in `GameFurniture`. What differs between
  them is read from the definition's custom params: how far a kick and a double click go, whether
  it slides as the hockey puck does, how readily it passes an avatar (`docs/room-games.md`,
  *Pushable furni*). What cannot come from them is a section
  of the definition's extra data (`PushableData`): the Banzai puck is the pushable whose
  section says it plays Banzai, with the step time Habbo's own was seen to have.
  Do not tell a pushable by its classname in room code. How a football rolls (its speeds, its
  turns, the dribble) was captured from Habbo: `docs/room-games.md`, *How a football moves*,
  has each case, and a number there is changed by a new capture, not from another emulator.
- **The tile an avatar is on is `MapModule.TileOf(avatar)`**: the one it is stepping onto, or the
  one it stands on. The expression was written out in nine places, under four names. A component
  reads the grain through `RoomGrainComponent`'s shorthands (`GrainFactory`, `State`, `PetConfig`,
  `WiredChestConfig`...), not `_roomGrain._grainFactory`; a delay that is a `TimeSpan` goes to
  `TimerSystem.Schedule` as one.
- **In `OnWalkOffAsync` and `OnWalkOnAsync`, `avatar.NextTileId` is the tile the step goes onto**
  and `avatar.X`/`Y` the tile it leaves. The step set it only after both, so the football read
  -1 at walk-off and was kicked the wrong way; a test of a furni that reads where an avatar is
  going walks the avatar, it does not call the hook.
  It is -1 when the avatar leaves without a step (a wired teleport, a bot picked up), and
  `OnWalkOffAsync` still runs: the ball read -1 as the room's corner and was kicked from it.
- **A state a room timer puts back is put back on pickup and on attach too.** The timer goes
  with the pickup, and with the room when it unloads; the pet toy stayed stored as "played
  with", and a dice as rolling, which refused every throw. `EndPassingState(passing, settled)`
  does it in both. Furni whose state means nothing outside a live room are `RoomActive` instead.
  Only the passing state goes: a landed dice (1 to 6) and a stopped wheel (1 to 10) still show it
  when the room loads again. A landed dice keeps its face through a pickup too, and shows it where
  it is placed next; a wheel is reset (unspun) by both.

## Furni that gives, rents or plays something
- **A crafting table's recipes are its definition's `crafting` section, and Habbo's are a stock
  table** (`FurnitureCraftingDefaults`, generated from a published list, never typed in:
  [Crafting](../crafting.md)). A new table of Habbo's is a new entry there, with its recipes; the
  achievement its badge text names goes on the entry. Do not mark a stock recipe secret or give a
  table recipes from another emulator's data: what the source does not say stays unsaid. The
  tables had the logic and the packets and no recipes, so every one of them opened nothing.
- **What Habbo's furni do that Habbo's files do not say is in the server's lists, and what any
  other furni does is a pack's item.** A crackable's contents, a vending furni's hand items and a
  crafting table's recipes are `Turbo.Database/Furniture/Defaults/`, keyed by classname, so
  Habbo's furni work as they are taken in. They were moved to a pack of their own for a while: a
  hotel without it had fridges with nothing in them. A pack's `furniture-behaviours` come before
  them ([Content packs](../packs.md#furniture-behaviours)). Either way the logic reads only its
  definition's section, never the lists.
- `clothing_change` (a booth that dresses whoever walks in), `rentable_space` and `youtube` (a
  video display) are ordinary `[RoomObjectLogic]` classes whose client packets arrive as
  `FurnitureInteraction` records, like the dice and the dimmer.
- A room never awaits a change to a player's figure. `RoomAvatarModule.ChangePlayerFigure`
  tells the player grain with `LogAndForget`: the player grain tells the presence, the presence
  comes back to this room to update the avatar, and a room waiting on that waits on itself.
  The mannequin awaited it and would have hung for the grain timeout on every use.
- A furni used up for what it gives (credit furni, a crackable, a pet product, a present) goes
  first and pays second: `RoomActionModule.DeleteItemByIdAsync` writes the item's destruction
  before it returns and throws when that write fails, and only then does the caller grant. A
  credit is paid under a reference of the item's own (`FurnitureExchangeLogic.CreditReference`),
  so a repeat pays nothing, and a grant that is refused gives the item back
  (`GiveBackUsedItemAsync`). Paid first, a delete that failed or a crash in between left the
  item to be used again. A present that holds an item is the exception: the item is taken out
  first, as deleting the present would drop it back to whoever it was given to. One that gives a
  membership holds no item and follows the rule.
- **What a used-up furni gives is found before it goes.** A crackable draws its prize and looks
  every furni of it up before the cracking hit counts (`FurnitureCrackableLogic.TryDraw`). It
  deleted the box first and looked the reward up after, so a box whose prize named a furni the
  hotel had not imported was destroyed for nothing, or for half of a set. With a furni missing
  the hit does not count and the box stays, to be cracked once the hotel has the furni.
- A recycler prize comes in a box (`EcotronBox`, Habbo's `ecotron_box`), which holds it as a
  present holds what it wraps: the prize is the row the box holds, and the box's legacy stuff
  data is the date it was wrapped, which the client's card prints. `FurnitureEcotronBoxLogic`
  opens it with the gifts' `PresentOpen`, at once, for its owner and for whoever its card offers
  Open to, the room's owner and staff who control every room. Whoever opens it, the prize goes to
  the inventory of the box's owner (the card cannot place it) and `PresentOpened` names it to the
  one who did; that it is the box owner's is inferred, so that opening one takes nothing from
  anybody. A gift's card offers Open to the gift's owner alone, and so does `FurniturePresentLogic`.
  A room copy leaves the boxes out with the presents, since a copy would hold nothing.
- A firework (`FurnitureFireworksLogic`) stands charged and is stored charged when it is placed,
  loaded or picked up: today's client has no way to charge an empty one. A use launches it and
  its launch lasts the seconds its custom params give (`FireworksFurniture.LaunchOf`).
- A furni on `FurnitureWalkToUseLogic` keeps its own timed work in `NextWorkAtMs` and
  `TickMoreAsync`. The base holds the furni's one room timer for the walks it waits on, and a
  `TimerSystem.Schedule` of the furni's own would replace that timer, forgetting every walk.
- The love locks, the Habboween locks and the Wild West wanted poster are one friend furni to
  the client, drawn on three engraving cards, and one logic here (`FriendFurniData.LOGIC_NAME`).
- A furni that lets a player build without room rights implements `IRoomBuildArea`; the
  placement path asks through `RoomFurniModule.HasBuildAreaRights` once room rights said no,
  for a new item and for moving one's own item inside the area. It does not check for a rentable
  space. A rent lives in the item's extra data (`RentableSpaceData`), ends on a
  `RoomTimerSystem` timer that is set again in `OnAttachAsync`, and ending it sends what the
  renter built there home. The status message reuses the refusal enum, and the client reads
  `RentableSpaceRentFailedType.None` there as "can rent".
- Many items leave a room through `RoomActionModule.ReturnItemsToOwnersAsync`: the room lets go
  of all of them, tells the client once per owner (`ObjectRemoveMultiple`) and hands each
  owner's inventory its share in one call. Room deletion and an ended rent both use it.
- A player may always pick up their own furni, whatever their rights
  (`RoomActionModule.RemoveItemByIdAsync`); otherwise a renter, or a guest whose rights were
  taken, could never get it back.
- A video display keeps a clock, not a stream: which video, how far in, paused or not. The
  client plays it and never says when a video ends, so each video's length is config
  (`RoomConfig.YoutubePlaylists`) and the room moves on by timer.
- A jukebox keeps a clock the same way: the client plays each song and never says when it ends,
  so the room says which disk plays and how far in (`NowPlaying`) and moves on by timer. Its
  disks are `IJukeboxGrain`'s, held as their owners' rows through the wired chest's holder column
  in `held_position` order; songs are `ISongDirectoryGrain`'s. The jukebox packets name no item,
  so they go to `IRoomGrain.InteractWithMusicPlayerAsync`. A song disk is the trax song category
  (`SongDisks`), its song id its legacy stuff data, and the client reads that id only from the
  item's extras. This client has no trax editor, so nothing composes or burns songs
  ([Songs and jukeboxes](../sound.md)).
- A post-it pad is a stack of sheets: its legacy stuff data is the count (`PostItPads`), bought
  as the product's quantity when above one, else `InventoryConfig.PostItPadSheets`. A pad whose
  data is no count (one older than the counting) is one sheet, and the inventory lists it as `1`
  (`InventoryFurnitureLoader.Build`), since the client reads anything else as none. `PlacePostIt`
  and `AddSpamWallPostIt` name the player's pad, not a room item, so they go to
  `IRoomGrain.PlacePostItAsync` / `AddSpamWallPostItAsync`: the room checks rights and the spot,
  takes a sheet (`IInventoryGrain.TakePostItSheetAsync`: `PostItPlaced`, or the pad used up
  with its last), makes a note of the pad's own kind owned by the room's owner, and gives the
  sheet back when no note came of it. Without building rights a placement in a room with a
  post-it wall is answered with the note editor (`RequestSpamWallPostIt` with the pad's id); the
  wall itself does nothing on a double-click.
- Which client packets the server still lacks is measured, not guessed:
  `python scripts/packetgap.py Room` (nitro-next is found through `NITRO_NEXT`) compares the
  composers nitro-next constructs and the messages it listens to with the handlers that do
  something and the composers something sends. Its "stub" and "unsent" are heuristics, so read
  the file before acting on a line. What it still lists, and why, is kept in
  [docs/room-gaps.md](../room-gaps.md): rented furni and talent shows. `UseObject` and
  `BotSkillListUpdate` have no known cause, so only a plugin's call sends them
  (`IHotelRooms.UseHandItemAsync`, `IHotelBots.SetMenuAsync`).
  `SpecialRoomEffect` is sent by the `:roomeffect` room command.
- The configuration furni (`FurnitureConfigurationControlLogic`: the Invisible Furni
  Controller, the Handitem blocker, the `:chooser` disabler and the Camera Disabler) each switch
  one flag of `ConfigurationItemStates`. The room is told whenever a switched-on one changes,
  arrives or leaves, and a player walking in is told on every entry, off or on, as Habbo does.
  Free furni movement has no furni and is sent as off.
- **A furni that switches something for the whole room is a `FurnitureRoomSwitchLogic`**: two
  states whatever its definition counts, switched by rights holders. The configuration furni, the
  Wired Disabler and the Pet Movement Disabler build on it; the first two each had their own copy.
- The Pet Movement Disabler (`pet_movement_disable`) is no flag of `ConfigurationItemStates`. While
  one is on, the pet tick takes no walk of a pet's own (`RoomPetModule.IsMovementDisabled`: no
  wander, no supply sought unasked), and switching it on stops a free pet's walk on the tile it is
  stepping onto. Owner commands and wired still move pets: whether Habbo's holds back a command
  was not seen, because the pets tried were too unhappy to obey.
- A furni that loses something when picked up says so through
  `IFurnitureLogic.GetPickupConfirmation` (a wired variable box: its stored values and every
  reference to it). The room then answers an unconfirmed pickup with `ObjectRemoveConfirm` and
  picks the item up only when the client sends the pickup again with its confirm flag set.
- A Room Area Hider hides furni by not sending them (`RoomFurniModule.AreaHide`): the client
  only takes the floor out of the area, and the area's tiles go -1 in the height map
  (`IsTileHiddenByArea`, refreshed by `RefreshAreaHiddenTiles`). Anything that sends a floor or
  wall item to the room asks `IsHidden` first, as placing and moving do, and a change to a hider
  or the Invisible Furni Controller is announced through `AnnounceHiddenItemsChangedAsync` (one
  ObjectRemoveMultiple / one Objects, as Habbo sends). The controller hides the invisible furni:
  hiders with "Make this furniture invisible" and the `RoomConfig.InvisibleFurniNames` kinds (the
  module keeps that flag as the clients were last told it, `RefreshInvisibleFurniAsync`).

## Teleporters
- A teleporter (`FurnitureTeleportLogic`, logic `teleport`) is half of a pair. The pair is made
  at purchase — one unit bought is two items, inserted, linked and committed in one transaction
  (`IFurnitureCustody.CreateTeleportPairsInInventoryAsync`) — and each half names the other in its
  `room_linker` section by **item id only**. Where the other half stands is looked up when it
  is used (`RoomFurniModule.GetRoomIdOfItemAsync`), because either half can be picked up and
  placed anywhere.
- The sequence is Habbo's, one `TeleportStates.STEP_DURATION` step at a time, in the three states
  the client draws (`TeleportStates`: closed, open, flashing): used from anywhere, it walks the
  player to the tile in front; opens; they step in; it shuts; it flashes; then the other half
  in this room flashes, opens and lets them walk out, or they are forwarded to the other half's
  room. With no usable other half it opens again and lets them back out. With the tile in front
  taken it cannot let them out: it lets go of them inside, and using it from there sends them on
  again without the door. The walk up, in and
  out, the hold and the forward are `FurnitureTransportLogic`'s, which the hoppers share; the
  teleporter says only what it does with a player inside (`OnInsideAsync`). Each step runs
  through one guard: a step that throws lets go of the player it held (logged by the room's
  timers) rather than leaving them unable to walk and the furni busy until it is picked up.
- Arriving from another room goes through `IRoomArrivalLogic`: the forward carries a
  `RoomEntryMethodType.Teleport` entry naming the far half, the avatar module starts the player
  inside it instead of at the door (a module asks the interface; it never names the furni), and
  the entry handlers let a teleport arrival past the door — doorbell and password, not bans or
  capacity (`IGrainFactory.PassesRoomDoorAsync`). A plugin's linked pair passes the door the
  same way when core finds it sending someone to its other half's room
  (`RoomEntrySnapshot.ThroughLinkedPair`), but it is no teleporter arrival: the arrival policies
  still place them and the entry method stays a plain one. The pending entry expires after
  `PlayerConfig.PendingRoomEntryTtlMs`, so a forward never followed cannot open a door later.
- The owner can pair two of their teleporters standing in one room with each other (build 116's
  relink dialog, `RelinkTeleportInteraction`): each then names the other. The half either was
  paired with before is **released** when it still names it back: its link is set to no item,
  so it leads nowhere and lets a player back out, rather than to a teleporter that no longer
  leads back. A former partner that no longer exists, or that was pointed elsewhere since, is
  left alone. Whoever owns the released half, it is released, wherever it is: its owner lost
  nothing they would not lose by the other half being picked up. Wired's
  `~teleport.target_id` is the other way to change a link and changes one half only; it takes
  what the dialog offers and nothing else, another half of the same kind standing in this room
  (`TryLinkToHalfHere`), because a link is what lets its users past the other room's door.
- **A released half is released by whoever holds its data, never by the relinking room for
  them.** Where it is kept is read from its row (`RoomFurniModule.FindOutsideRoomAsync`):
  - *In the same room*: the room clears its link there and then.
  - *In another room*: that room is told `IRoomGrain.InteractWithItemRemotelyAsync` with a
    `ReleaseTeleportLinkInteraction` naming the half that was paired anew, fire-and-forget
    (`LogAndForget`), because a room never waits on another room. That room loads its
    contents if they are not loaded (an unloaded room's grain comes up for the call and
    unloads again when left empty), its teleporter checks that it still names that half and
    lets go, and the change is saved with the room's other dirty furni. The interaction is
    honoured only from the hotel (`ActionOrigin.System`); no packet carries it.
  - *In an inventory*: its owner's inventory is told `IInventoryGrain.ReleaseTeleportLinkAsync`,
    fire-and-forget as well. The inventory checks the same thing, writes the row through the
    furniture custody (`SetExtraDataInInventoryAsync`, the row before the item, as a post-it
    pad's sheets are) and keeps the released item, so it is placed leading nowhere.
  - *Inside another furni* (a wired chest, a present: in no room and no inventory): nothing
    owns its data in a way that can release it, so the relink is still **refused** while a
    former partner is kept there.
- Who is in use decides differently near and far. The relink is refused while either of the two
  teleporters, or a half to release **in the same room**, holds someone, rather than break
  their trip. A half in another room is not asked first (that would be a room waiting on a
  room): the relink goes ahead, and that half lets go the moment it lets its player go
  (`FurnitureTransportLogic.Free`). The trip under way ends as it began, because a teleporter
  reads its link once, when it sends, and the forward names the arrival half itself.
- The far releases are tells: one that is lost (the silo stops between the relink and the
  call), or that arrives after the half was picked up or placed elsewhere, leaves that half
  naming a teleporter that no longer names it back, which then works one way until it is
  relinked. The same-room release has no such gap.
- `IRoomGrain.InteractWithItemRemotelyAsync` is the way one room has a furni of another do
  something: any `FurnitureInteraction`, run as the hotel's, with the target room loading
  itself first. It is told, never awaited, and it is not a grain method per furni type.
- One player at a time. While a teleporter holds someone, their own walk requests are refused
  (`IRoomAvatar.IsTeleporting`) without stopping the walk the teleporter has them on; every
  step re-checks the player is still where it left them and lets go the moment they are not
  (left, disconnected, moved by wired). Picking it up lets them go.

## Hoppers, gates and plates
- A hopper (`FurnitureHopperLogic`) is stepped into like a teleporter and sends the player to a
  random other room where a hopper of the same definition stands, arriving inside that one.
  Its kinds differ only in their requirement (`MeetsRequirement`) and the code they refuse
  with (`RefusalCode`): the HC Room Hopper (`vip_hopper`, a Habbo Club member,
  `CustomUserNotificationType.VipHopper`) and the Costume Hopper (`hween12_costume_hopper`, a
  player wearing a costume, `IRoomPlayer.WearsCostume`,
  `CostumeHopper`). A use without the requirement is answered with the code and nothing else.
  With it: open (1) as they step in, hop (2) while the room is looked for, shut once they have
  gone; at the other end hop, open, shut. That is what Arcturus Morningstar's hoppers send and
  what the HC hopper's asset draws (its door opens and shuts in 1, it shakes in 2).
- **A room never waits on a query that looks across rooms.** The hopper tells
  `IHopperDestinationGrain` and goes on. The grain reads the rooms a hopper of that definition
  stands in, the hotel's own furni or lent by the Builders Club, that are open to everyone, not
  hidden by the Builders Club and not banning the player, and asks the directory who is in
  them, one call per read (`GetRoomPopulationsAsync`). It tells the answer back as a
  `HopperDestinationInteraction` through `InteractWithItemRemotelyAsync`, naming the hopper's
  search; the hopper takes it from the hotel only, and only as the answer to the search under
  way (`TeleportForwardTimeoutMs`), so a late one for an earlier search is not taken for a
  later one. With no room, or no answer, it lets them back out.
- **A bounded read that samples has to be fair and has to finish.** The rooms are read
  `RoomConfig.HopperDestinationCandidates` at a time in id order from a random one, round past
  the last to the first, so each room is among the first read as often as any other; a window
  from a random place that stopped at the last read the rooms at either end a fraction as
  often. Full rooms are left out after the read, so reading goes on while every room read was
  full, until each has been read once; stopping after the first read said there was nowhere
  to go while rooms further on would have taken the player. The forward
  is `RoomEntryMethodType.RoomNetwork` naming the hopper they arrive in (`TeleportId`), which
  the avatar module places them in as it does a teleporter's far half. It does not pass the
  door: a room that was locked in between turns them away, and the hopper lets them out.
- **Never show a state the asset does not draw.** The client draws a state it has no animation
  for as animation 0 (`AnimatedFurnitureVisualization.getAnimationId`): the costume hopper,
  whose asset draws only idle and lit, would look idle while it hops. A logic whose sequence
  has more steps than its asset draws keeps the step (`FurnitureTransportLogic.Phase`) apart
  from the state shown (`DrawnState`), and decides by the step, never the state shown: the
  costume hopper is lit while it hops, yet nobody may walk onto it then.
- **The room's own code asks a furni what it does, never which class it is.** The map, placement,
  posture and pickup code holds no `is Furniture<Kind>Logic`: a furni answers a member every floor
  furni has, overriding the default where it differs (`CanStackItem`, `StandsOnFloorOnly`,
  `SetsTileHeight`, `ListensForTileClicks`, `KeepsLying`, beside `CanStack`/`CanWalk`/`CanSit`/
  `CanLay` on `IFurnitureFloorLogic`), or implements an interface for something only some furni
  do (`IRoomPassageLogic`, `IRoomBuildArea`, `IRoomGameFurni`). A system that owns a kind of
  furni (rollers, freeze, the game) still knows its own classes. The tiles knew the invisible
  click tile and the stacking helper by class, placement the roller, posture the breeding nest
  and pickup the variable box, so no other furni, a plugin's included, could do what they did.
  Wired's moves knew the game tiles by class, so a player's own move stacked one on a box that
  Habbo refused.
- **A furni that decides avatar by avatar who may step onto it implements `IRoomPassageLogic`**
  (the HC, costume and group gates). Its tile is open to every walk's plan; the avatar tick asks it at
  the step onto it, and a walk it refuses stops in front of it while the furni says why, when the
  client has a window for it (`TurnAwayAsync`).
  Planned around instead, a player with no other way through would get no path and no word
  why, and saying why is what the client's window is for. A diagonal step past its corner
  counts it as a blocked side for whoever it would turn away
  (`RoomMapModule.PassageRefusing`): a diagonal is refused only when both its side tiles are
  blocked, and the gate's tile is open to planning, so a non-member cut past a gate standing in
  a diagonal fence. Only walking is asked: wired, a roller or a teleport that puts an avatar
  down on it is not.
- The HC Gate (`vip_gate`, `FurnitureClubGateLogic`) admits a player who holds Habbo Club
  (`IRoomPlayer.HasHabboClubAt`, the room's clock); room rights do not count, and pets and bots
  never pass. It opens as a member steps in and shuts `GateStates.CLOSE_DELAY` after nobody
  stands in it. The close is set when they step in, not only when they step off: one who leaves
  the room from it (a disconnect, a kick) never steps off, and it stayed drawn open. The open
  state is never stored, and wired cannot change it. Nobody is
  offered a use, but the client sends a double-click anyway: a non-member is answered with
  `VipGate`, a member with nothing.
- The Costume Gate (`costume_gate`, `FurnitureCostumeGateLogic`) admits a player wearing a costume
  (`IRoomPlayer.WearsCostume`) and is the HC gate in everything else, so the two share a base,
  `FurniturePassageGateLogic`. It refuses in silence: the client's "No normals allowed!" window
  (`CostumeHopper`) speaks of the hopper. How all three gates open and shut is `SelfShuttingGate`,
  which each holds one of, since the group gate is group furni and has another base.
- The group gate (`gld_gate`, `FurnitureGuildGateLogic`) is group furni (slots, badge, colours and
  context menu as `guild_customized`) that admits the members of the group it was bought for
  (`IRoomPlayer.GuildMemberships`), whichever group they wear. Room rights, staff and the room's
  owner do not count, pets and bots never pass, and one of no group (bought while it was a plain
  gate) or of a deleted group admits nobody. It refuses in silence: the client's notice has codes
  for the hoppers, the HC gate and respect votes only.
- **What a walk asks is in the room already.** An admission is decided inside the avatar tick, so
  it reads what the avatar carries and never asks a grain. The groups a player is in are read once
  as they enter and told to the room by `PlayerGuildGrain` when the set changes (a join, a leave,
  a group created), with `LogAndForget`, since the room reads that grain on entry. Whether what
  they wear is a costume comes with the effect as they put it on (`SetPlayerEffectAsync`): the
  avatar keeps which effect that was and compares it with the one worn now, so an effect the hotel
  puts over it is none, and nothing has to be told when it comes off.
- A pressure, ring or arrow plate (`pressure_plate`, `FurniturePressurePlateLogic`) is down (1)
  while anybody stands on it, a user, a pet or a bot, and up (0) once nobody does. It goes down at
  the step on, or as it is placed or moved under somebody. A step off is told before the avatar is
  off the tile, so it looks who is left on the next timer run, and while it is held down it looks
  again every avatar tick, because leaving the room is no step off. That look only ever lets it
  up, so a state wired sets holds until the next step. The state is never stored.
- **Not everybody on a furni stepped onto it.** A pet put down by hand, and the pets and bots
  standing there as a room loads, send it no `OnWalkOnAsync` (a placed bot does). `OnInvokeAsync`
  comes for each of them at the next avatar tick, as it does whenever a tile with somebody on it
  changes, so a logic that minds who stands on it listens to that too and must do nothing when it
  hears it again. The plate stayed up under a pet that was there first.
- Whether a player in the room holds Habbo Club is `HasHabboClubAt(UtcNow)` everywhere (chat
  styles, `@is_hc`, the gate, the hopper), never the expiry compared by hand. Whether they wear a
  costume is `WearsCostume` in both furni that ask. Which effects are costumes is
  `EffectConfig.CostumeEffectIds`, the fifteen Habbo's texts call one.
- The hoppers' and gates' logics carry their classnames, so the gamedata import gives them to a new
  definition ahead of the gates' furnidata category (`gate`), the group gate's client logic
  (`furniture_guild_customized`) and the hoppers' (`furniture_random_teleport`, which names the
  Banzai teleporter's `random_teleport`). The plates share one logic, so `StockFurnitureLogics`
  names them. The furni library's fix gives them to the definitions a hotel had, and the import
  maps Morningstar's `club_gate`, `club_hopper`, `costume_hopper`, `guild_gate` and
  `pressureplate` (its `pressureplate_group`, down
  only while every tile is taken, has no logic here). Morningstar has no costume gate: one it
  brings is plain furniture, which `StockFurnitureLogics` knows by its classname.

## Totems and vote counters
- A totem is three furni stacked on one tile, and what each does depends on those under it
  (`FurnitureTotemPieceLogic.Under`, the nearest lower one of a kind). Their states are the
  client's (`TotemStates`): the legs (`totem_leg`) are animal times four plus colour; the head
  (`totem_head`) is one of the same animals, 0 to 2 by itself and from 3 on in the colour of the
  legs under it; the planet (`totem_planet`) is the moon, the sun or the earth. The Jungle Totem
  (`lt_r26_totem1` to `3`: base, body, head) is the same three pieces.
- The head's colour is not its own: a use or a wired toggle turns it into the next animal, and it
  takes its colour again whenever the legs under it change, move, are placed or leave, and when it
  is placed or moved itself. A roller carries the stack as one and tells no logic.
- The combinations that give an avatar effect are in the planet's `customparams`, as Habbo's furni
  data has them: `(2,5,2=23)` is legs in state 2, head in 5, planet in 2, for effect 23. Its
  owner's use then leaves the planet as it is, gives them one copy of the effect and puts it on;
  with the effect running, it only puts it on again. Anyone else's use, and any use in another
  combination, steps the planet on. That the effect is the owner's, lasts as any copy does and is
  given again once it has run out is Arcturus Morningstar's, not seen on Habbo.
- The Vote Counter (`vote_count_add`, `FurnitureVoteCounterLogic`, the client's
  `furniture_vote_counter`) shows a state (closed 0, counting 1) and a total (`IVoteStuffData`).
  Opening it starts from zero; while it is open the first number sign (0 to 10) each user and bot
  holds up is added (`RoomAvatarModule.SetAvatarSignAsync`, the one way an avatar holds one up).
  Who has voted is kept by player or bot id, not by avatar, so coming back in gives no second
  vote, and only in memory. One vote a person and the start from zero are Morningstar's, not seen
  on Habbo; Morningstar counts no bots.
- `Altitude` has no order of its own: sorting by `x.Z` compiles and throws as soon as there are two
  to compare. Sort by `x.Z.Value`.

## Temporary furni
- A temporary furni is a floor item the room makes from a definition alone
  (`RoomFurniModule.PlaceTemporaryFloorItemAsync`): on the map, in the furni list players are
  sent, open to wired, and nowhere else. It has no row, no inventory and no persistence, and it
  is gone when the room unloads. `wf_act_place_furni` makes them from its saved snapshot of
  the picked furni (`WiredFurniSnapshotEntry.DefinitionId`), `wf_act_remove_furni` takes them
  away and touches nothing else.
- Its id is the lowest free one in the client's temporary band (`FurniIdBands.TemporaryMin` to
  `TemporaryMax`, handed out by `RoomFurniModule.NextTemporaryItemId`), and
  `IRoomItem.IsTemporary` is just that range. The band lies above every row id, and the client
  reads it to draw the info stand as temporary furni. Whoever may handle furni in the room
  moves, uses and picks one up as any other (official client capture, WIN63-202610131318);
  picked up, it is simply gone.
- Whatever writes items somewhere asks `IsTemporary` first: the dirty-item hook is not set
  (`RoomObjectModule.AttatchObjectAsync`), a pickup removes it and hands it to no inventory, and
  `ReturnItemsToOwnersAsync` lets them go the same way. A new path that persists or returns room
  items needs the same check.
- **What uses itself up for something to keep refuses a furni that isn't owned outright**: a use
  through `IsOwnedOutrightBy`, anything else through `IsBorrowedOrTemporary`. Every copy of one
  monsterplant seed grew a plant, and a copied breeding nest gave a baby. Add such a logic to
  `WiredActionPlaceFurni.CanBeCopied`'s list too, which both the save and the run ask.
- They cost nobody anything, so the room caps them (`RoomConfig.TemporaryFurniMax`); a stack on
  a repeater would otherwise fill the room. Reaching the cap or a blocked tile is not an error.
- A removed one's id is handed to the next, and the ids start again at the band's first each
  time the room loads, so anything keyed by furni id that outlives the furni must let go when one
  leaves: the wired system drops the stored variable values of a furni that is picked up
  (`ForgetFurniValues`), or the next furni to get that id would inherit them.
- A new item has no logic until it is attached, and a check that type-tests `Logic` before
  then silently answers "not mine": the wired and variable-fx placement caps tested it and so
  refused nothing for as long as they existed. `PlaceFloorItemAsync` calls
  `RoomObjectModule.EnsureLogic` before it checks the spot, not only before the limits: asked
  before, the roller did not know a roller from the inventory and let it onto itself. A check that
  can still see an item without one (its definition names no logic) falls back to the definition
  (`item.Logic is { } logic ? logic.CanWalk() : item.Definition.CanWalk`).
- **Placement is checked in the entry point, never at its callers.**
  `RoomFurniModule.PlaceFloorItemAsync` / `PlaceWallItemAsync` own the spot (`CanPlaceFloorItem`,
  one occupancy rule for new and moved items) and the limits. The limits used to be asked by two
  of four placement paths, so a Builders Club wired box skipped the cap. The one exception is the
  way a player asks the furni to face: `RoomActionModule` (inventory placement, move) and the
  Builders Club placement apply `FurnitureDefinitionSnapshot.FacingWhenPlaced` /
  `FacingAfterMove` themselves, because crackable rewards, present contents and temporary furni
  place through the same entry point at ways of their own, and Habbo's rule is for a player's
  request.
- **A placement the custody refuses is taken back.** `WritePlacementAsync` answers false when the
  player's inventory no longer holds the item: a trade committed between the inventory's answer and
  the room's write. The room logged that and kept the item, so its first owner could redeem there
  what its new owner held. Every caller removes it, and a use of an item with no row in the room
  throws (`WriteUseAsync`), so nothing is granted for it. A write that failed is not a refusal: it
  stays queued.
- **`RemoveItem` destroys a post-it or a photo, nothing else**: the client sends it from those two
  widgets alone. It took any wall item, so a room's owner could destroy a guest's.
- **A bounds question returns false; it does not throw.** `RoomMapModule.GetTileIdForSize` /
  `TryGetTileIds` answer by coordinate. It used to throw while its callers checked for `false`,
  and the wired movers guarded it three ways (a pre-check, a `try`, nothing).
- **"None" and a real id never share a value.** A tile with no top item said `-1`, and temporary
  furni ids counted down from `-1` then, so every empty tile named the first temporary furni. Use
  `RoomMapModule.NO_ITEM` (0) or a nullable.
- **Footprint maths is `FloorFootprint`** (`Turbo.Primitives/Rooms`): rotation swap, tiles,
  distance, adjacency. Two copies of the adjacency test forgot the east/west swap.

## Avatar effects
- A player's effects are `player_effects` rows, one per effect id, owned by `PlayerEffectGrain`
  (`IPlayerEffectGrain`). Write-through. Give effects through `GiveEffectAsync` and ask first with
  `CheckGiveEffectsAsync` when something is charged for them; never write the table from anywhere
  else. The full rules, setup and the list of what is not built are in
  [Avatar effects](../avatar-effects.md).
- A running copy ends at an absolute `expires_at` (UTC, read through `TimeProvider`), never at a
  remaining time. The expiry timer only tells the player; every call also looks for ended copies.
- The room's avatar is the record of what is worn. The grain tells the presence which effect to
  wear and **every effect the player owns**; the room acts only where the avatar is bare or wears
  one of those, so an effect the hotel applied (riding, a game team, a freeze) is never
  overwritten. When one effect expires, pass only that id to take off.
- Ids the hotel applies itself (`EffectConfig.ReservedEffectIds`: game teams, a rider, freeze ids)
  can never be given as an inventory effect: the room cannot tell the two sources apart. Sums
  against the caps are made in a wide type, since a client names a purchase's quantity.
- The client reads `secondsLeftIfActive` of exactly `-1` as "not running" and zero is never sent
  for a running copy; `duration` is a divisor and is never zero.
- **A furni that puts an effect on is one of six logics, by its class in Habbo's furni data**, and
  the effect is the first of its definition's custom params (`AvatarEffectFurni`): `effect_area`
  (on while stood on), `effect_area_directional` (the same, and it turns who steps onto it the way
  it faces, `TurnsAvatarTo`), `effect_tile` (kept after), `effect_trap`, `effect_provider` (used from
  beside it) and `effect_box`. What the custom params say wins over the class: the clown car is a
  tile in the data, but it gives a time to hold as the traps do, and a capture showed it works as
  one. A new one is a line in `StockFurnitureLogics`.
- **An avatar keeps one effect under the one it wears.** What put the worn one on is
  `IRoomAvatar.EffectSource`. Only a `Kept` one (the player's own, an effect tile's, a game team's)
  is remembered in `KeptEffectId`; a trap, a freeze and a teleport put that one back when they end
  (`PutKeptEffectBackAsync`), never what they found on the avatar. Each used to remember what it
  found, so a teleport out of a trap or a freeze in a pool could bring back an effect that was over.
  An area does not put it back: who steps off a cross trainer wears nothing (2026-12-24).
- **A trap holds with `HeldUntilMs`, not with the freeze.** `SetFrozen` is wired's and the Freeze
  game's: a thaw frees nobody from a trap, a trap thaws nobody, and `@is_frozen` does not count it.
  Hold and effect end on the avatar's own clock (`EffectEndsAtMs`), since picking the trap up frees
  nobody early. A wired teleport's landing ends the hold and leaves the effect.
- **An effect tile and an effect area are pressure plates** (`FurniturePressurePlateLogic`): at 1
  while stood on whatever states their data lists, usage 0. An area answers as the step begins, to
  users and bots; a tile gives its effect one cycle after a walk ends on it, so not to who walks
  across, and a pet presses it without getting the effect. A trap catches users only. Water keeps
  its state, which is its shore (`ShowsPressed`).
- **A step from one tile of a furni to another of its tiles is `OnStepAcrossAsync`**, neither a walk
  off nor a walk on: a trap catches again on it, wired's Walks On stays quiet.
- A catalog effect product keeps its effect id in the product's extra parameter
  (`EffectProducts`); the snapshot puts it where the client reads a sprite id. A purchase is
  validated before the buyer is charged.
- An effect's number is its row's (`avatar_effects`), and "an effect the hotel has" is a row whose
  library has a file. Ask `IAvatarEffectProvider.Has` (in a room, `RoomGrain.AvatarEffects`), or
  `IGivableEffects.CanGive` for one a player may own; never compare an id with a highest number.
  A wired box that takes an effect checks it with `WiredEffectParamRule`.
- **A logic that reads an effect from its definition's `customparams` is listed in
  `EffectCustomParams`** (`Turbo.Primitives/Furniture`), with where in the params the number is.
  Habbo's furni data names Habbo's number, and an import writes the hotel's there for each of
  Habbo's effects that has another number here (`docs/gamedata.md`, *Effect and pet numbers*).
  The effect tile and the totem planet were missed at first, because the list was made from the
  logics someone remembered: grep `CustomParams` under `Turbo.Rooms/Object/Logic` for readers
  when you add or change one. The classname also needs its line in `StockFurnitureLogics`, which
  is what the import goes by.

## Pets and bots
- A pet or bot is a row (`pets`, `bots`) that is either in its owner's inventory
  (`room_id` null) or standing in a room. The hand-over is a grain call that moves the row
  first (`IInventoryGrain.TryCheckOut*Async` / `Return*Async`), so a crash in between leaves
  it where the database says it is. Rooms load theirs through `IRoomNpcProvider` and write
  stats back through `IRoomPersistenceGrain.EnqueueDirty*Async`; never update those rows from
  anywhere else.
- In a room they are avatars (`IRoomPet`, `IRoomBot`); behaviour over time lives in
  `RoomPetTickSystem` / `RoomBotTickSystem`, actions in `RoomPetModule` / `RoomBotModule`. Pet
  commands arrive as chat
  ("&lt;name&gt; &lt;word&gt;") and are matched against `PetConfig.CommandWords`, which must agree
  with the hotel's `pet.command.<id>` texts.
- Pet-related furniture is a `[RoomObjectLogic]` like any other: `pet_food`, `pet_drink`,
  `pet_toy`, `pet_nest` (`IPetSupplyLogic`), `pet_breeding_nest`, `pet_package`, `pet_saddle`,
  `pet_revive`, `pet_rebreed`, `pet_fertilizer`, `pet_dye`, `pet_custom_part`, `monsterplant_seed`.
  The stock Habbo names are mapped to these by `StockFurnitureLogics`, which the imports and
  the furni library's fix read; map new ones there rather than editing rows by hand. A product used on a pet is a
  `UseWithPetInteraction` on the item; what an item applies (package contents, a hair part) is
  a JSON section read with `FurnitureExtraDataSections.Read` from the item's extra data, with
  the definition's extra data as the per-type default.
- A pet product can also be used straight from the inventory: Flash's use button sends
  `CustomizePetWithFurni` with the item's inventory ref, a floor item's id negated, so a
  negative id goes to `IRoomGrain.UsePetProductFromInventoryAsync`. The room gives the item its
  logic without placing it (`RoomObjectModule.EnsureLogic`) and asks the same
  `FurniturePetProductLogic.TryGetPetToTake` / `TryApplyAsync` as the room's own flow; it
  consumes the item from the inventory before applying it and gives it back when the product
  then has no effect. Only the room flow checks `IsOwnedOutrightBy`; the inventory flow refuses
  rented items (`FurnitureItemSnapshot.IsRented`) instead.
- A pet using something faces it and stays until it is done. Arriving beside an item it
  cannot stand on, it turns to the item's tile next to it (`RoomPetModule.TurnToItem`, through
  `FloorFootprint.NearestTileTo`); standing on one it can (a walkable ball, bowl or food), it
  faces the furni's way, as on a seat, bed or nest; fed from a hand, it turns to the player
  (`TurnTo`). Every serving then holds the pet's next decision until its action ends
  (`StayUntilActionEnds`, in `FurniturePetSupplyLogic` for all its kinds). Only the drink held
  it, so a cat playing beside its ball looked round mid-play; the turn faced the item's anchor,
  a diagonal from beside the far end of a long trough; and a pet on a walkable ball kept the
  way it walked on.
- A command that names a supply sends the pet to one, as the free pet goes on its own: nest,
  drink and play (`WalkToSupplyAsync`). Play with no toy in the room plays where the pet
  stands; it did so beside a ball too, looking wherever it had looked.
- A drink and food keep different counts. A drink shows what is left, its highest state full,
  goes down a level a drink, stays in the room empty and is full again after
  `PetConfig.SupplyRefillMs` (official captures). Food is never refilled: it comes at state 0,
  full, goes up a level a meal, and at its last state it is finished, stays in the room and is
  eaten from no more (inferred, as `FurniturePetFoodLogic` says why). It had the drink's count
  and refill, so a fresh food jumped to its last state and pets came back to food they had
  eaten up.
- A pet on a seat or bed faces the furni's way, as a player there does. Every sit and lie of a
  pet goes through `RoomPetModule.SitDown` / `LieDown`, which take the furni's rotation and the
  pet's height on it (`PetSeatHeight` on a seat, the bed's own on a bed), and every turn of a pet
  through `TurnTo`, which a seat or bed refuses (`IsHeldByFurni`). A seat turned under a sitting
  pet turns it too, because the tile's invoke sits it again. Arriving was the only sit that
  faced the seat: looking round, following, the lead-in to a drink and the sit and lie commands
  each turned or sat a seated pet its own way.
- A pet's name changes where the pet is: the room renames one standing in it
  (`RoomPetModule.RenamePetAsync`, the owner only, never a dead monsterplant waiting to be
  revived) and writes the row at once (`PersistNowAsync`), because the client reads its pets tab
  again on the answer and that list reads a placed pet's row; the inventory renames one it holds.
  The Users packet is the only carrier of a name, so the room sees the pet leave and arrive
  (`ShowUnderNameAsync`, shared with the staff edit).
- Wire shapes (pet figure struct, `PetInfo` field order, bot skill ids, chatter string) come
  from the client (habbo-js) and are recorded on the enums and helpers under
  `Turbo.Primitives/Pets` and `Turbo.Primitives/Bots`; verify against the client before changing.

## Room runtime

- **A furni is in the room all the way or not at all.** `RoomObjectModule.AttatchObjectAsync` gives
  it its logic before it joins and takes it out again when anything fails on the way in, and the
  room's load logs a furni that fails and goes on without it. One that threw used to stay half in:
  the room never finished loading, and each later try stopped at the first furni the try before
  had added. A load that is cut short is taken up where it stopped. A furni left out keeps its row,
  so its id is still taken (`RoomLiveState.LeftOutItemIds`).
- **So is an avatar**, a player walking in or a pet or bot the room loads
  (`RoomObjectModule.AttachAvatarAsync`). Pets and bots load through
  `RoomPetModule.StandLoadedAsync`, which logs one that fails and goes on without it, and each load
  skips those already here. One that failed used to stop every entry, and each try added the ones
  before it once more. What is sent about an avatar that is in already (a bot's dance) is not waited
  on there: a send that failed counted as a load that did.
- **Detaching is not leaving.** A furni's logic detaches when the furni is picked up, when its
  plugin reloads and when it fails to come in; only the first takes it out of the room for good. What
  is stored for a furni is deleted in `OnPickupAsync` or on `RoomItemPickupEvent`, never on detach:
  wired deleted a borrowed furni's stored values on detach, so a plugin reload lost them.
- **Only furni have a logic.** An avatar has none: what users, pets and bots do is in the room's
  modules and tick systems, and a furni's `OnWalkOnAsync`, `OnWalkOffAsync` and `OnInvokeAsync` are
  handed the avatar itself (`IRoomAvatar`). The furni interfaces are not generic; a base class
  takes one type parameter, its context, logic or object
  (`FurnitureLogic<IRoomFloorItemContext>`). `ActionContext.CreateForAvatar` says who is behind what
  an avatar does: the player, or nobody for a pet or a bot. In a hook, `ctx` is the furni's own
  context and not the one who walks, and code that mixes them up compiles.
- **"Every furni that is a X" is `FurniModule.LogicsOf<X>()`**, not a walk through `Items` that
  type-tests each one's `Logic`. X is a logic class, a base class, or an interface for something
  furni can do (`IRoomGameFurni`); such an interface extends `IFurnitureLogic`, so whoever asks can
  reach the item through `Context`. The room keeps the answer up to date as furni come, go and change
  logic, so it is safe to ask in a tick and to walk while furni come and go. The furni are in the order
  they came into the room, which a reload of the room changes: sort by id where the first one must
  stay the first. Walk `Items` only for something every furni has (its owner, its definition, its
  place). An item in the room is only given another logic through `RoomItemIndex.SetLogic`, never
  `item.SetLogic`.
- **A room grain that is up is not a room that is read.** `OnActivateAsync` hydrates the room's
  row and lists it in the directory; only an entry (`EnsureRoomActiveAsync`) reads its map, furni,
  pets and bots. A call from outside the room (another room, a service, the Web API) reads what
  it touches first, as `InvokeFurniLogicAsync`, `SharedVariableBoxesAsync` and the Web API's
  `EnsureWebApiRoomReadAsync` do; and a variable box read that way is a variable only from the
  next wired tick, so a call that asks for variables registers the boxes itself
  (`ProcessVariableBoxesAsync`). The Web API looked for its add-on among furni the room had not
  read and answered `wired.variables.api_disabled` for every room nobody was in.
- **What a call into the room or its tick sends to the room goes out when it ends**
  (`RoomGrain.PublishToRoomAsync`), the sends to everyone joined into one stream item in the
  order they were made: each stream item is a call to every player's presence, and a busy tick
  made a dozen. A send to all but some players is an item of its own, and a send that releases
  a hold ends its item, so the room's packets, and a player's held behind them, keep their order.
  Outside a call or the tick (activation, a test calling the grain) a send goes out at once. So
  `await SendComposerToRoomAsync` inside a call no longer means the room stream has it: code that
  names the room's last publish mid-call, as a watch view does (`TakeSharedWatchView`), calls
  `FlushRoomPublishes` first, or the view would show what the waiting sends are about without
  counting them and the watcher would get them twice.
- **Automatic human chat look-at keeps the body fixed and uses only its forward direction
  or either adjacent octant.** Ignore speakers outside that range and on the same tile.
  AS3's avatar renderer accepts the server's head direction; apply this rule in the chat
  system, not as a global clamp that changes explicit direction updates or pet behavior.
- **A change the client draws before it asks is answered with the avatar's update, whatever
  came of it.** Build 116's drag to turn shows the avatar turned before it sends `TurnTo`; a
  refusal that changed nothing and sent nothing left the drawing turned for good, so
  `TurnToAsync` marks the avatar dirty on every outcome but a walk, which sends its own updates.
- **Reading an avatar is not telling the room of it.** `IRoomAvatar.GetSnapshot()` changes
  nothing; `TakeUpdate()` is for a `UserUpdate` that goes to everyone in the room, and only it
  clears `IsDirty`, which is what the avatar tick sends by. A `Users` is no such update: it has
  no status and no head direction, so the tick still follows it with one. The snapshot's getter
  used to clear the flag, so an entry between two ticks took everybody's changes with it, and
  someone who sat down just then stood for everyone already there; so did a sitting bot that was
  renamed. An avatar keeps no copy of its snapshot either: it did, and what the room hears in a
  packet of its own (sleep, a look, a name, a worn group) marks nothing dirty, so whoever walked
  in was shown a sleeper awake and the look of before.
- **A sit on a seat passes `canStandUp: false`.** The sit status's last token is the client's
  `canStandUp` (`sit 0.55 1` on the floor, `sit 0.55 0` on a seat): it shows the own avatar
  menu's Stand button and lets build 116 drag a floor sitter round. Turbo wrote the height
  alone, which left every floor sitter without a Stand button.
- **A posture change and a sleep change are reported where they happen, and only when they
  happen.** Code that sits, lays or stands a player or a bot reads the posture before
  (`RoomAvatarModule.PostureOf`) and reports it after (`PublishPostureChanged`), as the buttons,
  `RoomMapModule.InvokeAvatarAsync` and the first step of a walk do; code that puts one to sleep
  or wakes them calls `PublishIdleChanged`. Wired's User Performs Action hears both. It fired
  Sit and Stand from the buttons alone, on every press, and never Lay or Awake: sitting on a
  chair, getting out of a bed and waking up were each done in a place that told no one.
- **Where people come in is `RoomMapModule.EntryX` / `EntryY`, never the model's `DoorX` /
  `DoorY`.** It is the model's door, or the open tile nearest it when a model row puts its door
  off the map or on a hole. The spawn, the entry tile and camera the client is told
  (`RoomMapSnapshot.DoorX`), leaving on the door tile, the floor plan rebuild, the pets' search
  for a free tile and the wired place-furni refusal all read it; only the floor plan save reads
  the model's own door, to keep it. The spawn read the raw door and put players on a hole, or on
  0,0 for a door off the map, and each of the other five would have disagreed with it.
- **A place a room frees goes to its line, from the one funnel every way out goes through.**
  `RoomAvatarModule.RemoveAvatarFromPlayerAsync` ends with `RoomQueueModule.AdmitAsync`, so
  leaving, the door tile, a kick, a ban, a wired kick and a session ending all hand the place on;
  a held place running out or given back, and a raised visitor limit, call it too. Anything that
  empties a room on purpose (`RemoveEveryoneAndUnloadAsync`, deletion) sends the line away
  *first* (`SendEveryoneAway`), or the avatars it removes would give their places to the line it
  is about to close. A held place counts as taken in every full check
  (`RoomQueueModule.IsFull`), and a spectator in none: they are no visitor. A reload of a full
  room is a leave and an entry of one avatar, so the place is held for the reloader first
  (`IRoomGrain.HoldPlaceForReentryAsync`, from `RoomService`), or the leave hands it to the line
  and the re-entry, which no capacity check stops, puts the room one over.
- **Rejected room entry does not load room contents.** Activation hydrates the metadata, rights
  and bans needed for the access decision. Load map, furniture and NPC state only after an
  allowed decision, before clearing the player's current room; recheck access after loading
  because bans, capacity or deletion may have changed while it awaited. Doorbell approval
  ensures contents are ready before marking the pending entry approved.
