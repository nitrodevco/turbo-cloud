# Your Own Linux Server

- [Introduction](#introduction)
- [What You Need](#what-you-need)
- [Installing](#installing)
    - [What It Asks](#what-it-asks)
    - [Your Domain and Cloudflare](#your-domain-and-cloudflare)
    - [The Asset Host](#the-asset-host)
    - [Habbo's Data](#habbos-data)
    - [Your Account](#your-account)
    - [What It Does](#what-it-does)
    - [Options](#options)
- [Changing Something](#changing-something)
- [The Web Server](#the-web-server)
    - [Certificates](#certificates)
- [Starting and Stopping](#starting-and-stopping)
- [Deploying](#deploying)
    - [How an Update Goes](#how-an-update-goes)
    - [From the Panel](#from-the-panel)
    - [By Hand](#by-hand)
    - [By Itself](#by-itself)
    - [A Hotel From Before the Updates Page](#a-hotel-from-before-the-updates-page)
    - [When It Needs Your Yes](#when-it-needs-your-yes)
    - [When a Deploy Fails](#when-a-deploy-fails)
- [The Client and the Imager](#the-client-and-the-imager)
    - [Building the Client](#building-the-client)
- [Every Day](#every-day)
- [Where Everything Is](#where-everything-is)

## Introduction

One command installs a whole hotel on an empty Ubuntu or Debian server: the server, the admin panel,
the public site and, if you want them, the game client and its imager. It asks you everything about the
hotel in the terminal, checks your answers as you give them, installs what is missing, builds the hotel from
its repositories and keeps it running. It ends with a link to make your own account on. After that the hotel
can deploy itself whenever one of its repositories updates.

A server managed by Ploi has its own way: [Deployment](deployment.md#deploying-with-ploi).

## What You Need

- A server with Ubuntu 24.04 or Debian 12, or newer, that you can sign in to and use `sudo` on.
- 12 GB of free disk space, and 4 GB of memory. With less memory it adds 2 GB of swap, as a build of
  the client doesn't fit otherwise.
- A domain name, whose DNS records you can change. This guide has it on [Cloudflare](https://cloudflare.com),
  behind its proxy; without the proxy it works too.

## Installing

Sign in to the server and run:

```shell
curl -fsSL https://get.nitrodev.co/install.sh | sudo bash
```

It takes you through nine short steps. Most have an answer between brackets already, which Enter accepts. Then it
shows all your answers on one screen, where you can change any of them before the hotel is built. Building takes
five to fifteen minutes.

You can stop at any time with Ctrl+C. Your answers are saved, and `sudo turbo setup` continues at the step you
were at. To begin again from the first question, run `sudo turbo remove` ([Starting over](#starting-over)).

### What It Asks

| Step | |
| --- | --- |
| 1. **Server user** | The name of the user the hotel runs as, `turbo` unless you change it. It is made for the hotel, and only asked for the first time. |
| 2. **Required software** | Shows which of .NET, Node.js and Caddy are here and which are missing, and asks to install those. Without them it ends there. |
| 3. **Database** | **Setup the database for me** makes one on this server, asks nothing more, and shows the name, user and password it made, to copy. **Enter details manually** takes one you have, here or elsewhere, and tries it at once, as the hotel will use it. |
| 4. **Your hotel** | Its name, which Habbo its furniture, clothing and texts come from, and whether to install the game client and its imager on this server too. |
| 5. **Assets** | Where players load the furniture, clothing and pictures from: this server, or another one, which it tries right away ([below](#the-asset-host)). |
| 6. **Addresses** | Your domain. It then shows an address under it for each part: Enter accepts them all, and `n` lets you change them one by one. |
| 7. **Discord sign-in** | The application players sign in to the site with, and the redirect to give it. Enter skips it for now. |
| 8. **Starting data** | [The hotel's first rows](database.md#a-new-hotels-rows), and [Habbo's furniture, clothing, texts and pictures](#habbos-data). One list: the optional ones have a box, `[*]`. Tab goes to the next box, the space bar unchecks or checks it, and Enter continues. |
| 9. **Automatic updates** | Whether updates of the server, the panel and the site are pulled and deployed by themselves, or wait for `sudo turbo deploy`, and the same for the client and its imager. Also whether the hotel starts by itself when the server does. |

After that come:

- **Check your answers**: all of them, numbered. Enter a number to change that part, `r` to start over, or press Enter
  to install.
- **Connect your domain**: the DNS records to make, whether each works ([below](#your-domain-and-cloudflare)), and
  the [certificates](#certificates).
- **Installing your hotel**, and a check of every address.

A hotel at `example.com` is proposed these addresses:

| Address | |
| --- | --- |
| `https://example.com` | `turbo-web`, the main site |
| `https://admin.example.com` | `turbo-admin`, the admin panel |
| `https://play.example.com` | `nitro-react`, the game client |
| `https://example.com/gamedata` | The gamedata: the texts, furniture data and other files the client loads |
| `wss://example.com/ws` | The websocket, which is the client's connection to the game |
| `https://imager.example.com` | `nitro-imager`, the imager |
| `https://assets.example.com` | The artwork |

The site, the panel, the client and the artwork each need a whole address, without a path. The gamedata, the
websocket and the imager may share one, each under a path, or have their own.

### Your Domain and Cloudflare

It lists a record for every name, with this server's address in it. Add them where your domain's DNS is and
press Enter: each name is then opened over the internet, and has to lead back to this server. One that doesn't
says why, such as no record yet, or another server's address. Check again as often as you like, or type `s` to
skip it: the hotel gets a certificate for the rest, and `sudo turbo cert renew` gets the others later.

On Cloudflare:

1. **Leave the records Proxied**, the orange cloud. Players then reach Cloudflare, and Cloudflare your server.
2. **Make the SSL/TLS mode Full (strict)**: your domain, **SSL/TLS → Overview → Configure → Custom SSL/TLS →
   Full (strict) → Save**. Cloudflare then comes to your server over `https`, and checks the certificate the
   hotel has of its own. In Full mode it takes any certificate, and in Flexible or Off it comes without `https`
   and players get a page that redirects for ever. The setup sees which it is, and says so.
3. **Turn Always Use HTTPS off** (**SSL/TLS → Edge Certificates**) until the hotel has its first certificate, if
   it is on. Let's Encrypt can't reach your server otherwise. Turn it on again afterwards: a renewal doesn't
   mind.
4. **Make Browser Cache TTL "Respect Existing Headers"** (**Caching → Configuration**), or players keep old
   pictures for hours.

Until the first certificate is there, Cloudflare shows error 526 at your names. That is the strict mode at
work. Its own free certificate, which players see, covers your domain and one level under it: `play.example.com`,
but not `play.hotel.example.com`.

If your provider has a firewall in front of the server, let ports 80 and 443 through. One on the server itself
(`ufw`) is opened for you.

### The Asset Host

The furniture, clothes and pictures the client loads are gigabytes. The hotel downloads them from Habbo and
publishes them to an asset host, where players load them. That can be this server, which serves them at an
address of their own, or another one it sends them to over SFTP, FTPS or FTP. Another one is tried right away:
a small file is sent there, loaded from the address players will use, and removed again.

Without one the client loads them from where its own configuration says. The admin panel can add an asset host
later: [Asset bundles](asset-bundles.md).

### Habbo's Data

With `habbo` checked in the starting data, the hotel fills itself while it runs: it takes in Habbo's texts, clothing
and furniture, downloads the artwork and publishes it to the asset host. This starts as soon as the hotel does and
goes on by itself, also after a restart. The texts and clothing are there within a minute or two. The furniture and the
artwork are tens of thousands of files, which take from a few minutes to an hour with the server and its connection.
The admin panel shows how far it is, under **Gamedata > Sync & publish**.

The shop stays empty, as Habbo doesn't publish what it sells: [fill it](first-hotel.md#the-catalog) once the furniture
is there. Whatever Habbo adds later waits for you in the panel.

Without it you [do the same by hand](first-hotel.md#taking-habbos-data-in). For a hotel that runs already it is
number 6 of `sudo turbo setup`; what the hotel has taken in before stays as it is.

### Your Account

It ends with what to do next, and the first of that is a link to the admin panel:

```
  1. Make your account with this link. Whoever opens it owns the hotel, so keep it to yourself.
     It works once, until 2026-12-26 18:00 UTC.

     https://admin.example.com/setup#token=...
```

Open it on the device you sign in with. Choose the name you play under, give your Discord user ID if you want to
sign in to the site with it, and make a passkey. You are then the hotel's owner, in the `admin` group and
superuser, and the page takes you into the panel or straight into the hotel. Whoever opens the link owns the
hotel, so keep it to yourself.

`sudo turbo owner` makes another one: for a second owner, or for yourself when you lost your passkey.

### What It Does

- Installs packages: git, MariaDB for a database made here, [Caddy](https://caddyserver.com), the web server,
  and certbot, for its certificates. A MariaDB or MySQL that is there already is used and otherwise left alone:
  the hotel gets a database and a user of its own in it, `turbo`, or `turbo_2` when that name is taken. If
  something else has ports 80 and 443, Caddy stays out.
- Makes the user who runs the hotel, `turbo` or the name you gave. It can't sign in or become root.
- Clones the repositories into `/srv/turbo`, installs .NET and Node.js for that user, and builds. The client is
  [built by the hotel itself](#building-the-client) once it runs, and the installer waits for that. A .NET or
  Node.js the server has already is left alone and not used: a deploy brings the hotel's own up to date by itself.
- Writes everything you answered to `/srv/turbo/server/appsettings.Production.json`. Only the
  hotel's user can read it.
- Makes the hotel a service, started again whenever it stops and after every deploy.
- Opens each public address, and says which don't answer yet.

It is safe to run again: it keeps what is there, brings its own scripts and services up to date, and continues
where an earlier run ended.

### Options

Behind a pipe, options go after `bash -s --`:

```shell
curl -fsSL .../install.sh | sudo bash -s -- --repo site=https://github.com/me/my-site.git
```

| Option | |
| --- | --- |
| `--answers FILE` | Ask nothing: take the answers from a file ([`answers.example`](../scripts/linux/answers.example)), and the proposals for the rest |
| `--repo PART=URL`, `--branch PART=NAME` | A part from your own fork, or from another branch. The server's is `stable` and the client's `main`. A panel or site from your fork, or of a branch you name, is followed by itself, rather than as the server goes with it |
| `--dir FOLDER` | Another folder than `/srv/turbo`, the first time |

The parts are `server`, `panel`, `site` and `client`, which the imager comes with.

A repository has to be one anyone can clone. For a private one, use its `git@` address, give the hotel's
user a deploy key (in `/srv/turbo/home/.ssh`) and run the installer again. The server's own needs one for
root as well, who takes its scripts from it. The client's takes no `git@` address: set a private one
[in the panel](client-releases.md#setting-the-repository), with its access token.

## Changing Something

```shell
sudo turbo setup
```

It shows the hotel's settings on one screen, numbered. Enter a number to change that part, and press Enter when you
are done: it writes the settings and restarts the hotel. Ctrl+C before that leaves the hotel as it is. This is also
how you add the client and the imager later, with number 2. For the addresses alone there is a
[shorter way](#other-addresses).

The panel's **Settings** page can have another value for some of these. The addresses here win over those. The
hotel's name, the Habbo it follows and Discord only do when you change number 2 or 5; otherwise the panel's stay.

You can edit `appsettings.Production.json` by hand too: change the one in `/srv/turbo/server`, then run
`sudo turbo build server`, which takes it into the release that runs. Keep it plain JSON, without comments,
as the setup reads it.

### Other Addresses

```shell
sudo turbo urls
```

It asks for the domain and shows every address with the one it had, so another domain takes one answer: what was
under the old one is under the new one. Answer `n` to change them one by one. Once you accept them it goes on as the
setup did: the DNS records to make, whether each name leads here, and the certificates. Until then the hotel stays
where it was. Then it takes a minute, in which the hotel restarts:

- The settings have the new addresses, also where the panel's **Settings** page had others.
- The client's [external variables](gamedata.md) that name an old address have the new one, such as where the
  artwork is, and so does the asset host in the panel.
- Caddy serves the new names with their certificates, and no longer answers at the old ones.

Nothing is built again. If you press Ctrl+C before that, or something fails, the hotel stays at its old addresses
and keeps their certificates.

You can also keep the same addresses: they are then written everywhere once more, and the certificates that are
missing are made.

It ends with what only you can do:

- **Discord**, when the site moved: give your application the new redirect.
- **Passkeys**, when the panel has another name. A passkey only works at the name it was made at. Get a link for a
  new one with `sudo turbo owner`, and make the other staff theirs in the panel
  ([Lost passkeys](admin-panel.md#lost-passkeys)).

What kind of asset host the hotel has is `sudo turbo setup`'s to change.

## Starting Over

```shell
sudo turbo remove
```

It deletes the hotel from this server and then sets up a new one from the first question, or deletes the installer
too and leaves it at that. You also get there with `r` on the screen of `sudo turbo setup`, and before the hotel is
built. It first shows what it deletes, and only starts when you type `remove`.

| Deleted | |
| --- | --- |
| Database | The one the setup made, and its user |
| Files | What the hotel has in `/srv/turbo`: the code, .NET and Node.js, the settings, the artwork and everything uploaded |
| Services, web server | The hotel's services, and its addresses in Caddy |
| User | The one the hotel ran as |
| Settings | `/etc/turbo`, with your answers |

Nothing brings these back. To keep a copy of the database, make a [backup](admin-panel.md#database-backups) in the panel
and download it first.

These stay:

- **A database of your own**, whose details you entered. A new hotel needs an empty one, so empty it yourself first.
- **Artwork on another asset host.**
- **Caddy, MariaDB, certbot and the other packages**, the swap file and the open ports, as something else on the
  server may use them.
- **The certificate, when you start over**, so that a new hotel at the same addresses has it at once. Let's Encrypt
  gives the same names only five a week. Without a new hotel it is deleted.

Your DNS records and your Discord application aren't on the server, and work for a new hotel at the same addresses.

## The Web Server

Caddy serves every address. The setup writes `/srv/turbo/caddy/hotel.caddy` whole each time. Anything of your
own goes in `/etc/caddy/Caddyfile`, which imports it.

Behind Cloudflare it takes a player's own address from Cloudflare's `CF-Connecting-IP`, and only when the
connection comes from one of Cloudflare's ranges, which the setup looks up each time it runs.

When another web server has ports 80 and 443 here, it stays, and Caddy is not installed. The setup then ends
with a list of what that web server has to serve or pass on, and where to. The repositories have examples for
nginx: [the panel's](admin-panel.md#setting-it-up-in-production-ploi), [the site's](public-site.md),
[the gamedata's](gamedata.md#setting-it-up-in-production-ploi) and
[the game connection's](../scripts/ploi/nginx-websocket.conf).

### Certificates

The hotel has certificates of its own, from [Let's Encrypt](https://letsencrypt.org), which Cloudflare checks in
Full (strict) mode. Let's Encrypt opens each name over the web, through Cloudflare, and `certbot` on your server
answers it. No key or token of your Cloudflare account is needed.

`certbot` renews them by itself, well before they end, and Caddy goes on with the new ones at once.

```shell
sudo turbo cert              # each name, until when its certificate is good, and whether players reach it
sudo turbo cert renew        # new ones now, also for a name that has none yet
```

[Other names](#other-addresses) get theirs from `sudo turbo urls`.

`sudo turbo status` warns you when one ends within ten days, which means that renewing it fails: `turbo cert`
says why. Don't renew by hand more than a few times a week, as Let's Encrypt refuses the sixth.

A name without a certificate is served with one nobody trusts, which Cloudflare refuses with error 526.

## Starting and Stopping

The hotel is a service, `turbo-server`, and the imager another, `turbo-imager`. If one ends, it is started again
within seconds, also when the panel's **Restart** ends it, and a deploy restarts what it replaces.

```shell
sudo turbo stop              # until you start it, or the server restarts
sudo turbo start
sudo turbo restart imager    # one of them; players are warned before the server restarts
sudo turbo boot off          # don't start it by itself when the server starts
sudo turbo boot on
```

## Deploying

```shell
sudo turbo deploy            # everything
sudo turbo deploy client     # one part
```

The server, the panel and the site are one version: the server's repository says which panel and which site it
goes with. They are updated together, whichever of the three you name. The client and its imager are the hotel's own
to update ([below](#building-the-client)).

### How an Update Goes

1. What is new is built beside what is live. If a build fails, nothing changes.
2. The plugins you have are tried on the new server, and your database is looked at. If a plugin would not load any
   more, or the new version deletes data, it stops there and asks you first ([below](#when-it-needs-your-yes)).
3. Players are warned with the restart countdown: five minutes, or what you set as `Turbo:Updates:CountdownMinutes` on
   the panel's **Settings** page. With nobody online there is none.
4. The hotel closes, and its database is backed up to `/srv/turbo/server/.deploy/backups`, which keeps the last three. Its
   [artwork](deployment.md#artwork-on-deploy) is kept as it is then, too.
5. The database is migrated, and the new server, panel and site go live together.
6. If the new server doesn't come up, the database, the artwork and all three go back to how they were.

When only the panel or the site has something new, it goes live at once and the hotel stays open. A panel that is open
in a browser says then that there is a new version, with a button to load it.

```shell
sudo turbo deploy --now      # without the countdown
sudo turbo restart           # the same countdown, for a restart; --now skips it there too
```

To call a countdown off, use **Call it off** in the panel or `:shutdown cancel` in the hotel. An update you call
off is tried again a day later, or when you start it yourself.

### From the Panel

**Server → Updates** shows what is live, what is new and what each update would bring. **Update now** starts one and
shows how far it is, and there you choose whether the hotel updates by itself, and when. It needs the permission
`admin.server.update`, which no wildcard gives: the hotel's owner gives it on the panel's **Permissions** page, to
themselves first ([Admin Panel](admin-panel.md#updating-the-hotel)).

The panel can only ask for an update. Which repositories and branches the hotel follows is in `/etc/turbo/turbo.conf`,
which is not the hotel's to write.

### By Hand

`turbo deploy` pulls and builds in one go. You can do each by itself, such as to see what is new in the site
before players get it:

```shell
sudo turbo pull site         # bring /srv/turbo/site to what is newest, and say what that brought
sudo turbo build site        # build what is in that folder, and put it live
sudo turbo deploy site       # both
```

`build` takes the folder as it is, so it also builds again what is live already. All three take any of the parts,
or several, and work with automatic updates on or off. With them on, the next round deploys what you only pulled:
`sudo turbo auto off` stops that.

The hotel builds its [client](#building-the-client) itself. `sudo turbo deploy client`, or `build client`, asks it to
build the newest, as **Build and deploy** in the panel does.

### By Itself

Every five minutes the server looks for something new in each repository, and updates the hotel if you chose that. It
asks the repositories; nothing has to be able to reach your server, so there is no webhook or key to set up. The setup
asks whether you want this. To change it afterwards, use the panel's Updates page or:

```shell
sudo turbo auto off          # only when you say so
sudo turbo auto on
sudo turbo auto at 05:00     # only at five in the morning, by the server's clock
sudo turbo auto at any       # whenever there is something new
```

The hotel follows the branch `stable`, which only moves to a version whose server, panel and site have all
passed their tests. An update by itself waits while the hotel is in maintenance.

This is not for the client and the imager: the hotel looks for their updates itself, each minute, and **Auto deploy** on
the panel's Client page turns that on and off ([below](#building-the-client)).

The `turbo` command and the services belong to the server's administrator, so a deploy leaves them alone. Run
the installer again now and then to bring those up to date too.

> [!NOTE]
> Whoever can push to a repository can then change your hotel. Follow your own fork
> (`--repo`) if you want to see a change before your players do.

### A Hotel From Before the Updates Page

A hotel installed before 2027 follows `main`, and its Updates page can show nothing yet. Run the installer once more:
that adds what the page needs, and changes the hotel to `stable` unless you chose a branch yourself. Then update it with
`sudo turbo deploy`, unless it updates by itself. That first update still restarts the hotel without a warning, as the
server that runs doesn't know the countdown yet.

### When It Needs Your Yes

An update that would leave a plugin out, or that deletes data, is built but doesn't go live. The panel's Updates page and
`sudo turbo status` say which plugin it is, or that it is about data. Then:

- Update the plugin on the panel's **Plugins** page. The next round sees that and goes on by itself.
- Or go on as it is: **Update anyway** in the panel, or `sudo turbo deploy --anyway`. The hotel then runs without that
  plugin until there is a version of it that fits.

### When a Deploy Fails

What was live stays live, or is put back with its database and artwork. The panel and `sudo turbo status` say what
went wrong, and `sudo turbo logs deploy` has the whole log. It isn't tried again by itself until the repository has something newer;
`sudo turbo deploy` tries again now.

When the database can't be put back either, the hotel stays closed rather than run on half of one.
[Going Back](deployment.md#going-back) says how to do it by hand.

A folder you changed something in is not deployed over: keep your changes in a fork instead.

## The Client and the Imager

Both come from [nitro-next](https://github.com/nitrodevco/nitro-next), and the hotel builds both from the same commit.

- **The client** (`nitro-react`) is built to plain files ([below](#building-the-client)). Its page reads the
  configuration it ships with, and over that your hotel's [external variables](gamedata.md), at its own address: change
  one in the panel, and the client has it the next time it is opened, without a build.
- **The imager** (`nitro-imager`) draws avatars, badges, pets and furniture, and takes about 1 GB of memory. It is a
  service of its own, `turbo-imager`, which takes up each new build by itself: [The Imager](client-releases.md#the-imager).
  It starts drawing within a minute of your first publish to the [asset host](#the-asset-host), and reads the files
  straight from the folder when that is this server. Anything else it can be told goes in
  `/srv/turbo/server/.deploy/shared/client-releases/imager/.env`.

### Building the Client

The hotel builds the client itself and gives it new [packet ids](packet-ids.md) with every deploy. You do that in the
panel, under **Server → Client**: [Client Releases](client-releases.md). The setup fills in what it needs there:

- **The target**: the folder `/srv/turbo/www/client/current`, which Caddy serves at the client's address. It is
  called "This server", and has no public URL, as the address may not work yet during the install. Add yours to have
  each deploy look there before it puts a client live.
- **The repository** and its branch, from `--repo client=URL` and `--branch client=NAME`.
- **Auto deploy**, if you chose automatic updates for the client.

They are the panel's from then on: change them there. Running the setup again leaves them alone.

Everyone online is warned and disconnected for a moment when a client goes live, because of the new ids. To deploy
without that, turn off [`ShuffleOnRelease`](client-releases.md#new-ids-with-every-deploy).

A hotel whose client was built by an earlier version of this installer hands it over by itself: run the installer
again, or `sudo turbo deploy client` once the server is up to date. The old client stays live until the new one is
there.

Its imager goes along: the old one draws until the hotel's first takes over, and the settings in its `.env` are kept.
The folders `/srv/turbo/client` and `/srv/turbo/imager` are of no use after that, and can be deleted. The service itself
is brought up to date by running the installer again.

## Every Day

| Command | |
| --- | --- |
| `sudo turbo status` | What is live, what runs, and how the updates stand |
| `sudo turbo logs` | What the server says; `logs imager`, `logs deploy` and `logs web` for the others |
| `sudo turbo restart` | The server and the imager again; `stop` and `start` too |
| `sudo turbo deploy` | What is newest, live; `pull` and `build` for one half of it |
| `sudo turbo auto` | What updates by itself, and when |
| `sudo turbo cert` | The certificates, and whether players reach each address |
| `sudo turbo urls` | Other addresses, with their certificates |
| `sudo turbo setup` | The hotel's settings, to see or change |
| `sudo turbo owner` | A link for another owner, or for one who lost their passkey |
| `sudo turbo remove` | Delete the hotel, to [start over](#starting-over) or for good |

## Where Everything Is

| | |
| --- | --- |
| `/srv/turbo/server`, `panel`, `site` | The repositories |
| `/srv/turbo/server/appsettings.Production.json` | The hotel's settings, with the database's password |
| `/srv/turbo/server/.deploy` | The server's releases, and the plugins, content packs, artwork, camera pictures and client they share. `backups` has the database before each of the last three updates, and `updates/logs` what each said |
| `/srv/turbo/www` | The built panel, site and client, and `assets` for published artwork |
| `/srv/turbo/caddy` | The hotel's addresses, for Caddy |
| `/etc/turbo/certs` | A certificate and its key for each name, from what certbot keeps in `/etc/letsencrypt` |
| `/etc/turbo/turbo.conf` | What is installed, and from which repositories |
| `/etc/turbo/answers` | What you answered last, without the passwords |
| `/usr/local/lib/turbo` | The setup and the `turbo` command |
| `/var/log/turbo-install.log` | All the installer did |
