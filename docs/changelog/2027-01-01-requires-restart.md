---
title: "The manifest's Grains setting is RequiresRestart"
date: 2027-01-01
pr: turbo-cloud@e8336bfaf
breaks: yes
who: "plugins whose manifest says Grains. Others have nothing to do."
---

**What**: `"Grains": true` in `manifest.json` is now `"RequiresRestart": true`, which says what it means
for the plugin: the server loads its C# once, as it starts, and changed code waits for a restart. It is
still what lets a plugin declare grains, and it still never restarts the server by itself. The panel, the
console and `TPP007` use the new name.

**Breaks plugins**: one that still says `"Grains": true` is refused with `TPP007`.

**Action**: rename the setting (`docs/upgrading.md`, "RequiresRestart"). What waits for a restart and when
to set it: `docs/plugin-loading.md`, "Plugins That Require a Restart".
