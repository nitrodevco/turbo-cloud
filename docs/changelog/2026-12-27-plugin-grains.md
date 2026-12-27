---
title: "Plugins can have grains of their own"
date: 2026-12-27
pr: turbo-cloud@79696f064
breaks: no
who: "plugins that want keyed state many calls change at once. Others load and reload as before."
---

**What**: a plugin whose manifest says `"Grains": true` may declare Orleans grains. They take the
plugin's services by constructor and are deactivated, with those services still there, as the plugin
stops. Orleans takes grain types only as the server starts, so installing such a plugin or changing
its C# applies at the next restart; the version running goes on until then, and the panel says what
waits. Texts, settings, the client module and turning it off and on still apply at once. `TestHotel`
runs a plugin's grains, and `hotel.Grains` calls them.

A grain declared without `"Grains": true` is refused with `TPP007` as the plugin is compiled, and a
class implementing one of the hotel's own grain interfaces with `TPP008`. Neither worked before: the
server never registered them.

**Action**: none; `docs/grains.md`, "Grains of a Plugin".
