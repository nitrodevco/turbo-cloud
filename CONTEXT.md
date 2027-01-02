# Turbo Cloud Architecture Context

`Turbo.Cloud.sln` is the main emulator solution. `Turbo.Main` is the runtime host and composition root.

## Core structure and responsibilities
- `Turbo.Main/`
  - Host startup and wiring (`Program.cs`), configuration, lifetime, and console commands.
- `scripts/linux/`
  - Installing, updating and deploying a whole hotel on a Linux server (`docs/linux-server.md`): it asks everything on the terminal, writes `appsettings.Production.json` and builds. What only the database holds goes through `Turbo.Main setup`, never through SQL of its own.
- `Turbo.Plugins/`
  - Runtime discovery, loading, start/stop, and unload lifecycle for plugins.
- `Turbo.Packs/`
  - Content packs (`docs/packs.md`): reading an uploaded one, planning and installing it through the content sections (`IContentSection`) the domain modules register, the ledger of what each gave, and the files kept for what still waits.
- `Turbo.PacketHandlers/`
  - Incoming message handling orchestration and domain dispatch.
- `Turbo.Events/`
  - Event behavior/handler pipeline registration and execution.
- `Turbo.*` domain modules (`Rooms`, `Players`, `Catalog`, `Inventory`, etc.)
  - Domain services, snapshot providers, and Orleans grain orchestration.
- `Turbo.Operations/`
  - Running the hotel: bans, the maintenance and shutdown countdown, the operator chat commands (`docs/commands.md` §4.1), and its end of an update, whose work the scripts below do (`docs/rules/host-features.md`, *Updates*).
- `Turbo.Import/`
  - Copying another emulator's hotel (Arcturus Morningstar) into the database: `Turbo.Main import` (`docs/importing.md`).
- `Turbo.WebApi/`
  - The hotel's one web host and what a project registers routes on it with (`IWebApiRoutes`); the routes themselves stay in each project's `Api` folder.
- `Turbo.Database/`
  - EF Core context and persistence infrastructure.
- `Turbo.Primitives/`
  - Cross-module contracts, identifiers, snapshots, and message types.

## Hard boundaries
- Keep host composition and module registration in `Turbo.Main`; avoid leaking host concerns into domain modules.
- Keep packet handlers focused on request/response orchestration, not persistence infrastructure wiring.
- Keep database querying and persistence access out of packet handlers.
- `Turbo.PacketHandlers` has no direct `Turbo.Database` project reference; the architecture check rejects reintroducing it.
- A project references only the projects it uses. The references removed as unused are listed in
  `scripts/architecture_policy.json` and the same check rejects them; code that comes to need one
  removes its entry in the same change.
- Keep grain lifecycle/state logic within grain modules; do not bypass grain boundaries with direct cross-layer shortcuts.
- Keep plugin lifecycle operations inside `Turbo.Plugins`; do not duplicate plugin loading logic in unrelated modules.
- A plugin's own grains (`"RequiresRestart": true`) are registered once, before `AddOrleans`, and run only while
  the plugin does (`Turbo.Plugins/Grains`); its changed code waits for a restart (`docs/orleans.md`).
- One web host serves every HTTP route (`WebApiHost`, `Turbo:WebApi:Url`): the panel's under
  `/api/admin`, the public API's under `/api/public`, plugins' under `/api/plugins/<key>`, the
  client's files under `/gamedata`. A project registers an `IWebApiRoutes`; it does not start a
  web application of its own (`docs/rules/host-features.md`, *Web routes*).
- Theme authoring builds in ignored staging directories on the plugin filesystem. The plugin
  manager publishes complete directories and handles load/rollback under its existing reload gate;
  theme creation and package installation share a case-insensitive key reservation, taken before
  anything is copied. Failure cleanup verifies the operation marker and preserves the original
  error if cleanup also fails. This is a host-level guarantee, not a transaction with arbitrary
  external filesystem writers.
- The protocol's parsers and serializers live in one project, and the server speaks that one
  protocol (`IPacketProtocol`); there is no per-session revision:
  - `Turbo.Protocol/**` (`Headers.cs`, `PacketTables.cs`, `Parsers/<Domain>/`, `Serializers/<Domain>/`)
  - A packet is registered by name and its header comes from the hotel's stored manifest
    (`packet_manifests`, read by `PacketProtocol.ReloadAsync` as the server starts). Nothing
    outside `Turbo.Protocol` gives a core packet a header or names one by number.
  - Follow the packet addition checklist in `Turbo.Protocol/README.md`; do not add them anywhere else.
- Extended profile flow boundary:
  - `Turbo.PacketHandlers/Users/*ExtendedProfile*Handler.cs` orchestrates lookup + response mapping only.
  - `Turbo.Players/Grains/PlayerDirectoryGrain.cs` owns username/id lookup semantics and cache coherence.
  - `Turbo.Players/Grains/PlayerGrain.cs` exposes profile snapshots consumed by handlers.

## Data and lookup semantics
- `AssetDiscoveryCatalog` owns discovery snapshots, cache freshness, refresh coordination and
  background-read lifetime. `AssetDiscoveryService` captures client releases locally per run;
  `AssetSyncService` orchestrates transfers and metadata persistence. Sync, explicit refresh and
  cold preview reads share one discovery gate; cached previews remain immediate.
- `AssetJobs` owns the whole job lifetime as a hosted singleton. Shutdown closes admission,
  cancels work and awaits transfers and final metadata saves before stopping the catalog.
  `PluginJobs` does the same for a linked repository's check or update; both run on
  `HostJobs<TKind>` (`docs/rules/host-features.md`, *Shared host pieces*).
- Furniture trades commit both accepted offers, movements and a request-bound receipt in one
  custody transaction through the initiating inventory. Inventory grains reconcile current rows
  from durable participant obligations before using cached furniture; the recovery worker retries
  delivery independently. Open trade conversations remain transient, and unknown commit responses
  retain their operation identity. Historical receives invalidate caches rather than replay ownership.
- Theme audience rules resolve through `IThemeResolver`, required by `IThemeAudiences`.
  Resolution takes preview requests explicitly and does not own displayed revisions.
  Session initialization and live reload share the singleton `IThemeClientState`; replacement
  audience providers record accepted previews and supplied revisions there too.
- `IThemeFileService.ThemeViewAsync` returns the session variables and revisioned look from one
  materialization. The built-in provider owns one cache for both projections; session initialization
  records the revision of that same result. Variables-only reads do not consume revision-history slots.
- Username-to-id lookup behavior is case-insensitive.
- Directory cache updates must keep forward and reverse mappings consistent across set/invalidate paths.
- Avoid adding handler-level fallbacks that bypass directory-grain lookup responsibilities.

## Session and room runtime flow
- Connection accepted:
  - session is added to gateway/session tracking.
- After SSO success:
  - session is registered to `PlayerPresenceGrain` for that player id.
- Player outbound targeting:
  - one of exactly three ways, by who it is for; `AGENTS.md`, *Session and room routing*, names
    them. The player wrappers go through the presence grain, which fans out to that player's
    sessions.
- Room activity:
  - active room indexing/lookup and keepalive ping responsibilities stay in `RoomDirectoryGrain`.
- Lifecycle:
  - inactive grains are Orleans-managed and can deactivate automatically unless explicitly marked `[KeepAlive]`.

## Grain runtime patterns
- Every grain that does cross-grain calls or DB work must inject `ILogger<IGrainInterface>` (typed on its interface) and log caught exceptions. No bare `catch { }`.
- Independent grain calls (e.g. checking online status for N friends) must use `Task.WhenAll`, not sequential `await` in a loop.
- Identical grain calls must not repeat inside loops — hoist before the loop.
- DB batch operations use single `WHERE ... IN (...)` queries, not per-entity `ExecuteDeleteAsync` loops.
- Housekeeping writes (e.g. delivered flags) follow the timer-flush pattern: queue dirty state, flush with `RegisterGrainTimer`, flush on `OnDeactivateAsync`. See `RoomPersistenceGrain` for reference.
- Do not hardcode limits (`Take(N)`, capacity constants) in grains. They are options on the module's config class, read by the grain through `IOptions<TConfig>`; handlers do not pass them in. Numbers a client chose are clamped to those limits in the grain.
- A config option carries the hotel default it ships with and a summary; `required` is only for an option with no sensible default, and none has needed it so far. Nothing reads an option by key name from `IConfiguration`, except the settings layer (`Turbo.Main/Settings`, `IServerSettings`), which lists and overrides every option by path for the admin panel. Mark an option `[SecretSetting]` when its value must never be shown, and `[StartupSetting]` when the panel itself stands on it or it names a program, file or folder of the server's, or an API a secret is sent to (`docs/settings.md`).
- When a delete + insert must be atomic, use EF tracked operations (`Remove` + `SaveChangesAsync`), not `ExecuteDeleteAsync`.
- Replace `.Ignore()` on grain tasks with a `LogAndForget` helper that logs faulted continuations.
- In-memory collections that grow per-event (message history, queues) must have a configurable cap.
- One grain per responsibility: isolate heavy I/O (DB writes, persistence) into secondary grains so the primary domain grain stays responsive (e.g. `RoomGrain` → `RoomPersistenceGrain`).
- Use grain single-threading for concurrency safety: per-player `CatalogPurchaseGrain` for catalog buys, one `CatalogLtdRaffleGrain` per limited-edition series. Do not add manual locks inside grains.
- Grains orchestrate their own outbound: when state changes, the grain sends the composer itself (through the wrappers above). Callers do not build or send composers after calling a grain method.
- All mutations to grain-owned data must go through grain methods. Do not update the database directly — grains may hold cached state that will not reflect raw DB changes.

## Placement rules
- New host startup/wiring behavior:
  - `Turbo.Main/` (usually `Program.cs`, `Extensions/`, or `Console/`)
- New incoming packet behavior:
  - `Turbo.PacketHandlers/<Domain>/<Name>MessageHandler.cs`
- New domain service/provider:
  - `Turbo.<Domain>/...` in the existing service/provider structure
- New grain behavior:
  - `Turbo.<Domain>/Grains/...`

## Pattern references
The rules for one area (grains, room objects, wired, inventory, handlers...) are in `docs/rules/`;
`AGENTS.md`, *Rules by area*, says which page covers what.

Use and adapt these examples before inventing new structure:
- `docs/patterns/ServicePattern.cs`
- `docs/patterns/HandlerPattern.cs`
- `docs/patterns/UnitTestPattern.cs`

## Consolidation roadmap

See [Architecture consolidation](docs/architecture-consolidation.md) for the dated dependency
audit, proposed component boundaries, staged refactors and advisory Jev review workflow.
Its target architecture is a roadmap; the hard boundaries above remain the current contract.
