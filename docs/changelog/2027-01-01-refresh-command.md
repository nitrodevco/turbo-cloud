---
title: ":reload is now :refresh"
date: 2027-01-01
pr: turbo-cloud@8dfb1f922
breaks: yes
who: "plugins with a command or an alias named refresh. Others have nothing to do."
---

**What**: core's command that reads the catalog, texts, furniture and the like from the database again
is `:refresh <subject>`. The client runs `:reload` itself (it saves and reloads the room), so the line
never reached the server. The permission is still `command.reload`. The server also warns for every name
the client runs itself when a command takes it; before, it knew 13 of them.

**Breaks plugins**: one that registers `refresh` as a name or an alias is refused, as the name is taken.

**Action**: give that command another name (`docs/upgrading.md`, "A command named refresh").
