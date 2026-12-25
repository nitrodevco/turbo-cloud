---
title: "The hotel's owner is made by setup"
date: 2026-12-25
pr: turbo-cloud@1d9dac8a2
breaks: yes
who: "plugins that handle OwnerConfirmedEvent or take IOwnerBootstrap, and hotels that set Turbo:Owner."
---

**What**: `Turbo.Main setup` gets a new hotel ready: it makes the tables, fills in what a hotel starts with and
prints a link to the admin panel. Whoever opens it chooses the name they play under, makes their passkey, links
their Discord account if they like, and owns the hotel. Nobody becomes the owner any other way: not the first
player in development, and not a player whose name or Discord account the configuration has. The panel's
setup links are kept in the database (`admin_setup_links`), so a restart no longer voids them.

**Breaks plugins**: `OwnerConfirmedEvent` and `IOwnerBootstrap` are gone, and the settings `Turbo:Owner:Name`,
`Turbo:Owner:DiscordId` and `Turbo:Owner:FirstPlayerInDevelopment` are read by nothing.

**Action**: `docs/upgrading.md`, "The hotel's owner".
