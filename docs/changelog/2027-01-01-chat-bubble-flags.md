---
title: "A chat bubble's flags hold in the client's picker too"
date: 2027-01-01
pr: turbo-cloud@8b83b2980, nitro-next@07633c052
breaks: yes
who: "plugins that bring chat bubbles, call ChatStyles.IsPurchasableStyle or build a ChatStyleSnapshot."
---

**What**: the client's style picker and the server go by the same flags of a chat bubble.
`staffOnly` is built into the chat bundle, so the picker shows such a bubble to staff alone.
`staffOverrideable` lets staff speak in a club or ambassador bubble, not only pick it. An owners only
bubble (`purchasable`) shows for its owners whatever its id. The client's
`disabled.custom.chat.styles` variable is not read any more.

**Breaks plugins**: `ChatStyles.IsPurchasableStyle` is removed, and `ChatStyleSnapshot` has a new
required `StaffOverrideable`: a plugin that calls the one or builds the other stops compiling.

**Action**: see `docs/upgrading.md`, "Chat bubble flags".
