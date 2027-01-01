---
title: "Plugins can have earnings in the earnings window"
date: 2027-01-01
pr: turbo-cloud@820d1ae4e
breaks: no
who: "plugins that keep earnings for players to claim: arcades, shares, daily payouts."
---

**What**: a public class implementing `IIncomeRewardSource` in a plugin is found as the plugin loads
and takes the plugin's services by constructor. Its rows are in the player's earnings window, and a
claim asks it to pay them, until the plugin unloads. Before, only the marketplace's sales could: a
plugin's class was never called. A source that throws is logged, and the player still sees and is paid
their other earnings. The inspector lists it as `income-reward-source`.

**Action**: none; `docs/hotel-api.md`, "Earnings a player collects".
