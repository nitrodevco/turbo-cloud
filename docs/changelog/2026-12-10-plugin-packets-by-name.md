---
title: "Plugin packets are registered by name; the host gives the headers"
date: 2026-12-10
pr: turbo-cloud@11f5ae9
breaks: yes
who: "plugins that call IExtensionPacketRegistry.RegisterParser or RegisterSerializer, and their client modules' api.packets calls. Plugins that only use named messages ([PluginMessage]) are not affected."
---

**What**: a plugin no longer numbers its own packets. `IExtensionPacketRegistry.RegisterParser`
and `RegisterSerializer` take the packet's **name** (`<plugin key>.<name>`), the host gives the
name a header, and a client that accepted `client.messages` is told every name and its header in
`TurboPluginMessagesMessage`, beside the named messages (with an empty schema). A parser and a
serializer registered under one name share its header. `IExtensionPacketRegistry.HasHeader` is
removed; `Headers`, `TryGetHeader` and `Changed` are new. Core packets get their headers from the
hotel's manifest and never from the space plugin packets are given theirs from, so a hotel can
change its packet ids without any plugin changing. That space is now all of 20000-32767:
Turbo's own extension packets moved from 30000-30012 to 19900-19912 in the default manifest, and
`ExtensionPackets.FIRST_TURBO_HEADER` / `LAST_TURBO_HEADER` are removed. A hotel still on the
default ids takes the new ones as it starts.

**Breaks plugins**: `RegisterParser(int header, IParser)` and
`RegisterSerializer(Type, ISerializer)` are gone, so a plugin that calls them no longer compiles,
and a serializer that passes its own number to `AbstractSerializer<T>` is refused when it is
registered. A client module that names a header in `api.packets.registerParser`,
`registerComposer` or `send` no longer reaches its plugin: the header is not the one the host gave.

**Action**: name each packet and let the host hand the serializer its header:

```csharp
registry.RegisterParser("myplugin.requestHud", new RequestHudParser());
registry.RegisterSerializer("myplugin.hudState", typeof(HudStateMessage), header => new HudStateSerializer(header));

internal sealed class HudStateSerializer(int header) : AbstractSerializer<HudStateMessage>(header) { ... }
```

In the client module, pass the same names where the headers were:
`api.packets.registerParser('myplugin.hudState', ...)`, `api.packets.send('myplugin.requestHud')`.
See `docs/plugin-packets.md`.
