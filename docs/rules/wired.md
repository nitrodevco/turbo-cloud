# Wired Rules

- [Wired chests](#wired-chests)
- [Wired](#wired)
- [Variable fx](#variable-fx)
- [System boundaries: wired is a user of the room, not a part of it](#system-boundaries-wired-is-a-user-of-the-room-not-a-part-of-it)

Rules for wired boxes, wired chests, variable fx, and the boundary between wired and the rest of
the room. A plugin's box is hosted by core's own kinds, so these hold for it too
([Wired](../plugin-wired.md) is the plugin author's page).

## Wired chests
- A chest's contents are `IWiredChestGrain`'s (keyed by the chest's item id), not the room's.
  The furni it holds are ordinary `furniture` rows with `chest_item_id` set, owned by the
  chest's owner and in no room, so they keep their id, serial and extra data. Every query that
  lists an inventory excludes them (`ChestItemEntityId == null`); a new one must too, or a
  stored furni shows up in its owner's inventory as well as in the chest.
- Every move commits the rows, the credits (`wired_chests`) and its log entry
  (`wired_chest_transactions`) in one database transaction. A deposit takes rows the depositor
  holds in no room and no chest and then tells their inventory to let go
  (`ReleaseFurnitureAsync`, memory only, like a placement); a withdrawal re-owns rows and tells
  the receiver's inventory (`ReceiveFurnitureAsync`). Credits leave through the wallet's
  referenced credit (`wiredchest:<transaction id>`), and a refused credit puts them back.
- **Once a chest move is committed, nothing after it may throw or be cancelled.** The credit
  to the receiver is tried once more under the same reference when it throws, and counts as
  refused when it throws again, so the credits go back (`PayOutAsync`); the tells to the
  inventory and the viewers are logged when they fail (`TellAfterCommitAsync`); all of them
  take `CancellationToken.None`. Before, a wallet call that threw left the credits out of the
  chest with nobody paid. The room reaches the grain only through
  `FurnitureWiredChestLogic.MoveAsync`, which turns a call that throws into a failed move and
  reads the count again, so `Summary` never keeps what the chest held before.
- The calls go one way: the room awaits the chest grain; the chest grain awaits inventories
  and wallets, never a room. The player's trade window is `IWiredTradeGrain` (keyed by player);
  the room and the chest grain only tell it, and it awaits the chests, where it sets the
  reward aside, and the room, which carries the deposit out (`DepositIntoWiredChestAsync`).
- **What an open contract trade gives is set aside in the chest** (`IWiredChestGrain.HoldAsync`,
  one hold per player, memory only, released however the trade ends). Whatever wired hands out
  passes over it: count with `RoomWiredTransactionSystem.FreeContentsAsync`, never with
  `Summary`, which is what the chest holds and what the variables and conditions read. The
  trade's own withdrawal says `FromHold`. Whoever takes held furni all the same (the owner)
  cancels the trade. Without the hold a give emptied the chest under a trade the player had
  already accepted.
- **Only the chest's owner and the room's owner lock a chest, and only its owner unlocks it**
  (`wiredchests.lock_info.rule_6`, and the window enables the checkbox for those two). The
  right to modify wired lets a player use an unlocked wired chest, not lock it: the lock had
  been open to them because it reused the check for using the chest.
- **What a chest shows goes with its state.** `SetStateAsync` writes `visuals` with the state it
  sets, so the window, a wired toggle and the appearance setting all send the one update Habbo
  sends. Read what it shows through `ShownItems`, never `Summary.Preview`: the preview is there
  while the chest is closed, and a scan of "previewed items only" had counted it. The state is
  all a chest announces as changed (`OnStateChangedAsync`): its contents, lock and settings are
  stuff data too, and "Furni State Is Changed" had fired on every deposit.
- The settings (lock, capacity, name, appearance, notifications) are the chest furni's map
  stuff data under the client's keys (`WiredChestData`), and the logic
  (`FurnitureWiredChestLogic`) decides who may do what. It mirrors the grain's counts into
  `Summary`, which conditions read without awaiting. Capacities and upgrade prices are
  `WiredChestConfig`, shipped as the client's own config defaults; change both together.
- What a chest tells its owner goes through `RoomWiredChestSystem.TellOwner`, which nobody waits
  for. The room's chests share one queue that sends the notices one at a time: for an owner who is
  offline a notice is a database write, two of them at once can be kept in either order (a give
  that empties a chest says "empty", then "wired"), and each trims the same older rows. The queue
  is bounded (`WiredChestConfig.MaxPendingNotices`), and an unloading room finishes it. The room
  tick had waited for every one of these writes. `LogAndForget` alone is for a call whose order
  does not matter, or that goes to an active grain.
- Credits given by the give-currency box or a reward contract wait under its earnings category
  until the player claims them (`IIncomeRewardService.DepositQuietlyAsync`: the reward window tells
  them, so no earnings notice does); a trade's go to the wallet.
- A contract's payment goes into a full chest, whatever its kind, and the overflow to the chest's
  owner (`FurnitureWiredChestLogic.OverflowToOwnerAsync`): what holds for one kind of chest holds
  for the other, and the credit chest had been left out of three of these rules.
- A contract (`wired_contract_payment` / `_trade` / `_reward`) is its furni's extra data
  (`WiredContractData`), checked against the editor's limits when saved. Initiate Transaction starts
  it only with a usable chest of each kind it uses, in any option and on either side
  (`WiredContractOffers.ChestKinds`), and pays
  a reward out at once (`RoomWiredTransactionSystem.RewardAsync`); a payment or trade opens the
  player's `IWiredTradeGrain`, which holds the offer to the contract (`WiredContractOffers`,
  Habbo's counting: options add up in their order, and an offer that is not used up does not do)
  and, on confirm, has the room take the whole offer into the chests and pay the reward out of them
  (`IRoomGrain.CompleteWiredContractTradeAsync`). The room checks the chests can cover the reward
  before it takes the payment. The payment goes in chest by chest and the reward comes out node by
  node, each its own transaction, so a step can still fail after the payment went in: whatever was
  paid is then given back (`ReturnPaymentAsync`: the newest furni of the chest, or the credits to
  the purse), and a part of the reward already handed over stays with the player. A new step that
  can fail after the payment goes inside that same return. Every end, good or bad, is a
  `WiredTransactionCompletedEvent` / `WiredTransactionFailedEvent` for the triggers.
- Cancel Transaction only marks the trade; it ends after `WiredChestConfig.CancelGraceMs`, so
  an Initiate Transaction on the same stack replaces it without the window closing, which is
  what the box's usage text promises. The grace is as long as a stack takes, and a marked trade
  takes no confirm. A second Initiate or a deposit while a trade is open is refused as "already
  trading", so a trade must end when its player leaves the room
  (`RoomWiredTransactionSystem.PlayerLeft`). The trade grain reports where it is to the room for a
  deposit as for a contract (`SetProgress`), and that report is what the room knows of an open
  trade: the deposits had a second list of their own.
- A transaction that failed goes through `RoomWiredTransactionSystem.FailAsync`, which tells the
  player and fires Transaction Failed. A give or a withdrawal is no transaction: it calls
  `TellFailure`. Both count the room's error and write its log line for the reasons the chests are
  to blame for, so do not call `ReportMisconfigured` with them; it is for a box that tells nobody.
- **Every monitor error goes through `RoomWiredMonitorSystem.RecordError`**, which counts, logs and shows
  one per `WiredConfig.ErrorNoticeCooldownMs` for each kind. Only the execution cap had waited; the
  others counted every time, where Habbo counted the one its bubble showed.
- A custom contract addon puts itself on the policy (`IWiredPolicy.CustomContract`); the
  Initiate box builds the contract from it at run time, and the transaction is then the box's,
  which is what the triggers select.

## Wired
- Every wired box is a `[RoomObjectLogic("wf_...")]` under `Turbo.Rooms/Object/Logic/Furniture/Floor/Wired/`
  deriving from the base of its kind (`FurnitureWiredTriggerLogic`, `...ConditionLogic`,
  `...SelectorLogic`, `...AddonLogic`, `...ActionLogic`, `...VariableLogic`). The boxes on one
  tile form a stack that `RoomWiredSystem` runs: trigger → selectors (filter and invert are
  applied there) → addons mutate the `WiredPolicy` → conditions → the actions the outcome picks.
  Actions whose `IsNegative` is set (the `wf_act_neg_*` boxes) run when the conditions fail.
- A plugin's box is not one of these: it derives from a contract (`Turbo.Contracts.Wired`) and is
  hosted by `Object/Logic/Plugins/PluginWired*Logic`, core's own kinds that read its declaration
  (`FurnitureWiredLogic.Plugins.cs`), so every rule here holds for it too. A rule added to a base
  class reaches plugin boxes by itself; one added per box needs a contract member
  (`docs/plugin-wired.md`).
- **A box does what Habbo's box does, and nothing more.** Its options, their ranges and text
  limits, its sources and what it fires on or acts on are Habbo's: the official client's editor
  (habbo-js `roomevents/wired_setup`) and the server's editor reply
  (`WiredOfficialEditorContractTests`, [Wired Triggers](../wired-triggers.md),
  [Wired Effects](../wired-effects.md), [Wired Conditions](../wired-conditions.md),
  [Wired Add-ons](../wired-addons.md), [Wired Selectors](../wired-selectors.md),
  [Wired Variables](../wired-variables.md), and build 140's in
  [Wired of Client Build 140](../wired-build-140.md); the furni that are not boxes in
  [Wired Furni](../wired-furni.md)). No option of our
  own, not even to keep what another emulator's box could do: an imported room gets what
  Habbo's box can hold, and the importer reports the rest as lost (`WiredSettings`). User
  Enters Room kept a user name for Morningstar rooms, which Habbo's editor has no field to show
  or clear, so the box turned people away for a reason nobody in the room could see. Where a
  box here still differs from Habbo's, the page of its kind lists it. A save may
  hold what Habbo's server takes, which can be more than its editor writes: before narrowing a
  rule to the editor's values, look for a save of that box in the lab replay
  (`official-wired-lab-replay.json`). Change Variable's operand high word was narrowed to the
  editor's 0 or -1, and the replay showed Habbo taking 1 and 2147483647.
- Int params follow the official client's editor exactly; declare them with
  `GetIntParamRules()` and read them with `GetIntParamOrDefault`, as the type the rule declares: a
  `WiredEnumParamRule<T>` param is read as `T` (fallback `T.Member`), a bool rule as `bool`.
  Reading an enum param as `int` and casting throws inside the accessor, and the fallback
  hides it: `GetTargetType` did that, so every box with a variable target ignored the target
  it was saved with and logged an exception on each run. A mismatch is now logged as an error
  naming the box class; treat that line as a bug in the box, not as bad data. A variable
  target is read through `GetTargetType(variable, index)`, not by hand.
  All three cases found were in shared helpers that take the index as an argument, where the
  rule is out of sight: `GetTargetType`, `TryResolveOperand` (its value-or-variable switch
  always read as "value", so an operand variable never worked) and `RequiresAll` (the "all
  must match" switch always read as off). A helper that reads a param says in its summary
  which rule the box must declare there, and a new one is checked against every caller's
  `GetIntParamRules()`. Two-int longs (`pushIntAsLong`) are read whole with `GetLongParam`
  (`ToLong` for a save's ints), the "value or another variable" operand block with
  `TryResolveOperand`. Reading the low word alone matched every editor save and no hand-made
  one: Habbo reads the high word too (lab replay wlab8/0). A variable made without a value
  holds -1 once given (`FurnitureWiredVariableLogic.Given`), whichever path gives it.
  Two-slot boxes (move furni to, furni to furni, send signal) read each slot with
  `WiredSlotSelection.ForSlot`; the second slot is `StuffIds2`.
- Conditions override `EvaluateCore` and state the positive rule only; the base applies the
  `wf_cnd_not_*` negation and the client invert switch.
- `IWiredContext.GetSelection(box)` is the only way a box resolves its inputs. It is synchronous
  because it only reads room state; never reintroduce an async twin or block on a task
  (`GetAwaiter().GetResult()`) inside a grain. When a synchronous caller needs a module answer,
  give the module a synchronous core (`CanPlaceFloorItem`) and let the async method wrap it.
- **A box with more than one slot of a kind reads the slot it means.** `ctx.GetSelection(box)`
  is every slot of the box together, furni and users. Place Furni took its custom target user
  and the holders of its value variable from it, so with nobody triggering the target was a
  user of the reference slot, and the value was read off a furni to place. A slot is read with
  `WiredSlotSelection.ForSlot` / `ForUserSlot`, which answer with their own kind only. A
  furni slot and a user slot read together (a variable's reference holders) are
  `GetMergedSelection(ctx, slot)`, or `(ctx, furniSlot, userSlot)` when the two indices differ;
  six boxes built that union by hand.
- **`GetFurniSources()` / `GetPlayerSources()` and `GetStuffIds()` hand out a shared list.**
  They are worked out once per saved configuration and read on every selection; a caller that
  wants another list builds its own. A save, a load and a held configuration store a new
  source list rather than change one, which is what the cache stands on.
- **A value read in a loop over the room is read before the loop**: a param
  (`GetIntParamOrDefault`), the operand variable (`GetVariable` parses an id and looks it up;
  `TryReadOperandOnHolder` takes the variable). A param is never read raw
  (`_wiredData.GetIntParam`) nor inside a `try` that catches whatever the loop body throws.
- **What the stacks decide is listed when the stacks are rebuilt, not worked out per read.**
  `ProcessWiredStacksAsync` lists the event index, the timed triggers, the Global Placeholder
  add-ons (`GlobalPlaceholders`, which every formatted text reads) and the Says Keyword triggers
  (`ChatTriggers`, which every chat line asks); each of the last two sorted the stacks or walked
  the room's furni on every read. While stacks wait to be rebuilt, a box placed a moment ago is in
  none, so a list a non-wired path needs then falls back to the room's furni.
- **A variable store is keyed by `WiredVariableKey`, and a read neither formats nor creates.**
  `KeyValueStore` used to build the key's text two to four times per read; the text
  (`ToStorageKey`) is only what a permanent store is saved under
  (`StorageKeyDictionaryConverter`, which keeps the saved JSON as it was). A furni or avatar gets
  a room-active store when something is given to it (`TryGetStore(..., create: true)`), not when
  it is read: a "furni with variable" selector or a furni fx gave every furni in the room an
  empty one, and removing a temporary furni's values made its store again right after it went.
- **A per-target check stops once it has its answer.** `FurnitureWiredConditionLogic.Quantify`
  returns at the first miss for "all" and the first match for "any", so a condition passes it a
  lazy `Select` (or an iterator) that reads nothing else, never a list it filled first.
- **The trigger is asked before anything is spent.** A stack runs its selectors and add-ons,
  then asks `CanTriggerAsync`, then spends its Execution Limit, plans its moves and asks its
  conditions. The trigger used to be asked last, so an event it turned down (a keyword said by
  someone who is not the owner) used up one execution of the limit. It cannot go before the
  selectors: a trigger may listen on what a selector picked. What needs neither goes in
  `MatchesEventAsync`, which is asked before a context is built.
- **What a holder held goes when the holder does, and what a box created goes with the box.**
  A player and a bot by `PlayerLeftEvent` / `BotRemovedEvent` (after their own stacks, above),
  a pet by `PetRemovedEvent`, a furni by `RoomItemDetachedEvent`; a variable box picked up
  takes its values out of the room's stores (`RoomWiredSystem.ForgetVariableValues`). The
  last two were missing: a pet's values stayed for the room's life, and a box put down again
  found everything it had given.
- **A variable that can be created is held or not, the built-in ones too.** `@handitem` is
  "can create/delete" and not "always available" in the client, so an empty hand holds no
  `@handitem`; it answered 0 and was held by everyone.
- **A variable that is not "always available" is not held while it is empty.** The flag is the
  whole rule: with `WiredVariableFlags.AlwaysAvailable` every target holds the variable and an
  empty one reads its default (`@wired_effect` is 0); without it a target with nothing behind
  the variable answers false from `TryGetValueForAvatar` / `TryGetValueForItem`. `@effect` and
  `@dance` answered 0, `@sign` -1 and `@room_entry.teleport_id` 0, so the menu listed all four
  on every user. `UserValueVariable` / `FurnitureValueVariable` are for a variable that cannot
  be empty on what it binds to (an id, a position), whatever its flag.
- **`@wired_effect` is a layer over the worn effect, not the worn effect.** Writing it sets
  `IRoomAvatar.WiredEffectId` through `RoomAvatarModule.SetAvatarWiredEffectAsync`; the room
  is shown `ShownEffectId` (the wired one while there is one, else `EffectId`), and 0 uncovers
  what was worn. It lives on the avatar only, so nothing saves it and a leaver takes it along.
  Swimming, a trap, a freeze and a teleport are shown over it: what put the effect on decides
  (`IRoomAvatar.EffectSource`), not which one it is (a teleport's 4 covers, a star shower's 4 does
  not). An
  effect that goes on or off unseen is not sent. Everything that asks what an avatar *wears* (a
  game team, a freeze, the costume hopper) reads `EffectId`; `@effect` and "User Has Effect" read
  `ShownEffectId`, as Habbo's do (2026-12-23). The ids of `@wired_effect` and `@is_camera_controlled`
  in `HabboVariableIds` are the next free ones, not recorded from Habbo.
- **A permanent variable's store is written once per execution.** The store is one extra data
  section, serialized whole; `RoomWiredSystem.StorageChanged` holds the write until the
  execution that changed it ends, and makes it at once outside one. A box that writes its
  own section on every change does that work once per holder a stack touches.
- Wired time is counted in half-second pulses. Convert through `WiredPulses`; do not write the
  500 again.
- Anything that happens over time is an event the system consumes: signals
  (`WiredSignalEvent`, antennas are picked furni), stack calls (`WiredStackCalledEvent`), clocks (`WiredClockTickEvent` from
  `FurnitureClockLogic`), games and scores (`RoomGameSystem` events), variable writes
  (`WiredVariableChangedEvent`), avatar actions (`AvatarPerformsActionEvent`) and item use
  (`RoomItemUsedEvent`). Periodic and "at given time" triggers are paced by
  `RoomWiredSystem.Timers` from the tick, not by an event.
- An event, a timer firing or a delayed continuation is one `WiredExecution`. Signals and stack
  calls sent inside it run inside it at once (receivers' selectors and conditions read the room
  as sent), each stack at most `WiredConfig.MaxStackVisitsPerWindow` signal or call runs per
  500 ms window; a delay starts a new execution. Every stack run and action is charged to the room's decaying usage
  (`ExecutionCost*`); past the cap the execution is cancelled and EXECUTION_CAP counted. Heavy,
  DELAYED_EVENTS_CAP, RECURSION_TIMEOUT and KILLED are their own settings; do not add depth or
  per-tick hop limits.
- Movement of furni and users goes through `IWiredExecutionContext` (`ProcessFloorItemMovementAsync`,
  `ProcessUserMovementAsync`, `ProcessUserDirectionAsync`); the system flushes one
  `WiredMovements` packet per action. A furni mover derives from `FurnitureWiredMoveActionLogic`
  and only plans (`PlanMoves` on a `WiredMovePlan`): it reads positions through `plan.Where`,
  rolls its dice there, and holds every side effect back with `plan.Then`. "Can Perform
  Movements" (`wf_cnd_valid_moves`) is why: before the conditions are asked, the system picks and
  orders the effects that would run and plans their moves on one `WiredGhostLayout`, so a furni
  moved twice is checked from where the first move leaves it, and the moves then made are the
  checked ones (each re-checked against the room when made, for delays). Effects run in a random
  order unless "Execute In Order" sets `IWiredPolicy.ExecuteInOrder`. Placement rules live once,
  in `RoomMapModule.EvaluateTile` and `CanPlaceFloorItem`; a ghost reads them through
  `IRoomTileView`, never through a copy. A quarter turn is `FurnitureDefinitionSnapshot.Turned`,
  which steps through the directions the furni's asset file gives; any other turn a mover asks
  for, the plan leaves out when the furni cannot make it (`CanFace`), keeping the move. Turbo
  turned lamps Habbo leaves facing one way, because no definition knew a furni's directions. Text an action shows goes through `FormatTextAsync` so the
  placeholder addons apply, also when the text is another furni's: Open UI sent a window's texts
  as the furni held them, so `$(id)` reached the user as written. Selections carry player ids and
  furni object ids; bots are not in them, bot actions resolve the named bot from their string
  param.
- **An internal variable's place in the editor's list is its id.** The client sorts by variable
  id, and `WiredVariableIdBuilder.CreateInternalOrdered` builds one from the target's band, the
  box's `SubBandType` and its `Order`, highest first. So the order is declared, never
  incidental: `python scripts/wiredvars.py` prints the list as the editor shows it. Leave gaps
  in `Order` for what is not written yet, because a variable's id is what a saved box stores
  and renumbering one loses every reference to it. The furni and user lists are numbered to a
  layout given in full, and the slots of the variables below are reserved and deliberately
  empty.
- **A furni's rotation, as a variable, is its place among its directions.** `@rotation` and the
  turn `@occupation` carries count where the furni faces among the directions its definition
  lists (`FurnitureDefinitionSnapshot.DirectionIndex`), and a written number turns it to the
  direction at that place (`DirectionAt`). They counted quarter turns, the direction halved,
  which is right only for a furni of the four even directions: a floor switch (2 and 6) facing
  6 read 3 where Habbo reads 1, and a football facing 5 read 2 where Habbo reads 5. A wall item
  reads 0; the wall it hangs on is not its rotation.
- **A variable with nothing behind it is not declared.** Its slot in the layout is reserved
  rather than written, as user `@level` was until the account level existed
  (`UserLevelVariable`).
- **What a variable reads is on the avatar before it is asked for.** A variable is
  synchronous and must never await a grain, so anything an account owns is put on the avatar
  when it enters (`RoomAvatarModule.LoadBadgesAsync`, `LoadHabboClubAsync`) and pushed again
  when it changes. `PlayerSummarySnapshot` is not the way to carry it: that call is on every
  hot path. **Store the moment, not the verdict, where one exists.** `@is_hc` reads
  `IRoomPlayer.HabboClubExpiresAt` and compares it against now, so a membership running out
  while its owner stands in the room needs nobody to notice and no timer to run; only a
  purchase is pushed (subscription grain → presence → room).
- **A user variable is keyed by the avatar's room index, never by the player.** That index is
  how the client addresses any avatar and the only id a player, a pet and a bot all have; a
  player's own id is a value a variable reports (`@user_id`), exactly as `@pet_id` and
  `@bot_id` report theirs, so keying by it would confuse the address with the answer. Every
  path agrees on this: the menu passes the index the client sent, `GetTargetIds` looks the
  index up for each selected player, the fx system keys by `holder.ObjectId`, and
  `PlayerActiveStore` keeps one store per avatar and drops it on `PlayerLeftEvent.ObjectId`.
  A subclass of `UserVariable<IRoomAvatar>` then answers for all three kinds, one of
  `UserVariable<IRoomPlayer>` only where a player is meant, and `@pet_id` / `@bot_id` take
  `IRoomPet` / `IRoomBot`. Indices are handed out by a counter that only climbs while the room
  is loaded, so one is never two avatars; a player who leaves and returns is a new avatar and
  holds nothing of what the old one did.
- **A leaver is read until its own stacks have run, and never acted on.** The avatar is out of
  the room before wired hears `PlayerLeftEvent` / `BotRemovedEvent`, and the stack that fires
  runs later still (the end of the call, or the next tick). User Leaves Room dropped the
  leaver's values on the event and then ran its stack for nobody: every variable read as not
  held. Now the values go when that execution ends (`RoomWiredSystem.Leaving.cs`), and while it
  runs `RoomWiredSystem.TryGetAvatarOrLeaver` answers with the avatar as it left
  (`RoomAvatarModule.TryGetDeparted`). Whatever *reads* a user variable's target goes through
  it (`UserVariable.TryGetAvatarForKey`, the stored variables' `TryGetStore`, the triggering
  selection); whatever changes an avatar keeps asking `AvatarModule.TryGetAvatar`, so a
  teleport or a kick skips the leaver as it skips anyone who is gone. A delayed effect of that
  stack is a new execution and finds nobody, as the captures say. The event itself is published
  by `RoomAvatarModule.RemoveAvatarFromPlayerAsync`, the one place the door tile, a kick, a ban
  and the unload all go through; published by the room's leave call alone, none of those fired
  the trigger or let go of the values.
- **Wired says "user" and means any avatar.** `IWiredSelectionSet.SelectedAvatarIds` holds
  players, pets and bots alike, by room index, and every selector gathers all three; narrowing
  to one kind is what `wf_slc_users_bytype` is for, and its mask (`WiredUserTypeFlags`: 1 players, 2 pets, 4 bots, the editor's `usertype.1/.2/.4`)
  is honoured. A box reads the selection through `GetAvatars` when what it does suits any
  avatar (move, teleport, freeze, direction, hand item, a name in text) and through
  `GetPlayers` when only a player can be the subject (kick, mute, a badge, a team, a score);
  `GetPlayers` is `GetAvatars` with the others dropped, so a pet in the selection is skipped
  rather than mistaken for a player. Whatever names a player by player id — an event, a game
  team, a signal — is looked up and put into a selection as that player's avatar.
- **A trait every avatar can hold belongs on `IRoomAvatar`, implemented once on `RoomAvatar`.**
  Posture, hand item, freeze, idle, dance and effect are all declared there, and `RoomAvatar`
  carries the one implementation; a kind-specific interface declares only what that kind alone
  has (`PlayerId`, `BadgeCodes` and `AchievementScore` on a player, `Skills` on a bot, the pet's
  stats). A trait declared twice, once on `IRoomPlayer` and once on `IRoomBot`, is drift: the two
  copies drifted apart exactly that way, the player's `SetDance` refusing to *stop* a dance while
  seated and the bot's forgetting to mark the snapshot dirty. The test is what the client draws,
  not what the hotel calls a user: `RoomObjectUserTypes.getVisualizationType` maps `bot` and
  `rentable_bot` to `"user"`, so a bot dances and wears effects exactly as a player does, while a
  pet keeps its own visualization and only `AvatarLogic` reads the effect update — a pet therefore
  holds the value and shows nothing, which is a no-op and not a special case to write. A dance and
  an effect are on `RoomAvatarSnapshot` for the same reason, so room entry replays both for every
  avatar in one pass instead of branching per kind.
- **An event about an avatar names it by room index, not by player id.** `AvatarEvent` derives
  from `RoomObjectEvent` and so carries `ObjectId`, which is the address wired already selects
  and stores by; `PlayerEvent` carries a `PlayerId` and is for what happens to the *account*
  behind an avatar (entering, leaving, chatting, a controller level changing). An action —
  waving, dancing, sitting, a sign — is the avatar's, so `AvatarPerformsActionEvent` is an
  `AvatarEvent`: a bot or a pet reports it exactly as a player does, and nothing has to invent a
  player id it does not have. `CausedBy` still names the player when there is one and is the
  room's own system context otherwise. `SeedSelectionFromEvent` resolves a `PlayerEvent` through
  `AddPlayerById` and any `AvatarEvent` through `AddAvatarByObjectId`, with a general
  `case AvatarEvent` last so a new avatar event needs no wiring; the two walk-on/off cases sit
  above it only because they add their furni as well. Prefer an `AvatarEvent` for anything a bot
  or a pet could also do, and keep a `PlayerEvent` for what only an account can.
- **How a player got into the room is the room's to remember, not the client's.**
  `OpenFlatConnection` carries no reason (its third field is always -1), so a furni that sends
  someone elsewhere says so as it sends them: it hands a `RoomEntrySnapshot` to
  `IGrainFactory.ForwardPlayerToRoomAsync`, which puts it on their presence against the room it
  is forwarding them to, and the room applies it as the avatar is made and drops it. It is kept
  against one room id, so a forward the player never followed cannot colour a later entry, and
  anything else is `RoomEntryMethodType.Default`.
  `wf_act_teleport_to_room` tells the two apart by the `RoomLinkerData` it followed: a fixed
  `RoomId` is a room network, a paired `ItemId` is a teleporter arrival and the player arrives at
  that half, which is what `@room_entry.teleport_id` reports. It follows room linkers
  (`wf_room_linker`) only, never a teleporter: a save that picks anything else is refused
  (`require_room_linker`), and of the furni a source brings when it runs it takes the linkers
  and follows one at random. It takes no text: with no linker it sends nobody.
- **A text connector carries a word, not a key.** The editor writes it into its table as
  `12 (Bubble Juice)`, and the client only localises a string that *begins* with `${`, so a key
  would be shown as a key. The hotel's own texts are `IHotelTextProvider`'s
  (`Turbo.Gamedata/Texts/`), read from `gamedata_texts` by key, and a text that is only a
  reference to another one is followed to its end; for an id the hotel has no text for, the
  editor simply shows the number. `WiredTextConnectors` names hand items (`handitem{id}`),
  effects (`fx_{id}`), dances and signs by the client's own keys, and the room reads a
  variable's family of texts (`TextPrefix`) before the variable is first described.
- **A variable with no value is held or not, never a zero.** `WiredVariableFlags.HasValue` is
  what says a variable carries a number. Without it the client only draws who holds one, and
  "has variable" is the only question anything asks of it, so an avatar or furni it is false
  for must answer that it holds nothing. `@is_hc`, `@has_rights`, `@is_owner`, `@is_frozen`,
  `@is_muted`, `@is_trading`, `@is_idle` and `@projectile.animation.is_travelling` each reported
  `0` instead, which put every avatar and every furni in the room on the holder list and left
  each flag saying nothing at all. The user and furni families answer this the same way and
  have the same three shapes: `TryGetValueForAvatar` / `TryGetValueForItem` for a variable that
  can be absent, `UserValueVariable` / `FurnitureValueVariable` for one that every target it
  binds to holds, and `UserFlagVariable` / `FurnitureFlagVariable` for one that is held or not.
  A flag declares no `Flags` of its own, because `WiredInternalVariable.Flags` is already
  `None`. A shape added to one family belongs on the other in the same change; `AGENTS.md` used
  to say the two differ here on purpose, and the seven user flags are what that cost.
- **A projectile's flight is followed, not guessed.** The server moves furni at once and the
  client animates over the animation time it was sent, so `WiredProjectileFlight` follows that
  same clock to answer the `@projectile.animation.*` variables: where the furni looks to be,
  how far it has come, whether it is still going. The clock is the client's own; what counts
  as a collision is this server's reading, recorded on the type. A flight outlives its landing
  so a stack can read how the shot went, and is dropped when the furni leaves the room.

- User variables are keyed by the avatar's room index, like everything else wired says about an
  avatar. Every walk over "who holds a variable" goes through
  `RoomWiredSystem.GetLiveTargetIds(targetType)`: the "users with variable" selector yielded
  player ids from its own enumeration and so found nobody. Derived variables (level-up, time
  utility) implement `IWiredSubVariableProvider` on the variable box tile and are rebuilt with
  the variable boxes. Value timestamps live in `KeyValueStore.Timestamps`
  (`Turbo.Rooms/Wired/Storage/`).
- Freeze effect ids are `WiredConfig.FreezeEffectIds`; the list ships as the five the
  client's editor names (218, 12, 11, 53, 163). This page said it shipped as zeros and was an
  option while the boxes read a static array, so neither half was true. The effect Teleport
  To, Bot Teleport and Kick put on is one option, `WiredConfig.TeleportEffectId`; the two
  later boxes each had their own `4`. Their delays stay constants in the boxes: an id is the
  hotel's data, one of Habbo's timings is not a setting
  (`Turbo.Tests/Architecture/config-allowlist.txt`). Team effect ids belong to the game, not
  to wired: `RoomConfig.GameTeamEffectIds`.
- A box's constructor takes `IStuffDataFactory` and its `IRoomFloorItemContext`, nothing for
  grains: it reaches them through `RoomGrainComponent`'s `GrainFactory` shorthand. Every box
  took an `IGrainFactory` and passed it up to a `_grainFactory` field on `FurnitureWiredLogic`
  that two boxes read, beside the shorthand fifteen other files used.
- Everything in a wired save comes from a client and is checked before it is stored, in
  `FurnitureWiredLogic.ApplyWiredUpdateAsync`; the same checks run again when a box loads, and
  stored ints that fail them are replaced by the box defaults. A new box gets this for free as
  long as it declares its inputs honestly:
  - One rule per int param, the narrowest that fits: `WiredEnumParamRule<T>`,
    `WiredFlagsParamRule<T>` (a set of checkboxes), `WiredBoolParamRule`, `WiredRangeParamRule`,
    or a shared one from `WiredRules` (`VariableTarget`, `HandItem`, `TileOffset`,
    `NonNegative`, `ThreeWayComparison`, `Team`, `UserType`). `WiredRules.AnyInt`
    is only for values with no bound at all (half of a 64-bit value, a bit mask, a variable's
    value). A radio or dropdown the editor numbers is an enum in
    `Turbo.Primitives/Rooms/Enums/Wired/` with an enum rule, read as that enum, not a range
    rule and `private const int` names in the box: the three-way comparison radio is the first
    three members of `WiredComparisonType` (six boxes had a `0, 2` range and a second compare
    method beside `WiredComparison.Compare`), the "User type" radio is one `WiredUserTypeFlags`
    kind compared with `WiredUsers.TypeOf` (two boxes each named 1, 2 and 4, and Triggerer
    Matches read it as a mask, which matched a Habbo on 3), the four teams are
    `GameTeams.All` (three boxes listed them), and easing and the highlight's type and
    animation are enums the snapshots carry. Never cast an unchecked int to an enum, and never
    use a client int as a loop bound or an array index; rectangles go through `WiredArea`,
    which cuts them to the map and to `WiredConfig.SelectorMaxAreaSize`.
  - A value out of range is stored or refused as Habbo's server does it, which is per box and
    seen only by saving it there: a box that pulls it in (Time Utilities' unit 5 stored as 2,
    User Direction's 511 as 255) takes `WiredClampParamRule`; one that stores its default (Adjust
    Counter Time's type 9 as 0) an enum rule with `DefaultsOutOfRange`; one that refuses it a range
    or enum rule with the hotel's key as its `ErrorKey` (Set Highlight's `invalid_type`,
    `invalid_strength`, `invalid_color`). Without a key a refusal answers server error 1, which
    Habbo never sent for these. Ints past a box's rules are taken and dropped, as Habbo took
    Show Message's fourth (`TryNormalizeIntParams`); a box refused them until 2026-12-21.
  - The key a refused save answers with is a constant in `WiredSaveErrors`, with the hotel's
    text as its summary. Twenty-one of them sat in the boxes and the Link helpers, six of
    those second copies of keys `WiredSaveErrors` already had under another name.
  - Text is cut to `GetStringParamMaxLength()` and stripped of control characters on save and
    on load. Override it with the client's own input limit for the box (`TextInputParam`/
    `TextAreaParam` in the habbo-js editor) instead of truncating at execution time; an effect,
    a condition, an add-on or a selector whose editor writes no text keeps none (0, the default
    of the four bases). An editor that joins several inputs with a tab, or has a text area
    of so many lines, is described input by input in `GetTextFields()` (`WiredTextField`): one
    total let a long bot name push the message after it out, Give Reward's 2000 cut a full save
    of 2139, and a coded variable's short name let its code run past its input. Text that is
    expanded (`FormatTextAsync`) is capped again after expansion. A regex built from player
    text is escaped and run with a match timeout.
  - Picked furni must be in the room, are de-duplicated and capped by
    `WiredConfig.SelectedItemsLimit`; variable ids must parse (`WiredVariableId.TryParse`), exist, and
    fit `GetMaxVariableIds()`; sources outside `GetAllowed*Sources()` fall back to the default.
  - A box that takes one kind of furni (counters, click tiles, chests, contracts, antennas, wired
    windows) refuses a wrong pick in `RefusePickInSlot`, which runs only for a slot whose saved
    source reads the picks. It is also asked, with null, about a pick that is not in the room:
    Habbo refuses that save with the same text, where a box that takes any furni is saved without
    the missing one (official client capture 2026-12-17). Habbo saves and stores a chair picked on Adjust Counter Time, Control
    Counter, Counter Time Matches, Counter Reaches Set Time and User Clicks Tile when the source
    is a selector (and, on the first, the triggering furni or a signal), and refuses it with
    `require_counter_furni` / `require_click_tiles` only on "picked furni" (official client
    capture 2026-12-14). Those five used `CanPickFurni`, which refuses under every source; that
    one is left for Condition Evaluation, which Habbo does refuse under both sources, and Link
    Speaker, which has no source. Whatever the save let through, the box still filters by kind
    when it runs.
  - Malformed input is refused or dropped without throwing. Do not catch an index or parse
    exception to detect it: a client could fill the log one request at a time.
  - Stored data is as untrusted as sent data, and a box that was never saved stores nothing.
    `FillInternalDataAsync` rebuilds every list to the shape the box declares, so code after
    it reads by index without a `try`: int params by their rules, and the definition and type
    specifics by `NormalizeSpecifics` (one entry per declared type, the default where the
    stored one is missing or does not fit). `List<object>` comes back from JSON as
    `JsonElement`, never as the `int` or `bool` that was saved; the base class used to index
    and cast inside a `catch`, which logged an exception for every freshly placed action,
    condition and selector and dropped every delay, quantifier and invert switch on the first
    room load after a save. Sources are read through `ResolvedSources` for the same reason.
    A new kind of stored list gets its normaliser in the base class, not a `try` at each
    reader.
- A box that creates value outside the room (`wf_act_give_reward`: badges, furniture; the two
  reward track boxes: a track's prizes) raises
  `MinimumControllerLevelToSave`, so holding the room's wired permission is not enough to
  configure it. A box only staff may save is also listed in `RoomCopyWiring.STAFF_BOXES`.
- The wired menu changes variables through two packets. `WiredSetObjectVariableValue` works on
  one furni or user that is in the room right now, and its last field says what to do
  (`WiredVariableMenuOperationType`: edit a value, give the variable, take it away); each
  operation asks for the flags the client checks before it shows the button (`HasValue` and
  `CanWriteValue` to edit, `CanCreateAndDelete` to give or take), because the client is not
  trusted to have checked. `WiredDeleteAllVariableHolders` takes a stored furni or user
  variable from every holder the box keeps, present or not
  (`FurnitureWiredVariableLogic.RemoveAllValues`), and is logged. Both go through
  `RoomWiredSystem`, remove through `RemoveValue` so triggers and fx hear of it, and answer
  with the refreshed list the tab is showing.

- **A box's save packet is read from the client's composer, never mirrored from what the server
  sends it.** The two shapes differ: the client sends back only what the player can change.
  A condition's save carries one definition specific (the quantifier the player picked) and no
  type specifics, while the def the server sends carries the quantifier *type* and the invert
  flag as well. Reading those two back misaligned every condition save from the byte after the
  variable ids. A value the client only ever draws is declared by the box, not stored with it:
  `FurnitureWiredConditionLogic.QuantifierType` and `IsNegative()` feed
  `GetTypeSpecifics()` directly. Today only actions (the delay), conditions (the quantifier)
  and selectors (filter and invert) send a specific at all, and none of them sends a type
  specific.
- **A wired code is checked against the client's code table, both halves.** An editor class
  declares its own `code` and its negative twin's `negativeCode`, so `wf_cnd_not_wearing_b`
  has a code of its own (22) and must not reuse the positive box's (11), or the client opens
  the wrong editor. `scripts/wiredgap.py` reads both getters and reports any code two boxes
  claim; a second furni that is genuinely the same box inherits its twin instead of declaring
  the code again (`WiredTriggerAtTimeLong`).
- **An option whose editor greys out an input does not need that input.** The "says something"
  trigger's third mode is "Match all text": the client disables the keyword box, so the trigger
  fires on anything said. Reading it as "every word of the keyword must appear" meant it never
  fired, because the keyword is empty.
- **A wired timezone is looked up through `WiredTimeZones`** (`Find`, `IsKnown`), never through
  `TimeZoneInfo` itself. Which names a host knows differs: Ubuntu moved the tz database's old ones
  (`US/Central`, `America/Argentina/ComodRivadavia`) to `tzdata-legacy` and Windows has no `EET`,
  so a box saved with one lost it there and followed the room's zone. `LegacyLinks` holds all of
  them, not only those Habbo's list offers.
- **A sentinel is a value the rule has to allow.** The condition-evaluation addon writes -1 in
  its mode param when the player picks one of the counted modes, and puts which one in the next
  param and the number after that. A rule of `0..6` refused the save outright, and the modes
  were read one slot early. Check an editor's `readIntParamsFromForm` for a branch that
  rewrites a param before trusting the obvious reading of it.
- **A request that is not a save is not answered with a save.** `WiredSaveSuccess` closes the
  editor, so "apply furni to set conditions" (`ApplySnapshot`, which re-captures a box's furni
  snapshot through `FurnitureWiredLogic.ApplyFurniSnapshot`) answers nothing at all: the client
  expects no reply and keeps the editor open.
- Which boxes the server still lacks is measured too: `python scripts/wiredgap.py` (the official
  client, habbo-js, is found through `HABBO_JS`) lists every wired code the client has an
  editor for and no box returns. The client knows codes, never furni names; the furni a code
  belongs to is looked up in the hotel's `furniture_definitions`. Do not write a box for a code
  no furni in the hotel carries: nobody can place it, and its param layout goes untested.
  On 2026-12-21 it found a box for every code and no code claimed by two
  ([What the room system is still missing](../room-gaps.md)).
- What an editor class does not say is in two other places, and both are read before a box is
  written or called unknowable. The hotel's texts and furnidata
  (`nitro-assets/gamedata/ExternalTexts.json`, `FurnitureData.json`): the `usage_info` and
  option texts say what a box does, and the furni's display name says which code it is.
  `wf_xtra_rotate_to_dir` is "Projectile" (21) and `wf_xtra_mov_curve` is "Movement Curve"
  (22, the code table's JUMP_STRENGTH); neither name gives it away. And the editor's pictures:
  the projectile's four directional systems are explained only by
  `wired_misc_directional_system_N.png`, and `WiredDirections` was read off those tile by tile.
- The projectile addon is partly done: turning a projectile to its flight direction, a curved
  trajectory, overshooting, turning the shooter and the seven `@projectile.animation.*`
  variables (`WiredProjectileFlight`) are in; scaling the animation time with distance and the
  bunny hop are not, because nothing the server can read says how they work. Its nineteen
  params are all declared anyway, so a save comes back as it was made. It speaks only for its
  projectiles (`WiredProjectileSettings.ProjectileIds`, or every furni the stack moves when
  that is its source, `AllMoved`), unlike the rest of the policy, which covers the whole stack.
- Variable ids that mean something by position (fx: override min, override max, audience;
  place furni: spawn variable, value variable; projectile: time, distance; highest/lowest
  filters: sorted by, amount) set `HasPositionalVariableIds`. The base then keeps every slot
  and stores "none" as id 0; without it an unknown id is dropped and the next variable slides
  into its place, and a variable picked for two slots is kept once (the filters lost their
  amount's variable that way).
- A movement's arc is the stack's, not the action's: `wf_xtra_mov_curve` (the client's "jump
  strength") sets `IWiredPolicy.JumpStrength`, and `WiredExecutionContext` writes it into every
  move of the stack as the jump power of a user and the curve strength of a furni. An action
  never sets either.
- A value-or-variable input is read one way: the switch as a bool, then the literal, or the
  variable through `TryReadVariableOperand`. `TryResolveOperand` is that plus a literal stored
  as a long; a box whose editor stores one int reads the literal itself
  (`WiredAddonJumpStrength`).
- A box that wants one value of a variable its selection holds several times reads it through
  `ReadOnOneHolder`, which draws a holder each run, as Habbo does. The operand read the first
  holder and the Send Dataframe box had its own copy of that loop, so the box Habbo was asked
  about and the one it was not both read the same furni every time.
- Where Habbo has no value it still answers: -1 for a number (`WiredVariableValue.NoNumber`)
  and "null" for a text (`WiredPlaceholderText.NO_VALUE_TEXT`). A box that sends, prints or
  stores "nothing" writes one of those; it does not leave the key out or the placeholder as
  written. The dataframe boxes left a row nobody held out of the frame and a key the frame did
  not carry unfilled, where Habbo sent and filled -1 and "null"; and "null" was spelt out in
  two boxes before it had a name.
- What a box does only in the client is sent to the selected players and nothing is kept:
  `wf_act_click_conf` sends `WiredClickSettings`, the client applies it and forgets it on
  leaving the room. It goes out with `LogAndForget`, like everything a box sends from the tick.
- A box that awaits a send stops at one that fails, not only at one that is slow. Give Reward
  awaited "you got nothing" before it took the claim back, so a message that failed left the user
  with a claim and no prize, and nobody after them was served. A hide followed by a show needs no
  `await` between them: calls to an active grain arrive in the order they are made, and a presence
  with a session stays active. Calls to a grain that is not active yet do not (Orleans 10.4.2, 300
  runs of 200 calls each: always in order when it was active, never when it was not).
- Count the messages Habbo sends, not only what is in them. Its camera operations of one
  execution reach a user as one `CinematicWired`, so `RoomWiredCinematicSystem` holds them while
  `RoomWiredSystem.IsExecuting` and sends them when the execution ends; a box that sent its own
  message each time played the same operations as four messages where Habbo sent one.
- A variable box described again takes its dependents with it. `ProcessVariableBoxesAsync`
  rebuilds the boxes that changed and then `DependentBoxIds`: the sub-variable add-ons whose
  variables hang on one of them or that stand on its tile, and the echoes of it. A box that
  describes itself from another box's variable is added there; rebuilt alone, a renamed box
  left `old.year` in the room's list. Within one pass an echo comes after every other box, and
  a box that throws is logged and skipped: one lost reference had taken a room's variables.
- **`RoomWiredSystem` is the engine**: stacks, triggers, timers, delays and the variable boxes.
  What only reads or serves it is a system of its own: `RoomWiredMonitorSystem` (errors, notices,
  logs), `RoomWiredVariableAccessSystem` (Web API, Variable Management),
  `RoomWiredSharedVariableSystem` and `RoomWiredVisualizationSystem`. A new feature of that kind
  gets its own, not another partial of the engine.
- **An event is one visit of a stack.** Its triggers are asked in turn until one takes the event,
  and it is counted and charged once. Whom the event is about is seeded in
  `SeedSelectionFromEvent`, before the selectors run, never in a trigger's `CanTriggerAsync`.
- **A delayed run holds its box as it was fired**, snapshots included (`WiredHeldConfig`), and
  never cleans up or writes what the box has saved since.
- A write to a user goes through `UserVariable.TryGetAvatarToChange`, which finds only who is in the
  room. Reading a leaver is fine; writing one put a ghost on a tile.
- An add-on that stores a value before its stack's effects run (the capturer, the chest
  scanner) calls `RoomWiredSystem.StoreValueAsync`, which asks the variable's flags and flushes
  what the write moved. It does not call `SetValueAsync` / `GiveValueAsync` on a context of its
  own: nobody flushed that one, and a variable without a value took a number.
- A box whose editor accepts wall furni and that keeps a snapshot sets `KeepsWallSnapshot` and
  reads an entry through `TryGetSnapshotState`, which finds a floor or a wall furni. A floor-only
  read makes a picked wall furni one that silently never matches.
- **A snapshot entry belongs to its furni only when the source is the picked furni.** The
  snapshot is stored once, by furni id, with the furni's definition in each entry. A box whose
  furni come from a selector, a trigger or a signal reads it by type
  (`GetFurniSnapshotByDefinition`): a furni takes an entry of a picked furni of its own type,
  one at random when several were picked, and a type nobody picked has none
  (`TryChooseSnapshotEntry`). The wall snapshot is kept and read the same way
  (`GetWallSnapshotByDefinition`): a selector hands over wall items too. Furni Matches
  and "for the current state" of Furni State Is Changed compare the same way, a furni passing
  when it stands as any picked furni of its type was saved. Match Snapshot
  looked the selector's furni up by id, so they found nothing unless exactly one furni was
  picked, whose state then went to furni of every type.
- **An altitude a box sets on a furni where it stands is not a placement.** Match Snapshot
  restoring only the altitude goes through `plan.SetAltitude`, as Set Furni Altitude does. Sent
  through `plan.Move` it was asked whether the furni may be stacked on its own tile, and a tile
  under a lamp nothing stacks on stayed down while Habbo raises it.
- **A furni that leaves the room leaves every box that picked it, at once and for good.**
  `GetStuffIds` drops it from the picks on the next read, and what a box keeps per picked
  furni goes with it: the snapshot sections are cut to the picks before every read
  (`DropEntriesOfFurniNoLongerPicked`). A removed furni's entry stayed, so furni of its type
  still took what it had been saved as and Furni Matches failed on it for good. Anything new
  a box stores by picked furni id is dropped the same way.
- **A trigger that offers a furni source listens on that source.** `MatchesEventAsync` may ask
  the box's own picks only when `TakesOnlyPickedFurni()` holds; otherwise it lets the event
  through and `CanTriggerAsync` asks `ctx.GetSelection(this)`, the selectors having run by
  then. Counter Reaches Time, the transaction triggers and Bot Reaches Furni asked
  `GetStuffIds()` whatever the source, so a selector's counter or contract never fired them.
  Counter Reaches Time, Control Counter and Adjust Counter all take every `IWiredClock`, one
  that counts down too: "picks only the counters that count up" stood here and was a guess.
- **A furni a system owns the state of answers no to `CanChangeState`**, and Toggle Furni State
  and a write to `@state` then leave it alone: counters, and the tiles, blocks, gates,
  scoreboards, exits and sphere of the room's game. Toggle Furni State starts a counter that does
  not run, through `IWiredClock.ControlAsync`. A written state the furni does not have becomes 0
  (`FurnitureStateVariable`), and an antenna takes neither ([Room Games](../room-games.md)).
- **Whether a furni is an antenna is asked of `WiredAntennas`** (`TakesAsAntenna` for a signal
  box's picks, `IsListedAntenna` for the furni itself), not of its logic or its class name.
- **What wired shows a player over their head counts against a limit**
  (`RoomWiredSystem.Messages`, `WiredConfig.MessagesPerBurst` and `MessagesPerWindow`): 10 in 5
  seconds and 40 in 30. A recording that asks something through whispers has to stay under it.
- **A Link reaches loaded rooms only**, with no setting to change that: a room that is not
  loaded gets nothing, then or when somebody enters.
- **What a stack does beside other boxes is asked of Habbo with a stack built for the
  question, and kept as a recording** ([Wired Stacks at Runtime](../wired-stacks.md)). Opening
  every editor said nothing of what a saved box does when it runs, and four rules here were
  guesses: a signal's antenna was its receiver's triggering furni (it is the sender's
  triggering furni, and the antenna is none: `WiredSignalEvent.TriggerFurniIds`; a trigger
  that only listens on its picks, as Receive Signal does, must not add them to
  `ctx.Selected`); Users By Type read a mask (one kind, the number held within 1 to 4);
  Execution Limit's window began at the first firing (the windows lie on the room's clock);
  and a placeholder's single name or value, or an operand on several holders, was the first
  (one is drawn each run). A new
  runtime rule comes with a scenario in `scripts/wired-stack-lab/`, recorded into
  `official-wired-stack-replay.json` and replayed by
  `WiredOfficialLabReplayTests.Stacks_do_what_Habbo_does`; a scenario saves every box it
  relies on, resets what it reads before each probe, and reads every holder that could have
  been reached (an antenna that was never reset looked like a triggering furni for a run).
- **An option that acts on a user is recorded on a walking user too.** The lab's Habbo stood still
  for every probe until 2026-12-27, so what a box does to a walk was a guess, and the tests said
  what the guess said. Three of four were wrong: Control User Camera let the walk go on, Move User To
  Furni slid a walker and measured "closer" in its own way, and Teleport To ended the walk at the
  wrong cycle. Fire the box with `clickon`, which clicks at the same point of a step each time. When
  a scenario leaves something out (a walk, a bot, a second user), write it down in the docs as not
  recorded.
- **Where a user is to wired is `MapModule.TileXYOf(avatar)`**, never `avatar.X`/`Y`: in the middle
  of a step that is the tile they step onto. The area and neighbourhood selectors and `@position` read
  the tile being left, so an area picked a user who had stepped out of it (`qlab-ctx82`, `ctx85`).
- **A box that moves a user moves them through `ProcessUserPushAsync`**, which knows a walker from a
  standing user and says whether the walk goes on. `@position` and Carry Users called
  `ProcessUserMovementAsync` themselves, and each ended the walk Habbo lets go on.
- **A refusal is asked of Habbo's room, not read off the client.** An editor's "allow" switch may be
  the client's alone: the room refused walking and using furni under a controlled camera, and
  answered the clicks on users and furni its client does not let through (`qlab-ctx74`).
- **A probe answers with something the room shows whoever triggered it.** A Show Message to a bot
  says nothing, so a trigger that heard the bot looked like one that did not (`qlab-ctx73`); toggle
  a lamp beside it.
- "Users" in a box is `GetUsers` (players and bots) or `GetAvatars` (pets too), whichever the
  official box means; `GetPlayers` is for what only a player has (a session, an inventory).
  With bots dropped, an "all users" quantifier passed with nobody asked.
- A marker a box checks when it is saved and reads when it runs is one pattern, held once
  (`WiredTriggerHabboSaysKeyword.MarkerPattern`). Two patterns disagreed about `#(a(b)`.
- A variable that mirrors another (`WiredVariableReference`) asks the same limits and announces
  the same change as the box it mirrors: `RefusesAsFull` before a give that adds a holder, and
  `Created` for every give.
- A long written into an int-backed value is clamped or refused, never cast: a cast wraps.
- An action answers `true` only when it did something; a stack that stops at the first success
  takes "nothing to toggle" for one otherwise. It does not catch what its targets throw to log
  it as bad box data.
- What a room keeps about someone who is not in it (a leaderboard's names and figures) is
  dropped when they leave and read again after a configured while
  (`WiredConfig.VariableLeaderboardAbsentPlayerRefreshMs`), not kept for the room's life.
- Two placeholder addons that differ in whose names they print share
  `FurnitureWiredNamePlaceholderLogic`. A furni's name on the server is its definition name;
  the localised name is the client's.
- **"In a group" is any group the user is in** (`IRoomPlayer.GuildMemberships`), not the one they
  wear. The Group Member condition and Users In Group compared the favourite, so a member wearing
  another badge failed both.
- **A box that uses one of several picks draws it anew each run.** Play Trax Sound took the first
  pack, which a few plays on Habbo do not tell from a draw; count about a hundred.
- **An effect that moves several furni takes them in a drawn order**
  (`GetFloorPicksInRandomOrder`), as Habbo's does: Match To Snapshot and Furni To Furni went
  through their picks in pick order, so of two furni wanting one tile the same one always won.
- **Where a furni may be moved to is asked of `WiredGhostLayout.CanMove`, for every effect.**
  It adds the movement physics to `RoomFurniModule.CanPlaceFloorItem`, the check a placement and
  a player's move make too, which holds the rules a kind of furni has of its own (a Battle Banzai
  or Freeze tile lies on the bare floor only, `IFurnitureFloorLogic.StandsOnFloorOnly`). A rule
  added in one move effect is missing from the others, and one added in wired alone is missing
  for players: the game tiles' rule lived in the ghost layout, and a player stacked a Battle
  Banzai tile on a box that Habbo refused.
- **A stack another stack starts gets the context it is handed, not the caller's own.** A
  signal's receiver shares the sender's context variables; a stack run by Execute Stacks gets
  what its caller was started with (`ContextValues.Parent`) and never what the caller gave
  itself. Execute Stacks in a stack with Execute In Order runs its stacks in place
  (`RoomWiredSystem.RunCalledStacksInPlaceAsync`); otherwise they wait behind the caller's
  effects, as a signal's receivers do.
- **A box that takes a variable's holder asks `WiredRules.IsAlwaysHeld` before looking for
  one.** The room holds its global variables from the start: giving and removing one does
  nothing and asking for one is true. Habbo takes these saves though its editors never send
  them, so the rule of a save is what Habbo's server takes, not what its editor offers, where
  the two were both seen.
- **An event names its triggering user where it is seeded** (`SeedSelectionFromEvent` and the
  switch beside it in `RoomWiredSystem`). Bot Reaches Furni named its furni and no user, so a
  box on the triggering user did nothing. Bot Reaches User named the user reached, where Habbo
  names the bot; whoever else an event concerns goes in `EventTargets`, which a source of its
  own reads ("The reached user", "The clicked user"), never in the triggering user's place.

## Variable fx
- A variable fx draws a wired variable over whoever holds it: a bar, hearts, a level badge or a
  number over avatars (user fx) or floor furni (furni fx). One addon per category
  (`wf_xtra_varfx_hp`, `_prog`, `_levelling`, `_status`, `_boss`, `_number`; wired codes
  1200 to 1205), all deriving from `FurnitureWiredVariableFxLogic`. Like every wired box, each
  is registered under its furnidata name (`WiredLogicNamesTests`).
- An fx shows nothing until three things hold, and none of them is a packet: a variable box
  stands on the fx box's own tile, the box's source (user or furni) is what that variable
  hangs on, and someone in the room actually holds the variable. An fx stacked on a trigger,
  or standing alone, is configured correctly and draws nothing.
- The editor never picks the variable an fx shows, only the two that may replace its value
  range and the one that gates its audience. Which variable it shows is the room's rule: the
  variable box on the same tile (`GetVariableBoxOnTile`, shared with the sub-variable addons),
  and only when that variable hangs on what the fx is drawn over. An addon that needs another
  kind of neighbour on its tile asks `FurnitureWiredAddonLogic.GetLogicOnTile<T>()`; do not
  write the tile walk out again. A levelling fx takes level,
  level cap and the experience bounds of the current level from the level-up addon on that
  tile (`WiredAddonVariableLevelUp.TryGetLevelProgress`).
- The box holds no state and sends nothing. It answers three questions: how the fx looks
  (`BuildConfig`), what one holder shows (`ResolveStatus`) and who may see it (`Visibility`).
  `RoomVariableFxSystem` (`Turbo.Rooms/Wired/VariableFx/`) does the rest: after something
  changed it works out, per player, every status that player should be seeing, compares it
  with what they were sent and sends the difference as one ordered batch. Do not send an fx
  message from a wired box or on a variable write; mark the system dirty with an event.
- The client filters nothing, so audience is decided here (`VariableFxVisibilityType`): only
  the holder, the holder's game team, everyone, or viewers who hold a user variable (with a
  given value). It also keeps nothing across rooms: configs and statuses go out again on every
  entry, configs first.
- What the client does not check, the server must get right, because the failure is an
  exception in the client, not a missing bar. All of it was read from the AS3 (the Christmas 2026
  styles and icons from client build 116) and is kept in
  `VariableFxStyles` / `VariableFxIcons`, the team colours of the "delegated colour" included
  (`VariableFxStyles.GetTeamColor`); the system and the boxes hold no client table of their own.
  A save is refused for none of it: Habbo stores the look the style has
  (`FurnitureWiredVariableFxLogic.StoreLook`):
  - a (category, style) pair outside the style table loses the whole config message;
  - a renderer must be one the style registers, a number display needs its `design` extra, an
    icon must be one the client has an asset for;
  - every status of a levelling fx, and of any fx using the levelling colour, must carry
    `is_maxed` (with `current_level` and `max_level`);
  - the two ends of a range override travel as a pair, so one overridden end repeats the
    default for the other; a maxed level sends both ends equal with `is_maxed`, which is how
    the client knows to draw the bar full.
- The client drops a status for an avatar or furni it has not been told about, and never asks
  again. Those objects reach it over the room stream while fx messages go to the player
  directly, so a new player, avatar or furni waits `WiredConfig.VariableFxEntryDelayMs` before
  anything about it is sent. A viewer's first batch, and a holder's first status, are marked
  "initialize": the client then draws the value without the change animation.
- The three variable ids of an fx box are positional (override min, override max, audience).
  `GetValidVariableIds` keeps the slots and stores "none" as id 0, which `WiredDataSerializer`
  writes as an empty string; the default implementation drops unknown ids and would slide the
  audience variable into the first slot. Any box with positional variable ids needs the same.
- Limits are `WiredConfig.VariableFx*`: boxes per room (enforced through
  `IRoomPlacementLimit`), statuses per viewer, the flush interval and the entry delay.

## System boundaries: wired is a user of the room, not a part of it
Wired touches everything, so it is where systems bleed into each other first. These rules came
out of pulling it apart; they hold for any system that grows the same way.
- **Wired lives in its own tree.** `Turbo.Rooms/Wired/**` (runtime, rules, variable storage),
  `Turbo.Rooms/Object/Logic/Furniture/Floor/Wired/**` (every `wf_*` furni, the counters
  included), `RoomWired*System*.cs`, `RoomGrain.Wired.cs` / `IRoomGrain.Wired.cs`, and the
  `.../Wired/` folders in `Turbo.Primitives`. A wired-only type anywhere else is misplaced,
  however neutral its name: the variable stores sat in `Grains/Storage`, two wired events in
  the events root, the wired grain methods in the floor-furniture partials.
- **Wired settings are `WiredConfig`** (`Turbo:Wired`), and only what wired code reads goes in
  it. A `Wired` prefix is not a reason: the bot follow distance (`BotConfig.FollowDistance`),
  the game duration and the team effect ids (`RoomConfig.Game*`) were all named `Wired*` while
  wired never read them.
- **A general module does not recognise a wired box.** No `is IWiredBox`, no
  `is FurnitureWiredLogic`, no wired error code outside the wired tree. When general code needs
  wired to have a say, it offers a seam that does not name wired and wired plugs into it in
  `RoomGrain`'s constructor, the one place that knows every system:
  - refusing a placement: `IRoomPlacementLimit`, asked through
    `RoomFurniModule.EnsureWithinPlacementLimits` (the wired box cap);
  - refusing a pickup: `IRoomPickupLimit`, asked through
    `RoomFurniModule.GetPickUpRefusalAsync` by one furni's pickup and by `:ejectall` (another
    player's variable box, `room.error.variable_permissions`). The action module tested for the
    variable box and the security module held its rule;
  - reacting to a change: a room event. `RoomSecurityModule` publishes
    `PlayerControllerLevelChangedEvent`; the wired system answers it with the wired permissions.
    The security module and the presence grain used to compute and carry `canModifyWired` /
    `canReadWired` themselves.
- **What wired drives is not wired's.** Teams, scores and the running game are
  `RoomGameSystem` (`GameTeamType`, `GameStartedEvent`, `GameEndedEvent`,
  `GameScoreChangedEvent`, `GameTeamChangedEvent`; the tag games' `TagHandedEvent` is no part of it and fires no wired): a counter furni starts a game, wired boxes
  join teams and give points, wired triggers listen, and the Battle Banzai and Freeze furni use
  the same system. Joining or leaving a team is also what tells the client it is playing
  (`YouArePlayingGame`), so that is sent from the game system and nowhere else; the variable fx
  system learns of team changes from the event, not from whoever moved the player. Frozen is
  avatar state (`IRoomAvatar.SetFrozen(isFrozen, thawsOnTeleport)`), not a set kept by whoever
  froze it; that set was never cleared when the avatar left.
- **A game-aware counter speaks to the game with its own id.** The counter that started the
  game last owns it ([Room Games](../room-games.md)), and the game system decides what that
  means: `StartGameAsync(clockId)` takes the game over, and `PauseGame(clockId)`,
  `ResumeGame(clockId)` and `EndGameAsync(clockId)` do nothing for a counter that is not the
  owner. A counter never asks
  `IsGameRunning` to decide whether its stop ends the game, and never ends it with the ownerless
  `EndGameAsync(ct)`, which is for a game no counter started (a plugin's arena). Every counter
  used to end the game it had not started, a use of a running one ended it where Habbo holds
  it, and a game's end held every counter in the room. Game furni play only while
  `IsGameInPlay`: a held game is still running (the gates stay shut), and takes no step.
- **A wired action asks the owning module; it does not redo the module's work.** A box picks
  the targets and the parameters, then makes one call: `RoomModerationModule.KickPlayerBySystemAsync`
  / `MutePlayerBySystemAsync`, `RoomChatSystem.WhisperToPlayerAsync`,
  `RoomFurniModule.MoveFloorItemAsync`. When the module has no such method, add it to the module
  (`...BySystemAsync` for "no actor, no rank check") and call that. The copies had already
  diverged: the wired kick protected only the owner while the wired mute protected staff too,
  and wired moved furni straight on the map, so `OnMoveAsync` never ran and a roller or wired
  box moved by wired kept its old tile in the roller index and the wired stacks.
- **One system may batch what another announces, not skip what it does.** Wired sends the moves
  of an action as one `WiredMovements` packet, so it passes `announce: false`; the map update and
  the logic callback still go through the furni module.
- **Wired reads the room through the modules, not through `_state`.** The avatar and furni
  modules have a read surface for everyone who is not them: `RoomAvatarModule.Avatars` /
  `Players` / `TryGetAvatar` / `GetAvatarsOnTile` / `HasAvatarOnTile` / `GetAvatarsOnItem` /
  `TryGetNearestAvatar`, `RoomFurniModule.Items` / `TryGetItem` / `TryGetFloorItem` /
  `GetFloorItemsOnTile` / `IsHighestOnTile`, `RoomMapModule.IsTileDisabled` / `IsEntryTile`,
  `RoomSecurityModule.IsGroupAdmin`, `RoomAvatarTickSystem.NextCycleAtMs`. They are
  bounds-safe, so a caller does not repeat the `InBounds` check or index a tile array. The only
  `_state` members wired code still touches are `RoomSnapshot` (its own masks and timezone) and
  `NextWiredBoundaryMs` (set with the other tick boundaries). Before reading `_state` from
  outside the owning module, look for the accessor; when it is missing, add it to the module.
- **Putting an avatar somewhere is `RoomAvatarModule.RelocateAvatarAsync`.** It stops the walk,
  tells the furni left and the furni landed on, moves the avatar on the map and fixes its
  height. Wired teleports and carried avatars use it; the walked step in `RoomAvatarTickSystem`
  shares its `NotifyWalkOffAsync` / `NotifyWalkOnAsync`. Whether the avatar may stand there, and
  how the room is told (wired batches a `WiredMovements` packet), stay with the caller. A
  `RemoveAvatar` / `SetPosition` / `AddAvatar` sequence anywhere else is drift: six copies (bot
  and pet moves, bot teleport, mount, dismount, ride sync) skipped the furni notifications and
  the invoke. The ridden pet passes `notifyFurni: false` so one step does not trigger twice.
- **Which tile is "toward" or "away from" something is the map's** (`RoomMapModule.GetStepsToward`
  / `GetStepsAwayFrom`, straight steps, longer axis first). The chase and flee boxes used to do
  it with index arithmetic of their own, each differently. A box decides what the furni wants;
  the map says where that is; the furni module says whether it fits.
- **A bubble nobody typed is `RoomChatSystem.SayAsAvatarAsync`** with an `AvatarSpeech` (style,
  shout, whisper to one player, width): bot lines and orders, pet replies, the wired message
  box, the word a player gets before a wired kick or mute. Six places built those composers by
  hand, and only some of them filtered the text; the chat system filters all of it. It is
  deliberately not chat: no flood check, no commands, no chat log, no `PlayerChatEvent`.
- **A general event speaks the room's language, the listener translates.**
  `AvatarPerformsActionEvent` carries an `AvatarActionType` and the expression, dance, sign or
  posture it was; `WiredAvatarActionMatcher.TryTranslate` turns that into the wired editor's
  own numbering. The avatar module used to publish `WiredAvatarActionType` and map expressions
  onto it, with anything unknown counted as a wave.
