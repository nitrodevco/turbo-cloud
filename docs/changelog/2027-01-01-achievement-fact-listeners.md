---
title: "Plugins can hear every achievement fact"
date: 2027-01-01
pr: turbo-cloud@820d1ae4e
breaks: no
who: "plugins that count what players do: quests, streaks, season passes."
---

**What**: a public class implementing `IAchievementFactListener` in a plugin is found as the plugin
loads, takes the plugin's services by constructor, and hears every fact the hotel records (a badge
worn, a pet fed, a room visited: `AchievementSources`) until the plugin unloads. Before, only core's
own quests and reward tracks could: a plugin's class was never called. A listener that throws is
logged and skipped, and no longer fails the action that recorded the fact.

**Action**: none; `docs/achievements.md`, "Hearing every fact".
