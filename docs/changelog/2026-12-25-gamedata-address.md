---
title: "The gamedata's address is used as it is set"
date: 2026-12-25
pr: turbo-cloud@1b252901c
breaks: yes
who: "hotels that set Turbo:Gamedata:PublicUrl, and plugins that read it, IGamedataHost.PublicUrl or PluginFileAddresses.ROUTE."
---

**What**: `Turbo:Gamedata:PublicUrl` is the whole address of the client's files, `https://example.com/gamedata`
or `https://gamedata.example.com`. Turbo no longer puts `/gamedata` behind it, so the files can have an
address of their own without it.

**Breaks plugins**: `IGamedataHost.PublicUrl` has the hotel's whole address too, and
`PluginFileAddresses.ROUTE` is `/plugins/`, under it. `PluginFileAddresses.FilesOf` takes that address as a
second argument, and answers as before without it.

**Action**: `docs/upgrading.md`, "The gamedata's address".
