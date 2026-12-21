---
title: "Reward tracks come from packs: content/reward-tracks.json replaces the panel's Import from Habbo, and a new hotel no longer has Habbo's two tracks"
date: 2026-12-21
pr: turbo-cloud@027df0ccb
breaks: yes
who: "new hotels, hotels whose two Habbo tracks have furni prizes that name no furni, staff who import tracks from a capture, and scripts that call /api/admin/reward-tracks/import."
---

**What**: a reward track is an item of a plugin's `content/reward-tracks.json`
(`docs/reward-tracks.md`, *Tracks in a pack*). Its furni prizes name the furni by classname, and
the track waits until the hotel has every furni it names. Uninstalling with the plugin's data
takes a track back only while no player has points on it or bought its premium. Habbo's
Introduction and Habboween 2026 tracks are the `habbo-reward-tracks` pack.

**Breaks plugins**: the migration `AddRewardTrackTables` no longer puts Habbo's two tracks in a
new database; a hotel that has them keeps them. The panel's **Import from Habbo**,
`POST /api/admin/reward-tracks/import` and `/import/preview` are removed, and a capture of
Habbo's `RewardTracks` message is no longer read. A track a plugin saves or removes is logged as
`rewardtracks save <ids> for <plugin key>`, from `plugin`.

**Action**: `docs/upgrading.md`, *Reward tracks come from packs*. In short: a new hotel installs
`habbo-reward-tracks` from the Plugins page once Habbo's furniture is in. A hotel whose tracks
list prizes that name no furni installs it with **Replace the rows the hotel keeps as its own**
ticked. Tracks from another hotel come as a pack made with **Make a pack**.
