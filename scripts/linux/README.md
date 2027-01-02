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
| `deploy.sh` | Builds the parts from their repositories and puts them live, and asks the hotel to do so with its client | the hotel's user |
| `imager-start.sh` | Starts the imager's service, [`scripts/imager`](../../docs/client-releases.md#the-imager) | the hotel's user |
| `systemd/` | The services, with `@DIR@` and `@USER@` for the folder and the user | |
| `site/` | What the install address says besides `install.sh` ([below](#the-install-address)) | |
| `try.ps1` | Tries all of it in Docker, on a Windows computer | you |

The server is deployed, started and set up by the scripts of [`scripts/ploi`](../ploi/README.md), and
the panel and the site by those in their own repositories: they need nothing of Ploi itself.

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
- The panel and the site go live by moving a link to a finished build, never by building where it is served from.
- Check them with `shellcheck -S warning`, and try an install on a clean Ubuntu
  (above).
