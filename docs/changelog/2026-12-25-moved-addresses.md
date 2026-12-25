---
title: "A hotel's variables follow it to other addresses"
date: 2026-12-25
pr: turbo-cloud@eac9c5bec
breaks: no
who: "plugins that keep a hotel's address in an external variable."
---

**What**: `sudo turbo urls` gives a hotel on its own Linux server other addresses, with their certificates. Every
external variable that names an old address has the new one from then on, a plugin's too, whichever part of the value
it is in. It is `IGamedataVariableService.MoveAddressesAsync`, which `Turbo.Main setup --addresses <file>` calls.

**Action**: none. A plugin that keeps an address anywhere else reads it from the settings each time instead
(`IGamedataHost.PublicUrl`).
