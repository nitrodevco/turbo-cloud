# Plugin packets

- [Introduction](#introduction)
- [Rules](#rules)
- [Usage](#usage)

## Introduction

A plugin can add packets of its own to Turbo's protocol without touching `Turbo.Protocol`, through
`IExtensionPacketRegistry` (`Turbo.Primitives`). It is the extension side of
`docs/client-capabilities.md`: a client that never asks for a plugin's capability never receives
its packets.

A plugin **names** its packet; it never numbers one. The host gives each name a header as it is
registered and tells every client the name and its header (`TurboPluginMessagesMessage`, to a
client that accepted `client.messages`), so the client module speaks the packet by the same name
and a plugin can be installed while the hotel runs. The hotel's own packets get their headers the
same way, from its manifest (`Turbo.Protocol/README.md`); nothing in a plugin or a client module
holds a header.

For a new plugin, prefer **named messages** (`docs/plugin-messages.md`): a record and a name, with
the codec handled by the host as well. The registry below is for a plugin that writes its own
parser or serializer, for a wire layout a message's schema cannot describe.

## Rules

- A name starts with the plugin's key and a dot (`myplugin.hudState` for the plugin `myplugin`),
  as a named message's does; another prefix is refused with `ArgumentException`.
- A name has one header, the same both ways: its parser reads it and its serializer writes it.
  One parser and one serializer per name, and one serializer per composer type, across all
  plugins; a second claim is refused with `InvalidOperationException`. A named message and a
  packet registered here share the names, so neither can take the other's.
- The header comes from the plugin space, `20000`-`32767` outside `30000`-`30099`
  (`ExtensionPackets.IsPluginHeader`). A core packet never has a header there, whatever the
  hotel's manifest says, so the two cannot meet. A name keeps its header for the life of the
  process: a reloaded plugin's packets come back where they were. It may be another after a
  restart, so do not write it down.
- A serializer is built by the function you register, from the header the host hands it. One that
  writes another header is refused with `ArgumentException`.
- A capability name is not empty and not a core name (`permission.nodes`, `chat.commands.v2`,
  `client.modules`, ...: every name in `ClientCapabilities.SUPPORTED`).
- Core is looked up first, then the registry, so a plugin cannot replace a core packet. A header
  nobody knows is logged as unknown, as before.
- Write serializers against the wire layout.

## Usage

Take the registry from the host services in `StartAsync`, register, and dispose the handles in
`StopAsync`. The registry does not remove anything itself.

```csharp
private readonly List<IDisposable> _registrations = [];

public Task StartAsync(IServiceProvider services, CancellationToken ct)
{
    var registry = services.GetRequiredService<IHostServices>()
        .GetRequiredService<IExtensionPacketRegistry>();

    _registrations.Add(registry.RegisterCapability("myplugin.hud"));
    _registrations.Add(registry.RegisterParser("myplugin.requestHud", new RequestHudParser()));
    _registrations.Add(
        registry.RegisterSerializer(
            "myplugin.hudState",
            typeof(HudStateMessage),
            header => new HudStateSerializer(header)
        )
    );

    return Task.CompletedTask;
}

public Task StopAsync(CancellationToken ct)
{
    foreach (var registration in _registrations)
        registration.Dispose();

    _registrations.Clear();

    return Task.CompletedTask;
}

public sealed record HudStateMessage(int Value) : IComposer, ICapabilityComposer
{
    public string Capability => "myplugin.hud";
}

internal sealed class HudStateSerializer(int header) : AbstractSerializer<HudStateMessage>(header)
{
    protected override void Serialize(IServerPacket packet, HudStateMessage message) =>
        packet.WriteInteger(message.Value);
}
```

The client module uses the same names: `api.packets.registerParser('myplugin.hudState', ...)` and
`api.packets.send('myplugin.requestHud')` (`docs/client-modules.md`).

A composer that implements `ICapabilityComposer` goes only to sessions that accepted its
capability. Send it as any other: to a player with `grainFactory.SendComposerToPlayerAsync`, to a
room with `IRoomGrain.SendComposerToRoomAsync` (or a room object's or wired context's
`SendComposerToRoomAsync`). The room writes a plugin's composer with its registered serializer
before its stream carries it (`WrittenExtensionPacket`), as the host's serializer knows no plugin's
types; a composer with no capability then goes to every session in the room. The parsed message is a normal `IMessageEvent`, handled by an `IMessageHandler<T>` in
the plugin. `IMessageHandler<T>`, `IMessageBehavior<T>` (packet middleware, ordered by `[Order]`)
and the `MessageContext` a handler answers through are contracts in `Turbo.Primitives.dll`, under
the namespace they always had (`Turbo.Messages.Registry`), so a plugin with packet handlers needs
no `Turbo.Messages` reference.
Like a core handler, it is reached only from a session that has logged in (`SignInGate`,
`docs/permissions.md` §11), unless it carries `[AllowAnonymous]`. A client may send an extension
packet whether or not it accepted the capability, so a handler should check that first, for the
session the packet came on:

```csharp
public sealed class RequestHudHandler(IGrainFactory grainFactory) : IMessageHandler<RequestHudMessage>
{
    public async ValueTask HandleAsync(RequestHudMessage message, MessageContext ctx, CancellationToken ct)
    {
        if (!await grainFactory.SessionAcceptsCapabilityAsync(ctx.PlayerId, ctx.SessionKey, "myplugin.hud", ct))
            return;

        // ...
    }
}
```

`SessionAcceptsCapabilityAsync` is false for a session that never asked for the capability, and
for one that is no longer the player's session; `IPlayerPresenceGrain.GetClientCapabilityVersionAsync`
gives the agreed version, 0 when there is none.

A registered capability is accepted at version 1 when a client asks for it
(`ClientCapabilities.Negotiate`); core names keep their own versions.

A plugin's client half, the code that runs in the client and speaks these packets, is a client
module served from the plugin's own folder: `docs/client-modules.md`.
