---
title: "FurnitureCategory has the furni and coins chests"
date: 2026-12-25
pr: turbo-cloud@d3eb1cad5
breaks: no
who: "plugins that read or set a furniture definition's FurniCategory."
---

**What**: `FurnitureCategory` has `FurniChest` (24) and `CoinsChest` (25), furnidata's special types
for the wired chests. A definition with either already held the number, without a name for it.

**Action**: none. A plugin that compares with `(FurnitureCategory)24` or `25` can use the names.
