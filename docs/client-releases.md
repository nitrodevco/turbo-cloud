# Client Releases

- [Introduction](#introduction)
- [Setting it up](#setting-it-up)
    - [1. Add a target](#1-add-a-target)
    - [2. Bring a release](#2-bring-a-release)
    - [3. Deploy it](#3-deploy-it)
- [What a deploy does](#what-a-deploy-does)
- [Shuffling with a release](#shuffling-with-a-release)
- [Going back](#going-back)
- [A client hosted somewhere else](#a-client-hosted-somewhere-else)
- [After a server update](#after-a-server-update)
- [Settings](#settings)
- [The routes](#the-routes)
- [Things to know](#things-to-know)

## Introduction

The panel's **Client** page (Server → Client) publishes the hotel's client: the files a browser
loads to play. It has three tabs.

- **Releases**: the builds the hotel has, which one is live, and **Deploy**.
- **Targets**: where the client is published to: a folder on this server, or a web host over SFTP,
  FTPS or FTP.
- **Packet ids**: the ids the hotel speaks, and **Shuffle** ([Packet Ids](packet-ids.md)).

A client is built **once**, for no hotel in particular. As it is deployed the server writes the
hotel's own packet ids, encryption key and configuration address into one small file beside the
build (`assets/hotel-<hash>.js`). So new ids need no build, a release from last month goes live with
today's ids, and the server needs neither Node.js nor the client's code.

`admin.settings.view` sees the page, `settings.manage` changes anything on it. Every change is in the
command log as `client ...`.

## Setting it up

### 1. Add a target

**Targets → Add a target.** The fields are the ones of the [asset targets](asset-bundles.md):

| Field | What to give |
| --- | --- |
| Protocol | **Folder** for a folder on this server, which your web server (nginx, Caddy, IIS) serves. **SFTP**, **FTPS** or **FTP** for a web host. |
| Remote path | The site's document root, a folder of its own. Files the hotel didn't put there are left alone, except an `index.html`, which it replaces. |
| Public URL | The address players open, such as `https://play.example.com`. The deploy looks there to see that the files can be loaded. Without one nothing is checked. |
| Cloudflare | A zone id and a token, if Cloudflare caches the site: the changed files are purged. |

**Test** signs in and looks at the folder. The first connection to an SFTP server remembers its key,
and a different one is refused from then on.

The web server must not let `index.html` be cached past a reload (`Cache-Control: no-cache`). What
is under `assets/` has its hash in its name and may be cached for ever.

### 2. Bring a release

A release is a zip of what the client's build makes (`packages/nitro-react/dist`). Either:

- **Upload it** on the Releases tab: build with `yarn workspace @nitrodevco/nitro-react build`, and
  zip the `dist` folder.
- **Have the build send it**: `yarn client:send` in the client's repository, as a CI job or from your own
  computer. It needs the hotel's address and [a build token](packet-ids.md#the-hotel) (the client's
  `docs/packets.md`).

The hotel reads a release as it arrives, and refuses what is no client. If the client uses a packet
this server doesn't have, the release is kept and says so, and can't be deployed: update the server first.

A release a build sends waits for staff, unless `DeployOnArrival` is on. Turn it on only if everyone who
has the build token may decide what players run.

### 3. Deploy it

**Deploy** on the release. Its dialog has one choice, [**Shuffle**](#shuffling-with-a-release).

## What a deploy does

Players notice nothing until everything that can go wrong has been tried:

1. Shuffles, if asked to.
2. Sends the new files to every target, beside the ones there. A file already there is not sent again.
3. Looks at each target's public address, for up to `PageCheckSeconds`: the new files must load.
4. Calls the [build hook](#a-client-hosted-somewhere-else), if the ids change and the hotel has one,
   and waits for that build.
5. If the ids change, warns everyone online and waits `ReloadNoticeSeconds`.
6. Replaces the page at every target, and looks at the public address again.
7. If the ids change, speaks the new ones and closes every connection. Clients reload by
   themselves, into the new release.

If one target fails at any of these, every target gets its page from before back and the hotel goes
on with its ids. **Stop** does the same up to step 6.

**When the ids stay the same nobody is disconnected.** Players have the new release the next time they
load the client.

Files the live client no longer uses stay at the target for `KeepOldFilesDays`, for pages that were
open before the deploy, and are then deleted. Only files the hotel put there itself are.

## Shuffling with a release

A **shuffle** gives every packet a new random id and, while the hotel encrypts, makes a new key pair.
Both belong to one revision: they wait, go live and are discarded together.

- **With a deploy**: tick **Shuffle** in its dialog.
- **With every deploy**: turn on **Shuffle on every release** on the Packet ids tab
  (`ShuffleOnRelease`). The dialog's box is then ticked to begin with, and a release that deploys on
  arrival is shuffled too.
- **Without a new release**: **Shuffle now** on the Packet ids tab. The ids wait until you publish
  the live release with them, there or by deploying any release.

A shuffle disconnects everyone for a moment, after the warning.

It makes scripts and bots written for the old ids useless until somebody works out the new ones. It
is **not a secret**: every browser that loads the client gets the ids and the public key.

## Going back

**Deploy** on an earlier release puts it live again, with the ids and key spoken now. The hotel keeps
the newest `KeepReleases`, and always the live one.

## A client hosted somewhere else

A client that is built and hosted by a service of its own (a static host that builds from Git) can't take a
release from the hotel. It builds with the hotel's ids itself ([Packet Ids](packet-ids.md#a-client-that-builds-itself)),
and the hotel only has to have it built again when the ids change:

- Save its deploy hook as **Build hook** (`Turbo:ClientUpdate:DeployUrl`) on the Targets tab.
- A deploy that changes the ids calls the hook, and waits up to `DeployReportMinutes` for that build
  to say it is published. The hotel's own targets change at the same moment.
- A deploy that changes no ids doesn't call it.
- With no target and no release, **Deploy** calls the hook.

## After a server update

An update can add or remove a packet, which changes the hotel's revision. As it starts, the server
publishes the live release again if the client at a target has another revision than it speaks. Ids that
wait go on waiting.

If the live release has a packet the new server lacks, it can't: the log says so, players can't enter, and
the Releases tab shows the problem. Deploy a client made for the new server.

## Settings

`Turbo:ClientUpdate`, on the panel's Settings page:

| Option | Default | What it is |
| --- | --- | --- |
| `Directory` | `client-releases` | The folder the releases are kept in. Relative to the server's folder; `scripts/ploi` and `scripts/linux` keep it outside the server's own releases. |
| `UploadMaxMegabytes` | `128` | The largest release taken. |
| `KeepReleases` | `10` | How many releases are kept. |
| `KeepOldFilesDays` | `7` | How long a target keeps files its client no longer uses. |
| `ShuffleOnRelease` | `false` | Whether every release goes live with new ids and a new key. |
| `DeployOnArrival` | `false` | Whether a release a build sends goes live by itself. |
| `PageCheckSeconds` | `20` | How long a target's public address is asked for what was published before the deploy gives up. |
| `DeployUrl` | empty | The build hook. A secret. |
| `DeployMethod` | `GET` | The HTTP method it is called with. |
| `DeployTimeoutSeconds` | `30` | How long that call may take. |
| `DeployReportMinutes` | `30` | How long a deploy waits for the hook's build to say it is published. |
| `BuildToken` | empty | What a client build signs in with. A secret. Empty: its routes refuse every caller. |
| `ReloadNoticeSeconds` | `30` | How long players are warned before new ids are spoken. `0`: at once, with no alert. |
| `BuildRequestsPerMinute` | `30` | Requests one address may make to the build token's routes a minute. |
| `JobLogLimit` | `200` | Lines of a deploy's log kept for the panel. |

The warning's text is the hotel text `hotel.client_update.notice`, with `{seconds}` filled in.

## The routes

Under `/api/admin`. Those of the panel ask for `admin.settings.view`, and for `settings.manage` where they
change something; each answers with the whole page's data.

| Route | What |
| --- | --- |
| `GET /client` | The ids, the job, the releases and the targets. |
| `POST /client/releases` | A release: the zip is the request's body. 400 when it is no client. |
| `DELETE /client/releases/{id}` | 409 for the live one. |
| `POST /client/deploy` | `{ "releaseId": 3, "shuffle": true }`. Without a `releaseId`, the live release again. 409 while another job runs, with nowhere to publish to, or when the server lacks a packet the client uses. |
| `POST /client/job/cancel` | Stops the deploy. |
| `POST /client/shuffle` | New ids and key, which wait. |
| `POST /client/activate` | Publishes the live release with what waits, and speaks it. 409 when nothing waits. |
| `DELETE /client/pending` | Forgets what waits. |
| `POST /client/build-token` | A new build token, shown this once. |
| `POST /client/targets`, `PUT` and `DELETE /client/targets/{id}` | A target. |
| `POST /client/targets/{id}/test`, `/forget-host-key` | Signs in to it; forgets its SFTP key. |

With the build token (`Authorization: Bearer`) instead of a session:

| Route | What |
| --- | --- |
| `POST /client-build/release` | A release, as above. Answers `{ "message": "..." }`, what became of it. |
| `GET /client-build/manifest` | What to build with ([Packet Ids](packet-ids.md#a-client-that-builds-itself)). |
| `POST /client-build/finished` | `{ "revision": "..." }`: that build is published. |

## Things to know

- **Every target gets the same client and the same ids.** The hotel speaks one set of ids at a time,
  so a target for trying things out has to belong to another hotel.
- One job runs at a time, and it is the process's own: a server that stops in the middle leaves the
  ids waiting. If it stopped while it switched, it publishes the live release again as it starts.
- The build token also sends releases. Keep it like a password, and out of any name that starts
  with `VITE_`, which a build puts in the files a browser loads.
- The published configuration address is the client's own `/config/nitro-config.json` with the hotel's
  [external variables](gamedata.md) over it, from `Turbo:Gamedata:PublicUrl` (or `/gamedata` on the
  client's own address when that is empty).
