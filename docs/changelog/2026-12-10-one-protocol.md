---
title: "One protocol: Turbo.Revisions is Turbo.Protocol, and the revision registry is gone"
date: 2026-12-10
pr: turbo-cloud@c9867544
breaks: yes
who: "plugins that name IRevision, IRevisionManager, ISessionContext.RevisionId or MessageContext.SetRevisionId; nobody else."
---

**What**: the server speaks one protocol, `IPacketProtocol` (`Turbo.Primitives.Networking.Protocol`),
in place of a registry of revisions chosen per session. `IRevision` and `IRevisionManager` are
removed, with `ISessionContext.RevisionId` / `SetRevisionId` and `MessageContext.SetRevisionId`.
The parsers and serializers moved from `Turbo.Revisions/Revision20260909/` to `Turbo.Protocol/`.
A client whose hello names a production other than `IPacketProtocol.Revision` is sent disconnect
reason 122 (incompatible client version) and closed; before, it stayed connected and every packet
it sent failed.

**Breaks plugins**: a plugin that names `IRevision`, `IRevisionManager`,
`ISessionContext.RevisionId`, `ISessionContext.SetRevisionId` or `MessageContext.SetRevisionId`
no longer compiles.

**Action**: a plugin that read a session's revision takes `IPacketProtocol` by constructor and
reads `Revision`. Packets a plugin registers itself (`docs/plugin-packets.md`,
`docs/plugin-messages.md`) are unchanged.
