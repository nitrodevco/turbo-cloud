# Contracts: The Hotel API

- [Introduction](#introduction)
- [Where it comes from](#where-it-comes-from)
- [Where each member may be called from](#where-each-member-may-be-called-from)
- [The areas](#the-areas)
    - [Identity links](#identity-links)
    - [Wallet rules](#wallet-rules)
    - [Earnings a player collects](#earnings-a-player-collects)
- [FakeHotel](#fakehotel)
- [Why the fake cannot drift](#why-the-fake-cannot-drift)
- [Adding to it](#adding-to-it)

## Introduction

`IHotel` (`Turbo.Contracts.Hotel`) is the running hotel as a plugin uses it: its players, rooms,
wallets, inventories, catalog, notices and clock. A plugin takes it by constructor and never needs
a grain, a session or a table for the everyday actions. Its tests use `FakeHotel`
(`Turbo.Testing`), the same API in memory with the same rules, and assert on what the plugin did.

Without it, every plugin that wanted tests wrote its own adapter: an interface of the hotel actions
it uses, a host class over `IGrainFactory.GetPlayerWalletGrain`, `ISessionGateway`,
`GetRoomDirectoryGrain` and `TurboDbContext`, and a fake. Those adapters were the same verbs over
and over (send to a player, pay, find a player, names of players, who is online, give furni, give a
badge, whisper, the room's owner, public rooms, club). They are this API now.

```csharp
public sealed class DailyBonus(IHotel hotel)
{
    public async Task PayAsync(PlayerId player, CancellationToken ct)
    {
        var day = hotel.Clock.GetUtcNow().ToString("yyyyMMdd");
        var paid = await hotel.Wallet.CreditAsync(player, "credits", 50, $"bonus:{player}:{day}", "bonus.daily", ct);

        if (paid == WalletOutcome.Done)
            await hotel.Notify.AlertAsync(player, "bonus.paid", "You got %0% credits!", ["50"], ct);
    }
}
```

```csharp
[Fact]
public async Task A_bonus_is_paid_once_a_day()
{
    var hotel = new FakeHotel();
    var alice = hotel.Players.Add("Alice", online: true);
    var bonus = new DailyBonus(hotel);

    await bonus.PayAsync(alice, ct);
    await bonus.PayAsync(alice, ct);

    hotel.Wallet.AssertCredited(alice, "credits", 50);
    hotel.Notify.AssertAlerted(alice, "bonus.paid");

    hotel.Clock.Advance(TimeSpan.FromDays(1));
    await bonus.PayAsync(alice, ct);

    hotel.Wallet.AssertCredited(alice, "credits", 100);
}
```

## Where it comes from

- Any class the plugin's assembly declares (a command, a message handler, a web route, an admin
  page, a room listener) takes `IHotel` by constructor, like any host service.
- A service the plugin registers itself in `ConfigureServices` takes it too: the host puts the
  hotel in every plugin's own container.
- It is DI only. There is no static `Hotel.Wallet`: plugins load in their own load contexts and a
  static would be state shared across them.

## Where each member may be called from

Every member carries `[HotelCall(...)]`, and its guide is this table. The rule test
`HotelApiTests` fails a member without one.

| Context | Means | Members |
| --- | --- | --- |
| `Anywhere` | in memory; fine inside any turn | `Players.OnlineIds`, `Wallet.CurrencyExists`, `Inventory.FindFurniture`/`Furniture`, `Catalog.Offers`/`OffersOf`, `Clock` |
| `NotFromItsGrain` | asks the grain of the player or room it is given; never await it inside that grain's own turn (a room's listener or command awaiting its own room waits on itself) | sends, whispers, kicks, room players, room furni, bots, current room, club, permissions, wallet changes and balances, furni grants, badges, alerts and notifications, wired events, room holds and watches |
| `OffGrain` | reads the database (or waits on other plugins); never inside a room's turn (listener, command, furni logic): copy what you need out of the turn and read it after | player and room reads, search, toplists, public rooms, circulation, catalog edits and publish, staff notices |

## The areas

| Area | Members |
| --- | --- |
| `Players` | `GetAsync(id)`, `FindAsync(name)` (any case), `NamesAsync(ids)`, `SearchAsync(prefix, take)` (at most 50), `OnlineIds()`, `CurrentRoomAsync(id)`, `ClubAsync(id)` (active, streak days), `OnlineTimeAsync(id)` (time online in all and in the session running now; the total is saved as a session goes, every `Turbo:Players:AchievementOnlineIntervalSeconds`, and counts from the version that added it), `RespectsAsync(id)` (respects received from players, the infostand's figure, and given to players; pets' not counted), `HasPermissionAsync(id, node)`, `TopByAsync(stat, take, skip)` (respects, achievement score or a currency's balance; at most 100; system accounts never ranked), `CountAsync(activeSince)` (logged in since then or online now; all with null; system accounts not counted), `RecentAsync(activeSince, take, skip)` (the same players, last login first, at most 100, each with their look and whether online), `FindByIdentityAsync(provider, id)`, `LinkIdentityAsync(id, identity, replace)` and `UnlinkIdentityAsync(id, provider)` (see below), `SendAsync(id, message or composer)` (false when offline) |
| `Rooms` | `GetAsync(id)` (name, owner, owner's name, on the public list), `PublicIdsAsync()`, `PlayersAsync(id)`, `FurniAsync(id)` (the floor furni a player there can see: item id, definition, tile; none when no one is in it), `SendAsync(id, message or composer)` and `WhisperAsync(id, player, text)` (false, and the room not loaded, when no one is in it), `KickAsync(id, player, by)` (as `by` would kick from the client: the room's kick setting, rights and ranks decide; false when the player is not there or `by` may not kick them), `UseHandItemAsync(id, player)` (one sip or bite of the drink or food in their hand; false when they are not there, carry nothing or carry what can only be held, a hand item above 999), `InvokeFurniLogicAsync(id, itemId, message)` (a message to your own furni logic there, `docs/plugin-wired.md`), `LoadAsync(id)`, `HoldAsync(id, holder, lease)` and `ReleaseAsync(id, holder)` (keep a room no one is in loaded and awake), `WatchAsync(player, id, envelope, lease)` and `UnwatchAsync(player, id)` (send a player another room inside your message: its entry view, then its packets); holds and watches are your plugin's, end on their own and when it unloads (`docs/plugin-room-watch.md`) |
| `Bots` | The bots placed in rooms, told what to do as a wired bot action tells them: `InRoomAsync(room)` (id, name, motto, owner, tile), `SayAsync(room, bot, text, shout)`, `WhisperAsync(room, bot, player, text)`, `WalkToAsync(room, bot, x, y)`, `WalkToFurniAsync(room, bot, itemId)`, `GestureAsync(room, bot, gesture)` (wave, blow a kiss, laugh, cry, jump), `DanceAsync(room, bot, 0-4)`, `SignAsync(room, bot, 0-17)`, `SetMenuAsync(room, bot, items)` (links and navigator searches in the bot's menu, in place of those it had and after its owner's own buttons; kept until the bot is picked up or the room unloads; false when a label or target is blank or holds a comma). A bot says at most ten lines in five seconds and every line goes through the room's word filter; in a room no one is in there are no bots out and every order answers false (the room is not loaded for it) |
| `Wallet` | `CurrencyExists(name)`, `BalanceAsync`, `CreditAsync` and `DebitAsync(player, currency, amount, reference, cause)` |
| `Inventory` | `FindFurniture(name)`, `Furniture(id)`, `GrantFurnitureAsync(player, definition, cause)`, `GrantFurnitureAsync(player, definition, reference, cause)` (once per reference: `Granted`, `AlreadyGranted`, `Refused`), `HasBadgeAsync`, `GiveBadgeAsync` (false when they had it) |
| `Catalog` | `Offers(page)` (the live catalog), `OffersOf(definition)` (a furni's live offers on pages every player sees), `CirculationAsync(definitions)` (held by players, system accounts left out), `MoveOfferAsync`, `SetPageExpiryAsync`, `PublishAsync` (the panel's catalog editor, with its checks and history) |
| `Notify` | `AlertAsync(player, textKey, defaultText, parameters)` (the hotel's alert, its text from the hotel's texts), `NotificationAsync(player, type, parameters)` (a client notification whose `notification.<type>` variable the hotel or the plugin's `external_variables.json` has), `StaffNoticeAsync(notice)` (`docs/plugin-notices.md`) |
| `Navigator` | `Public`: the navigator's Public tab through the admin panel's own editor. `CategoriesAsync()` (every category in order, hidden ones too, its key, name, shown, opens closed, thumbnails, staff picks, rooms in order); `EnsureCategoryAsync(key, defaults)` makes the plugin's category under `key` (`<plugin-key>:<name>`, `HotelPublicKey`) once, from `defaults` (name, shown, opens closed, thumbnails, rooms), and after that answers it as staff left it, so call it every start; `AddRoomAsync(key, room, first)` (false when it is in it), `RemoveRoomAsync(key, room)` (false when it was not), `OrderRoomsAsync(key, rooms)` (every room once). Only the plugin's own categories, by key; a missing key, a room that does not exist or a bad order throws `ArgumentException`. Each change is in the command log as the plugin's (source `plugin`); players see it with their next search. To order a category's rooms at search time instead (busiest first), see `IPublicRoomOrder` in `docs/plugin-policies.md` |
| `Wired` | `FireAsync(room, event, triggerer)` and `FireForPlayerAsync(player, event)`: a plugin's wired event for its own triggers (`docs/plugin-wired.md`); false, and the room not loaded, when no one is in it |
| `Status` | `Current`: whether the hotel is open (`HotelAvailabilitySnapshot`: `Phase` `Open`, `MaintenanceScheduled`, `Maintenance`, `ShutdownScheduled` or `ShuttingDown`, `AtUtc` when a countdown ends, its `Reason`, `BlocksLogin` while it is closed to players without `hotel.maintenance.bypass`), in memory; each change (scheduled, called off, run out) is a `HotelAvailabilityChangedEvent` (`Previous`, `Current`) a plugin's `IEventHandler<T>` hears (`docs/plugin-policies.md`) |
| `Clock` | a `TimeProvider`: the hotel's time; `FakeHotel.Clock` moves only when the test moves it |

Reads are query methods with their own limits, not `DbSet`s: a plugin never builds a query on a
core table, so a core table can change without breaking it.

### Identity links

A player signs in to the public site with the Discord account linked to them (`docs/public-site.md`).
A plugin that proves a Discord account belongs to an existing player (an imported account's
returning owner: a code shown in the hotel, a staff check) links it with
`LinkIdentityAsync(player, HotelIdentity.Discord(id, name), replace: false)`: `Linked`,
`AlreadyLinked`, `TakenByAnother` (another player has it), `PlayerHasAnother` (the player has
another Discord account), `NoSuchPlayer` or `Unsupported` (a service the hotel keeps no links for;
`discord` is the one). An identity is one player's and a player has one of each service, as the
database's unique indexes keep it. `replace: true` is staff's override: it moves the identity from
whoever had it and drops the player's other one; the plugin gates the route or command that asks
for it with a permission node (`docs/permissions.md`). A link made raises
`PlayerIdentityLinkedEvent`. The plugin's proof is its own: the hotel takes the link as given.

### Wallet rules

A currency is named as in the hotel's currency types, in any case. Every change is keyed by a
reference of the plugin's (`<plugin-key>:<id>`, at most 128 characters), so a retry after a crash
cannot pay twice, and is recorded in the movement log under the plugin's cause code
(`docs/movements.md`). `Done`, `AlreadyDone` (made before under that reference; treat it as done)
or `Refused` (no such currency, an amount below 1, a balance that cannot cover a debit or would
overflow; no receipt is kept, so the same reference can go through later). A credit and a debit
keep apart receipts: a debit under a credit's reference takes it back, once. A blank reference, one
too long or one starting with `#op:`/`#debit:` throws (`HotelReference.ThrowIfInvalid`): that is a
bug in the plugin, not something a player did (`docs/wallet-idempotent-credit.md`).

A furni grant takes a reference the same way when giving it twice would be wrong (a prize, a
claim, a reward a retry may ask for again): the item and its receipt (`furniture_grant_receipts`,
per player and reference) are written in one transaction, so a repeat makes nothing and answers
`AlreadyGranted`, and the reference is the movement's cause ref in the movement log. The grant
without a reference stays for things given once per call.

### Earnings a player collects

`Wallet.CreditAsync` pays into the purse at once. What should wait in the client's earnings window
until the player claims it goes into the earnings vault, in one of two ways:

- **Deposit it** as it is earned: `IIncomeRewardService.DepositAsync(player, category, type, amount,
  reference, ct)` (a host service, taken by constructor). The hotel keeps it, tells an online player
  and pays it when claimed, also once the plugin is gone. Prefer this.
- **Declare an `IIncomeRewardSource`** for earnings the plugin keeps itself: a table of its own, or a
  share worked out when asked. There is nothing to register: the class is found as the plugin loads,
  built with the plugin's services, and removed as it unloads. It must be public, concrete and top
  level.

```csharp
public sealed class ArcadeEarnings(IHotel hotel, ArcadeWins wins) : IIncomeRewardSource
{
    public VaultRewardCategoryType Category => VaultRewardCategoryType.Games;

    public async Task<ImmutableArray<IncomeRewardSnapshot>> GetRewardsAsync(PlayerId player, CancellationToken ct) =>
        [.. (await wins.UnpaidAsync(player, ct)).Select(win => new IncomeRewardSnapshot
        {
            RewardCategory = Category,
            RewardType = VaultRewardType.Credits,
            Amount = win.Credits,
            ProductCode = "",
        })];

    public async Task<bool> ClaimAsync(PlayerId player, CancellationToken ct)
    {
        foreach (var win in await wins.UnpaidAsync(player, ct))
        {
            // One reference per win: a claim made twice, or again after a crash, pays it once.
            if (await hotel.Wallet.CreditAsync(player, "credits", win.Credits, $"arcade:win:{win.Id}", "arcade.win", ct)
                == WalletOutcome.Refused)
                return false;

            await wins.MarkPaidAsync(win.Id, ct);
        }

        return true;
    }
}
```

- The categories are the window's own (`VaultRewardCategoryType`). Several sources may share one: a
  claim asks each of them. Every row is of its source's category, or its claim button does not pay it.
- Two claims may run at once (Claim All and a category's button), and the player may try a failed one
  again: pay each earning under a reference of its own, as above.
- A source that throws is logged. The player still sees and is paid every other earning, and the claim
  is answered as failed, so the client lets them try again.
- When the plugin unloads its rows leave the window. They are the plugin's to keep, and are back when
  it is.

## FakeHotel

A plugin's tests usually reach it through a test hotel, which loads the plugin as the server
does and gives it this `FakeHotel` as its hotel (`docs/plugin-testing.md`); on its own it tests one
class of a plugin.


`new FakeHotel()` (optionally from a start time) holds what the test adds and records what the
plugin does:

- set up: `Players.Add(name, online)` (a `FakePlayer` whose `IsSystemAccount`, `Respects`, `HandItem`,
  `AchievementScore`, `Club`, `LastLoginAt` and `Permissions` the test sets; it passes as its `PlayerId`),
  `Rooms.Add(name, owner, isPublic)`, `Rooms.Enter(room, player)`, `room.AddFurni(definition, x, y)`, `Bots.Add(room, name, owner, x, y)` (a `FakeBot` whose tile, dance, sign, menu and gestures are what it was told; a walk arrives at once), `Wallet.Set(player, currency,
  amount)`, `Wallet.AddCurrency(name)` (credits, duckets and diamonds are there), `Inventory.AddFurniture(name)`,
  `Inventory.Hold(...)`, `Catalog.AddOffer(...)`, `Status.Set(snapshot)` (open until then),
  `Navigator.Public.AddStaffCategory(name, rooms)` (a staff one; a test changes any `FakePublicCategory`'s
  name, shown, rooms as staff would); ids count up from 1, or from `Players.NextId`,
  `Rooms.NextId` and `Inventory.NextFurnitureId` when the test sets them;
- fail: `Wallet.FailNext(count, throws)` and `Inventory.FailNext(count, throws)` make the next
  credits, debits, grants or badge gifts fail as a hotel write that failed does (refused, nothing
  changed, no receipt kept, so a retry under the same reference goes through), or throw the
  exception given, as a crash mid-call does;
- read back: `Bots.Lines` / `Bots.SaidBy(bot)`, `Players.SentTo(player)`, `Players.Identities`, `Rooms.SentTo(room)`, `Rooms.WhispersTo(player)`,
  `Rooms.Kicks`, `Rooms.HandItemUses`, `Wallet.Movements`, `Inventory.Grants`, `Notify.Alerts`, `Notify.StaffNotices`,
  `Catalog.Publishes`, `Wired.Fired`, `Navigator.Public.All` / `.Category(key)` (a room in a shown
  category is on `Rooms.PublicIdsAsync`, as on a hotel);
- assert: `Wallet.AssertCredited/AssertDebited/AssertUntouched`, `Players.AssertSent<T>/AssertNothingSent`,
  `Rooms.AssertSent<T>/AssertWhispered`, `Bots.AssertSaid`, `Rooms.IsHeld(room)`, `Rooms.Watching(player)`,
  `Rooms.WatchEnvelope(player, room)` (a `FakeRoom`'s `Banned` and `DoorClosed` keep a watcher
  out), `Inventory.AssertGranted/AssertHasBadge`,
  `Notify.AssertAlerted/AssertNotAlerted`, `Wired.AssertFired<TEvent>/AssertNothingFired`. A failure throws `HotelAssertionException` with what
  happened instead, so it works in any test framework.

`Turbo.Testing.dll` ships in the server's bin folder beside `Turbo.Contracts.dll`; a plugin's test
project references it from `$(TurboBin)` (the template's does).

## Why the fake cannot drift

`Turbo.Tests/Hotel/HotelContract.cs` is one set of scenarios (wallet references and refusals,
names in any case, search, toplists without system accounts, rooms no one is in, grants and
circulation, grants under a reference, badges, sends to offline players) run twice: `FakeHotelContractTests` on `FakeHotel`,
`HostHotelContractTests` on the host's implementation over a database and the real wallet,
inventory and badge grains. A rule changed in one and not the other fails one of them. Holds and
watches live in the room and presence grains, which that host world fakes: their rules are tested
on the grains (`RoomHoldTests`, `PresenceRoomWatchTests`, `PluginRoomLeaseTests`) and on the fake
(`FakeRoomWatchTests`), both from the same `RoomWatchLimits`.

## Adding to it

Add a member when two plugins need the same hotel action, not before: the API is small on
purpose. A new member gets its `[HotelCall]`, the host's implementation in `Turbo.Main/Hotel`, the
fake's in `Turbo.Testing`, a contract scenario, and a line in the table above. Each area is its own
registration (`AddTurboHotel`), so a host can put another implementation of one area in front.
