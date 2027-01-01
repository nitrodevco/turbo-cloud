---
title: "Furniture services take the furniture picked"
date: 2026-12-25
pr: turbo-cloud@2706679cb
breaks: yes
who: "plugins that call or replace IGamedataFurnitureService, or replace IAssetBundleStore, and scripts that call the panel's gamedata routes."
---

**What**: `PreviewHabboValuesAsync`, `TakeHabboValuesAsync` and `PreviewVendingRepairAsync` of
`IGamedataFurnitureService` take the ids of the definitions to work on, or `null` for every one, and
`ListIdsAsync` gives the ids of everything a search finds. `IAssetBundleStore.FolderStamp` says
whether a kind's folder has changed since it was last read.

**Breaks plugins**: a call to one of the three has an argument to add, and a class that implements
either interface itself has a method to add. In the panel's API, both previews are a `POST` to
`.../habbo-values/preview` and `.../vending-repair/preview`, and the client's files moved out of
`GET /api/admin/gamedata` to `/api/admin/gamedata/files`.

**Action**: `docs/upgrading.md`, "Furniture-service replacements", and pass `null` for the ids to
keep what a call did.
