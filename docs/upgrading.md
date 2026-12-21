# Upgrading a Plugin

- [Introduction](#introduction)
- [The catalogue comes from packs (2026-12-21)](#the-catalogue-comes-from-packs-2026-12-21)
- [Chat styles are plugin content (2026-12-21)](#chat-styles-are-plugin-content-2026-12-21)
- [Reward tracks come from packs (2026-12-21)](#reward-tracks-come-from-packs-2026-12-21)
- [Rooms move between hotels in packs (2026-12-20)](#rooms-move-between-hotels-in-packs-2026-12-20)
- [The recycler's prizes are rows (2026-12-20)](#the-recyclers-prizes-are-rows-2026-12-20)
- [Furniture behaviours come from packs (2026-12-20)](#furniture-behaviours-come-from-packs-2026-12-20)
- [Achievements come from packs (2026-12-20)](#achievements-come-from-packs-2026-12-20)
- [Effects and pet types are rows (2026-12-20)](#effects-and-pet-types-are-rows-2026-12-20)
- [Figure data is rows (2026-12-20)](#figure-data-is-rows-2026-12-20)
- [A furni's number is its definition's id (2026-12-20)](#a-furnis-number-is-its-definitions-id-2026-12-20)
- [Plugin files served from src (2026-11-29)](#plugin-files-served-from-src-2026-11-29)
- [To .NET 11 (2026-11-22)](#to-net-11-2026-11-22)
- [Furniture-service replacements (2026-10-29)](#furniture-service-replacements-2026-10-29)
- [Theme-file providers (2026-10-28)](#theme-file-providers-2026-10-28)
- [Theme audience providers (2026-10-28)](#theme-audience-providers-2026-10-28)
- [To source-only plugins (2026-10-27)](#to-source-only-plugins-2026-10-27)
    - [1. Build a server that ships the plugin SDK](#1-build-a-server-that-ships-the-plugin-sdk)
    - [2. Move to the template's layout](#2-move-to-the-templates-layout)
    - [3. Manifest](#3-manifest)
    - [4. Server project](#4-server-project)
    - [5. Whatever the project file added to the assembly](#5-whatever-the-project-file-added-to-the-assembly)
    - [6. Client module](#6-client-module)
    - [7. From the server's internals to the contracts](#7-from-the-servers-internals-to-the-contracts)
    - [8. What else changed shape the same day](#8-what-else-changed-shape-the-same-day)
    - [9. The plugin rules](#9-the-plugin-rules)
    - [10. Tests](#10-tests)
    - [11. Check it as the server will](#11-check-it-as-the-server-will)
    - [12. Release](#12-release)

## Introduction

What a plugin author does when Turbo changes what plugins are. Each change, with who it affects and
whether it breaks a plugin, is in `docs/plugin-changelog.md` (one file per change in
`docs/changelog/`); this page is the work, in order. A pull request with a breaking change adds its
changelog entry and its steps here together.

## The catalogue comes from packs (2026-12-21)

Catalog pages, the pictures they show and the front page's featured items are sections of a
plugin's content (`docs/packs.md`, *Catalog pages*). The Catalog page's **Import** tab, which
read a capture of Habbo's catalogue, is gone with the routes behind it.

**The hotel:**

1. `POST /api/admin/catalog/import` and `/import/preview` are removed, and a capture file is no
   longer read: there is no converter for one saved before. A catalogue from Habbo or from
   another hotel is a pack with `content/catalog-pages.json`, installed on the Plugins page.
   **Make a pack** there writes one from a hotel's pages.
2. What differs from the import:
    - a page that sells furni the hotel lacks waits whole and is made when the last of them
      is; the import made the page and left those offers out;
    - a page is found by its link key, and only pages a plugin gave are ever changed by it;
    - pages a newer pack no longer has stay, unless the plan's **Delete what it gave before and
      no longer has** is ticked, and then only the ones still as the plugin gave them go;
    - nothing is published unless the plan's tick says so.
3. **Safe from imports** is gone from a page's settings, and so is its column
   (`catalog_pages.safe_from_imports`, dropped by the migration
   `DropCatalogPageSafeFromImports`). The hotel's record of what each plugin gave does its
   work: a page staff changed is kept as the hotel's on an update, and a page no plugin gave is
   never touched. `safeFromImports` is no longer in the answers or the body of
   `/api/admin/catalog/pages`.
4. The node `admin.catalog.import` is gone. Installing a pack with catalog pages needs
   `catalog.manage` beside the plugin nodes; a grant of the old node does nothing.
5. A whole catalogue with its pictures may pass the largest package a hotel takes, uploaded or
   from a GitHub link (`Turbo:Plugin:MaxUploadBytes`, 16 MB). Raise it for such a pack.

**A plugin's code:**

6. `CatalogPageDraft.SafeFromImports` and `PermissionNodes.Admin.CATALOG_IMPORT` are removed.
   Drop the argument and the node.
7. `TurboDbContext.HabboClassNamesByNumberAsync` is removed: nothing in the server reads
   Habbo's own number for a furni any more. A tool that has one looks the classname up in
   `habbo_furniture` (`sprite_id`) itself.
8. New, and nothing to change for: `IContentSection.Prunes` and `Compared`, the options
   `Prune`, `CatalogParentId` and `PublishCatalog`, and the outcomes `Dropped` and `Pruned`.

## Chat styles are plugin content (2026-12-21)

A plugin's chat bubbles are a section of its content, `content/chat-styles.json`
(`docs/plugin-data.md`, *Chat bubbles*). The `chatstyles/` folder is no longer read, and the
panel no longer takes in a `habbo-free-flow-chat-com` bundle file.

**A plugin or theme with a `chatstyles/` folder:**

1. Move `chatstyles/chatstyles.json` to `content/chat-styles.json`. The list and its fields are
   the same; `system` may now be given too.
2. Move each `chatstyles/<assetId>/` folder to `content/chat-styles/<assetId>/`.
3. Raise the plugin's version and install it. Its bubbles are saved at the install, not at each
   load. The bubbles the hotel has from the old folder, still as the plugin drew them, are
   adopted; one staff changed is kept as the hotel's.
4. Installing a plugin with chat styles needs `content.manage`, as saving one on the panel does.
5. A bitmap that is no image, or a style without an id, is now reported in the install's plan.
   It was only logged as the plugin loaded.

**The hotel:**

6. `POST /api/admin/content/chat-styles/import` and **Take in a bundle file** are removed.
   Styles from another hotel come as a plugin: **Make a pack** on that hotel's Plugins page
   writes one with the styles chosen and their bitmaps.
7. A style whose look came from Habbo's client is not written over by a plugin, whatever the
   install is asked to replace.

**A plugin's code:**

8. `IChatStyleService.ImportBundleAsync` is removed. Save a style with `SaveAsync`, or ship the
   styles as content.

## Reward tracks come from packs (2026-12-21)

A reward track is an item of a plugin's `content/reward-tracks.json` (`docs/reward-tracks.md`,
*Tracks in a pack*). The panel's **Import from Habbo** on the Reward tracks page and the routes
behind it are gone, and a new hotel is no longer given Habbo's two tracks by a migration.

**The hotel:**

1. Nothing changes for the tracks a hotel has: the migration that put Habbo's Introduction and
   Habboween 2026 tracks in left them there, and only stops doing so for a database made from
   now on.
2. A hotel whose two tracks have furni prizes that name no furni (the Reward tracks page lists
   each as "it names no furni this hotel has") installs the `habbo-reward-tracks` pack from the
   Plugins page, once Habbo's furniture is in, and ticks **Replace the rows the hotel keeps as
   its own** in the plan. The pack's tracks take the place of the hotel's two, whole; players
   keep their points and what they claimed.
3. A new hotel installs `habbo-reward-tracks` to have the two tracks at all.
4. `POST /api/admin/reward-tracks/import` and `/import/preview` are removed. A capture of
   Habbo's `RewardTracks` message is no longer read: tracks from another hotel come as a pack,
   which names each furni prize by classname. **Make a pack** on the Plugins page writes one
   from the hotel's tracks.
5. The command log has no `rewardtracks import` line any more. A track a plugin saved or
   removed is `rewardtracks save <ids> for <plugin key>`, from `plugin`.

**A plugin's code:**

6. Nothing to change. `AdminRewardTracks`, in the admin project, is not part of the plugin
   contracts.

## Rooms move between hotels in packs (2026-12-20)

A room is a file in a plugin's `content/rooms/` folder (`docs/packs.md`, *Rooms*). The panel's
**Rooms → Import** page and the routes behind it and behind a room's Export are gone.

**The hotel:**

1. **Importing a room** is installing a pack that holds it, on the Plugins page. A room file
   saved before (an export, or one the QX script **Room Copy** wrote) still reads: put it in a
   folder as `content/rooms/<any name>.json`, add a `manifest.json` beside `content/`
   (`{ "Name": "My rooms", "Key": "my-rooms", "Version": "1.0.0", "Author": "Me" }`), zip the
   folder and install it. The plan asks whose the rooms become; left alone, the hotel's owner.
2. **Exporting a room** is its Export button as before, which now opens Make a pack with the
   room chosen and downloads a zip. It needs `admin.plugins.view` and `admin.plugins.manage`
   beside `admin.rooms.export`; `admin.rooms.view` is no longer part of either.
3. A room built from a pack keeps the name its file has, and goes into the navigator category
   its file names when the hotel has one of that name. The import page's name and category
   fields are gone: the owner or staff change both in the room's settings.
4. Installing a pack again builds no second room, where each build on the import page made
   another.
5. `GET /api/admin/rooms/{id}/copy`, `POST /api/admin/rooms/copies` and
   `POST /api/admin/rooms/copies/preview` are removed. A script that called them packages
   through `POST /api/admin/plugins/hotel/package` (`content: [{ "section": "rooms", "keys":
   ["<room id>"] }]`, `contentOnly: true`) and installs through `POST /api/admin/plugins/install`.
6. The `plugin_content` table has a new column, `room_owner`, added by the migration at startup.

**A plugin's code:**

7. `IContentSection` changed shape. A section over `JsonContentSection<TItem>` that overrides
   `MissingAsync` adds the `PluginContentOptions options` parameter before the token, and needs
   nothing else. One that implements the interface itself also answers `true` from the new
   `Updates` and `Listed`, and replaces `WritePack(rows)` with
   `WritePackAsync(rows, ct)`, returning the same files in a task.
8. `ContentBatch` carries the install's options (`Options`), after `DryRun`.
   `ContentSectionInfo` has `Listed`, and `PluginContentReport` has `RoomOwner`.
9. `IOwnerBootstrap` has a new member, `FindOwnerAsync`: the hotel's owner, when they have
   signed up. A plugin that replaces the owner bootstrap implements it.
10. `IRoomCopyService.PlanAsync` has an overload that takes the `RoomCopyTarget` and refuses
    what `BuildAsync` would before making anything. A `RoomCopyTarget` with an empty `Name`
    builds the room under the copy's own name, and `RoomCopyRoom` has `CategoryName`, the room's
    navigator category by name.

## The recycler's prizes are rows (2026-12-20)

The recycler's prize table is two tables, `recycler_levels` and `recycler_prizes`, filled by a
pack or on the panel (`docs/packs.md`, *The recycler*). Nothing of it is in the server or its
config any more.

**The hotel:**

1. After the upgrade both tables are empty, so **the recycler is closed** until the hotel has a
   table. Install the `habbo-recycler` pack from the Plugins page: it is the table the server
   used to fall back on, the Eco furni in five levels.
2. A hotel that set `Turbo:Catalog:Recycler:PrizeLevels` enters those levels on the **Recycler**
   tab of the Catalog page instead, and takes the key out of its settings: nothing reads it.
   `Enabled`, `NumberOfSlots`, `DucketCost`, `CooldownSeconds` and `PrizeBox` stay where they
   are.
3. The table the server shipped named `eco_mushroom1` and `eco_mushroom2`, which Habbo calls
   `eco_mush1` and `eco_mush2`, so no recycle gave them. The pack has Habbo's names.
4. A level is numbered 1 to 8, the stars the client draws. A config table could name any
   number.

**A plugin's code:**

5. `RecyclerConfig.PrizeLevels`, `RecyclerConfig.EffectivePrizeLevels()`,
   `RecyclerPrizeLevelConfig` and `RecyclerPrizeDefaults` are removed. The table is read through
   `IRecyclerPrizeProvider.GetPrizeLevels()` (`Turbo.Primitives.Catalog.Providers`).
6. A plugin that adds furni to the recycler ships `content/recycler-prizes.json`, and
   `content/recycler-levels.json` for a level the hotel may not have.
7. `IContentSection` has a new member, `Brings`: the names an item gives the hotel once written,
   which a plan counts in for the plugin's later sections. A section that extends
   `JsonContentSection<TItem>` brings nothing unless it overrides `Brings(TItem)`; one that
   implements the interface itself answers `[]`.

## Furniture behaviours come from packs (2026-12-20)

What a crackable holds, which hand items a vending furni gives and a crafting table's recipes are
no longer tables in the server. They are the `furniture-behaviours` section of a pack, and
Habbo's are the `habbo-furniture` pack (`docs/packs.md`, *Furniture behaviours*).

**A plugin's code:**

1. `FurnitureBehaviours.CrackablesByName`, `VendingByName`, `CraftingByName` and `LogicOf`, and the
   `Turbo.Database.Furniture.Defaults` tables (`FurnitureBehaviourDefaults`,
   `FurnitureVendingDefaults`, `FurnitureCraftingDefaults`), are removed. A plugin that gave its
   own furni a behaviour through them ships a `content/furniture-behaviours.json` instead: one
   item per classname, with the section its logic reads.
2. `FurnitureBehaviours` keeps the names of the logics (`CRACKABLE`, `VENDING_MACHINE`,
   `EFFECT_PROVIDER`, `CRAFTING`), `BaseName` and `MayTake`.

**The hotel:**

3. Every furni keeps the behaviour its definition holds: nothing is taken away, and no migration
   runs.
4. Install the `habbo-furniture` pack from the Plugins page. It adopts the furni whose section
   equals the pack's, keeps the ones that differ as the hotel's own, and gives the rest theirs.
   A furni that runs another logic than the pack says is refused, naming that logic.
5. Until the pack is installed, a furni taken in from Habbo arrives without a behaviour: a new
   crafting table has no recipes, a new box nothing in it. The pack's install gives them theirs.
   **Repair vending** lists nothing without a pack that names vending furni.
6. A behaviour is for one classname. The tables also matched a colour (`fridge*2`) by its base
   name; the pack lists each colour Habbo has. A hotel's own recolour of a vending furni gets its
   items on the **Behaviour** editor, or an item of its own in a pack.
7. The Morningstar import gives a crafting table only the recipes the source holds. Install the
   pack after the import for Habbo's.
8. A crackable whose prize names a furni the hotel lacks is no longer destroyed for nothing: the
   cracking hit does not count until the hotel has the furni, and the server log names it.

## Achievements come from packs (2026-12-20)

Achievement definitions reach a hotel as plugin content (`content/achievements.json`), installed
by staff. The server installs none as it starts, the definitions compiled into it are gone, and
an achievement's ID is the hotel's own (`docs/achievements.md`).

**A plugin's code:**

1. `IAchievementPack` and `IAchievementPackRegistry` are removed. Delete the pack class and its
   registration, and move its definitions into the plugin's `content/achievements.json`: one
   item per achievement, with camel-case fields, no `Id` and no `Revision`, and each wallet
   reward's currency as a key (`"currency": "activity_points:0"`) instead of a currency type and
   an activity point type (`docs/achievements.md`, *What an item holds*).
2. `AchievementIds` and `AchievementIdRange` are removed, and no ID is reserved. Code that named
   an achievement by number names it by key: read `IAchievementCatalog.Current` and match `Key`.
   An ID is stable within one hotel and differs between hotels.
3. A definition on a source the plugin registers is given once the plugin is loaded. Nothing
   needs to run before the catalog loads.

**The hotel:**

4. Achievements a hotel already has stay, with their IDs, their progress and what players were
   awarded. No migration runs.
5. `Turbo:Achievements:InstallDefaults` is read by nothing: remove it. To get what the server
   used to install as it started, and Habbo's achievements from now on, install the
   `habbo-achievements` pack from the Plugins page (`docs/achievements.md`, *The Habbo pack*).
   It adopts the achievements that are equal to the hotel's and keeps the ones that differ as
   the hotel's own.
6. The console's `achievement export`, `defaults`, `import` and `sync` are gone. A file written
   for `achievement sync` becomes a pack as in step 1; to keep a copy of the catalog, make a pack
   of it (`docs/packs.md`, *Making a pack from a hotel*). `retire`, `unretire`, `disable`,
   `enable`, `offseason` and `reload` stay.
7. A currency an achievement pays in can't be deleted or given another kind on the Content page.
   Turn it off, or publish the achievement without that reward first.

## Effects and pet types are rows (2026-12-20)

An avatar effect and a pet type are rows (`avatar_effects`, `pet_types`), each named for the
library that draws it, and `asset_bundles.ids` is gone. Every effect and every pet type kept its
number (`docs/gamedata.md`, *Effect and pet numbers*).

**A plugin's code:**

1. `AssetBundleIds` is gone. A bundle's numbers are still on its snapshot
   (`AssetBundleSnapshot.Ids`), now read from the rows.
2. Whether an effect may be used is no longer a range. Ask `IAvatarEffectProvider.Has` for an
   effect the hotel has, or `IGivableEffects.CanGive` for one a player may own. A wired box that
   takes an effect checks it with `WiredEffectParamRule`.
3. `EffectConfig.MaxEffectId`, `EffectConfig.DurationOverrides` and `WiredConfig.MaxEffectId` are
   gone. An effect's own length is `IAvatarEffectProvider.DurationSecondsOf`.

**A plugin's data, and anything that held a number:**

4. One of Habbo's effects or pet types that arrives after the hotel took its number has another
   number here. Read an effect's number from the hotel (its bundle's `Ids`), not from Habbo's
   effect map.
5. An effect can be given, sold or saved in a wired box only once the hotel has its library. A
   plugin that gives an effect of its own ships the library, uploaded under **Assets**.

**The hotel:**

6. The migration (`MoveEffectAndPetNumbersToRows`) drops a column, so the server stops and asks
   before it runs: back the database up, then `Turbo.Main migrate --allow-destructive`
   (`docs/database.md`). It is in the same release as `MoveFigureDataToRows` and
   `DropFurnitureSpriteId`, so one backup and one run cover all three.
7. An effect's own length moved from `Turbo:Effects:DurationOverrides` to its row. Lengths saved
   on the panel's Settings page are moved by the migration; lengths written in an `appsettings`
   file are not, so enter those on the effect's bundle page under **Assets** and remove the key.
   `Turbo:Effects:MaxEffectId` and `Turbo:Wired:MaxEffectId` are read by nothing: remove them.
8. A hotel that sold an effect it has no library of syncs it from Habbo or uploads it: until
   then the catalogue editor and a purchase refuse it. Effects players already own stay theirs.
9. An effect library uploaded before this release is given its row as the server first starts.
   One drawn under a number another effect has gets the next free number, and is stored renamed.

## Figure data is rows (2026-12-20)

The hotel's colours, kinds of clothing, pieces and parts are rows of their own
(`figure_palettes`, `figure_colors`, `figure_set_types`, `figure_sets`, `figure_set_parts`,
`figure_parts`), and `gamedata_figure_records` is gone. Every colour, piece and part kept its
number (`docs/gamedata.md`, *Numbers*).

**A plugin's code:**

1. `IGamedataFigureService.GetPalettesAsync` returns a `FigurePalettesSnapshot`: the palettes are
   its `Palettes`, with the next free colour and palette numbers beside them.
2. `FigureImportItem` has `HotelKey`: the key the record has in the hotel, when the hotel had taken
   Habbo's number.
3. A plugin that read `gamedata_figure_records` reads the figure data through
   `IGamedataFigureService` (records, as before) or `IFigureDataProvider`.

**A plugin's data, and anything that held a number:**

4. A piece or a colour of Habbo's that arrives after the hotel took its number has another number
   here. Read a piece's number from the hotel (a search by its fields), not from Habbo's file.

**The hotel:**

5. The migration (`MoveFigureDataToRows`) drops a table, so the server stops and asks before it
   runs: back the database up, then `Turbo.Main migrate --allow-destructive`
   (`docs/database.md`). It is in the same release as `DropFurnitureSpriteId`, so one backup and
   one run cover both.
6. A colour whose number a colour of another palette had too gets a new number. Habbo's figure
   data has none, so this is a hotel's own colours only; a saved look that wore one loses that
   colour at its next fitting.
7. A clothing library the hotel uploaded is given the parts its file holds as the server first
   starts. One that redrew a part another library also draws no longer takes that part over:
   upload it again under the other library's name to replace it.

## A furni's number is its definition's id (2026-12-20)

`furniture_definitions.sprite_id` is gone. The number the client knows a furni by (the furnidata
`id`, the type in every packet, the type the client sends) is the id of the furni's definition
row, so it differs from hotel to hotel and no two furni can share one
(`docs/gamedata.md`, *How it works*).

**A plugin's code:**

1. `FurnitureDefinitionSnapshot.SpriteId` is removed: use `Id`. The same field is gone from
   `FurnitureItemSnapshot`, `RoomItemSnapshot`, `RecyclerPrizeSnapshot`, `FurnitureListItem` and
   `FurnitureImportItem`; each has its definition's id already. Delete `SpriteId = ...` from the
   snapshots your tests build.
2. `IFurnitureDefinitionProvider.TryGetDefinitionBySprite(type, sprite)` is removed. A type the
   client sent is a definition's id: `TryGetDefinition(id)`, or `TryGetDefinition(type, id)`
   (`FurnitureDefinitionProviderExtensions`) when the client said floor or wall, which answers
   nothing for a furni of the other kind.
3. `CatalogProductSnapshot.SpriteId` is `ClassId` (a furni's definition id, or what the product's
   type reads there, as an effect's id), and `CatalogGiftRequest.SpriteId` is `BoxStuffTypeId`.
4. `IGamedataFurnitureService.ImportAsync` and `IGamedataImportJobs.StartAsync` take the clashes
   to merge as Habbo's (`takeAsHabbo`; `[]` takes none), and `FurnitureImportAction` has `Clash`.
5. A room copy file has no `sprite` beside a furni's `className`; one written before still reads,
   and the field is ignored.

**A plugin's data, and anything that held a number:**

6. Name furni by classname (`TryGetDefinitionByName`), never by a number: a config value, a seed
   row or a constant that held a sprite id names another furni now, or none. A number stored in a
   plugin's own table is not rewritten by the server's migration; rewrite it in a migration of
   the plugin's, before the hotel updates if it needs the old numbers (after the update only
   Habbo's own numbers are left, in `habbo_furniture`).
7. A client module that compares a furni's type with a number compares its class name instead
   (`IFurnitureData.className`).

**The hotel:**

8. The migration (`DropFurnitureSpriteId`) drops a column, so the server stops and asks before it
   runs: back the database up, then `Turbo.Main migrate --allow-destructive`
   (`docs/database.md`).
9. It rewrites the numbers the server stored: wired chest logs, reward track prizes, wired
   contracts, and the number a wired condition or selector compares `@class_id` with. A number a
   wired setup copied out of `@class_id` into a variable of its own is not known to be a furni's,
   and is left as it is: set it again.
10. Players' clients read the new numbers from the furnidata as they load; nothing is cached
    across a reload. A tool of the hotel's that kept furnidata ids (a CMS page, a script) reads
    them again.

## Plugin files served from src (2026-11-29)

Clients are served a plugin's `wwwroot/src/` at `/gamedata/plugins/<key>/<path>`, and its
`wwwroot/template-patches.json` at `/gamedata/plugins/<key>/patches/<hash>`; nothing else of
`wwwroot/` is served (`docs/client-modules.md` §3). A plugin with no `wwwroot/` files but its patch
file needs nothing.

1. Move every file of `wwwroot/` but `template-patches.json` into `wwwroot/src/`, keeping its folders:
   `wwwroot/icon.png` becomes `wwwroot/src/icon.png`, `wwwroot/styles/` becomes
   `wwwroot/src/styles/`, `wwwroot/windows/` becomes `wwwroot/src/windows/`. A file left beside
   `src/` is the hotel's to read and no client's.
2. Paths stay as they were: `"styles/tab0.png"` in a patch, an overlay, a font or an image style, and
   `assetUrl('icon.png')` in a module, name the same file, now in `src/`.
3. An address a plugin wrote out in full names `/gamedata/plugins/<key>/<path>`, with no `assets/`.
4. A hotel moves its own data plugin and the themes made in its panel the same way:
   `plugins/hotel/wwwroot/styles/` and `wwwroot/windows/` into `plugins/hotel/wwwroot/src/`, and so for
   each theme. The panel writes uploads and windows into `src/` from now on.

## To .NET 11 (2026-11-22)

The server is built for .NET 11, and a plugin's project builds against its assemblies, so the
project moves with it. A plugin that is only sources and a manifest, compiled by the server, needs
nothing.

1. Install the .NET 11 SDK (11.0.100 or later). The policy analyzer `Turbo.Plugin.props` brings in
   is built against the C# 15 compiler, which SDK 10 cannot load. A plugin with a `global.json`
   pins `11.0.100` in it.
2. Set `<TargetFramework>net11.0</TargetFramework>` in `server/<Name>.csproj` and in
   `tests/<Name>.Tests/<Name>.Tests.csproj`.
3. Build the server you point `TurboBin` at from this version: its bin folder is now
   `Turbo.Main/bin/Debug/net11.0`, which is also the template's default in `tools/host.mjs` and
   `Directory.Build.props`.
4. A plugin that pins a package of its own moves EF Core and `Microsoft.Extensions.*` to 11.0.0,
   and drops its references to `Microsoft.Extensions.*.Abstractions`, `Microsoft.Extensions.Options`
   and `Microsoft.Extensions.Primitives`: .NET 11 carries them, and a reference warns NU1510.
5. Rename a type called `union` or `closed`, or write it `@union`/`@closed` where it is used:
   both are C# 15 keywords now, and `closed x;` or `union x;` no longer declares a field.

`npm run check` (or `dotnet build server/<Name>.csproj`) then fails where the server's compile
would, as before.

## Furniture-service replacements (2026-10-29)

Custom replacements of `IGamedataFurnitureService` must implement `PreviewVendingRepairAsync`
and `RepairVendingAsync`. The preview returns versioned, paged suggestions; apply accepts explicit
selections, preserves saved access unless requested otherwise, and rejects stale selections with
`VendingRepairConflictException`. Apply the selected batch and its history in one transaction.
The built-in implementation supports these methods; ordinary furniture logic plugins need no
change. See [Gamedata](gamedata.md) for the API and repair behavior.

## Theme-file providers (2026-10-28)

Implementations of `IThemeFileService` now implement `ThemeViewAsync`, returning a `ThemeView`
whose `Look` and `SessionVariables` come from the same materialization. Do not implement this by
combining independent `ThemeVariablesAsync` and `ThemeLookAsync` calls: invalidation between them
could pair different builds. Keep the existing methods as projections of your shared build.

Preserve the session projection: null when the default file supplies the requested theme, otherwise
the merged variables without the external-text URL. The complete `Look` includes that URL when
present and uses the existing revision algorithm. Continue retaining revisioned views for `FindLook`;
variables-only requests must not consume retention slots. A build first requested as variables
must still be retained when subsequently requested as a view or look.

Custom `IThemeAudiences` implementations initializing a session consume `ThemeViewAsync` once and
record its `Look.Revision` in the shared `IThemeClientState`. Existing callers of the legacy
theme-file methods need no source changes. See `docs/plugin-data.md`, "Replacing the theme-file provider".

## Theme audience providers (2026-10-28)

Host integrations implementing `IThemeAudiences` now implement its inherited `IThemeResolver`.
Implement `ResolveAsync` for the supplied batch of players and accepted preview requests,
returning the default theme and an entry for every player. Recheck permissions and saved choices
without reading or changing displayed revisions. There is no default implementation that skips
live updates.

Inject the host's singleton `IThemeClientState` into the audience provider. In `SessionAsync`,
record the accepted preview request (null if rejected) and `Look.Revision` from the same
`IThemeFileService.ThemeViewAsync` result used for the session variables, using `NoteDrawn`. Register the audience replacement after
the content module; the default `IThemeResolver` alias follows `IThemeAudiences`. Keep one shared
tracking service for session initialization and live reload. Existing plugins using the audience
API without implementing it need no changes.

## To source-only plugins (2026-10-27)

Turbo no longer loads a plugin's assembly. The server compiles the plugin from its C# sources as it
loads it, against the plugin surface only (`Turbo.Contracts`, `Turbo.Primitives`, `Turbo.Database`
and the packages listed in `docs/plugin-loading.md`), refuses code that breaks the plugin rules
(`TPP001` to `TPP006`), and builds the client module from `client/src/` itself. A plugin folder holds
sources and files, never a `.dll`.

A plugin made before this ships an assembly, so it no longer loads: the folder is **Rejected**
(`X.dll is a .dll file`), or it compiles and fails where it used the server's internals. Go through
the steps below from top to bottom. Two plugins went through them and are worth reading beside this
page:

- [turbo-events-plugin#1](https://github.com/Diddyy/turbo-events-plugin/pull/1): layout, project
  file and release only; the plugin used no internals.
- [turbo-roomcopy-plugin#1](https://github.com/Diddyy/turbo-roomcopy-plugin/pull/1): the same, plus
  two internals moved to contracts (the furni custody to `IRoomFurniWriter`, the box variable ids to
  `WiredVariableId.OfBox`).

The template (`docs/examples/turbo-plugin`) is already in the new shape: when in doubt, copy what it does.

### 1. Build a server that ships the plugin SDK

Build `Turbo.Main` from turbo-cloud main (`dotnet build Turbo.Main/Turbo.Main.csproj`). Its bin
folder now holds `plugin-sdk/Turbo.Plugin.props`: the references, C# version, policy analyzer and
Orleans generator the server compiles plugins with. Your project imports it from there, so your
build fails where the server's compile would. `TurboBin` names that bin folder.

### 2. Move to the template's layout

```
manifest.json                 at the plugin's root
server/                       the C# sources (and the server project, server/<Name>.csproj)
client/src/index.ts(x)        the client module's entry, if the plugin has one
wwwroot/src/                  files clients load (icons, images, data): no JavaScript
wwwroot/template-patches.json changes to the game's windows, as data
gamedata/                     texts and variables, as before
tests/<Name>.Tests/           the tests
```

The server compiles `server/**/*.cs` unless the manifest says otherwise. **Check this first:** when
`Sources` matches no `.cs` files but the folder contains C# sources or a `.csproj` outside `bin/`
and `obj/`, the server rejects the plugin with `no sources found`. The reason names the globs and
where it found code. Move the sources under `server/`, or name them in `Sources` (step 3). A genuine
data plugin with no code still loads (`docs/plugin-data.md`). Never let `Sources` reach your tests:
`["**/*.cs"]` compiles `tests/` too, which does not build without xunit.

### 3. Manifest

- Remove `AssemblyFile` and `BuiltAgainst`. Neither is read any more.
- Add `"Sources": ["src/**/*.cs"]` only if your sources are not under `server/`. Globs are relative to
  the plugin's folder; `bin/` and `obj/` are never sources, and a glob that leaves the folder is
  refused.
- Keep `"ApiVersion": 1`. The plugin API stays 1.

```json
{ "Name": "Turbo Events", "Key": "events", "Version": "1.0.0", "Author": "Diddyy", "TablePrefix": "events_", "ApiVersion": 1 }
```

### 4. Server project

Replace the hand-written references with the SDK import. Before (turbo-events):

```xml
<EnableDynamicLoading>true</EnableDynamicLoading>
<CopyLocalLockFileAssemblies Condition="'$(DesignTime)' != 'true'">false</CopyLocalLockFileAssemblies>
...
<PackageReference Include="Microsoft.EntityFrameworkCore" />
<PackageReference Include="Microsoft.Orleans.Core.Abstractions" />
<Reference Include="Turbo.Contracts" HintPath="$(TurboCloudPath)\Turbo.Contracts\bin\..." Private="$(TurboPrivate)" />
<None Include="manifest.json" CopyToOutputDirectory="PreserveNewest" />
```

After:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="$(TurboBin)/plugin-sdk/Turbo.Plugin.props" />
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <RootNamespace>TurboEvents</RootNamespace>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
    <NoWarn>$(NoWarn);CS1591</NoWarn>
  </PropertyGroup>
  <ItemGroup Condition="'$(DesignTime)' == 'true'">
    <!-- dotnet ef, at the server's EF Core version. -->
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

- Set `TurboBin` in `Directory.Build.props` (default: a turbo-cloud checkout's built `Turbo.Main`) or
  pass `-p:TurboBin=...`. turbo-events' `Directory.Build.props` is a working one.
- A plugin brings **no package of its own**. Every package reference goes; what the plugin may use is
  the framework (.NET, ASP.NET Core, `Microsoft.Extensions.*`) and the list the props reference. Code
  from a package that is not on the list has to become the plugin's own source (if its license
  allows), or use what the framework has (`System.Text.Json`, `HttpClient`, ...).
- `Directory.Packages.props` pins only your tests' packages.

### 5. Whatever the project file added to the assembly

The server reads the `.cs` files the manifest names and nothing else: not the `.csproj`, not
`Directory.Build.props`. Anything those added to the assembly is missing from the server's compile.

- `InternalsVisibleTo` in the project file: move it into a source file, so the assembly the server
  compiles is the one your tests saw (turbo-events' `server/Properties.cs`):

  ```csharp
  using System.Runtime.CompilerServices;

  [assembly: InternalsVisibleTo("TurboEvents.Tests")]
  ```

- `EmbeddedResource` (a JSON file, images, a word list): there is no assembly file to embed in. Ship
  the file in the plugin's folder and read it with `IPluginFiles` (take it by constructor;
  `OpenRead("data/rooms.json")`, null when the file is missing), or turn small data into a constant
  in code.
- The assembly's folder (`typeof(X).Assembly.Location`, `AppContext.BaseDirectory`): the plugin's
  assembly is compiled in memory and has no file. Read the plugin's own files through `IPluginFiles`.
- `Compile Include` of sources outside `server/`: name them in the manifest's `Sources` instead.

### 6. Client module

The server builds the module from `client/src/index.tsx` (or `index.ts`) and registers it; it serves
no JavaScript from `wwwroot/src/` (`docs/client-modules.md`, "How the server builds a module").

- A module shipped as built JavaScript (`wwwroot/<key>.js`, now `wwwroot/src/`): move its sources to `client/src/`, entry
  `index.ts` or `index.tsx`, and delete the built file and the build step (esbuild in your scripts).
  A plain `.js` module becomes `index.ts` as it is: rename it and fix what TypeScript reports.
- A module may import its own `.ts`, `.tsx` and `.json` files under `client/src/`,
  `@nitrodevco/client-module-sdk` (and `.../theme`), and the client's `react`, `react/jsx-runtime`
  and `zustand`. Any other package, a `.js` file, a file outside `client/src/`, a `data:` or `https:`
  import fails the build, with its `file:line:column`. A module that loaded a peer `.js` file by URL
  imports it statically instead.
- A plugin that called `IClientModuleRegistry.Register(Key, "<key>.js")`: drop the call when the
  entry is `client/src/index.ts(x)` (the server registers that one itself), or pass a `.ts`/`.tsx`
  entry under `client/src/` (`Register(Key, "client/src/other.ts")`). A `.js` entry throws.

### 7. From the server's internals to the contracts

A plugin that compiled against `Turbo.Rooms`, `Turbo.Furniture`, `Turbo.Events` and the rest stops
at `CS0234 The type or namespace name 'Rooms' does not exist in the namespace 'Turbo'` (or `CS0246`
for a type). Each internal a plugin used has a contract now:

| A plugin that used | Uses |
| --- | --- |
| references to `Turbo.Events`, `Turbo.Messages`, `Turbo.Pipeline`, `Turbo.Runtime` | nothing more: `IEventHandler<T>`, `IMessageHandler<T>`, `IMessageBehavior<T>`, `MessageContext` and `IEventPublisher` are in `Turbo.Primitives` under the same names; drop the references |
| a core furni logic (`FurnitureFloorLogic`, `FurnitureWalkToUseLogic`) and its modules (`_ctx`, avatar, map) | `FurniLogic` with `[FurniLogic("key")]` and its `IFurniContext` (`docs/plugin-wired.md`, "Furni logic"): `WalkToAsync`, `WalkToInOrderAsync`, `TileInFront`, `TilesBeside`, `StandsBeside`, `Schedule`/`CancelSchedule` for a timer, `UsagePolicy`, `Walkable`, `OnDetachedAsync` |
| the room's users and map (`RoomGrain`, avatar and map modules) | `IRoomTurn` (`IFurniContext` is one): `RoomUsers` (each a `RoomUser` with `Rotation`, `IsWalking`, `IsIdle`, `EffectId`), `Map` (`IsFloor`, `IsFree`, `CanStand`, `FurniAt`), `StopWalkingAsync`, `SetRotationAsync` |
| the room's chat system (`ChatSystem`, `AvatarSpeech`, `SayAsAvatarAsync`, `WhisperToPlayerAsync`) | `IRoomTurn.SayAsync(user, text, RoomSpeech.Talk)` (or `RoomSpeech.Whisper`, `new RoomSpeech { Shout = true, StyleId = ... }`); in a command, `ICommandRoom.SayAsync` / `WhisperAsync` |
| avatar effects, bot figure or following, temporary furni | `IRoomTurn.SetEffectAsync`, `SetBotFigureAsync`, `SetBotFollowingAsync`, `PlaceTemporaryFurniAsync`, `RemoveTemporaryFurniAsync` |
| the room's furni at a tile from a command | `ICommandRoom.FloorItemsAt(x, y)` |
| a core wired box (`WiredActionShowMessage`) as a base class | a `WiredEffect` of your own with that editor (`docs/plugin-wired.md`), `UsesTextPlaceholders => true`, and `IWiredEffectContext.SayAsync` |
| the furni custody (`IFurnitureCustody.CreateInRoomAsync`, `FurniToPlace`) | `IRoomFurniWriter.CreateInRoomAsync` (`Turbo.Database.Furniture`) with `NewRoomFurni`, in your own unit of work; the room must not be loaded |
| `WiredVariableIdBuilder.CreateFromBoxId(id)` | `WiredVariableId.OfBox(id)` (`Turbo.Primitives.Rooms.Wired.Variable`): the same ids |
| an embedded resource or the assembly's folder | `IPluginFiles.OpenRead(path)` (step 5) |

Contracts are added when plugins need them. When yours is missing, open an issue naming what you
used and why: do not reach the internals by reflection.

### 8. What else changed shape the same day

Code that compiled against the contracts last week may still need these (each is in the changelog):

| Error | Change |
| --- | --- |
| `IWiredEffectContext` has no `ShowMessageAsync` | `SayAsync(user, text, RoomSpeech, ct)`, answering whether it was shown; `onlyForThem: true` is `RoomSpeech.Whisper` |
| `RoomUser` / `RoomFurni` constructor takes more arguments (in tests) | `RoomUser` gained `Rotation`, `IsWalking`, `IsIdle`, `EffectId`; `RoomFurni` gained `Rotation`, `Definition` |
| `PurchaseRequest` / `PurchaseCompletedEvent` needs `Kind` (in tests) | pass the `PurchaseKind` (`Catalog`, `ClubMembership`, `Gift`, `RoomAd`, `ClubGiftClaim`, `LimitedEdition`) |
| `IsArrivingByTeleportAsync` does not exist | `PassesRoomDoorAsync` (teleporters and a plugin's linked pairs) |

### 9. The plugin rules

Code that does one of these is **Rejected** with the rule, file and line (`docs/plugin-loading.md`,
"What a plugin may not do"). There is no setting to allow them; take the code out.

| Rule | You did | Do instead |
| --- | --- | --- |
| `TPP001` | `Assembly.Load*`, `AssemblyLoadContext`, `Activator.CreateInstanceFrom` | ship the code as sources; reflection over the plugin's own types (`typeof(X).Assembly.GetTypes()`) is fine |
| `TPP002` | `[DllImport]`, `[LibraryImport]`, `extern`, `NativeLibrary` | the framework's managed API, or a service outside the server that the plugin calls over HTTP |
| `TPP003` | `unsafe`, pointers, `Unsafe` | `Span<T>`, `MemoryMarshal`, `BinaryPrimitives` |
| `TPP004` | `System.Reflection.Emit` | ordinary code, a source generator the server ships (`[JsonSerializable]`, `[GeneratedRegex]`, `[LoggerMessage]`, `[GenerateSerializer]`) |
| `TPP005` | `Process.Start` | HTTP to a service that runs it, or a scheduled task in the plugin (`docs/plugin-scheduler.md`) |
| `TPP006` | `Microsoft.CodeAnalysis` | not available to plugins |

A folder holding an executable file (`.dll`, `.exe`, `.so`, `.dylib`, `.wasm`, `.nupkg`, or any file
that starts like one) is Rejected the same way. Delete it from the plugin's folder. Images, fonts,
`.nitro` bundles, texts and JSON are fine.

### 10. Tests

The tests run the plugin's project build beside the server's assemblies, not inside the server, so
they may reference what they need from `TurboBin` (`Turbo.Testing.dll` for `FakeHotel`, Orleans'
abstractions). Move them to `tests/<Name>.Tests/` with a `ProjectReference` to
`../../server/<Name>.csproj`; the template's `tests/Skills.Tests/Skills.Tests.csproj` is the shape.

### 11. Check it as the server will

- `npm run check` in a template plugin, or `dotnet build server/<Name>.csproj`: the same references,
  C# 15, nullable, no unsafe code and the policy analyzer, so it fails exactly where the server's
  compile would, as `server/File.cs(line,column)`.
- Then load it: name the plugin's folder (a template plugin's `dist/<key>/`, which `npm run dev`
  keeps current) in the server's `Turbo:Plugin:DevPluginPaths` and look at the admin panel's plugin
  list.

| The panel says | Cause |
| --- | --- |
| Rejected: `no sources found` | `Sources` missed the code in the folder: step 2 |
| Rejected: `server/bin/X.dll is a .dll file` | build output in the plugin's folder: step 9 |
| Rejected: `server/X.cs(12,9): TPP005 ...` | a plugin rule: step 9 |
| Failed: `CS0234 ... 'Rooms' does not exist in the namespace 'Turbo'` | an internal: step 7 |
| Failed: `The client module of <key> did not build: ... is not built into a client module` | a package or `.js` import: step 6 |
| Failed: `A circular dependency was detected for ...` | a replacement takes its own contract by constructor: reach the one it replaces through `ctx.Host<T>()` or `IServiceSlot<T>.Under(this)` (`docs/plugin-services.md`) |

### 12. Release

A server linked to your repository (admin panel, Plugins, Link from GitHub) installs a release's
**sources**: GitHub's archive of the tag, never a file attached to the release.

- Tag `v<Version>` where `Version` is the manifest's at that commit. The server installs whatever
  the tag holds and shows the manifest's version, so check it in the workflow:

  ```yaml
  - name: The tag is the manifest's version
    run: |
      version=$(jq -r .Version plugin/manifest.json)
      if [ "v$version" != "$TAG" ]; then
        echo "manifest.json says Version $version: tag v$version, or change the manifest first." >&2
        exit 1
      fi
  ```

- Build turbo-cloud's `Turbo.Main` (for `plugin-sdk/`), test, check the package, and make the
  release with no asset (`gh release create "$TAG" --verify-tag --generate-notes`). Drop the zip
  step, the `BuiltAgainst` stamp and the pinned turbo-cloud ref. turbo-events' `release.yml` and
  `ci.yml` are working ones.
- The server installs the folder holding the plugin's `manifest.json`, every file in it (tests and
  docs included), so nothing under it may be a binary. A repository with several plugins names the
  plugin's folder in the link's **Folder** field.
- For the panel's upload, `npm run package` (or the plugin's `scripts/package.sh`) makes the zip of
  the sources.

Done: the plugin loads from its sources, and a restart or a reload with nothing changed loads the
kept compile without compiling again (`docs/plugin-loading.md`, "Kept").
