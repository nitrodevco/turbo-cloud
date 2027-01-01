# Packet Ids

- [Introduction](#introduction)
- [The manifest](#the-manifest)
- [Shuffling](#shuffling)
- [The encryption key](#the-encryption-key)
- [Things to know](#things-to-know)
- [Updating a hotel to this](#updating-a-hotel-to-this)

## Introduction

Turbo does not hold a packet's id in its code. A packet is a **name** (`Turbo.Protocol/Headers.cs`),
and the hotel keeps a **manifest** that says which id each name has. The client is given the same
manifest as it is [published](client-releases.md), so the two always agree, and a hotel can give every
packet a new random id whenever it likes: a script written against yesterday's ids reads nothing today.

The manifest's **revision** is what the client sends in its hello. A client built with other ids
names another revision and is disconnected with reason 122 (incompatible client version) before it
can send anything else.

## The manifest

```json
{
  "revision": "TURBO-2612111504-5f0c1d2e",
  "incoming": { "AuthenticationOKMessage": 2491, "PingMessage": 3928 },
  "outgoing": { "ClientHelloComposer": 4000, "PongComposer": 2596 }
}
```

- It is written from the **client's** side and with the client's names: `incoming` is what the
  client receives.
- `revision` is the default manifest's own (`Turbo.Protocol/default-manifest.json`, the ids a
  stock client ships with) while the ids are exactly the default ones. Any other ids are named
  `TURBO-yyMMddHHmm-hash`: when they were made, in UTC, and eight digits of a hash of the ids. A
  revision stays with its ids from then on, so it says how old a shuffle is, and two different
  sets of ids never share one. (A hotel that shuffled before the stamp keeps its `TURBO-<hash>`
  until it shuffles again.)
- Two packets never move: the client's hello and the server's disconnect reason. A client built
  with any ids can say which revision it is, and be told why it is being closed.
- The hotel's manifest is the `Current` row of `packet_manifests`. New ids are in the `Pending` row
  until the client that has them is live. Each row has the [encryption key](#the-encryption-key)
  that goes with its ids.
- Plugins' packets are not in it. The host gives each a header from a space no core packet uses
  and tells clients at runtime (`docs/plugin-packets.md`), so a shuffle never touches a plugin.

## Shuffling

A shuffle draws a new random id for every packet but the two pinned ones and, while the hotel encrypts, makes a
new key pair. The hotel does it with every [deploy of its client](client-releases.md#what-a-deploy-does), which
writes both into the client's files. It goes on speaking the old ids until every target has those files: then it
warns everyone online, replaces the page, changes over, and clients reload by themselves.

- To shuffle with nothing new to deploy, press **Build and deploy** under **Server → Client** all the same: the
  client is built from the same commit and goes live with other ids.
- To deploy without a shuffle, turn `Turbo:ClientUpdate:ShuffleOnRelease` off on the panel's Settings page.
- What a deploy drew that failed or was stopped is never used: the next one draws again.

A hotel that never shuffled speaks the default ids, which any stock client has.

## The encryption key

A client can encrypt its connection the way Habbo's does: a Diffie-Hellman exchange signed with the
hotel's RSA key, then RC4. The client has the public half of that key, so it travels with the
manifest.

1. Turn on `Turbo:Crypto:Enabled` on the panel's Settings page. It applies at once.
2. Deploy the client again. The hotel makes its key pair for the ids it speaks, and players have the
   key the next time they load the client.

- The key is kept with its ids (`packet_manifests.key_pair`) and a [shuffle](#shuffling) replaces
  both: a client with other ids is never left with a key that no longer fits.
- Until a player loads the new client, their old one connects unencrypted, as does any other
  client without the key: the client starts the exchange, and the server does not insist on one.
- A client that has the key never goes on without it. If the server can't exchange keys with it, it
  is disconnected.
- **Turning it off** changes the client deployed next. The server goes on answering clients that
  have the key.
- `Turbo:Crypto:EnableServerToClientEncryption` says whether what the server sends is encrypted
  too. The server tells the client as they exchange keys, so it needs no deploy; it applies after a
  restart.
- This is Habbo's scheme and not a substitute for TLS: serve the WebSocket as `wss://` as well.

## Things to know

- A server update that adds or removes a packet changes the manifest and so the revision, unless
  the default manifest changed with it. The client is then
  [published again by itself](client-releases.md#after-a-server-update).
- The ids are only given to a client the hotel [publishes itself](client-releases.md). One that is built and hosted
  somewhere else has the default ids, and can't enter a hotel that has shuffled.
- A packet added to a hotel still on the default ids takes its id from the default manifest; on a
  hotel that has shuffled, it is drawn at random.
- To go back to the default ids, delete both rows of `packet_manifests` while the server is
  stopped, then deploy the client again.

## Updating a hotel to this

What a hotel that ran an earlier version has to do, once:

- **Update the server and the client together.** The server's own extension packets moved from
  30000-30012 to 19900-19912, and the client's hello now names the manifest's revision. An old
  client against a new server loses the Turbo extensions; [deploy](client-releases.md) the new client with the
  server update.
- **Apply the migration** that adds `packet_manifests`: at startup when `Turbo:Database:Migrate` says so, otherwise with `Turbo.Main migrate`.
- **Update every plugin that registers packets.** A plugin no longer gives a packet a header: it
  registers it under `<plugin key>.<name>` and the host assigns the header (`docs/plugin-packets.md`,
  and the changelog entry of 2026-12-10). Its client module uses the same names
  (`api.packets.registerParser('myplugin.state', ...)`).
- **The bug report and client errors plugins** must register their packets as `bugreport.request`
  (server to client), `bugreport.capture` and `clienterrors.report` (client to server): those are
  the names the client claims. Until they do, `:bugreport` gets no capture and no client errors
  arrive.
- **Drop `Turbo:Crypto`'s old keys.** `KeySize`, `PublicKey` and `PrivateKey` are no longer read,
  from the settings files or as `TURBO_CRYPTO_PUBLIC_KEY` and `TURBO_CRYPTO_PRIVATE_KEY`: the server
  makes [its own pair](#the-encryption-key).
- **Clients must be granted `client.messages`** to use any plugin packet: the server tells a client
  the headers of plugins' packets through it. The stock client asks for it; a hotel that set
  `turbo.extensions.disabled` in the client's configuration gets no plugin packets.
- **Anything that named a packet by number** (a script, a proxy rule, a custom client) has to read
  the manifest instead: the `Current` row of `packet_manifests`.
