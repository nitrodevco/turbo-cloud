---
title: "A plugin's PATCH admin routes work from a panel on its own address"
date: 2027-01-01
pr: turbo-cloud@33de35b8b
breaks: no
who: "plugins with an admin route that answers PATCH."
---

**What**: a browser is now allowed to send `PATCH` to the admin API from `Turbo:Admin:PanelUrl`. Where the
panel has another address than the API, the browser used to refuse it before it was sent. A panel on the
API's own address was never affected.

**Action**: none.
