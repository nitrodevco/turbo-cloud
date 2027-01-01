---
title: "Quiet earnings, and a chest withdrawal's earnings category"
date: 2026-12-25
pr: turbo-cloud@9f86a49d6
breaks: yes
who: "plugins that put earnings into a player's vault, or withdraw from a wired chest."
---

**What**: `IIncomeRewardService.DepositQuietlyAsync` puts an earning into the vault without the "new
earnings" notice `DepositAsync` sends, for a payer that tells the player itself. Credits that wired
gives use it, as Habbo sends no notice for them.

**Breaks plugins**: `WiredChestWithdrawRequest.EarningsCategory` is a `VaultRewardCategoryType`, where
it was a `WiredEarningsCategory`, since a full credit chest files its overflow under Wired chests.
A class that implements `IIncomeRewardService` itself has a method to add.

**Action**: `docs/upgrading.md`, "Wired chest withdrawals".
