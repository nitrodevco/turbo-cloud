# Grains & Orleans

- [Introduction](#introduction)
- [Grains in Five Minutes](#grains-in-five-minutes)
- [Turns](#turns)
    - [Code That Runs in a Room's Turn](#code-that-runs-in-a-rooms-turn)
    - [Never Wait on Yourself](#never-wait-on-yourself)
- [Where Each Hotel Call May Be Made](#where-each-hotel-call-may-be-made)
- [Reaching a Grain Directly](#reaching-a-grain-directly)
- [Keeping State in a Plugin](#keeping-state-in-a-plugin)
- [Grains of a Plugin](#grains-of-a-plugin)
    - [What Waits for a Restart](#what-waits-for-a-restart)
    - [What a Plugin's Grain Can Take](#what-a-plugins-grain-can-take)
    - [When the Plugin Stops](#when-the-plugin-stops)
    - [What to Know Before You Ship One](#what-to-know-before-you-ship-one)

## Introduction

Turbo runs on [Orleans](https://learn.microsoft.com/dotnet/orleans/): each player, room, wallet
and inventory is a **grain**, a small object with its own state that Orleans keeps in memory while
it is used. You can write a whole plugin without naming a grain, through the
[hotel API](hotel-api.md), but you can't write a correct one without knowing the one rule grains
impose: **a grain does one thing at a time**. This page explains that rule and what it means for
the code you write.

For how core configures and uses Orleans (storage, streams, the silo), see
[Orleans Internals](orleans.md).

## Grains in Five Minutes

- A grain is keyed by an id: room `42` is always the same grain, wherever it is called from.
- It is activated on demand, the first time it is called, and collected when it has been idle a
  while. You never create or destroy one.
- It handles **one call at a time**. A call waits until the grain is free; inside a call, the
  grain's state is yours alone, with no locks.
- Calls are asynchronous messages. Awaiting a grain from another grain is normal and cheap.

## Turns

A grain's handling of one call, from start to finish, is a **turn**. While a room is in a turn,
everything else that wants that room waits: other players' clicks, timers, wired.

### Code That Runs in a Room's Turn

Several kinds of plugin code are called by the room itself, inside its turn:

- [furni logic](furni-logic.md) hooks and their scheduled runs;
- [wired boxes](plugin-wired.md);
- [room event listeners](plugin-room-events.md);
- [chat commands](commands.md) typed in the room (not operator commands);
- room arrival and avatar effect [policies](plugin-policies.md).

This code reads the room's state directly and in memory: its users, its floor, its furni. Keep it
quick, because the room waits for it.

### Never Wait on Yourself

> [!WARNING]
> Code in a room's turn must never await a call back into the **same** room. The call waits for
> the turn to end, and the turn waits for the call: the room hangs until Orleans times the call out.

So a room listener must not await `hotel.Rooms.PlayersAsync(itsOwnRoom)`, and a command must not
await `hotel.Rooms.SendAsync(theRoomItWasTypedIn, ...)`. Use what the turn gives you instead
(`IRoomTurn`, `ICommandRoom`), which acts on the room in place. Calling **another** grain is fine:
a player's wallet, their inventory, another room.

The database is the other thing a turn must not wait on. Copy what you need out of the turn and
read the database after, from a handler, a web route or a task.

## Where Each Hotel Call May Be Made

Every member of the hotel API says where it may be called from with `[HotelCall]`
([`Turbo.Contracts/Hotel/IHotel.cs`](../Turbo.Contracts/Hotel/IHotel.cs)):

| `HotelCallContext` | Means | Examples |
| --- | --- | --- |
| `Anywhere` | In memory. Fine in any turn. | `Players.OnlineIds`, `Wallet.CurrencyExists`, `Clock` |
| `NotFromItsGrain` | Asks the grain of the player or room it is given. Never await it inside that grain's own turn. | sends, whispers, wallet changes, badges, alerts |
| `OffGrain` | Reads the database. Never inside a room's turn. | player and room reads, search, toplists |

Your editor shows the attribute on each member; [Contracts: The Hotel API](hotel-api.md) lists them
all.

## Reaching a Grain Directly

Plugin classes can take `IGrainFactory` by constructor, as core's own commands do, and core's
grain interfaces are in `Turbo.Primitives`:

```csharp
public sealed class PlayerNames(IGrainFactory grains)
{
    public Task<ImmutableDictionary<PlayerId, string>> OfAsync(List<PlayerId> ids, CancellationToken ct) =>
        grains.GetPlayerDirectoryGrain().GetPlayerNamesAsync(ids, ct);
}
```

Prefer `IHotel` when it has what you need: it keeps the same rules as the grains, says where each
call may be made, and has an in-memory twin, `FakeHotel`, for your tests. A grain interface has
neither, and changes with core.

## Keeping State in a Plugin

Most plugins need no grain of their own. Keep a plugin's state:

- in memory, in a singleton service the plugin registers, for what can be rebuilt (a cache, a
  leaderboard read at start);
- in the plugin's own tables, for what must survive a restart ([Database](database.md#a-plugins-tables));
- in a furni's state or extra data, for what belongs to one furni ([Furni Logic](furni-logic.md)).

A singleton is shared by every call that reaches it at once (handlers run side by side), so guard
its state as you would any shared object.

## Grains of a Plugin

A plugin may declare grains when its state belongs to one thing at a time (a match, an auction, a
player's progress) and many calls change it at once. It says so in its `manifest.json`:

```json
{ "Name": "Auctions", "Key": "auctions", "Version": "1.0.0", "Author": "you", "Grains": true }
```

```csharp
public interface IAuctionGrain : IGrainWithIntegerKey
{
    Task<bool> BidAsync(PlayerId player, int amount, CancellationToken ct);
}

internal sealed class AuctionGrain(AuctionBook book, IGrainContext context)
    : Grain,
        IAuctionGrain
{
    private readonly long _id = context.GrainId.GetIntegerKey();
    private int _highest;

    public override async Task OnActivateAsync(CancellationToken ct) =>
        _highest = await book.HighestBidAsync(_id, ct);

    public async Task<bool> BidAsync(PlayerId player, int amount, CancellationToken ct)
    {
        if (amount <= _highest)
            return false;

        await book.SaveBidAsync(_id, player, amount, ct);
        _highest = amount;

        return true;
    }
}
```

`AuctionBook` is a service the plugin registers. The plugin's other classes reach the grain as they
reach core's, through `IGrainFactory`: `grains.GetGrain<IAuctionGrain>(id)`. Its interface and class
are in the plugin's own sources; a type a call carries has `[GenerateSerializer]` and an `[Id(n)]` on
each member, as core's do.

Code that declares a grain without `"Grains": true` is refused (`TPP007`), and so is a class that
implements one of the hotel's own grain interfaces (`TPP008`).

### What Waits for a Restart

Orleans takes its grain types once, as the server starts. So the server code of a plugin with grains
is loaded then, and stays until the server stops:

| What you do | When it applies |
| --- | --- |
| install the plugin, or turn on one that was off as the server started | at the next restart |
| change its C# sources, or update to a version that does | at the next restart; the version running goes on until then |
| change its texts, settings, client module, theme or only its version | at once |
| turn off and on again, or uninstall, one the server started with | at once |
| reload a plugin it depends on | at once, unless changed code of its own waits: then it stops until the restart |

The new code is compiled as it arrives, so a mistake in it is reported then, not at the restart. What
waits is said by the panel's Plugins page, the console and `:reload plugins`. Putting the old sources
back takes the wait away. While a version waits, the files in `wwwroot/src/` are already the new
version's.

A plugin without grains keeps loading and reloading as it always has.

### What a Plugin's Grain Can Take

A grain takes by constructor what the plugin's other classes take: the plugin's services, then the
host's (`IHotel`, `IGrainFactory`, `TimeProvider`, `ILogger<T>`), and its own `IGrainContext`. Each
activation has a scope of its own, so a scoped service lives as long as the grain does. For a
database context, take `IServiceScopeFactory` and open a scope for each piece of work.

Grain timers (`this.RegisterGrainTimer`) work. `[PersistentState]`, reminders and streams do not:
save to the plugin's tables, and use a [scheduled task](plugin-scheduler.md) for what must run
whether or not a grain is active.

### When the Plugin Stops

As the plugin is turned off, reloaded or uninstalled, or the server stops, its active grains are
deactivated before its services go: `OnDeactivateAsync` runs with the services and tables still
there, so save there what is only in memory. The plugin waits for them
`Turbo:Plugin:GrainStopWaitMs` (10 seconds) at most, then goes on without them.

While the plugin is off, a call to one of its grains fails with `The plugin auctions is not running,
so its grain AuctionGrain cannot activate.` The same holds for a grain that calls another of the
plugin's from its `OnDeactivateAsync`.

### What to Know Before You Ship One

- **Static fields outlive the plugin.** Its code stays loaded, so a static keeps its value when the
  plugin is turned off and on. Keep state in a service or a grain.
- **Names are yours alone.** The hotel registers a grain as `plugin.<key>.<type name>`, so it may be
  called what a grain of the hotel's or another plugin's is. An `[Alias]` is shared by the whole
  hotel: start it with your key. A plugin whose alias is taken is left out as the server starts, and
  its error says so.
- **A plugin that keeps the server from starting** is kept out by adding its key to `Disabled` in
  `plugins.json` in the plugin folder: one that is off is not registered at all.
- **In tests**, `TestHotel` runs the grains for you ([Testing](plugin-testing.md#grains)).
