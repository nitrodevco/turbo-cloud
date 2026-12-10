# Packet Ids

- [Introduction](#introduction)
- [The manifest](#the-manifest)
- [Rotating the ids](#rotating-the-ids)
    - [1. Rotate](#1-rotate)
    - [2. Build the client](#2-build-the-client)
    - [3. Bring the build into use](#3-bring-the-build-into-use)
- [Settings](#settings)
- [The routes](#the-routes)
- [Things to know](#things-to-know)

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
  "revision": "TURBO-5f0c1d2e3a4b5c6d",
  "incoming": { "AuthenticationOKMessage": 2491, "PingMessage": 3928 },
  "outgoing": { "ClientHelloComposer": 4000, "PongComposer": 2596 }
}
```

- It is written from the **client's** side and with the client's names: `incoming` is what the
  client receives.
- `revision` is the default manifest's own (`Turbo.Protocol/default-manifest.json`, the ids a
  stock client ships with) while the ids are exactly the default ones, and `TURBO-<hash of the
  ids>` for any others. Two different sets of ids never share a revision.
- Two packets never move: the client's hello and the server's disconnect reason. A client built
  with any ids can say which revision it is, and be told why it is being closed.
- The hotel's manifest is the `Current` row of `packet_manifests`. Rotated ids wait in the
  `Pending` row until a client built with them is live.
- Plugins' packets are not in it. The host gives each a header from a space no core packet uses
  and tells clients at runtime (`docs/plugin-packets.md`), so a rotation never touches a plugin.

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
curl -H "Authorization: Bearer $BUILD_TOKEN" https://admin.example.com/api/client-build/manifest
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
  -d '{"revision":"TURBO-5f0c1d2e3a4b5c6d"}' https://admin.example.com/api/client-build/finished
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

The build token opens the two `/api/client-build` routes and nothing else. Keep it in the client's
`.env` under a name that does not start with `VITE_`, so it is never part of what a browser loads.

## The routes

| Route | Who | What |
| --- | --- | --- |
| `GET /api/client-update` | `admin.settings.view` | The revision spoken, the pending revision, when it comes into use, whether a deploy address and a build token are set. |
| `POST /api/client-update/rotate` | `settings.manage` | New pending ids. 409 while a countdown runs. |
| `POST /api/client-update/deploy` | `settings.manage` | Calls the deploy address. 409 without one, 502 when it refuses or cannot be reached. |
| `POST /api/client-update/activate` | `settings.manage` | Starts the warning and the switch. 409 when nothing is pending. |
| `DELETE /api/client-update/pending` | `settings.manage` | Forgets the pending ids and calls a countdown off. |
| `GET /api/client-build/manifest` | the build token | The manifest to build with. |
| `POST /api/client-build/finished` | the build token | `{ "revision": "..." }`: the build is published. |

## Things to know

- The countdown is the process's own. A restart while it runs leaves the ids pending; report the
  build again, or press Activate.
- A server update that adds or removes a packet changes the manifest and so the revision, unless
  the default manifest changed with it. The client must be built again after such an update, as it
  must after any update that changes a packet.
- A packet added to a hotel still on the default ids takes its id from the default manifest; on a
  hotel that has rotated, it is drawn at random.
- To go back to the default ids, delete both rows of `packet_manifests` while the server is
  stopped and publish a client built with its own default manifest.
