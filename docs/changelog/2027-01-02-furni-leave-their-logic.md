---
title: "A pack's furni may leave its logic to its behaviour"
date: 2027-01-02
pr: turbo-cloud@5ffb6c62e
breaks: no
who: "authors of content packs with furni that have a behaviour, and plugins with a content section of their own."
---

**What**: a furni in `content/furniture.json` no longer has to repeat the `logic`, `usagepolicy` and `states` its
behaviour gives it. Before, a pack that left them out lost the behaviour on its second install. A content section
whose rows another section gives part of can do the same: it names that section in `ContentRow.SharedWith` and
answers `IContentSection.ValueFor`.

**Action**: none. A pack that says them in both files works as it did. On a hotel where a second install already took
a furni's behaviour, install the pack again and choose the pack's behaviour where it says staff removed it.
