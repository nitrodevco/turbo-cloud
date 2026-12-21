# Core Test Helpers

What `Turbo.Tests/Support` offers for a regression test in core, so a test can be written without
reading the helpers' source. The rule that a behaviour change comes with a test, and the
verification loop, are in [`AGENTS.md`](../../AGENTS.md) under *Tests*;
[`docs/patterns/UnitTestPattern.cs`](../patterns/README.md) shows the shape. Plugin tests use
[the test hotel](../plugin-testing.md) instead.

## Helpers at a glance

Read a `Turbo.Tests/Support` file only when you need a member not listed here.
- `RoomHarness(width, height, heights?, clock?)`: a room grain with real modules and no silo;
  `.Room`, `.Module<T>()`, `.CreateFloorItem(...)`, `.AddToRoom(item)`, `.TileHeight(x, y)`,
  `.ItemsById`, `.Fakes`, `.Clock` (a `ManualTimeProvider` from a fixed start: room time moves
  only on `.Clock.AdvanceMs(ms)`, never wait with `Task.Delay`) and `.NowMs()`. `LiveRoomHarness`:
  the same built by the grain's real constructor (every system, event listener and logic
  registered); use it when events or logic assignment matter. `RoomHarness.AddPlayer(id)` puts a
  fake `IRoomPlayer` in the room as object `id` whose `PlayerId` is `id`.
- `WiredRoom(width, height, ...)`: a `LiveRoomHarness` with users, furni and wired
  boxes; `.Enter(objectId, x, y, name?, rotation?, playerId?)` stands a user in it (player
  `100 + objectId` by default), `.ContextFor(avatar or objectId)` is that user's `ActionContext`.
- `RoomWalks(wiredRoom)`: walks in that room as its tick runs them; `.WalkAsync(avatar, x, y,
  ticks?)` returns where the avatar stood after each tick, `.PassTimeAsync(time)` runs the furni's
  timers, `.AddPet(x, y)` and `.AddBot(x, y)` stand one in it. Assert the path as well as the
  result: a step that throws is logged and ends the walk, so a test that a pet changes nothing
  passed with a pet that never reached the furni. `RoomWalks.PetAt(x, y)` is that pet's snapshot,
  for a room that loads it.
- `GrainHarness.Create(assembly, typeName, fakes, db?, playerId?)`: any other grain with its live
  state, the given database, default configs and a recording grain factory; a `Random` field
  gets `Random.Shared`, and `GrainHarness.Replace(grain, scripted)` gives it a `Random` subclass
  whose draws the test chooses (`HopperDestinationGrainTests.ScriptedRandom`).
- `SessionHarness`: the real session gateway with the real presence grain; `.NewSession(n)`,
  `.Received(key)`, `.WasClosed(key)`. `SessionAsserts.PresenceObserver(...)` finds the observer the
  presence routes to.
- `PacketHarness`: client bytes -> protocol parser -> handler -> serializer; `Incoming(name)` /
  `Outgoing(name)` default header ids (`.Protocol` speaks the default manifest; `NewProtocol(store)`
  with a `MemoryPacketManifestStore` is one that reads a manifest a test stored), `Payload(w => ...)`, `await SendAsync(header, payload)` returns the
  replies as readable packets.
- `SettingsHarness(db, appSettingsJson, (services, config) => services.Configure<T>(...))`: the real
  server settings (an appsettings.json, the panel's overrides, the environment under `.EnvironmentPrefix`);
  `.Settings`, `.Running<T>()` (what the server took at start), `.Restart()`. `TestHotelConfig` has every kind.
- `InMemoryDb(throwOnUnorderedTake)` and `SqliteDb` (relational; `.Insert(entity)`) are database
  factories. `CapturingLogger<T>.AtLeast(level)` asserts on log output.
- The `MySql*` tests run only when `TURBO_TEST_MYSQL` names a server (no database; one that may
  create them), and each makes and drops a database of its own. CI does not set it, so run them
  yourself when a change touches migrations, raw SQL, transactions or the provider: seven of them
  once broke unnoticed, and a migration that seeds rows changes what every one of them starts
  from (`MySqlHostHotelReadsTests` inserted currencies 1 to 3 after a migration, since retired, had seeded them). A fixture that drives the real host `IHotel` builds it through
  `Turbo.Tests/Hotel/HostHotelServices.Build`.
- A row a `MySql*` test seeds with `ExecuteSqlRawAsync` gives every value as a parameter (`{0}`):
  the statement's text is a format string, so the braces of a JSON value written into it are read
  as placeholders. A null is the exception, written as `NULL` in a statement of its own (a
  constant; building the text raises EF1003), because EF refuses a null parameter of no type. The
  insert names every column that has no default (`updated_at`).
- A test that reads a hotel's own git-ignored file (`appsettings.Development.json`,
  `appsettings.Production.json`) skips with `Assert.SkipUnless(File.Exists(...))` when the checkout
  has none, as CI's has neither; a file in the repository is read without one, so its absence fails.
  `ShippedAppSettingsTests` read both unguarded and failed every CI run until it skipped them.
- `Turbo.Tests` runs on the server garbage collector (its csproj): under the workstation one the
  parallel suite waited on a single collecting thread, 10-20% of 24 cores busy, and a class of 2 s
  alone took 167 s in the run. A test that is quick alone and slow in the suite waits on something
  shared; time it alone (`--filter`) first. A collection with `DisableParallelization` runs after
  every parallel test, alone, except under `scripts/run_tests.py`, which gives it a process of its
  own: keep such collections few, and only for what another test's work would disturb.
- `Fakes`: an unconfigured call returns a completed task, `default`, or another fake for an
  interface, so a grain method returning a record or class gives null. Stub it with
  `Fakes.Handlers["MethodName"] = call => ...` or `Fakes.Instances[(typeof(IMyGrain), key)] = ...`;
  `Fakes.RegisterLogics(names)` is the furni logics a faked logic provider says it has, and its
  `(floor, wall)` overload says which kind of furni each is for; `RegisterNeedsCustomParams(names)`
  the ones it says need custom params.
  `Fakes.Log` records the calls made. What was sent, in order (`SentComposers`):
  `.Sent<T>(route?)` by any route (`SendRoute.Session`, `.Player`, `.Room`, `.Direct`, `.Any`),
  `.SentToRoom<T>()` (each room publish unwrapped), `.SentToPlayer<T>(playerId)` (presence sends,
  batches unwrapped), `.RoomPublishes()` (whole `RoomOutboundSnapshot`s) and `.AvatarUpdates()`
  (each `UserUpdateMessageComposer`'s avatars). `TrySendComposerAsync` is not a send there; read
  the log for it.
- `NewDefinitions.LogicOf(className, category?)` is the logic the furni library gives a new floor
  definition of that classname from core's registered logics (`.FloorLogics`), and
  `NewDefinitions.KeyOf(typeof(TLogic))` the key a logic class registers under. A room runs the
  logic its definition names, so a test of which logic a furni gets asks this, and a room test
  gives its furni that logic.
- `NotesContentSection(name?, title?, order?)`: a plugin content section (`docs/packs.md`) over
  rows it keeps itself, for the rules every section shares. `.Put(note, text)` is a row staff
  saved, `.TextOf(note)`, `.Remove(note)`, `.Writes`; `.Has` is what a note's `needs` may name
  (a note naming something else waits), `.Stores` how the hotel stores a text, `.Fails` an
  exception a write throws, `.Pruning` whether it deletes what a pack no longer has. A text
  `REFUSED` is refused, and a note whose text starts with `HELD` can't be removed. Its nodes are the hotel's (`INSTALL_NODE`, `EXPORT_NODE`), since the panel
  resolves only nodes the hotel registers. `ContentSectionsTests` is where a real section is
  tested, over its real editor.
- Text a test compares with text the code built is built the same way (`"a\nb\n"`), not a
  multi-line raw string literal: `core.autocrlf` checks the literal out with CRLF on Windows.
- Copy the shape of the one example test closest to your subject; there is no need to read them all.
