---
title: "Reward tracks can come in packs: content/reward-tracks.json"
date: 2027-01-01
pr: turbo-cloud@027df0ccb
breaks: no
who: "authors of packs with reward tracks."
---

**What**: a reward track is an item of a plugin's `content/reward-tracks.json`
(`docs/reward-tracks.md`, *Tracks in a pack*). Its furni prizes name the furni by classname, and
the track waits until the hotel has every furni it names. Uninstalling with the plugin's data
takes a track back only while no player has points on it or bought its premium.

A track a plugin saves or removes is logged as `rewardtracks save <ids> for <plugin key>`, from
`plugin`. The import of a capture of Habbo's tracks stays as it is.

**Action**: none. Tracks from another hotel come as a pack made with **Make a pack**.
