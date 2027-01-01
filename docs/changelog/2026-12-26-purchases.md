---
title: "A purchase is delivered or refunded, whatever fails"
date: 2026-12-26
pr: turbo-cloud@4e7151320
breaks: yes
who: "plugins that charge a player for something, or call the purchase methods of a grain."
---

**What**: `IGrainFactory.BuyAsync` and `BuyUnrecordedAsync` charge a player and hand over what they
paid for as one operation. When the server stops halfway, it gives the price back or hands over the
rest once it runs again. The hotel's own purchases all go through it. `docs/purchases.md` is the page.

**Breaks plugins**: `IGrainFactory.RefundAsync`, `IInventoryGrain.GrantLtdFurnitureAsync` and
`ReceiveEcotronBoxAsync` are gone. `IPlayerSubscriptionGrain.ExtendPurchasedAsync`,
`IPlayerGrain.ChangeNameAsync` and `IRoomGrain.CreateEventAsync` take the purchase's `MovementCause`.

**Action**: `docs/upgrading.md`, "Purchases".
