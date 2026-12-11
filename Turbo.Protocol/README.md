# Protocol Contract

This project is the source of truth for the protocol the server speaks: which packets exist, how
each is read and written, and which header each has. There is one protocol, `PacketProtocol`
(`IPacketProtocol`), and every session is served by it. A client whose hello names a production
other than `IPacketProtocol.Revision` is sent disconnect reason 122 (incompatible client version)
and closed.

## Names and headers
A packet is registered by **name**; its header comes from the hotel's packet manifest.

- `Headers.cs` lists the names: `MessageEvent` for what the server reads, `MessageComposer` for
  what it writes. A constant's value is its own name.
- `PacketTables.cs` registers a parser or serializer for each name. It is built whole for one
  `PacketIdMap`, which gives every name its header.
- The hotel's manifest is one row of `packet_manifests` (`PacketManifestStore`), read as the
  server starts (`PacketProtocol.ReloadAsync`). `PacketIdMap.Reconcile` keeps the stored header
  of every packet the server still knows, drops the others, and gives a packet the manifest lacks
  a header nothing in its direction has. The result is stored before it is spoken.
- Rotated ids (`PacketProtocol.RotateAsync`) wait in the `Pending` row and are spoken only after
  `ActivatePendingAsync`, which moves them to `Current` in one save and swaps the tables for every
  session. The panel drives both (`docs/packet-ids.md`).
- `default-manifest.json` is the manifest a stock client is built with (the client ships the same
  file): the client's names, from the client's side (`incoming` is what it receives). A hotel
  with no stored manifest starts from it. While a hotel's ids are still the default ones a new
  packet takes its default id; once they differ, or when the file lacks the packet, the id is
  drawn at random below the plugin space. A stored id inside the plugin space
  (`ExtensionPackets.IsPluginHeader`) is not kept either: the host gives plugins' packets their
  headers from there (`docs/plugin-packets.md`), so the two never meet.
- The revision follows from the ids: the default manifest's own for exactly its ids, and
  `TURBO-yyMMddHHmm-hash` for any other (when the ids were made, UTC, and a hash of them). Adding or removing a packet therefore changes it,
  unless the default manifest changes with it.
- `ClientHelloMessageEvent` and `DisconnectReasonMessageComposer` keep their default header in
  every map (`PacketNames`): the hello is read before the server knows what the client was built
  with, and the disconnect reason tells a client built with other ids why it is dropped.

## What lives here
- `Headers.cs`, `PacketTables.cs`, `default-manifest.json`
- `PacketNames.cs`, `PacketIdMap.cs`, `PacketManifestStore.cs`, `PacketProtocol.cs`
- Incoming packet parsers: `Parsers/<Domain>/*MessageParser.cs`
- Outgoing message serializers: `Serializers/<Domain>/*MessageComposerSerializer.cs`

## Boundary
- `turbo-cloud` owns `Parsers`, `Serializers`, the names and the registration
  (`CONTEXT.md`, "Hard boundaries").
- Nothing outside this project gives a core packet a header, and no code names one by number: a
  test asks `PacketHarness.Incoming(name)` / `Outgoing(name)` for the default one.
- A plugin adds packets of its own through the extension packet registry
  (`docs/plugin-packets.md`), not by editing these folders.
- Handler and grain rules (for example the extended profile flow) are in `AGENTS.md` and
  `CONTEXT.md`.

## Packet addition checklist
1. Add the name to `Headers.cs`: `MessageEvent` for a packet the server reads (`XMessageEvent`),
   `MessageComposer` for one it writes (`XMessageComposer`). The suffix is how the name reads in
   a manifest (`XComposer`, `XMessage`), so keep it.
2. Add the packet to `default-manifest.json` under the client's name, with the id the client's
   own default manifest gives it. Without an entry the packet gets a random id and the hotel's
   revision stops being the stock one, so a stock client no longer connects.
3. Add the parser class under `Parsers/<Domain>/*MessageParser.cs`.
4. Add the serializer class under `Serializers/<Domain>/*MessageComposerSerializer.cs`.
5. Register the mappings in `PacketTables.cs`:
   - incoming: `Parsers` with `ids.Incoming(MessageEvent.X)` as the key
   - outgoing: `Serializers` with the composer type and `ids.Outgoing(MessageComposer.X)`
6. Ensure the required `using` directives are present in `PacketTables.cs` for new
   parser/serializer namespaces.
7. A layout only a client naming a protocol feature in its hello reads is a second serializer
   for the same composer type, registered in `FeatureSerializers`; the one in `Serializers`
   keeps writing what it wrote (`docs/client-features.md`).
8. Keep naming consistent (`*MessageParser.cs`, `*MessageComposerSerializer.cs`), and keep
   parsers and serializers deterministic and side-effect free.
