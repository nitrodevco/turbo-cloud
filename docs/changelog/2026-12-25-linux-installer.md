---
title: "One command installs a hotel on a Linux server"
date: 2026-12-25
pr: turbo-cloud@1b252901c
breaks: no
who: "anyone who sets up a hotel on an Ubuntu or Debian server of their own."
---

**What**: `scripts/linux/install.sh` asks everything about a hotel on the terminal and installs it: .NET, Node.js,
Caddy and the database, the server, the panel, the site, and the client with its imager, at the addresses you
give. It works behind Cloudflare's proxy, gets and renews certificates of its own, sees that your domain leads to
the server, tries the asset host, runs the hotel as a service, and can deploy what is new in the repositories by
itself. The client is built with the hotel's own
packet ids and built again when they are rotated. `sudo turbo` is the command for afterwards.
`Turbo.Main setup --hotel <file>` tells a hotel where it is, for its client.

**Action**: none. `docs/linux-server.md` is the guide.
