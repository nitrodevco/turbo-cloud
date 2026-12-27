# Packet Ids

- [Introduction](#introduction)
- [The manifest](#the-manifest)
- [Setting it up](#setting-it-up)
    - [The hotel](#the-hotel)
    - [The client](#the-client)
    - [Trying it](#trying-it)
- [Rotating the ids](#rotating-the-ids)
    - [1. Rotate](#1-rotate)
    - [2. Build the client](#2-build-the-client)
    - [3. Bring the build into use](#3-bring-the-build-into-use)
- [The encryption key](#the-encryption-key)
- [Settings](#settings)
- [The routes](#the-routes)
- [Things to know](#things-to-know)
- [Updating a hotel to this](#updating-a-hotel-to-this)

## Introduction

Turbo does not hold a packet's id in its code. A packet is a **name** (`Turbo.Protocol/Headers.cs`),
and the hotel keeps a **manifest** that says which id each name has. The client is built from the
same manifest, so the two always agree, and a hotel can give every packet a new random id whenever
it likes: a script written against yesterday's ids reads nothing today.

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
  revision stays with its ids from then on, so it says how old a rotation is, and two different
  sets of ids never share one. (A hotel that rotated before the stamp keeps its `TURBO-<hash>`
  until it rotates again.)
- Two packets never move: the client's hello and the server's disconnect reason. A client built
  with any ids can say which revision it is, and be told why it is being closed.
- The hotel's manifest is the `Current` row of `packet_manifests`. Rotated ids wait in the
  `Pending` row until a client built with them is live.
- Plugins' packets are not in it. The host gives each a header from a space no core packet uses
  and tells clients at runtime (`docs/plugin-packets.md`), so a rotation never touches a plugin.

## Setting it up

Done once. Until it is, the hotel speaks the default ids and any stock client connects; nothing
has to be set up for a hotel that never rotates. A hotel [installed on its own server](linux-server.md#its-packet-ids)
with its client has all of it set up already.

### The hotel

1. **Make a build token**: on the panel, **Server → Packet ids → Generate a build token**. The
   hotel makes a random token, saves it (`Turbo:ClientUpdate:BuildToken`) and shows it **once**:
   copy it for the client's host then, as it is never shown again. Generating another replaces
   it, and builds that still have the old one are refused until they are given the new one.
2. **Make sure the client's build can reach the admin API**: the two build routes are on the same
   host and port as the panel's API (`/api/admin/client-build/...`). If that is behind a firewall, let
   the build host through to those two paths; they accept nothing but the build token.
3. **Optional, the deploy address**: if the client's host has a deploy hook (an address that
   builds and publishes the site when called), save it under **Deploy address**
   (`Turbo:ClientUpdate:DeployUrl`). Set `Turbo:ClientUpdate:DeployMethod` to `POST` on the
   Settings page if the hook wants that. Without it you start the client's build yourself.
4. **Optional, the warning**: `Turbo:ClientUpdate:ReloadNoticeSeconds` (30) and the hotel text
   `hotel.client_update.notice`.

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
| The client is built somewhere that cannot reach the hotel | Leave both keys out, copy the manifest into `packages/nitro-packets/packet-manifest.json` by hand before building (the `curl` under [2. Build the client](#2-build-the-client)), and press **Activate** on the panel once it is published |

Neither key may be given a `VITE_` name: Vite puts those in the files a browser downloads. With the
names above, only the ids and the revision are in the output.

The page the client is served from must not be cached past a reload (`index.html` with
`Cache-Control: no-cache`; the hashed files under `assets/` may be cached for ever). A player's
client reloads when the ids change, and a cached page would bring the old build back.

If players reach the client with an `sso` ticket in the address, a reload sends the same ticket
again. Either issue tickets that survive a reload, or serve the client from a page that writes a
fresh ticket each time it is loaded.

### Trying it

1. Build and publish the client once with the two keys set. Nothing is pending, so it is given the
   current ids and the hotel answers its report with "nothing to do". The log line
   `Packet ids of revision ..., from the hotel` shows the fetch worked.
2. On the panel, **Rotate ids**. The page shows the waiting revision.
3. **Start the client build** (or start it yourself). When it reports back, the page shows the
   countdown; everyone online gets the alert, is disconnected, and comes back on the new build.
4. The command log has each step as `client ...`.

If the build fails with `the hotel answered 401`, the token in the client's environment is not the
one saved on the panel. If it fails with `has no id for ... packet(s) this client has`, the server
and the client are of different versions: update whichever is behind.

## Rotating the ids

On the panel, under **Server → Packet ids** (`admin.settings.view` to see, `settings.manage` to
change). Every step is in the command log as `client ...`.

### 1. Rotate

**Rotate** draws a new random id for every packet but the two pinned ones and stores the result as
the **pending** manifest. Nothing changes for anyone online: the server goes on speaking its
current ids. Rotating again replaces the pending ids; **Discard** forgets them.

### 2. Build the client

A client build reads the manifest from the hotel:

```bash
curl -H "Authorization: Bearer $BUILD_TOKEN" https://admin.example.com/api/admin/client-build/manifest
```

It answers with the pending manifest while one waits, and the current one otherwise, so a build
always gets the ids it will be served with. The client's build does this itself when its `.env`
names the address and the token (`TURBO_MANIFEST_URL`, `TURBO_BUILD_TOKEN`; the client's
`docs/packets.md`).

**Deploy** on the same page has the server call the hotel's deploy address
(`Turbo:ClientUpdate:DeployUrl`): the deploy hook of wherever the client is hosted, which builds
and publishes it again. The address is called from the server and is never sent to a browser.
Without one, build and publish the client by hand.

### 3. Bring the build into use

When the build is published it tells the hotel, with the revision it was built with:

```bash
curl -X POST -H "Authorization: Bearer $BUILD_TOKEN" -H "Content-Type: application/json" \
  -d '{"revision":"TURBO-2612111504-5f0c1d2e"}' https://admin.example.com/api/admin/client-build/finished
```

The client's build sends this itself as it finishes. A host that publishes some time after the
build sets `TURBO_BUILD_REPORT=off` in the client's environment and runs `yarn packets:activate`
as its last step instead: told before the new files are live, players reload into the old build
and are turned away until it is.

The server then:

1. Checks the revision is the pending one. A build made with other ids is answered 409 and brings
   nothing into use; a build of the ids already spoken is answered 200 and changes nothing.
2. Sends everyone online an alert (the hotel text `hotel.client_update.notice`, `{seconds}` filled
   in; "The hotel has been updated. Your client will reload in 30 seconds." by default).
3. After `Turbo:ClientUpdate:ReloadNoticeSeconds`, makes the pending manifest the current one,
   speaks its ids, and closes every connection with disconnect reason 122. A client reloads on
   that reason and comes back as the new build.

**Activate** on the panel does the same without a build's report, for a client published some
other way. Use it only once the new build is live: clients that reload into the old build are
turned away at their hello until it is.

## The encryption key

A client can encrypt its connection the way Habbo's does: a Diffie-Hellman exchange signed with the
hotel's RSA key, then RC4. The public half of that key is compiled into the client, so it travels
with the manifest.

1. Turn on `Turbo:Crypto:Enabled` on the panel's Settings page. It applies at once.
2. Build and publish the client, set up as [above](#the-client). The first build that asks has the
   server make the hotel's key pair and save it (`Turbo:Crypto:KeyPair`, a secret). Every build is
   given its public half beside the ids:

```json
{
  "revision": "TURBO-2612111504-5f0c1d2e",
  "encryption": { "modulus": "c5a1…", "exponent": "10001" },
  "incoming": { "PingMessage": 3928 },
  "outgoing": { "PongComposer": 2596 }
}
```

`encryption` is null while the setting is off, and the client built then does not encrypt.

- The key is not part of the revision. A build that only adds the key brings nothing into use, and
  players get it the next time they load the client. Until then their old client connects
  unencrypted, as does any other client built without the key: the client starts the exchange, and
  the server does not insist on one.
- A client that has the key never goes on without it. If the server can't exchange keys with it, it
  is disconnected.
- **Turning it off** changes the next build only. The server goes on answering clients that have
  the key.
- **A new key**: put `Turbo:Crypto:KeyPair` back on the Settings page and build the client again.
  Clients with the old key can't connect from the moment it is put back, so do both together.
- `Turbo:Crypto:EnableServerToClientEncryption` says whether what the server sends is encrypted
  too. The server tells the client as they exchange keys, so it needs no build; it applies after a
  restart.
- This is Habbo's scheme and not a substitute for TLS: serve the WebSocket as `wss://` as well.

## Settings

`Turbo:ClientUpdate`, on the panel's Settings page:

| Option | Default | What it is |
| --- | --- | --- |
| `DeployUrl` | empty | The address the server calls to have the client built and published. A secret. |
| `DeployMethod` | `GET` | The HTTP method it is called with. |
| `DeployTimeoutSeconds` | `30` | How long that call may take. |
| `BuildToken` | empty | The token a client build reads the manifest and reports back with. A secret. Empty: both build routes refuse every caller. |
| `ReloadNoticeSeconds` | `30` | How long players are warned before the new ids are spoken. `0`: at once, with no alert. |
| `BuildRequestsPerMinute` | `30` | Requests one address may make to the two build routes a minute. |

The build token opens the two `/api/admin/client-build` routes and nothing else. Keep it in the client's
`.env` under a name that does not start with `VITE_`, so it is never part of what a browser loads.

## The routes

| Route | Who | What |
| --- | --- | --- |
| `GET /api/admin/client-update` | `admin.settings.view` | The revision spoken, the pending revision, when it comes into use, whether a deploy address and a build token are set. |
| `POST /api/admin/client-update/rotate` | `settings.manage` | New pending ids. 409 while a countdown runs. |
| `POST /api/admin/client-update/deploy` | `settings.manage` | Calls the deploy address. 409 without one, 502 when it refuses or cannot be reached. |
| `POST /api/admin/client-update/activate` | `settings.manage` | Starts the warning and the switch. 409 when nothing is pending. |
| `DELETE /api/admin/client-update/pending` | `settings.manage` | Forgets the pending ids and calls a countdown off. |
| `POST /api/admin/client-update/build-token` | `settings.manage` | Makes a new build token, saves it and answers with it, this once. 409 when the environment sets the token. |
| `GET /api/admin/client-build/manifest` | the build token | The manifest to build with, and the [encryption key](#the-encryption-key). |
| `POST /api/admin/client-build/finished` | the build token | `{ "revision": "..." }`: the build is published. |

## Things to know

- The countdown is the process's own. A restart while it runs leaves the ids pending; report the
  build again, or press Activate. A hotel installed with [`scripts/linux`](linux-server.md) reports it again in its
  next automatic round.
- A server update that adds or removes a packet changes the manifest and so the revision, unless
  the default manifest changed with it. The client must be built again after such an update, as it
  must after any update that changes a packet.
- A packet added to a hotel still on the default ids takes its id from the default manifest; on a
  hotel that has rotated, it is drawn at random.
- To go back to the default ids, delete both rows of `packet_manifests` while the server is
  stopped and publish a client built with its own default manifest.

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
