---
title: "The recycler's prizes are rows: recycler_levels and recycler_prizes replace Turbo:Catalog:Recycler:PrizeLevels and the table built into the server"
date: 2027-01-01
pr: turbo-cloud@0cf1c3fb1
breaks: yes
who: "every hotel with a recycler (it is closed until the hotel has a prize table), hotels that set Turbo:Catalog:Recycler:PrizeLevels, and plugins that read RecyclerConfig's prize levels."
---

**What**: what the recycler gives is two tables, `recycler_levels` (a level, numbered 1 to 8 as
the client draws its stars, and its odds) and `recycler_prizes` (a level and a furni's classname).
They are filled by a pack's `content/recycler-levels.json` and `content/recycler-prizes.json`
(`docs/packs.md`, *The recycler*) or on the new **Recycler** tab of the panel's Catalog page, and
the next recycle draws from a change. A prize is kept whether or not the hotel has its level or
its furni, and given once it has both, so a furniture pack can add its furni to the levels a hotel
already has. `scripts/sql/fresh-start/recycler.sql`, which `setup` offers a new hotel, is the Eco
furni in five levels.

**Breaks plugins**: nothing of the prize table is in the server. Both tables start empty, so the
recycler is closed after the upgrade until the hotel runs `recycler.sql` or enters a table.
`RecyclerConfig.PrizeLevels`, `EffectivePrizeLevels()`, `RecyclerPrizeLevelConfig` and
`RecyclerPrizeDefaults` are removed, and a `Turbo:Catalog:Recycler:PrizeLevels` setting is read by
nothing.

**Action**: `docs/upgrading.md`, *The recycler's prizes are rows*. In short: run
`scripts/sql/fresh-start/recycler.sql` with the server stopped, or enter the hotel's own levels on
the Recycler tab and take `PrizeLevels` out of the settings. A plugin reads the table through
`IRecyclerPrizeProvider.GetPrizeLevels()`; furni are added to it by a pack's
`content/recycler-prizes.json`.
