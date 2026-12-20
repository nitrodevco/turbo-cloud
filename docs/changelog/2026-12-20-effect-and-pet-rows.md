---
title: "Effects and pet types are rows: an effect the hotel has replaces MaxEffectId, and asset_bundles.ids is gone"
date: 2026-12-20
pr: turbo-cloud@a1072d98e, turbo-admin@7f53ad2
breaks: yes
who: "plugins that used AssetBundleIds, EffectConfig.MaxEffectId, EffectConfig.DurationOverrides or WiredConfig.MaxEffectId, anything that holds an effect's or a pet type's number from Habbo's files, and every hotel (a migration that drops a column)."
---

**What**: an avatar effect and a pet type are rows (`avatar_effects`, `pet_types`), each named
for the library that draws it, and every one kept its number (`docs/gamedata.md`, *Effect and
pet numbers*). An uploaded effect library is an effect like any other: it has its entry in the
effect map and can be given, sold and used in wired. One of Habbo's effects whose number the
hotel gave an effect of its own becomes a row under the next free number; its library is stored
renamed to it, and Habbo's texts, product, furni params and actions table are read in the
hotel's number. The client's list of pet types is written from the rows, so a pet that is taken
away leaves its place empty and no later type moves. An effect's own length is on its row, set
on its bundle's page under **Assets**.

**Breaks plugins**: `AssetBundleIds` is gone, and so are `EffectConfig.MaxEffectId`,
`EffectConfig.DurationOverrides` and `WiredConfig.MaxEffectId`. `asset_bundles.ids` is dropped.
An effect can be given, sold or saved in a wired box only once the hotel has its library. An
effect's or a pet type's number in the hotel can differ from the number in Habbo's files.

**Action**: `docs/upgrading.md`, *Effects and pet types are rows*. In short: ask
`IAvatarEffectProvider.Has` or `IGivableEffects.CanGive` instead of comparing with a highest id,
read a bundle's numbers from `AssetBundleSnapshot.Ids`, and ship the library of an effect a
plugin gives. A hotel backs its database up and runs `Turbo.Main migrate --allow-destructive`
(the same run as for `MoveFigureDataToRows` and `DropFurnitureSpriteId`), enters on the Assets
page any effect length it had written in an `appsettings` file, and removes the three keys.
