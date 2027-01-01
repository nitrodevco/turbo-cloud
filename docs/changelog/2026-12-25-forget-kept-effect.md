---
title: "An avatar's kept effect can be taken off from under another"
date: 2026-12-25
pr: turbo-cloud@d2714a047
breaks: yes
who: "plugins that implement IRoomAvatar themselves (a fake in a test, usually). Plugins that go through IRoomTurn, RoomUser and FurniLogic are not affected."
---

**What**: `IRoomAvatar.ForgetKeptEffect()` sets `KeptEffectId` to 0 and leaves the worn effect as it
is. A player who leaves their team while a trap, a freeze or a teleport covers the team's effect no
longer gets it back.

**Breaks plugins**: a class of its own that implements `IRoomAvatar` does not compile without the new
member.

**Action**: add it to a fake: `docs/upgrading.md`, "Avatar effects".
