# Client features: Habbo's newer packet layouts

- [Introduction](#introduction)
- [The hello tail](#the-hello-tail)
- [On the session](#on-the-session)
- [Feature serializers](#feature-serializers)
- [room_dimmer_lights](#room_dimmer_lights)
- [trax_playlist_machine_id](#trax_playlist_machine_id)
- [pet_inventory_locations](#pet_inventory_locations)
- [avatar_collectibles](#avatar_collectibles)
- [paid_name_change](#paid_name_change)
- [avatar_management](#avatar_management)
- [Build 116 without a feature](#build-116-without-a-feature)
- [Build 140 without a feature](#build-140-without-a-feature)
- [Build 153 without a feature](#build-153-without-a-feature)
- [Not client capabilities](#not-client-capabilities)

## Introduction

From build 116 (protocol `FLASH34`) Habbo's client ends its hello with a list of **features**: the
newer layouts of Habbo's own packets it reads. A server that sees a name writes those packets the
new way for that connection; a client that sends no list reads the layouts it always did. The
one protocol therefore serves both.

| Feature | Constant | Server |
| --- | --- | --- |
| `avatar_collectibles` | `ClientFeatures.AVATAR_COLLECTIBLES` | implemented for numbered clothing, no NFT avatars, [below](#avatar_collectibles) |
| `avatar_management` (build 153) | `ClientFeatures.AVATAR_MANAGEMENT` | implemented, [below](#avatar_management) |
| `avatar_management_state` (build 153) | `ClientFeatures.AVATAR_MANAGEMENT_STATE` | implemented: no layout, a packet of its own, [below](#avatar_management) |
| `avatar_roster_capacity` (build 153) | `ClientFeatures.AVATAR_ROSTER_CAPACITY` | implemented, [below](#avatar_management) |
| `paid_name_change` | `ClientFeatures.PAID_NAME_CHANGE` | implemented: no layout, packets of its own, [below](#paid_name_change) |
| `pet_inventory_locations` | `ClientFeatures.PET_INVENTORY_LOCATIONS` | implemented, [below](#pet_inventory_locations) |
| `private_marketplace_offers` | `ClientFeatures.PRIVATE_MARKETPLACE_OFFERS` | nothing to gate: its one new layout, emerald offers (type 5), is never sent; the private marketplace is [below](#build-116-without-a-feature) |
| `room_dimmer_lights` | `ClientFeatures.ROOM_DIMMER_LIGHTS` | implemented, [below](#room_dimmer_lights) |
| `trax_playlist_machine_id` (build 137) | `ClientFeatures.TRAX_PLAYLIST_MACHINE_ID` | implemented, [below](#trax_playlist_machine_id) |

The names are in `Turbo.Primitives/Networking/Features/ClientFeatures.cs`.

## The hello tail

`ClientHelloMessage` is the connection's first packet:

| Field | Type | |
| --- | --- | --- |
| production | `string` | must be the revision the server serves (`IPacketProtocol.Revision`), or the client is disconnected |
| platform | `string` | `FLASH34` in build 116 |
| client platform | `int` | |
| device category | `int` | an older client's hello ends here |
| count | `int` | build 116 on |
| feature name | `string`, `count` times | |

`ClientHelloMessageParser` reads the tail only when bytes remain after the device category. The
count is bounded by what the packet holds and by `ClientFeatures.MAX_ADVERTISED` (64); a negative
count names nothing, a name longer than `ClientFeatures.MAX_NAME_LENGTH` (64) is dropped, and a
count with fewer names behind it than it says fails like any other short packet.

## On the session

`ClientHelloMessageHandler` hands the names to the session (`MessageContext.SetClientFeatures`),
which keeps only those in `ClientFeatures.KNOWN` and ignores the rest. They are read from
`ISessionContext.ClientFeatures` (a `FrozenSet<string>`, empty until the hello and for an older
client). The set belongs to the connection: nothing in a grain holds it.

## Feature serializers

A serializer takes a composer and nothing else, and its bytes are cached and shared by every
session a broadcast reaches (`ComposerPayloadCache`), so a serializer cannot ask who it writes
for. A feature's layout is a second serializer for the same composer type instead, registered in
the protocol's `FeatureSerializers` (feature name, then composer type), beside the plain one that
stays in `Serializers`:

```csharp
public IReadOnlyDictionary<
    string,
    IReadOnlyDictionary<Type, ISerializer>
> FeatureSerializers { get; } =
    new Dictionary<string, IReadOnlyDictionary<Type, ISerializer>>
    {
        {
            ClientFeatures.ROOM_DIMMER_LIGHTS,
            new Dictionary<Type, ISerializer>
            {
                {
                    typeof(RoomDimmerPresetsMessageComposer),
                    new RoomDimmerPresetsMessageComposerSerializer(
                        ids.Outgoing(MessageComposer.RoomDimmerPresetsMessageComposer),
                        keepFurnitureLights: true
                    )
                },
            }.ToFrozenDictionary()
        },
    }.ToFrozenDictionary(StringComparer.Ordinal);
```

`PackageEncoder` writes a composer with the feature serializer when the session has the feature
and the protocol has one for the composer's type, and with the plain serializer otherwise. The
cache keys bytes by serializer as well as composer, so the two layouts of one broadcast are held
apart. When two features a session has both register the same composer type, the feature whose
name sorts first (ordinal) writes it; none do today, and a packet two features change needs one
serializer that knows both.

To add a layout: write the serializer (the same class with a constructor flag when it differs by
a field, as the moodlight's does), register it under its feature with the header of the plain
one, and leave the plain serializer writing exactly what it wrote. An incoming packet a feature
changes needs nothing here when the older client already sent the field, as below.

## room_dimmer_lights

Each moodlight preset gains "keep furniture lights unchanged" (`DimmerPresetSnapshot.KeepFurnitureLights`).

| Where | Without the feature | With it |
| --- | --- | --- |
| `RoomDimmerPresetsMessageComposer`, each preset | `int id`, `int type`, `string color`, `int brightness` | the same, then `bool keepFurnitureLights` |
| `RoomDimmerSavePresetMessage` | `int presetId`, `int effectType`, `string color`, `int brightness`, `bool apply`, `bool` (always false), `int objectId` | the same bytes; the second `bool` is the flag |
| The furni's data | `state,presetId,effectType,#RRGGBB,brightness` | the same, with `,true` after it while the active preset keeps furni lights |

The save packet and the furni's data are not gated: an older client always sends false, and reads
only the first five parts of the data. The flag is stored with the preset in the item's `dimmer`
extra data section; a preset stored before it existed reads with it off, so nothing is migrated.

## trax_playlist_machine_id

Build 137 plays a sound machine and a jukebox beside each other, and of several sound machines the
one switched on last. A sound machine's list says which machine it is, so a client ignores the list
of another one.

| Where | Without the feature | With it |
| --- | --- | --- |
| `PlayListMessageComposer` | `int synchronizationCountMs`, `int count`, then each song: `int id`, `int lengthMs`, `string name`, `string author` | the same, then `int machineId` (the furni's item id) |
| `GetSoundMachinePlayListMessage` | no fields; answered by the first machine that plays | no fields; answered by every machine that plays |

The request names no machine, so the server cannot tell which one the client just started. A client
with the feature gets the list of every machine that plays and keeps its own. One without it would
play whichever list came last, so it gets one. `PlayListSongAddedMessageComposer` names no machine in
build 137 either. The rest is in [sound.md](sound.md#trax-machines).

## pet_inventory_locations

The pets tab also lists the player's pets standing in rooms, each with its room. The client reads
every pet through one parser (`PetData`), so the feature changes the three packets whose pet it
reads with its location:

| Composer | Without the feature | With it |
| --- | --- | --- |
| `PetInventoryEventMessageComposer` | `int totalFragments`, `int fragment`, `int count`, then each pet in the inventory | the same, the pets in rooms among them |
| `PetAddedToInventoryEventMessageComposer` | pet, `bool openInventory` | pet with its location, `bool openInventory` |
| `PetReceivedMessageComposer` | `bool boughtAsGift`, pet | `bool boughtAsGift`, pet with its location |

A pet is `int id`, `string name`, `int typeId`, `int paletteId`, `string color`, `int breedId`,
`int partCount`, `partCount` times (`int`, `int`, `int`), `int level`, `int rarityLevel`. Its
location follows the rarity level: `int roomId`, `-1` for a pet in the inventory, and only for a
room `string roomName`, `string roomDescription` (`PetDataSerializer.SerializeWithLocation`). A
pet joining the inventory or just bought is always `-1`.

`PetRespectNotificationEventMessageComposer` (`int respect`, `int petOwnerId`, pet) writes the pet
without its location for every client. Build 116 read a location there too; build 128 reads that
packet's `PetData` with `includesRoom: false`, and the port follows build 128.

`GetPetInventoryMessageHandler` asks the inventory for the list with locations
(`IInventoryGrain.SendPetInventoryWithLocationsAsync`) only for a session with the feature. The
inventory reads the player's placed pets from their rows and the rooms through
`INavigatorService.GetRoomsByIdsAsync` (a loaded room live, the rest from the room cache), and
puts them in the fragments by id among the others, with their rooms in
`PetInventoryEventMessageComposer.Rooms`. The plain serializer writes only the pets with no room,
so an older client's list stays the pets in the inventory whatever the composer holds.

Placing and picking up are told as before: `PetRemovedFromInventory` when a pet is placed, on
which build 116 keeps the pet, marks it as in the room it is in and asks for the list again, and
`PetAddedToInventory` (ending `-1`) when it comes back. A placed pet's row is written on the
room's next hand-over, so its level in the list can trail the room by a moment; a rename is
written at once.

## avatar_collectibles

Build 116's layout of the room's user packets. A user's info stand lists what they wear that is
a collectible: "NFT Avatar #id" and, per numbered piece of clothing, the name of the clothing
furni whose custom params hold the figure set, "#serial" and, for a series size above zero,
"/size" (`InfoStandUserView`). The block is `AvatarCollectiblesSnapshot`: `string nftAvatarId`
(empty for none), `int count`, then `count` times `int figureSetId`, `int serialNumber`,
`int seriesSize`; the client lists only an entry whose serial number is above zero.

| Composer | Without the feature | With it |
| --- | --- | --- |
| `UsersMessageComposer`, a real user (type 1) | ..., `int achievementScore`, `bool isModerator`, `int badgesRank` | ..., `int achievementScore`, `bool isModerator`, `string` (empty), the block, `int badgesRank`, `int homeroomStanding` |
| `UsersMessageComposer`, a pet or a bot | unchanged | unchanged |
| `UserUpdateMessageComposer`, each entry | `int id`, `int x`, `int y`, `string z`, `int headDirection`, `int bodyDirection`, `int jumpPower`, `string status` | the same, then `int homeroomStanding` |
| `UserChangeMessageComposer` | `int id`, `string figure`, `string sex`, `string customInfo`, `int achievementScore`, the block, `int badgesRank` | the same: not replaced |

- The client reads the string before the block and keeps nothing of it, so what it stands for is
  not known; it is written empty.
- `homeroomStanding` is what a real user is to the group whose homeroom the room is, whichever
  group they wear: 0 none, 1 owner, 2 admin, 3 member (`RoomGuildStandingType`). Build 116 reads
  the integer and keeps nothing of it; build 140 keeps it, which is how "Invite to group" in the
  info stand knows who is in the group. The room asks the group when a player walks in and again
  when the group says a rank changed, and the change goes out with the next `UserUpdate`. It is 0
  for pets and bots.
- **The integer in `UserUpdate` is tied to this feature by assumption.** Nothing in the client
  says which feature it belongs to. It is written under `avatar_collectibles` so that one name
  selects build 116's layout of all the room's user packets; should a build name the features
  apart, it moves.
- `UserChange` always had the block's place (an empty string and a zero count were written
  there), so it has one serializer and carries `UserChangeMessageComposer.Collectibles` for
  every client.
- **The entries are the numbered clothing in the user's figure.** A limited clothing furni has
  its number and series size in its stuff data, and binding it
  (`FurniturePurchasableClothingLogic`) uses the furni up, so both are kept with every figure
  set it gives: `player_figure_sets.serial_number` and `series_size`
  (`PlayerFigureSetSnapshot`), 0 for clothing that is not numbered, for a series size that is
  not known and for every row from before the columns (migration `AddFigureSetSerialNumbers`).
  The player grain owns the figure, so it reads which sets in it (`FigureRules.SetIdsOf`) the
  player owns with a number (`IPlayerClothingService.GetNumberedAsync`), in the figure's order,
  whenever the figure is set or fitted and when it activates, and hands them on as
  `PlayerSummarySnapshot.Collectibles`. The room takes them with the rest of the summary: on
  entry (`RoomPlayerAvatarSnapshot.Collectibles`, the Users packet) and in the `UserChange` a
  change of looks sends. A set without a number is not sent; owning a numbered set without
  wearing it shows nothing.
- **The first number a set is given is the one it keeps.** Two copies of one limited clothing
  furni carry two numbers and give the same sets. Binding the second uses it up like the first
  and changes nothing: the number a player has been shown wearing does not change under them.
  A set owned without a number (granted by staff, bound from an ordinary furni, or from before
  the columns) takes the number of the first numbered furni bound to it. Binding a numbered
  furni refits the player's look (`IPlayerGrain.RefitFigureAsync`, told, not awaited), which
  tells the room when a piece they already wear got its number; clothing taken away
  (`RevokeAsync`) loses its row and its number with it.
- **Still empty**: `nftAvatarId`. Turbo keeps no NFT avatars (the NFT wardrobe answers empty),
  so the id is never written and "NFT Avatar #id" never shows. Clothing granted without a furni
  (the admin panel's grant, the Morningstar import) has no number; nothing but binding a
  limited clothing furni gives one.

## paid_name_change

Build 116's paid name change: an established player picks a new name from the avatar editor or
their own profile, for a price, and keeps their old names reserved. The feature changes no
layout. It says the client has the window, and the window's offer and reserved names are never
asked for, so a session that names it is sent both after its `UserObject` in the answer to
`InfoRetrieve` (`InfoRetrieveMessageHandler`), which build 116 sends after login and again after
a change. A session without it is sent neither.

| Header | Direction | Message | Fields |
| --- | --- | --- | --- |
| 7730 | out | `PaidNameChangeOfferMessageComposer` | `int cooldownDays`, `int reservedNamesLimit`, `int credits`, `int activityPoints`, `int activityPointType`, `bool banned` |
| 7731 | out | `ReservedNamesMessageComposer` | `int count`, then each `int id`, `string name` |
| 7731 | in | `ReleaseReservedNameMessage` | `int id`; answered with 7731 |
| 7732 | in | `PurchaseNameChangeMessage` | `string name` |
| 7732 | out | `PaidNameChangeResultMessageComposer` | `short result` (`PaidNameChangeResultType`: 1 success, 2 invalid name, 3 in use, 4 reserved, 5 not allowed, 6 no Habbo Club, 9 banned), `string name` |

- **The rules** are `Turbo:Players:NameChange` (`NameChangeConfig`): `Enabled` (true; off, no
  offer is sent and the client says changes are unavailable), `CreditsPrice` and
  `ActivityPointsPrice` (0) in `ActivityPointType` (5, diamonds), `CooldownDays` (30) and
  `ReservedNamesLimit` (3, Habbo's "up to three of your old names"; 0 for no limit). The offer's
  days are those left since `players.name_changed_at`, rounded up.
- **Who may** is the client's own order: the permission node `name.change` (granted by default;
  without it the offer says banned and a change is 9), then the wait, then Habbo Club (6), then
  the reserved names at the limit. The client checks a name with `CheckUserName`, which answers 0
  for a free name to a player nothing stands in the way of
  (`IPlayerNameChangeService.MayChangeNowAsync`) and 6 to any other; build 153 says the check is
  for this ([below](#build-153-without-a-feature)).
- **A change** (`PlayerNameChangeService.ChangeNameAsync`) holds the name to a new player's rules
  (`PlayerNames.Check`, `PlayerNames.IsAllowedByHotel`: length, characters, blocked names, the word
  filter; else 2), charges the price under `player.name_change` and gives it back when the change
  fails, a price the player cannot pay being 5. The player grain writes it
  (`IPlayerGrain.ChangeNameAsync`) in one transaction with the wait, the limit and who holds the
  name checked again: another player's name is 3, another player's reserved name 4. The old name
  becomes a row of `player_reserved_names`; a reserved name of one's own is taken back out of
  them; a change of case reserves nothing.
- **A reserved name is held** like a player's own: every way of getting a name asks
  `FindNameHolderAsync` (sign-up, the web sign-up and its suggestions, the new user flow), so no
  one else takes it. Releasing one (`IPlayerGrain.ReleaseReservedNameAsync`) frees it at once.
- **The new name reaches** whatever keeps a copy through `PlayerGrain.PublishRenameAsync`: the
  directory; the presence, which renames the avatar in the room the player is in
  (`UserNameChanged`) and tells online friends; the inventory (its cached owner name, its pets and
  bots read again); each loaded room holding the player's furni, borrowed furni, pets or bots, or
  owned by them (`IRoomGrain.OnPlayerRenamedAsync`: the owner names, and a room of theirs
  publishes its info again); and the navigator's listings of their rooms.
- **Still showing the old name:** a player already in a room keeps the furni owner names they were
  sent until they enter again (no packet renames a furni's owner); a friend request sent before
  the change, in the receiver's list until their messenger loads again; a friend's messenger woken
  while the friend is offline, for up to `MessengerFriendRowsFreshSeconds`; a room's wired variable
  leaderboard entry for a player not in it, and a game lobby, until they end; trophies and other
  records already written.

## avatar_management

Build 153's avatar switcher: one person with several avatars, who lists them, makes another and
goes on as one of them without logging out. An avatar is a player like any other, with its own
name, wallet, inventory, rooms and friends. An **account** is the player who signed up and the
avatars made from it, which name that player in `players.account_player_id` (null for the first;
migration `AddAccountAvatars`). Every player from before is an account of their own.

The three names come together and each gates one thing:

- **`avatar_management`**: `UserObject` ends with the avatar's id, as a string, while the player
  may use the switcher; the client shows its button by it. Not there for anyone who may not, nor
  for another client.
- **`avatar_management_state`**: the session is sent 7793 after its `UserObject`, which says the
  same outright.
- **`avatar_roster_capacity`**: 7790 ends with one more integer.

| Header | Direction | Message | Fields |
| --- | --- | --- | --- |
| 7790 | in | `GetAvatarListMessage` | none |
| 7790 | out | `AvatarListMessageComposer` | `int count`, then each `string id`, `string name`, `string figure`; `int creatableSlots`, `int 0` (read and not kept), and with `avatar_roster_capacity` `int emptySlots` |
| 7791 | in | `CreateAvatarMessage` | `string name`, `string gender` (`M` / `F`), `string figure`, `string roomType` (always empty), `bool publicProfile`, `int requestId` |
| 7791 | out | `CreateAvatarResultMessageComposer` | `string id`, `string name`, `string figure`, `int requestId`; a refusal is the id (`CreateAvatarFailureType`: -1 too many avatars, -2 out of slots, -3 invalid name, -4 invalid figure, -5 identity not verified, 0 anything else) with an empty name and figure |
| 7792 | in | `SwitchAvatarMessage` | `int requestId`, `string avatarId` |
| 7792 | out | `SwitchAvatarResultMessageComposer` | `int requestId`, `string status` (`OK`, or `NOT_AVAILABLE`, `NOT_FOUND`, `BANNED`), `string ticket` (empty unless `OK`) |
| 7793 | out | `AvatarManagementStateMessageComposer` | `string avatarId`, `bool available` |

- **The rules** are `Turbo:Players:Avatars` (`AvatarsConfig`): `Enabled` (true), `MaxPerAccount`
  (5, the first player included) and `TicketMinutes` (5). `IPlayerAvatarService` keeps them, and a
  plugin may ask it.
- **Who may**: anyone while it is on, except a safety locked player and a system account. They are
  still sent their list (the client takes an empty one for a failure), with their free slots empty
  and none to make an avatar in. A safety lock set while the player is online is held to at once,
  but the button goes at their next login.
- **The slots** are `MaxPerAccount` less the avatars there are, never below 0: `creatableSlots` for
  a player who may, `emptySlots` for one who may not. Lowering the limit takes no avatar away.
- **Making one** is a sign-up (`IPlayerAccountService.CreateAsync` with
  `RegistrationSource.Avatar`): the name rules, the registration policies and
  `PlayerRegisteredEvent` are those of any new player. The figure is fitted to what a player
  without Habbo Club or sold clothing may wear. Two asked for at once are counted one after the
  other, under a lock on the account's first player. The new avatar has its name already, so of
  the [new user flow](onboarding.md) only the room step waits for it; it gets what the hotel gives
  any new player. Without a public profile, its `profile_hidden` is set.
- **Turbo never answers -1 or -5**: the limit is -2, which has the client ask for the list again,
  and Turbo keeps no email address to verify. A registration policy's refusal is 0, for which the
  client has only its general error.
- **Switching** is logging in again: the client is given a ticket for the other avatar, closes the
  connection and logs in with it. The ticket works once, for `TicketMinutes`, and replaces any the
  avatar had; the login checks bans, maintenance and login policies as ever. An avatar of another
  account, the player's own id and anything that is no id are all `NOT_FOUND`; a banned avatar
  (`BANNED`) gets no ticket.
- **A ban is an avatar's, not the account's**, and so is every limit counted per player. Signing in
  on the site or with a linked identity still plays the player it is linked to; the others are
  reached through the switcher.
- **The looks to start from** are the [hot looks](#build-153-without-a-feature).

## Build 116 without a feature

What build 116 added that no feature name gates. The packets are in the protocol's block for
newer-client packets:

| Header | Direction | Message | Fields |
| --- | --- | --- | --- |
| 7700 | in | `GetPetRetirementPriceMessage` | none |
| 7700 | out | `PetRetirementPriceMessageComposer` | `int credits` |
| 7701 | in | `RetirePetMessage` | `int petId` |
| 7701 | out | `PetRetirementResultMessageComposer` | `int petId`, `bool success` |
| 7702 | in | `RenamePetMessage` | `int petId`, `string name` |
| 7702 | out | `PetRenameResultMessageComposer` | `int petId`, `bool success` |
| 7710 | in | `RelinkTeleportMessage` | `int sourceItemId`, `int targetItemId` |
| 7710 | out | `TeleportRelinkResultMessageComposer` | `short result`: 0 linked, 1 not (`TeleportRelinkResultType`) |
| 7720 | in | `RequestFurniByRoomMessage` | none |
| 7720 | out | `FurniByRoomInventoryEventMessageComposer` | `int count`, then each room: `int roomId`, `string roomName`, `string ownerName`, `int doorMode`, `int furniCount` |
| 7721 | in | `PickUpAllItemsFromRoomMessage` | `int roomId` |
| 7721 | out | `PickUpAllItemsFromRoomResultEventMessageComposer` | `int roomId`, `bool success` |
| 7740 | in | `MakePrivateMarketplaceOfferMessage` | `int price`, `int furniKind`, `int count`, `count` times `int itemRef`, `int recipientId` |
| 7740 | out | `PrivateMarketplaceMakeOfferResultMessageComposer` | `int result` (`MarketplaceMakeOfferCode`, 7 not a friend) |
| 7741 | in | `GetPrivateMarketplaceOffersMessage` (received) | none |
| 7741 | out | `PrivateMarketplaceOffersReceivedMessageComposer` | the private offer list |
| 7742 | in | `GetPrivateMarketplaceOffersMessage` (sent) | none |
| 7742 | out | `PrivateMarketplaceOffersSentMessageComposer` | the private offer list |
| 7743 | in | `BuyPrivateMarketplaceOfferMessage` | `int offerId` |
| 7743 | out | `PrivateMarketplaceBuyResultMessageComposer` | `int result` (1 bought, 2 gone, 4 short of credits), `int offerId` |
| 7744 | in | `CancelPrivateMarketplaceOfferMessage` | `int offerId` |
| 7744 | out | `PrivateMarketplaceCancelResultMessageComposer` | `int count`, `count` times `int offerId`, `bool success` |
| 7745 | in | `CancelAllPrivateMarketplaceOffersMessage` (build 128) | none; answered with 7744 |
| 7750 | in | `TurnToMessage` | `int x`, `int y` |

- **Retirement** deletes a pet in the inventory for good (`IInventoryGrain.RetirePetAsync`, cause
  `pet.retire`). `Turbo:Inventory:PetRetirementCreditsPrice` (default 0) is charged first and given
  back when the delete fails; a player who cannot pay keeps the pet. The client only shows the
  number, so whether Habbo charges or pays it is not known: Turbo charges. A pet standing in a
  room is refused; the client offers retirement for none.
- **Rename** is the owner's alone. A pet standing in the room the player is in is renamed by the
  room (`IRoomGrain.RenamePetAsync`: the room sees it leave and arrive under the new name, and
  the row is written before the answer); any other is asked of the inventory
  (`IInventoryGrain.RenamePetAsync`). Both hold the name to the rules a new pet's name is held to
  (`PetNames.Validate`), and the room refuses a dead monsterplant waiting to be revived, for
  which the client hides the button. A pet standing in another room is not renamed from afar.
- **Teleport relink** pairs two teleporters with each other from the info stand of one. Both
  must stand in the room the player is in, be teleporters proper (logic `teleport`; not a room
  linker), be different items and be the player's own, neither lent by the Builders Club nor
  temporary: what the client offers. It is a `RelinkTeleportInteraction` on the first one
  (`FurnitureTeleportLogic`), and the dialog is answered whatever came of it; the client shows
  no reason for a refusal. The client shows the button and lists a target only for a furni
  whose furnidata says `canrelink`, which the generated FurnitureData.json
  (`FurnitureDataWriter`) writes for a teleporter; the server trusts none of that and checks
  for itself. The rules for the halves they were paired with before are in
  [the teleporter rules](rules/room-objects.md#teleporters).
- **The marketplace search** gains a sixth int, the "Type" filter (`MarketplaceOfferSourceType`:
  0 all, 1 collectibles, 2 furni), read when present; the client filters nothing itself. In Habbo
  the collectibles are its NFT offers; Turbo has none, so they are the limited editions (a floor
  furni with a serial number) and furni everything else. Build 116's emerald (NFT) offers, the
  configuration's seven NFT fields and its emerald packets are Habbo's alone: Turbo sends no
  offer of type 5 and no tail, which leaves the client's emerald selling off.
- **A private marketplace offer** is made to one friend (`IMarketplaceService.MakePrivateOfferAsync`):
  what a public posting requires, and a recipient who is one of the seller's friends and not the
  seller, else result 7. It is kept in `marketplace_offers` with its `recipient_player_id` and stays
  out of everything public: the search, the item stats and the averages (a sale between friends
  is at any price), the next cheapest offer of a lost purchase, the seller's public lists, the
  public recall all and clear history. It does not expire, because the client offers no take back
  for an expired one: it is open until its recipient buys it (`BuyPrivateOfferAsync`, as a public
  purchase, at its price in credits) or its seller takes it back (`CancelOfferAsync`, as a public
  one; the answer names the one offer). Build 128's "Recall all" on "My private offers" (7745)
  takes back every open private offer of the seller's, those past the list's limit included
  (`CancelAllPrivateOffersAsync`, as the public recall all does the public ones); the answer
  names each offer taken back and succeeds also when there was none, and the client then asks
  for the list again. A sale's revenue waits with the public ones and is paid out by the
  earnings vault. The lists (`GetPrivateOffersAsync`, newest first, at most
  `OfferListLimit`): made to the player and open (7741), made by them, open and sold (7742).
  The private offer list is, per offer, `int recipientId`, `int sellerId`, then the public row
  without its offer count; its parser reads types 1 to 4 only. The client builds the two pages
  itself next to `marketplace_offers` and names the players from its own friend list.
- **Door mode 7, friends only** (`RoomDoorModeType.FriendsOnly`) is saved by the room settings
  like any other door. The owner, rights holders (in a group's homeroom, whoever the group gives
  rights), staff with `room.enter.locked` or control of every room, a teleporter arrival and the
  owner's friends walk in; anyone else is answered as a room that takes no visitors is
  (`CantConnect` with `NoEntry`, then `CloseConnection`), because the client asks nothing before
  it tries the door. The room stays listed in the navigator.
- **The inventory's By Room tab** lists the rooms where the player's own furni stand and sends
  all of them home from one. The client has the tab only when its configuration sets
  `enable_furni_by_room_fetching`, asks for the list at most every 20 seconds and sorts it by
  count itself. The list (`IInventoryGrain.GetFurnitureRoomsAsync`) is counted from the rows,
  which placing and picking up write at once, so borrowed and temporary furni are not in it; it
  holds the `Turbo:Inventory:FurniByRoomMaxRooms` rooms (default 500) with the most, and each
  room's name, owner and door come from the navigator, which leaves out a room that no longer
  exists. A room that hides its owner names none, except to the owner: the client tells "Your
  rooms" from "Other rooms" by the name. Turbo has no frozen rooms, the client's door mode 6,
  which refuses the pick-up before it is sent.
- **"Pick up furni from here"** asks the rows first how many of the player's furni stand in the
  room (`GetFurnitureCountInRoomAsync`), so a room id the client makes up loads no room. Then the
  room sends them home as `:pickall` does (`IRoomGrain.PickUpAllOwnedFromAfarAsync`, cause
  `room.pickall_by_room`), loading its furni when nobody is in it; borrowed and temporary furni
  stay. The handler asks the inventory and then the room, because the room awaits the inventory
  when it hands the furni over. The client waits 15 seconds for the answer: `success` is true once
  nothing of the player's is left there (also when nothing was), false when the room failed, and
  on success the client asks for its list again.
- **Drag to turn**: a player presses on their own avatar, holds and drags it round; letting go
  sends the tile next to the avatar in the direction the client shows (7750). The room turns the
  avatar whole, head and body, where a look (`LookToMessage`, a click on a tile) turns only the
  head for a target ahead or one octant off (`IRoomGrain.TurnToAsync`). A floor sitter keeps a
  look's rule: a diagonal turns the head onto it and the body to the straight direction clockwise
  of it. A walking avatar is not turned; one held by a seat or bed, or lying down, is not turned
  either, but its update is sent all the same, as it is for every turn: the client drew the turn
  before it sent it, and the update turns its drawing back where the room did not turn the
  avatar. The target may lie off the map, for an avatar at the edge turning outwards.
- **The sit status says whether the sitter may stand up**, which every client reads and build 116
  needs: `sit 0.55 1` on the floor, `sit 0.55 0` on a seat (Habbo's: `/sit 1.2 0/` on a seat). The
  client calls the last token `canStandUp`: it shows the own avatar menu's Stand button and lets
  build 116 drag only a floor sitter round. Turbo wrote the height alone, so a floor sitter had no
  Stand button and stood up only by walking.
- **The furni area menu** (a right click on the room lists the furni under the cursor, to select
  one) is the client's alone: it sends nothing new.

## Build 140 without a feature

Build 140 names no new feature either. What it added to a packet there was is a tail the client
reads while bytes are left, so it always goes out and an older client ignores it.

- **Group invitations and the groups window** are packets of their own, 7760 to 7767
  ([groups.md](groups.md#invitations)). A row of the members window's invited list ends with the
  invitation's id.
- **`AccountPreferences`** ends with `int keyboardLayout` (`KeyboardLayoutType`: 0 QWERTY, 1 AZERTY,
  2 QWERTZ) and `int wiredVolume` (0 to 100). The player sets the first with
  `SetKeyboardLayoutMessage` (7786) and the second with a fourth `int` of `SetSoundSettings`; a
  client that sends three leaves the wired volume as it was. The server only keeps them.
- **`ConfigurationItemStates`** ends with a `bool` nobody reads and `bool photosDisabled`, which
  closes the camera. A switched-on Camera Disabler (`conf_camera_disable`) sets it.
- **The integers build 116 left unexplained** in `Users` and `UserUpdate` are the user's standing
  in the homeroom's group, [above](#avatar_collectibles).

## Build 153 without a feature

- **`CheckUserName`** may end with a `bool`, true when the paid name change asks. The answer then
  ends with a `bool` true, which the client gives to the window that asked; any other answer is
  as it was. What the name is for decides whether a free one is 0 or 6 (`NameCheckPurpose`): the
  paid change by its own rules alone; any other check from a client with `avatar_management`, the
  new user flow's name or another avatar's, by whether the name step is to do or the account has a
  slot; a check from an older client, which doesn't say, by either of the first two. The player's
  own name is free to them, but taken for another avatar.
- **`GetHotLooks`** also fills the avatar switcher, which can make no avatar of a gender it has no
  look for. A client with `avatar_management` is therefore always sent one of each, first in the
  list: the hotel's own (`Turbo:Players:HotLooks`), else the look a player wears when given none.

## Not client capabilities

[Client capabilities](client-capabilities.md) are Turbo's own extensions, outside Habbo's
protocol: a client asks for them after login in `TurboClientCapabilitiesMessage` (header 19900),
they are versioned and negotiated, the presence grain keeps what was accepted, and they add
packets Habbo does not have. Client features are Habbo's: named before login in the hello, never
answered, kept on the connection, and they only choose between two layouts of a packet Habbo
already has. A client may have either, both or neither.
