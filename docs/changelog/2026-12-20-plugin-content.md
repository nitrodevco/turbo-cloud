---
title: "Plugin content: a content/ folder gives the hotel rows of its own"
date: 2026-12-20
pr: turbo-cloud@28da91a26, turbo-admin@e2fe9e5
breaks: no
who: "authors of data plugins and packs; plugins that call IPluginAdministration or IHotelDataPlugin; hotels that scripted the room model import."
---

**What**: a plugin may carry a `content/` folder, one JSON file per section (`room-models.json`,
`navigator-tabs.json`, `navigator-categories.json`, `event-categories.json`, `currencies.json`,
`catalog-root.json`). Its items are written into the hotel's own tables as the plugin is
installed, updated or rolled back, through the editors the panel uses, and recorded in a ledger:
an equal row the hotel has is adopted, one that differs is kept, and a row staff changed or
deleted since is left alone. Nothing is installed as the server starts. A plugin with nothing but
`content/` is a pack (`docs/packs.md`); the `starter` pack is how a new hotel gets its room
layouts, navigator, currencies and catalog root.

`IPluginAdministration.InstallAsync` and `RollbackAsync` take a `PluginContentOptions`, and
`PlanInstallAsync`, `PlanRollbackAsync`, `ContentSections`, `ContentKeysAsync`, `ContentOfAsync`
and `InstallContentAsync` are new. `PluginActionResult` carries the content report,
`PluginPackage` the sections a package brings, `PluginExportRequest` the rows to package
(`Content`, and `ContentOnly` for a pack that holds nothing else), and `PluginDataKind` has
`Content`. `ICatalogEditService.CreateRootAsync` makes a catalog's root. An event category is
known by its number, as the client titles it: `NavigatorEventCategoryRequest` takes a `Number`
for a new one.

**Removed**: the room model import and export (`GET /api/admin/content/room-models/export`,
`POST .../import`) and `Turbo:Admin:RoomModelsImportMax`: models move between hotels as a pack's
`room-models` section. The migration that seeded `credits`, `duckets` and `diamonds` is retired,
so a hotel made from now on has no currencies until the starter pack is installed; a hotel that
ran it keeps its rows.

**Breaks plugins**: only one that calls `IPluginAdministration.InstallAsync` or `RollbackAsync`,
which passes the new argument (`new PluginContentOptions(playerId)` installs content as the
panel does with nothing ticked), or one that implements that interface itself, which adds the
new members. A plugin that uses neither builds and loads as before.

**Action**: none for a plugin that has no content. To ship data with a plugin, add `content/`
(`docs/packs.md`). A new hotel installs `starter` from the Plugins page
(`docs/first-hotel.md`).
