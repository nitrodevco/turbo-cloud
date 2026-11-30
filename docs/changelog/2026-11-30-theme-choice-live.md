---
title: "A player's choice of theme is drawn live"
date: 2026-11-30
pr: turbo-cloud@634c4cd71, nitro-next@efe133d4e
breaks: no
who: "theme (data plugin) authors; a host with its own IThemeLiveReload."
---

**What**: a player who picks a theme in the client's Other settings is sent their new look at once
(`turbo.theme.changed`), and the client draws it with no reload. Before, the client reloaded the
page with the login ticket its login had already used up, and was disconnected.
`IThemeLiveReload.SendLookAsync(player, ct)` sends one player their look when their client draws
another; `turbo.theme.choose`'s handler calls it once a choice is kept.

**Action**: none; a host with its own `IThemeLiveReload` implements `SendLookAsync`.
`docs/plugin-data.md`, "Who gets which theme" and "Live reload".
