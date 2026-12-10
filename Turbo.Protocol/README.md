# Protocol Contract

This project is the source of truth for the protocol the server speaks: which header is which
message, and how each is read and written. There is one protocol, `PacketProtocol`
(`IPacketProtocol`), and every session is served by it. A client whose hello names a production
other than `PacketProtocol.Revision` is sent disconnect reason 122 (incompatible client version)
and closed.

## What lives here
- The registration and the served revision string:
  - `PacketProtocol.cs`
- Header ids:
  - `Headers.cs` (`MessageEvent` incoming, `MessageComposer` outgoing)
- Incoming packet parsers:
  - `Parsers/<Domain>/*MessageParser.cs`
- Outgoing message serializers:
  - `Serializers/<Domain>/*MessageComposerSerializer.cs`

## Boundary
- `turbo-cloud` owns `Parsers`, `Serializers`, `Headers.cs` and the registration in
  `PacketProtocol.cs` (`CONTEXT.md`, "Hard boundaries").
- A plugin adds packets of its own through the extension packet registry
  (`docs/plugin-packets.md`), not by editing these folders.
- Handler and grain rules (for example the extended profile flow) are in `AGENTS.md` and
  `CONTEXT.md`.

## Packet addition checklist
1. Update `Headers.cs`:
   - add/update incoming `MessageEvent` id constants
   - add/update outgoing `MessageComposer` id constants
2. Add the parser class under `Parsers/<Domain>/*MessageParser.cs`.
3. Add the serializer class under `Serializers/<Domain>/*MessageComposerSerializer.cs`.
4. Register the mappings in `PacketProtocol.cs`:
   - incoming: `Parsers` dictionary with the `MessageEvent` key
   - outgoing: `Serializers` dictionary with the composer type and the `MessageComposer` id
5. Ensure the required `using` directives are present in `PacketProtocol.cs` for new
   parser/serializer namespaces.
6. A layout only a client naming a protocol feature in its hello reads is a second serializer
   for the same composer type, registered in `FeatureSerializers`; the one in `Serializers`
   keeps writing what it wrote (`docs/client-features.md`).
7. Keep naming consistent (`*MessageParser.cs`, `*MessageComposerSerializer.cs`), and keep
   parsers and serializers deterministic and side-effect free.
