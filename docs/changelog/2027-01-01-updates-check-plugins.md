---
title: "Updates check your plugin first"
date: 2027-01-01
pr: turbo-cloud@088536c
breaks: no
who: "plugins on a hotel that is updated with the deploy scripts."
---

**What**: before an update closes the hotel, the new server compiles each plugin that is turned on, as it would
load it. When it would not take one, the update waits and names the plugin with the reason, in the panel's Updates page
and the deploy's log. A newer version of the plugin lets the update go on by itself. An update that fails restores the
whole database, your plugin's tables and their migrations included.

**Action**: none. To see it beforehand, run `dotnet Turbo.Main.dll check-plugins` in the new release's folder.
