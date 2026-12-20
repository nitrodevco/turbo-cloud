---
title: "Achievements come from packs: content/achievements.json replaces IAchievementPack, and an achievement's id is the hotel's own"
date: 2026-12-20
pr: turbo-cloud@fb3d4a131
breaks: yes
who: "plugins that registered an IAchievementPack or named an achievement by id, and hotels that used Turbo:Achievements:InstallDefaults or the console's achievement export, defaults, import or sync."
---

**What**: achievement definitions reach a hotel as plugin content. A plugin's
`content/achievements.json` holds one item per achievement, keyed by `key`, and installing the
plugin publishes them through the catalog's audited import: a new one under the hotel's next
free id, a changed one as its next revision (`docs/achievements.md`, *Adding your own
achievements without code*). An achievement waits while it names a currency, a source, a badge
image or a badge text the hotel lacks, and the plan says which. Uninstalling a plugin with its
data archives its achievements and keeps what players earned. The server installs none as it
starts: Habbo's 168 are the `habbo-achievements` pack, installed from the Plugins page.

**Breaks plugins**: `IAchievementPack`, `IAchievementPackRegistry`, `AchievementIds` and
`AchievementIdRange` are gone, and no id is reserved for a plugin: an achievement's id differs
from hotel to hotel. `Turbo:Achievements:InstallDefaults` is read by nothing, and the console's
`achievement export`, `defaults`, `import` and `sync` are removed. A currency an achievement
pays in can no longer be deleted or given another kind on the Content page.

**Action**: `docs/upgrading.md`, *Achievements come from packs*. In short: move a pack class's
definitions into the plugin's `content/achievements.json` (camel-case fields, no id, no
revision, a reward's currency as a key such as `activity_points:0`), and name an achievement by
its key. A hotel's achievements stay as they are, with their ids, progress and awards. It
removes the `InstallDefaults` key, and installs `habbo-achievements` to keep getting Habbo's:
the pack adopts the achievements equal to the hotel's and keeps the ones that differ as the
hotel's own.
