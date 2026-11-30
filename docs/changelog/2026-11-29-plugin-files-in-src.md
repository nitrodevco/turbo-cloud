---
title: "A plugin's served files are its wwwroot/src/"
date: 2026-11-29
pr: turbo-cloud@dd1f8c4b3, turbo-admin@7ed9324, nitro-next@c1948096a
breaks: yes
who: "plugins and themes with files clients load, and hotels with images uploaded on the panel."
---

**What**: Clients are served a plugin's `wwwroot/src/<path>` at `/gamedata/plugins/<key>/<path>`,
its built module beside it, and its `wwwroot/template-patches.json` only at
`/gamedata/plugins/<key>/patches/<hash>`, which names `"base": "../"` so a relative picture in it
is a file of `src/`. Nothing else of `wwwroot/` is served (`docs/client-modules.md` §3). The panel
writes uploads, fonts and windows into `wwwroot/src/`.

**Breaks plugins**: a file at the top of `wwwroot/` (an icon, `styles/`, `windows/`, an overlay,
a loading screen picture) is no longer served, so a module's icon, a theme's art and its windows
are missing until they move. The patch file stays where it is.

**Action**: `docs/upgrading.md`, "Plugin files served from src": move every file of `wwwroot/` but
`template-patches.json` into `wwwroot/src/`; the paths that name them stay as they are.
