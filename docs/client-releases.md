# Client Releases

- [Introduction](#introduction)
- [Setting it up](#setting-it-up)
    - [1. Add a target](#1-add-a-target)
    - [2. Build and deploy the client](#2-build-and-deploy-the-client)
- [Building from a repository](#building-from-a-repository)
    - [What the server needs](#what-the-server-needs)
    - [Setting the repository](#setting-the-repository)
    - [Build and deploy](#build-and-deploy)
    - [Building a certain commit](#building-a-certain-commit)
    - [Auto deploy](#auto-deploy)
- [A build that is sent](#a-build-that-is-sent)
- [What a deploy does](#what-a-deploy-does)
- [Shuffling with a release](#shuffling-with-a-release)
- [The releases listed](#the-releases-listed)
- [Going back](#going-back)
- [A client hosted somewhere else](#a-client-hosted-somewhere-else)
- [After a server update](#after-a-server-update)
- [Settings](#settings)
- [The routes](#the-routes)
- [Things to know](#things-to-know)

## Introduction

The panel's **Client** page (Server → Client) publishes the hotel's client: the files a browser
loads to play. It has two tabs.

- **Releases**: the [git repository](#building-from-a-repository) the server builds the client from, and
  [the last releases](#the-releases-listed) that were published, each with its [packet ids](packet-ids.md).
- **Targets**: where the client is published to: a folder on this server, or a web host over SFTP,
  FTPS or FTP. And what a client that is [built somewhere else](#a-client-hosted-somewhere-else) needs.

A client is built **once**, for no hotel in particular. As it is deployed the server writes the
hotel's own packet ids, encryption key and configuration address into one small file beside the
build (`assets/hotel-<hash>.js`). So new ids need no build: the live release is published again with them.

`admin.settings.view` sees the page, `settings.manage` changes anything on it but the repository, which
takes [`admin.client.repository`](#setting-the-repository) too. Every change is in the command log as
`client ...`.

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

### 2. Build and deploy the client

Set the repository the server [builds the client from](#building-from-a-repository), and press
**Build and deploy**. If the server can't build it, have a machine that can [send it](#a-build-that-is-sent).

## Building from a repository

The server can build the client itself, from a branch of a git repository: your fork of
[nitro-next](https://github.com/nitrodevco/nitro-next), or that one. It works with any git host,
public or private.

### What the server needs

On the machine the server runs on, for the user it runs as:

- **git**, 2.31 or newer.
- **Node.js**, the version the client's `package.json` asks for, with **corepack**. Node.js 25 and newer come
  without it: `npm install -g corepack`.
- About 1.5 GB of memory and 500 MB of disk to spare while it builds.

They are looked for on the server's `PATH`, and in `~/.node/bin`, where `scripts/linux/install.sh` puts
Node.js. The page says which are missing.

### Setting the repository

**Releases → Set the repository.**

| Field | What to give |
| --- | --- |
| Repository | Its web address, such as `https://github.com/you/nitro-next.git`. An SSH address is refused. |
| Access token | Only for a private one: a token that may read its contents, and nothing more. On GitHub a [fine-grained token](https://github.com/settings/personal-access-tokens) for that one repository with **Contents: Read-only**. |
| User name | Only where the host wants a certain one beside the token: a GitLab deploy token's own, `x-token-auth` on Bitbucket. |
| Branch | **Find branches** reads them. The client is built from its commits. |

The token is kept sealed, never shown, and sent to that host alone: an address on another host starts
without it. Saving reads the repository, so a wrong token or branch is refused there and then.

Building a client runs the repository's code, and its packages', on the server as the user it runs as. So
choosing the repository needs **`admin.client.repository`** besides `settings.manage`. No wildcard grants
it: give it by name, under Access or in the server's console with
`perm user <name> set admin.client.repository`. The build gets neither the access token nor the
server's own environment, which may hold the database's password, but it can read whatever that user can.

### Build and deploy

**Build and deploy** fetches the branch's newest commit, or [the one you choose](#building-a-certain-commit),
builds it and [deploys](#what-a-deploy-does) it to every target. Its dialog also has the choice every deploy
has, [**Shuffle**](#shuffling-with-a-release). It is one job, with git's and the build's output in its log:

- The first build installs the client's packages, which takes a few minutes. Later ones take about one.
- A build that fails changes nothing for players. Neither does **Stop** while it builds.
- If this server lacks a packet the client uses, the build is not deployed: update the server first.
- The release is named by its commit, and shows the branch and the commit's title. A build that didn't go live
  is not kept.
- The code is in `source` in the [release folder](#settings), and the branch's list of commits in `history`.
  Both are deleted with **Forget**.

### Building a certain commit

Under **Commit** in the dialog, choose one of the branch's last 30, or **An older one, by its hash**. **Build
again** on an [earlier release](#the-releases-listed) opens the dialog with that release's commit.

- This **turns Auto deploy off**, as the next push would replace the commit you chose. Turn it on again when you
  want the newest. If the server's environment sets `DeployOnPush`, the panel can't change it: the commit is
  built all the same, and the job's log says that pushes still deploy.
- Only commits of the chosen branch are built. A host such as GitHub also gives out the commits of other
  people's forks under your repository's address, and a build runs the code it is given.

### Auto deploy

Turn on **Auto deploy** (`DeployOnPush`). The server asks the repository every
`RepositoryCheckSeconds` where the branch is, so a push is found without a webhook, also by a server the git
host can't reach. What it finds it builds and deploys, shuffled if
[`ShuffleOnRelease`](#shuffling-with-a-release) is on.

- Only what is pushed after you turned it on, or after you chose the branch, counts as a push.
- Several pushes in a short time make one build, of the newest.
- A push that fails to build, or that you stop, is not tried again by itself: push a fix, or press
  **Build and deploy**. One the server was restarted over is built once it is back.
- Whoever can push to that branch decides what players run, and runs code on this server. Protect it.
- [Building a certain commit](#building-a-certain-commit) turns it off.

## A build that is sent

A machine of your own can build the client and send it: `yarn client:send` in the client's repository, as a CI
job or from your own computer. It needs the hotel's address and [a build token](packet-ids.md#the-hotel) (the
client's `docs/packets.md`).

The hotel reads the build as it arrives, and refuses what is no client. It then waits on top of the releases
for staff to press **Deploy**, and the next one sent takes its place. If the client uses a packet this server
doesn't have, it says so and can't be deployed.

With `DeployOnArrival` on, it goes live by itself. Turn that on only if everyone who has the build token may
decide what players run.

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
- **With every deploy**: turn on `ShuffleOnRelease` on the panel's Settings page. The dialog's box is then
  ticked to begin with, and a release that deploys by itself, on arrival or for a push, is shuffled too.
- **Without a new release**: **Publish again** on the live one, with **Shuffle** ticked.

A hotel that doesn't publish its client itself has **Shuffle now** on the Targets tab instead. The ids
then wait for [the client that is built somewhere else](#a-client-hosted-somewhere-else).

A shuffle disconnects everyone for a moment, after the warning.

It makes scripts and bots written for the old ids useless until somebody works out the new ones. It
is **not a secret**: every browser that loads the client gets the ids and the public key.

## The releases listed

The Releases tab lists the last `KeepReleases` releases that were published, newest first: the commit, when and
by whom it was published, and the packet ids it went live with. Only the live one's files are kept here.

## Going back

**Build again** on an earlier release [builds its commit](#building-a-certain-commit) and puts it live, with the
ids and key spoken now. It is there for releases built from the branch that is set now. One that was sent is sent
again.

## A client hosted somewhere else

A client that is built and hosted by a service of its own (a static host that builds from Git) can't take a
release from the hotel. It builds with the hotel's ids itself ([Packet Ids](packet-ids.md#a-client-that-builds-itself)),
and the hotel only has to have it built again when the ids change:

- Save its deploy hook as **Build hook** (`Turbo:ClientUpdate:DeployUrl`) on the Targets tab.
- A deploy that changes the ids calls the hook, and waits up to `DeployReportMinutes` for that build
  to say it is published. The hotel's own targets change at the same moment.
- A deploy that changes no ids doesn't call it.
- With no target and no release, **Have the client built** on the Targets tab calls the hook.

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
| `Directory` | `client-releases` | The folder the live client's files are kept in, and the code it is built from. Relative to the server's folder; `scripts/ploi` and `scripts/linux` keep it outside the server's own releases. |
| `UploadMaxMegabytes` | `128` | The largest client a build may send. |
| `KeepReleases` | `5` | How many of the last published releases are listed. |
| `KeepOldFilesDays` | `7` | How long a target keeps files its client no longer uses. |
| `ShuffleOnRelease` | `false` | Whether every release goes live with new ids and a new key. |
| `DeployOnArrival` | `false` | Whether a release a build sends goes live by itself. |
| `DeployOnPush` | `false` | Whether a push to the repository's branch is built and goes live by itself. Building a chosen commit turns it off. |
| `RepositoryCheckSeconds` | `60` | How often the repository is asked for a push. `0`: never. |
| `BuildMinutes` | `20` | How long fetching the client's code may take, and building it. |
| `SecretKey` | empty | The base64 AES-256 key the repository's access token is sealed with. Empty: one is made and kept in `Directory` as `.repository-key`. A secret. |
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
change something; those of the repository ask for `admin.client.repository` too. Each change answers with
the whole page's data.

| Route | What |
| --- | --- |
| `GET /client` | The ids, the job, the repository, the releases and the targets. |
| `PUT /client/repository` | `{ "url": "...", "branch": "main", "user": "", "token": "..." }`. Without a `token`, the saved one; with an empty one, none. 400 for an address or branch that isn't one, 409 when it can't be read. |
| `DELETE /client/repository` | Forgets it, its token and its code here. |
| `POST /client/repository/branches` | The same body without a `branch`. Answers `{ "branches": ["main"], "default": "main" }`. |
| `GET /client/repository/commits` | The branch's last 30: `[{ "hash": "...", "title": "...", "committedAt": "..." }]`. Asks for `settings.manage` alone. 409 without a repository, or when it can't be read. |
| `POST /client/build` | `{ "commit": "9b51c387d15a", "shuffle": true }`. Builds that commit, by its hash or the first 7 or more digits of it, and deploys it; `DeployOnPush` is turned off. Without a `commit`, the branch's newest. 400 when the branch has no such commit. 409 while another job runs, without a repository or a target, or when the server has no git or Node.js. |
| `DELETE /client/releases/{id}` | Forgets one that waits. 409 for one that was published. |
| `POST /client/deploy` | `{ "releaseId": 3, "shuffle": true }`, for one that waits or the live one. Without a `releaseId`, the live one again. 409 for an earlier one, while another job runs, with nowhere to publish to, or when the server lacks a packet the client uses. |
| `POST /client/job/cancel` | Stops the build or the deploy. |
| `POST /client/shuffle` | New ids and key, which wait. |
| `POST /client/activate` | Publishes the live release with what waits, and speaks it. 409 when nothing waits. |
| `DELETE /client/pending` | Forgets what waits. |
| `POST /client/build-token` | A new build token, shown this once. |
| `POST /client/targets`, `PUT` and `DELETE /client/targets/{id}` | A target. |
| `POST /client/targets/{id}/test`, `/forget-host-key` | Signs in to it; forgets its SFTP key. |

With the build token (`Authorization: Bearer`) instead of a session:

| Route | What |
| --- | --- |
| `POST /client-build/release` | A build: a zip of its `dist` folder is the request's body. 400 when it is no client. Answers `{ "message": "..." }`, what became of it. |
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
