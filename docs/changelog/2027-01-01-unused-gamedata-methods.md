---
title: "Four gamedata service methods nothing used are gone"
date: 2027-01-01
pr: turbo-cloud@ac2d9d9a6
breaks: yes
who: "plugins that call IGamedataHistoryService.ListAsync, IAssetPublishService.GetTargetAsync or IHabboReleaseService.GetAsync."
---

**What**: both `IGamedataHistoryService.ListAsync` methods, `IAssetPublishService.GetTargetAsync` and
`IHabboReleaseService.GetAsync` are removed. The panel had stopped using them, and nothing else did.

**Breaks plugins**: one that calls any of them stops compiling.

**Action**: call what the panel does (`docs/upgrading.md`, "Unused gamedata methods").
