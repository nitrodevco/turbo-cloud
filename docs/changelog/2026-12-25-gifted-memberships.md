---
title: "Memberships as gifts, and Builders Club upgrades"
date: 2026-12-25
pr: turbo-cloud@dc15021a
breaks: yes
who: "plugins that build a PresentGrantRequest or implement IPlayerSubscriptionGrain themselves (a fake in a test, usually)."
---

**What**: a catalog offer that gives a membership can be bought as a gift, and a Builders Club offer
can raise the furni limit instead of giving days: `CatalogProductDraft.FurniLimitIncrease`,
`CatalogProductSnapshot.FurniLimitIncrease` and `IPlayerSubscriptionGrain.RaiseFurniLimitAsync`.
`Turbo:Players:Subscriptions:BuildersClubMaxFurniLimit` is 2,000,000 by default; it was 1000.

**Breaks plugins**: `PresentGrantRequest.ProductCode` is required, and a class of the plugin's own that
implements `IPlayerSubscriptionGrain` must have `RaiseFurniLimitAsync`. Calling the grain, or making
and buying offers, is as it was.

**Action**: `docs/upgrading.md`, "Memberships as gifts".
