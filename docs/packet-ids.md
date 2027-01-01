# Packet Ids

- [Introduction](#introduction)
- [The manifest](#the-manifest)
- [Shuffling](#shuffling)
- [The encryption key](#the-encryption-key)
- [A client that builds itself](#a-client-that-builds-itself)
    - [The hotel](#the-hotel)
    - [The client](#the-client)
    - [Trying it](#trying-it)
    - [What happens when the ids change](#what-happens-when-the-ids-change)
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
- The hotel's manifest is the `Current` row of `packet_manifests`. Shuffled ids wait in the
  `Pending` row until a client with them is live. Each row has the [encryption key](#the-encryption-key)
  that goes with its ids.
- Plugins' packets are not in it. The host gives each a header from a space no core packet uses
  and tells clients at runtime (`docs/plugin-packets.md`), so a shuffle never touches a plugin.

## Shuffling

On the panel, under **Server → Client**. A shuffle draws a new random id for every packet but the two pinned
ones and, while the hotel encrypts, makes a new key pair. Both are stored as the **pending** manifest, and
nothing changes for anyone online. Shuffling again replaces them; **Discard**, on the Targets tab, forgets them.

They come into use with the client that has them:

- **The hotel publishes its client itself** ([Client Releases](client-releases.md)): tick **Shuffle** as you
  build and deploy, or publish the live release again with it. `Turbo:ClientUpdate:ShuffleOnRelease` does it with
  each deploy, also of a client the server [builds from its repository](client-releases.md#building-from-a-repository).
- **The client builds itself**: **Shuffle now** on the Targets tab, and see [below](#a-client-that-builds-itself).

Either way everyone online is warned, the hotel changes over, and clients reload by themselves.

A hotel that never shuffles speaks the default ids, which any stock client has.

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

## A client that builds itself

For a client the hotel can't publish: one that a static host builds from Git, or that
[the Linux installer](linux-server.md#its-packet-ids) keeps up to date, where all of this is set up
already. Its build asks the hotel for the ids, and says when players load it.

### The hotel

1. **Make a build token**: **Server → Client → Targets → Generate a build token**. The hotel makes a
   random token, saves it (`Turbo:ClientUpdate:BuildToken`) and shows it **once**: copy it for the
   client's host then. Generating another replaces it, and builds that still have the old one are
   refused until they are given the new one.
2. **Make sure the client's build can reach the admin API**: its routes are on the same host and port
   as the panel's API (`/api/admin/client-build/...`). If that is behind a firewall, let the build host
   through to those; they accept nothing but the build token.
3. **Optional, the build hook**: if the client's host has a deploy hook (an address that builds and
   publishes the site when called), save it under **Build hook**. Set `Turbo:ClientUpdate:DeployMethod`
   to `POST` if the hook wants that. Without it you start the client's build yourself.

### The client

In the environment of wherever the client (nitro-next) is built, or the `.env` at its repository
root:

```ini
TURBO_MANIFEST_URL=https://admin.example.com/api/admin/client-build/manifest
TURBO_BUILD_TOKEN=<the build token>
```

Then pick how the hotel learns that the build is live:

| How the client is published | What to set |
| --- | --- |
| The build's output is served the moment the build ends (the web root is `packages/nitro-react/dist`, or the host swaps it in within a few seconds) | Nothing more: the build reports back itself |
| The output is copied, uploaded or released some time after the build (a release folder swapped in later, a CDN upload, a container image) | `TURBO_BUILD_REPORT=off`, and `yarn packets:activate` as the **last** step of the deploy script, after the new files are being served |
| The client is built somewhere that cannot reach the hotel | Let the hotel [publish it](client-releases.md) instead |

Neither key may be given a `VITE_` name: Vite puts those in the files a browser downloads.

The page the client is served from must not be cached past a reload (`index.html` with
`Cache-Control: no-cache`; the hashed files under `assets/` may be cached for ever). A player's
client reloads when the ids change, and a cached page would bring the old build back.

If players reach the client with an `sso` ticket in the address, a reload sends the same ticket
again. Either issue tickets that survive a reload, or serve the client from a page that writes a
fresh ticket each time it is loaded.

### Trying it

1. Build and publish the client once with the two keys set. Nothing waits, so it is given the
   current ids and the hotel answers its report with "nothing to do". The log line
   `Packet ids of revision ..., from the hotel` shows the fetch worked.
2. On the panel, **Client → Targets → Shuffle now**. The page shows the waiting revision.
3. Start the client's build. When it reports back, the page shows the countdown; everyone online gets
   the alert, is disconnected, and comes back on the new build.

If the build fails with `the hotel answered 401`, the token in the client's environment is not the
one saved on the panel. If it fails with `has no id for ... packet(s) this client has`, the server
and the client are of different versions: update whichever is behind.

### What happens when the ids change

A build reads the manifest: the pending one while one waits, and the current one otherwise. With
`encryption` null, the client doesn't encrypt.

```json
{
  "revision": "TURBO-2612111504-5f0c1d2e",
  "encryption": { "modulus": "c5a1…", "exponent": "10001" },
  "incoming": { "PingMessage": 3928 },
  "outgoing": { "PongComposer": 2596 }
}
```

Once it is published it tells the hotel, with the revision it was built with:

```bash
curl -X POST -H "Authorization: Bearer $BUILD_TOKEN" -H "Content-Type: application/json" \
  -d '{"revision":"TURBO-2612111504-5f0c1d2e"}' https://admin.example.com/api/admin/client-build/finished
```

The client's build and `yarn packets:activate` do both. Told before the new files are live, players
would reload into the old build and be turned away until it is.

The hotel then checks that the revision is the pending one: a build made with other ids is answered
409 and brings nothing into use, a build of the ids already spoken is answered 200 and changes
nothing. It warns everyone online, publishes its own targets if it has any, speaks the new ids and
closes every connection with disconnect reason 122, on which a client reloads.

**Use them now** on the panel does the same without a build's report. Use it only once the new build is
live.

## Things to know

- The countdown is the process's own. A restart while it runs leaves the ids pending; report the
  build again, or deploy again. A hotel installed with [`scripts/linux`](linux-server.md) reports it again in its
  next automatic round.
- A server update that adds or removes a packet changes the manifest and so the revision, unless
  the default manifest changed with it. A client the hotel publishes is
  [published again by itself](client-releases.md#after-a-server-update); one that builds itself must
  be built again after such an update.
- A packet added to a hotel still on the default ids takes its id from the default manifest; on a
  hotel that has shuffled, it is drawn at random.
- To go back to the default ids, delete both rows of `packet_manifests` while the server is
  stopped, then deploy the client again.

## Updating a hotel to this

What a hotel that ran an earlier version has to do, once:

- **Update the server and the client together.** The server's own extension packets moved from
  30000-30012 to 19900-19912, and the client's hello now names the manifest's revision. An old
  client against a new server loses the Turbo extensions; build and publish the new client with the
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
  the manifest instead: `GET /api/admin/client-build/manifest` with the build token.
