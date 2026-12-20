---
title: "A furni's number is its definition's id: sprite_id is gone"
date: 2026-12-20
pr: turbo-cloud@82b851658, turbo-admin@4b84c00, nitro-next@6d6baf91c
breaks: yes
who: "every plugin that reads a furni's SpriteId or looks a furni up by sprite, plugins and client modules that hold a furni's number, and every hotel (a migration that drops a column)."
---

**What**: `furniture_definitions.sprite_id` is dropped. The number the client knows a furni by
(the furnidata `id`, the type in every packet, the type the client sends) is the id of the
furni's definition row, so no two furni can share one and nothing is numbered by hand
(`docs/gamedata.md`, *How it works*). Habbo's own number for an item is kept in
`habbo_furniture` alone. Taking in Habbo's furniture reports a **clash** for a classname a furni
of the hotel's own already has, and leaves it out until staff say it is Habbo's item.

**Breaks plugins**: `FurnitureDefinitionSnapshot.SpriteId` and
`IFurnitureDefinitionProvider.TryGetDefinitionBySprite` are removed, with `SpriteId` on
`FurnitureItemSnapshot`, `RoomItemSnapshot`, `RecyclerPrizeSnapshot`, `FurnitureListItem` and
`FurnitureImportItem`. `CatalogProductSnapshot.SpriteId` is `ClassId` and
`CatalogGiftRequest.SpriteId` is `BoxStuffTypeId`. `IGamedataFurnitureService.ImportAsync` and
`IGamedataImportJobs.StartAsync` take the clashes to merge as Habbo's. A room copy file has no
`sprite` field. On a hotel that updates, every furni's number changes: a number a plugin stored,
a config value or a client module's constant that named a furni names another one, or none.

**Action**: `docs/upgrading.md`, *A furni's number is its definition's id*. In short: use `Id`
for `SpriteId`, `TryGetDefinition` for a type the client sent, and name furni by classname
wherever a number was written down. A hotel backs its database up and runs
`Turbo.Main migrate --allow-destructive`; the migration rewrites the numbers the server stored
(chest logs, reward track prizes, wired contracts, `@class_id` comparisons), and a number a
wired setup copied into a variable of its own is set again by hand. A new hotel picks the furni
of its seeded reward tracks' furni prizes on the Reward tracks page (`docs/reward-tracks.md`).
