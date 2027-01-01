---
title: "Players who sign up on the site are not asked for a name twice"
date: 2027-01-01
pr: turbo-cloud@7bfd9515b
breaks: no
who: "plugins that create players from a sign-up form of their own."
---

**What**: with the new user flow on, a player created with `RegistrationSource.Site` typed their own
name as they signed up, so their first login no longer has the look and name step, only the starter
room. Players created with `Hotel` (the default) or `Panel` still get both steps.

**Action**: none; a plugin whose own sign-up form asks for the name may pass
`Source = RegistrationSource.Site` to skip the step (`docs/onboarding.md`, "How the client is told").
