---
title: "A player may have several avatars"
date: 2027-01-01
pr: turbo-cloud@82a1cb02d
breaks: no
who: "plugins with a registration policy or that handle new players, and any that treat a player as a person."
---

**What**: client build 153's avatar switcher works. A player makes another avatar of their account and
goes on as it without logging out; each is a player of its own. `IPlayerAvatarService` lists an
account's avatars, makes one and issues the ticket to switch with, and `players.account_player_id`
names the player an avatar's account began with. A new avatar goes through `IRegistrationPolicy` and
raises `PlayerRegisteredEvent` like any new player, with the new `RegistrationSource.Avatar`.
`NewPlayer.Account` makes a player an avatar of an account, `NewPlayerResult.Refusal` says what was
refused, and `IPlayerOnboardingService.CheckNameAsync` may be told what a name is for.

**Action**: none; a policy or handler that means people rather than avatars looks at `Source`
(`docs/client-features.md`, "avatar_management").
