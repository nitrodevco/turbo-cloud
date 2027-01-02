# A Hotel on Your Own Linux Server

`install.sh` turns an empty Ubuntu or Debian server into a hotel. The guide is
[`docs/linux-server.md`](../../docs/linux-server.md); this page is about the files.

```shell
curl -fsSL https://get.nitrodev.co/install.sh | sudo bash
```

| File | What it is | Runs as |
| --- | --- | --- |
| `install.sh` | What is downloaded: fetches this folder to `/usr/local/lib/turbo` and starts `setup.sh` | root |
| `setup.sh`, `setup/` | Asks everything step by step, writes the hotel's settings, builds and starts it; also `turbo setup`, which shows the answers to change any of them, `turbo urls` for the addresses alone, and `turbo remove`, which takes it all away | root, which hands the hotel's work to its user |
| `answers.example` | Every question, for an install that asks nothing | |
| `turbo` | The command for afterwards, linked from `/usr/local/bin` | root, which hands the hotel's work to its user |
| `deploy.sh` | Builds the server, the panel and the site from their repositories and puts them live as one, and asks the hotel to do so with its client | the hotel's user |
| `imager-start.sh` | Starts the imager's service, [`scripts/imager`](../../docs/client-releases.md#the-imager) | the hotel's user |
| `systemd/` | The services, with `@DIR@` and `@USER@` for the folder and the user. `turbo-deploy.path` starts a deploy when the panel asks for one, `turbo-deploy.timer` every five minutes | |
| `site/` | What the install address says besides `install.sh` ([below](#the-install-address)) | |
| `try.ps1` | Tries all of it in Docker, on a Windows computer | you |

The server is deployed, started and set up by the scripts of [`scripts/ploi`](../ploi/README.md), and
the panel and the site by those in their own repositories: they need nothing of Ploi itself. The other way round,
`scripts/ploi/update.sh` has `deploy.sh` update a hotel that this installer didn't set up.

## What an update is

The server's repository has the panel and the site as submodules, whose commits say which ones a version goes with. CI
moves those when the two pass their own checks ([`pins.yml`](../../.github/workflows/pins.yml)), and the branch `stable`
when all three pass together ([`quality.yml`](../../.github/workflows/quality.yml)). `deploy.sh` follows `stable`, builds
what is new of the three, and hands the panel's and the site's links to `scripts/ploi/deploy.sh --live --with`, which
switches them with the server's or puts all three back.

`deploy.sh` and the server leave each other files in `.deploy/updates/`, in the server's folder:

| File | From | What it says |
| --- | --- | --- |
| `restart`, `restart.answer` | deploy, server | Warn players and stop; and then until when the server counts, that staff called it off, or why it doesn't |
| `request.json` | panel | To update, or only to look for what is new. Taken away as it is read |
| `settings.json` | panel, `turbo auto` | Whether the hotel updates by itself, and at what time |
| `status.json`, `step`, `logs/` | deploy | What is live, what is new, the update under way and the last one |

What `deploy.sh` keeps for itself is in `state/`, in the hotel's folder (`.deploy/state/` on Ploi): the version of each part that is live, and the
version that failed, waits for a yes or was called off, so that it isn't tried over and over.

## Trying it in Docker

With Docker Desktop running, from the repository's root:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/linux/try.ps1
```

It makes an empty Ubuntu and runs the installer in it as a real server would, asking what it asks
there. The server comes from this folder as it is now, committed or not. So do the panel and the site when
`turbo-admin` and `turbo-web` are checked out. What isn't checked out comes from GitHub, as all of it does in a
real install. So does the client: the hotel builds it itself, and only from an address on the web. The addresses it
proposes work in a browser on the same computer. A hotel with the client needs 12 GB free.

- `-Push` gives it this folder again, as a push to GitHub would, to try the automatic deploy.
- `-Remove` takes away everything it made.

To try `sudo turbo remove` in there, choose to remove the installer too and run `try.ps1` again: that proposes its
addresses again, which a hotel started over with doesn't have.

The addresses are plain `http` ones, so this does not try a certificate, nor Cloudflare.

## The install address

`https://get.nitrodev.co` is a Cloudflare Pages project, `turbo-cloud-install`, with `install.sh` and what is in
`site/`. The workflow [`installer.yml`](../../.github/workflows/installer.yml) deploys it whenever one of those
changes on `main`, or by hand from the Actions page. Only `install.sh` comes from there: it takes the rest of this
folder from GitHub.

It was set up once:

1. A Cloudflare API token with the permission *Account · Cloudflare Pages · Edit*, as the repository's secret
   `CLOUDFLARE_API_TOKEN`, and the account's ID as `CLOUDFLARE_ACCOUNT_ID`.
2. A run of the workflow, which makes the project.
3. In Cloudflare, *Workers & Pages → turbo-cloud-install → Custom domains → Set up a custom domain*:
   `get.nitrodev.co`.

`install.nitrodev.co` is another program's (Turbo Stack), whose servers look there for their updates.

## Rules for changing them

- Root runs nothing the hotel's user (`turbo`, unless another name was given) can write: this folder's copy and
  the services are root's own, taken from the repository itself, and what is in the hotel's folder it only
  starts as that user.
- The panel's request only asks for the newest version, and names no repository, branch or command: whoever gets into the
  panel gets no further than what the hotel's administrator already follows. Where a part comes from is in `/etc/turbo/turbo.conf`, which
  is root's.
- The `deploy.sh` that runs is the one of the version that is live, and it calls the `scripts/ploi/deploy.sh` of the newer one:
  the options and the codes they end with stay as they are, and a new one is only added.
- `setup.sh` and `turbo` are the newest, and the hotel's folder may still have an older version's scripts. Setup doesn't
  update the hotel, so it leaves what those read (`AUTO` in `turbo.conf`), and `turbo` does without a script they don't have.
- Root writes in the hotel's folder as that user too (`write_as_turbo`): what is there may be a link.
- A password is on no command line, where a list of programs shows it: it goes through the environment, a
  file only its owner reads, or standard input.
- The certificates are certbot's to get and `setup/certs.sh` hands Caddy a copy for each name. A name without
  one has a placeholder, which also shows whether Cloudflare checks: Full (strict) refuses it with error 526.
- What takes long runs behind the bar of `setup/bar.sh`: `with_bar` runs a function, which says each step with
  `now`. It is a shell of its own, so what it sets is gone after it, and what it prints is only in the log.
- Until the first question, `sudo` may have setup in the terminal's background, where a program that reads or
  changes the terminal is stopped, and on Ubuntu 26.04 never woken. Nothing that runs before one may touch it:
  a restart, which finds everything here already, asks nothing before the bar.
- A question is one `ask`, `agree`, `choose` or `tick` in `setup/`, whose variable is in `ASKED` when it is no secret
  and in `answers.example`. Its check says what is wrong, so the question can be asked again.
- A step is an `ask_` function in `QUESTIONS`, with a line and a number in `setup/review.sh`: it runs once by itself,
  is skipped when a stopped setup continues, and runs again when its number is chosen. What it needs of another
  step, or makes another need, is in `settle`.
- Write to the person at the terminal: say what to do and what happens, in short sentences, with an answer that
  Enter accepts wherever there is a sensible one.
- No build has an address of the hotel in it, so `turbo urls` builds nothing. What has one is written by
  `write_addresses`, `caddy_file` and `Turbo.Main setup --addresses`; a new place goes in one of those.
- What the setup puts anywhere on the server, `setup/remove.sh` takes away again: a new folder, service, file or
  database goes in there too.
- `setup/caddy.sh` says the same as the nginx examples in `scripts/ploi` and in the panel's and the site's
  repositories: a path, limit or header that changes in one changes in the other.
- A `grep` that may find nothing gets `|| true`, or is a `sed -n`: under `set -e` and `pipefail` it ends the setup without
  a word otherwise. A hotel without an `https` address stopped at "Writing the settings" that way.
- Each script is one `main` called on its last line, so that it is read whole before any of it runs: a
  deploy replaces the file it is running from, and `install.sh` may come through a pipe.
- The client and its imager are the server's to build and publish (`docs/client-releases.md`), so that there is one way to
  do it: `deploy.sh` tells it from where and to where, once, and asks for a build. Nothing of them is cloned here.
- The panel and the site go live by moving a link to a finished build, never by building where it is served from. The files
  of the build it replaces are copied along for a week (`carry_over`), as a browser that has either open still asks for them.
- Nothing changes the database while the hotel runs, and nothing does without a note of how to go back (`.deploy/undo`).
  `scripts/ploi/start.sh` follows that note before it starts a server, so a deploy that a power cut ended goes back too.
  The artwork goes back with the database, as a new server may move its files as it starts.
- Check them with `shellcheck -S warning`, and try an install on a clean Ubuntu
  (above).
