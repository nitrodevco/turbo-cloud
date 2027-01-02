#!/usr/bin/env bash
# Builds the hotel's parts from their repositories and puts them live, as the user the hotel runs
# as. `turbo deploy`, the timer behind `turbo auto` and the panel's Updates page run it
# (scripts/linux/README.md), and on a server the installer didn't set up scripts/ploi/update.sh does:
#
#   deploy.sh [part...]   the parts named, or every installed one, when there is something new
#   deploy.sh --pull ...  only bring their folders to what is newest
#   deploy.sh --build ... only build what is in their folders, and put it live
#   deploy.sh --auto      what the panel asked for, or else what is new when the hotel updates by itself
#   deploy.sh --tools     only .NET and Node.js, which the builds need
#
#   --now                 restart the hotel without warning players
#   --anyway              also when the new server would not load a plugin that is installed, or deletes data
#
# The server, the panel and the site are one version, the hotel's: the server's repository has the
# commits of the other two it goes with (its submodules), and the three go live together or not at all
# (scripts/ploi/deploy.sh). They go live once they have built whole. An update that fails leaves what is
# live as it is, and is not tried again by itself until there is something newer.
#
# The client and its imager are the hotel's own to build and publish: this only asks it to
# (docs/client-releases.md).
#
# What the panel shows of an update, and asks for, is in files the server reads and writes (.deploy/updates,
# Turbo.Operations/Updates). It only asks for the newest, and says nothing of where that comes from: that is
# in turbo.conf, which is root's. scripts/ploi/update.sh writes one of its own from the site's .env.
set -euo pipefail

CONF="${TURBO_CONF:-/etc/turbo/turbo.conf}"
HOTEL="server panel site"
NODE_MAJOR=24
KEEP_BUILDS=3
KEEP_LOGS=10
# How long an update that staff called off waits, and one that the hotel was closed for, in minutes.
CALLED_OFF_MINUTES=1440
CLOSED_MINUTES=60

log() { printf '==> %s\n' "$*"; }
# Why goes to the panel as well.
fail() {
  printf 'ERROR: %s\n' "$*" >&2
  [ -z "${TURBO_WHY:-}" ] || printf '%s\n' "$*" >"$TURBO_WHY"
  exit 1
}
has() { case " $2 " in *" $1 "*) return 0 ;; *) return 1 ;; esac; }

# A part's own setting in turbo.conf: `setting client BRANCH` is CLIENT_BRANCH.
setting() {
  local name="${1^^}_$2"
  printf '%s' "${!name:-}"
}

# tree PART: the folder its repository is in.
tree() { if [ "$1" = server ]; then printf '%s' "$SERVER"; else printf '%s' "$TURBO_DIR/$1"; fi; }

# Writes what is on stdin whole, or not at all.
write() {
  cat >"$1.new"
  mv -f "$1.new" "$1"
}

# --- What the builds need. In this user's own folder, so a deploy can bring a newer one by itself.

# The .NET SDK global.json names, unless one it accepts is there. By its exact version, from
# Microsoft's own script.
ensure_dotnet() {
  local version script

  if (cd "$SERVER" && "$HOME/.dotnet/dotnet" --version) >/dev/null 2>&1; then return; fi

  version="$(sed -n 's/.*"version": *"\([^"]*\)".*/\1/p' "$SERVER/global.json" | head -n 1)"
  [ -n "$version" ] || fail "global.json names no .NET version."

  log "Installing the .NET SDK $version"
  script="$(mktemp)"
  curl -fsSL --retry 3 -o "$script" https://dot.net/v1/dotnet-install.sh
  bash "$script" --version "$version" --install-dir "$HOME/.dotnet" --no-path
  rm -f "${script:?}"
}

# Node.js, from its own site, checked against the list of hashes there.
ensure_node() {
  local arch from file work

  if [ -x "$HOME/.node/bin/node" ] \
    && [ "$("$HOME/.node/bin/node" -p 'process.versions.node.split(".")[0]')" -ge "$NODE_MAJOR" ]; then
    return
  fi

  case "$(uname -m)" in
    x86_64) arch=x64 ;;
    aarch64) arch=arm64 ;;
    *) fail "Node.js has no build for this processor ($(uname -m))." ;;
  esac

  log "Installing Node.js $NODE_MAJOR"
  from="https://nodejs.org/dist/latest-v$NODE_MAJOR.x"
  work="$(mktemp -d)"
  curl -fsSL --retry 3 -o "$work/SHASUMS256.txt" "$from/SHASUMS256.txt"
  file="$(awk '{print $2}' "$work/SHASUMS256.txt" | grep -E "^node-v[0-9.]+-linux-$arch\.tar\.xz$")"
  curl -fsSL --retry 3 -o "$work/$file" "$from/$file"
  (cd "$work" && grep " $file\$" SHASUMS256.txt | sha256sum --check --quiet)
  mkdir "$work/node"
  tar -xJf "$work/$file" -C "$work/node" --strip-components=1
  rm -rf "${HOME:?}/.node"
  mv "$work/node" "$HOME/.node"
  rm -rf "${work:?}"
}

ensure_tools() {
  ensure_dotnet
  ensure_node
}

# --- Each part.

# deploy_hotel PART...: builds those, and puts them live together.
deploy_hotel() {
  local part name with=() options=()

  # One that waited for a yes, or was called off, is built already.
  if [ "$ONLY" != build ] && [ "$(head -n 1 "$STATE/hotel.built" 2>/dev/null || true)" = "$WANTED" ]; then
    log "It was built before"
    while read -r part name; do with+=("$part=$name"); done < <(tail -n +2 "$STATE/hotel.built")
  else
    for part in "$@"; do
      if [ "$part" = server ]; then
        bash "$SERVER/scripts/ploi/deploy.sh" --build
      else
        bash "$(tree "$part")/scripts/ploi/deploy.sh"
        stage "$part" "$(tree "$part")"
        carry_over "$TURBO_DIR/www/$part/current" "$TURBO_DIR/www/$part/$STAGED"
        with+=("$part=$STAGED")
      fi
    done
    {
      printf '%s\n' "$WANTED"
      for part in "${with[@]}"; do printf '%s %s\n' "${part%%=*}" "${part#*=}"; done
    } | write "$STATE/hotel.built"
  fi

  if has server "$*"; then
    for part in "${with[@]}"; do options+=(--with "$TURBO_DIR/www/${part%%=*}/current=${part#*=}"); done
    [ "$NOW" = no ] || options+=(--now)
    [ "$ANYWAY" = no ] || options+=(--anyway)
    [ "$ASKED" = yes ] || options+=(--auto)
    # Its own ways to end are told apart from whatever else may end this.
    bash "$SERVER/scripts/ploi/deploy.sh" --live "${options[@]}" || exit $((100 + $?))
  else
    for part in "${with[@]}"; do point "${part%%=*}" "${part#*=}"; done
  fi

  for part in "${with[@]}"; do went_live "${part%%=*}" "${part#*=}"; done
  rm -f "${STATE:?}/hotel.built"
}

# The hotel is told what its client is built from and where it goes, unless the panel has that already,
# and builds and publishes what is newest within a minute or so, with its imager where that is installed.
ask_for_client() {
  local folder="$TURBO_DIR/www/client/current" pushes=false imager=false said

  if [ "$ONLY" = pull ]; then
    log "The hotel pulls the client itself when it builds it. To have that done: sudo turbo deploy client"
    return
  fi
  rm -f "${STATE:?}/client.live" "${STATE:?}/client.failed"

  log "Asking the hotel for its client"
  ensure_tools
  # There may be a link there, to a build from before.
  mkdir -p "$folder"
  # AUTO has it in a turbo.conf from before the panel's Updates page.
  if [ "$(setting client AUTO)" = yes ] || has client "${AUTO:-}"; then pushes=true; fi
  # Once: whether it is built with the client is the panel's from then on.
  if has imager "$PARTS" && [ ! -f "$STATE/imager.given" ]; then imager=true; fi
  jq --null-input --arg repository "$CLIENT_REPO" --arg branch "$CLIENT_BRANCH" --arg folder "$folder" \
    --argjson deployOnPush "$pushes" --argjson imager "$imager" '$ARGS.named' >"$STATE/client.json"

  if ! said="$(bash "$SERVER/scripts/ploi/setup.sh" --data none --no-owner --client "$STATE/client.json" 2>&1)"; then
    printf '%s\n' "$said" >&2
    fail "The hotel was not asked for its client."
  fi
  rm -f "${STATE:?}/client.json"
  # A server from before this has no such option.
  grep "^The running server builds the client" <<<"$said" || fail "This server can't build its client yet. Update it first: sudo turbo deploy server"

  if [ "$imager" = true ]; then
    touch "$STATE/imager.given"
    rm -f "${STATE:?}/imager.live" "${STATE:?}/imager.failed"
    # One that these scripts built, started again as what the hotel can hand another to (imager-start.sh).
    pkill -TERM -u "$(id -u)" -f "$TURBO_DIR/imager/packages/nitro-imager/dist/main.js" || true
  fi
}

# A client that an earlier version of this script built is handed to the hotel, once the server that is live is
# this version's. Each push is the hotel's own to deploy from then on.
hand_over_client() {
  [ -f "$STATE/client.live" ] && [ "$(live_commit server)" = "$(git -C "$SERVER" rev-parse HEAD)" ] || return 0
  ask_for_client
}

# stage PART TREE: copies a built site to where the web server has it, under a name of its own, which is in
# STAGED then. Nothing is served from there until `point`.
STAGED=""
stage() {
  local part="$1" dist="$2/dist" to="$TURBO_DIR/www/$1"

  [ -f "$dist/index.html" ] || fail "The build of the $part left no page in $dist."

  STAGED="$(date +%Y%m%d%H%M%S)-$(git -C "$2" rev-parse --short HEAD)"
  mkdir -p "$to"
  cp -a "$dist" "$to/$STAGED"
  chmod -R a+rX "$to/$STAGED"
}

# carry_over LIVE NEW: a tab that is open goes on asking for the files of the build it was opened with, so the new one
# has them too, until a week after they were replaced. Those that are newer than their build's page came that way, and
# are as old as that.
carry_over() {
  local file page="$1/index.html"

  [ -d "$1/assets" ] && [ -d "$2/assets" ] || return 0
  touch "$2/index.html"

  find "$1/assets/" -type f \( ! -newer "$page" -o -mtime -7 \) -printf '%P\n' | while read -r file; do
    if [ -e "$2/assets/$file" ]; then continue; fi
    mkdir -p "$(dirname "$2/assets/$file")"
    if [ "$1/assets/$file" -nt "$page" ]; then
      cp -p "$1/assets/$file" "$2/assets/$file"
    else
      cp "$1/assets/$file" "$2/assets/$file"
    fi
  done
}

# Whoever is loading it meanwhile gets the old one or the new one, never half.
point() {
  ln -sfn "$2" "$TURBO_DIR/www/$1/current.tmp"
  mv -Tf "$TURBO_DIR/www/$1/current.tmp" "$TURBO_DIR/www/$1/current"
}

# went_live PART NAME: says so, and drops the oldest builds.
went_live() {
  local to="$TURBO_DIR/www/$1" old

  find "$to" -mindepth 1 -maxdepth 1 -type d -printf '%f\n' | sort -r | tail -n "+$((KEEP_BUILDS + 1))" \
    | while read -r old; do [ "$old" = "$2" ] || rm -rf "${to:?}/${old:?}"; done

  log "The $1 is live: $2"
}

# --- What is newest.

# The installed ones of the three. The server is always there, and its version is what the hotel goes by.
hotel_parts() {
  local part
  for part in $HOTEL; do if has "$part" "$PARTS"; then echo "$part"; fi; done
}

# Gets a part's repository. One without the branch `stable`, as a fork may be, has its newest in main.
declare -A BRANCHES=()
fetch_part() {
  local part="$1" tree branch answered=0
  tree="$(tree "$part")"

  branch="$(setting "$part" BRANCH)"
  if [ "$branch" = stable ]; then
    timeout 60 git -C "$tree" ls-remote --exit-code --heads origin refs/heads/stable >/dev/null 2>&1 || answered=$?
    [ "$answered" -ne 2 ] || branch=main
  fi
  BRANCHES[$part]="$branch"

  timeout 300 git -C "$tree" fetch --quiet origin "+refs/heads/$branch:refs/remotes/origin/$branch"
}

# get_part PART: its repository, where no installer got it (setup/tools.sh). At the version that the server's goes with,
# as it only goes forward from there (`target`).
get_part() {
  local part="$1" tree version
  tree="$(tree "$part")"

  [ -n "${LISTENER:-}" ] && [ "$part" != server ] || return 0
  if [ -e "$tree/.git" ]; then
    git -C "$tree" remote set-url origin "$(setting "$part" REPO)"
    return
  fi

  log "Getting the $part"
  rm -rf "${tree:?}.new"
  timeout 600 git clone --quiet --branch "$(setting "$part" BRANCH)" "$(setting "$part" REPO)" "$tree.new" || return
  version="$(pinned "$part" HEAD)"
  if [ -n "$version" ]; then
    timeout 300 git -C "$tree.new" fetch --quiet origin "$version" && git -C "$tree.new" reset --quiet --hard "$version" || return
  fi
  mv -T "$tree.new" "$tree"
}

fetch() {
  local part
  for part in $(hotel_parts); do
    { get_part "$part" && fetch_part "$part"; } || { log "Can't reach the $part's repository ($(setting "$part" REPO))."; return 1; }
  done
}

branch_of() { printf '%s' "${BRANCHES[$1]:-$(setting "$1" BRANCH)}"; }

name_of() {
  case "$1" in
    server) echo turbo-cloud ;;
    panel) echo turbo-admin ;;
    site) echo turbo-web ;;
  esac
}

plain_url() { local url="${1,,}"; url="${url%/}"; printf '%s' "${url%.git}"; }

# pinned PART VERSION: the commit of the panel or the site that a version of the server goes with. Nothing for
# one that is from somewhere else than that version says, or from a branch of somebody's choice: it is followed.
pinned() {
  local part="$1" version="$2" name url
  name="$(name_of "$part")"

  [ "$(setting "$part" BRANCH)" = main ] || return 0
  url="$(git -C "$SERVER" config --blob "$version:.gitmodules" "submodule.$name.url" 2>/dev/null || true)"
  [ -n "$url" ] && [ "$(plain_url "$url")" = "$(plain_url "$(setting "$part" REPO)")" ] || return 0
  git -C "$SERVER" ls-tree "$version" "$name" | awk '$2 == "commit" { print $3 }'
}

# target PART [SERVER]: the commit a part goes to, which is what its folder has when that is newer still: its
# branch may be behind it, and a hotel's database can't go back.
target() {
  local part="$1" tree wanted=""
  tree="$(tree "$part")"

  if [ "$ONLY" != build ]; then
    case "$part" in panel | site) wanted="$(pinned "$part" "$2")" ;; esac
    if [ -n "$wanted" ]; then
      git -C "$tree" cat-file -e "$wanted^{commit}" 2>/dev/null || timeout 300 git -C "$tree" fetch --quiet origin "$wanted" \
        || fail "The server goes with $(name_of "$part") ${wanted:0:9}, which its repository doesn't have."
    else
      wanted="$(git -C "$tree" rev-parse --verify --quiet "refs/remotes/origin/$(branch_of "$part")" || true)"
    fi
  fi

  if [ -z "$wanted" ] || git -C "$tree" merge-base --is-ancestor "$wanted" HEAD; then wanted="$(git -C "$tree" rev-parse HEAD)"; fi
  printf '%s' "$wanted"
}

# Into TARGETS, by part. WANTED names all of it, for the files in state.
declare -A TARGETS=()
WANTED=""
targets() {
  local part named=""

  for part in $(hotel_parts); do
    TARGETS[$part]="$(target "$part" "${TARGETS[server]:-}")"
    named="$named $part=${TARGETS[$part]}"
  done
  WANTED="${named# }"
}

live_commit() { cat "$STATE/$1.live" 2>/dev/null || true; }

release_now() {
  local release
  release="$(readlink "$DEPLOYS/current" 2>/dev/null || true)"
  printf '%s' "${release##*/}"
}

# The server's, when something else than this put another release live: a deploy of Ploi's own, or someone who went back
# by hand. A release's name ends with its commit.
see_release() {
  local name commit=""

  name="$(release_now)"
  [ -n "$name" ] && [ "$name" != "$(cat "$STATE/server.release" 2>/dev/null || true)" ] || return 0

  # A hotel from before this has no release written down, and its version may be newer than that: one that is only new to
  # the panel or the site builds none.
  if [ -f "$STATE/server.release" ] || [ ! -f "$STATE/server.live" ]; then
    commit="$(git -C "$SERVER" rev-parse --verify --quiet "${name##*-}^{commit}" || true)"
  fi
  if [ -n "$commit" ] && [ "$commit" != "$(live_commit server)" ]; then
    printf '%s\n' "$commit" >"$STATE/server.live"
    touch -r "$DEPLOYS/current" "$STATE/server.live"
  fi
  printf '%s\n' "$name" >"$STATE/server.release"
}

# What is live, named as WANTED is.
live_now() {
  local part named=""

  for part in $(hotel_parts); do named="$named $part=$(live_commit "$part")"; done
  printf '%s' "${named# }"
}

# The parts that have to be built for what TARGETS has.
new_parts() {
  local part live

  for part in $(hotel_parts); do
    live="$(live_commit "$part")"
    if [ "$live" = "${TARGETS[$part]}" ]; then continue; fi
    if [ "$part" = server ] && ! changes_server "$live" "${TARGETS[server]}"; then continue; fi
    echo "$part"
  done
}

# Whether the server is another one between two of its versions: the hotel restarts only for that. The guides in docs/
# are in the kit for plugins (Turbo.Plugins/Sdk), where newer ones can wait for the next server.
changes_server() {
  git -C "$SERVER" cat-file -e "$1^{commit}" 2>/dev/null || return 0
  ! git -C "$SERVER" diff --quiet "$1" "$2" -- . ':!turbo-admin' ':!turbo-web' ':!docs' ':!docs-site' \
    ':!scripts/linux' ':!scripts/imager' ':!scripts/tests' ':!Turbo.Tests' ':!.github' ':!.claude' ':(exclude,glob)*.md'
}

# Brings a part's folder to its target. Never over changes made in it.
advance() {
  git -C "$(tree "$1")" merge --quiet --ff-only "${TARGETS[$1]}" || fail \
    "$(tree "$1") can't follow its repository: it has changes or commits of its own, or the repository's history was rewritten. Look with: git -C $(tree "$1") status"
}

# --- What the panel is told and asks for.

# Whether something starts this when the panel asks: root's turbo-deploy.path, or the daemon of scripts/ploi/update.sh,
# which holds LISTENER for as long as it runs. A hotel whose setup is older has neither, and its turbo.conf says what
# deploys by itself.
listens() {
  if [ -n "${LISTENER:-}" ]; then ! flock --nonblock "$LISTENER" true; else [ -f /etc/systemd/system/turbo-deploy.path ]; fi
}

# Whether the hotel updates by itself.
automatic() {
  if listens; then
    jq -e '.automatic == true' "$UPDATES/settings.json" >/dev/null 2>&1
  else
    # Of the three the server decides: it is the one that restarts.
    has server "${AUTO:-}"
  fi
}

# Whether this is the time of day for it: the hour from the time that is set, if one is.
in_time() {
  local at now

  listens || return 0
  at="$(jq -r '.at // empty' "$UPDATES/settings.json" 2>/dev/null || true)"
  [[ "$at" =~ ^([01][0-9]|2[0-3]):([0-5][0-9])$ ]] || return 0
  at=$((10#${BASH_REMATCH[1]} * 60 + 10#${BASH_REMATCH[2]}))
  now=$((10#$(date +%H) * 60 + 10#$(date +%M)))
  [ $(((now - at + 1440) % 1440)) -lt 60 ]
}

# commits PART FROM TO [PATH...]: a JSON object each. None when its history was rewritten.
commits() {
  git -C "$(tree "$1")" log --no-merges --max-count=500 --format='%H%x1f%ct%x1f%s' "$2..$3" -- "${@:4}" 2>/dev/null \
    | jq -cR --arg repository "$(name_of "$1")" \
      'split("\u001f") | { repository: $repository, commit: .[0], at: (.[1] | tonumber | todate), title: .[2] }' || true
}

# The update under way, for the panel.
RUNNING=null

# How the newest version stands, and on a second line why.
state_now() {
  local each

  if [ "$(live_now)" = "$WANTED" ]; then echo current; return; fi

  # It counts as failed until it is live (deploy), which is not for the panel to say meanwhile.
  if [ "$RUNNING" != null ]; then echo available; return; fi

  for each in failed waiting postponed; do
    if [ "$(head -n 1 "$STATE/hotel.$each" 2>/dev/null || true)" = "$WANTED" ]; then
      echo "$each"
      sed -n 2p "$STATE/hotel.$each"
      return
    fi
  done
  echo available
}

# What is live and what is newest, as the panel shows it (Turbo.Primitives/Updates/Snapshots/HotelUpdateVersionSnapshot.cs).
describe() {
  local part live said why="" restarts=false

  targets
  said="$(state_now)"
  case "$said" in *$'\n'*) why="${said#*$'\n'}" said="${said%%$'\n'*}" ;; esac
  if has server "$(new_parts | paste -sd' ')"; then restarts=true; fi

  for part in $(hotel_parts); do
    live="$(live_commit "$part")"
    if [ -z "$live" ]; then continue; fi
    if [ "$part" = server ]; then
      # What only moves the other two there is theirs to tell.
      commits server "$live" "${TARGETS[server]}" . ':!turbo-admin' ':!turbo-web'
    else
      commits "$part" "$live" "${TARGETS[$part]}"
    fi
  done | jq -s --arg state "$said" --arg message "$why" --argjson restarts "$restarts" \
    --arg branch "$(branch_of server)" --arg live "$(live_commit server)" --arg newest "${TARGETS[server]}" \
    --argjson liveAt "$(stat -c %Y "$STATE/server.live" 2>/dev/null || echo null)" \
    --argjson newestAt "$(git -C "$SERVER" log -1 --format=%ct "${TARGETS[server]}")" \
    '{ state: $state, branch: $branch, live: $live, liveAt: ($liveAt | if . then todate else null end),
       newest: $newest, newestAt: ($newestAt | todate), commits: (sort_by(.at) | reverse | .[:30]), commitCount: length,
       restarts: $restarts, message: $message }'
}

tell_panel() {
  mkdir -p "$UPDATES"
  describe | jq --argjson listens "$(if listens; then echo true; else echo false; fi)" --argjson running "$RUNNING" \
    --argjson checkedAt "$(stat -c %Y "$STATE/checked" 2>/dev/null || echo null)" \
    --argjson last "$(cat "$STATE/last.json" 2>/dev/null || echo null)" \
    '{ listens: $listens, checkedAt: ($checkedAt | if . then todate else null end), version: ., running: $running, last: $last }' \
    | write "$UPDATES/status.json"
}

# ended OUTCOME WHY: nothing is under way any more.
ended() {
  jq -n --arg outcome "$1" --arg message "$2" --arg by "$BY" --arg log "$LOG" \
    '{ outcome: $outcome, at: (now | floor | todate), by: $by, message: $message, log: $log }' \
    | write "$STATE/last.json"
  RUNNING=null
  rm -f "${UPDATES:?}/step" "${STATE:?}/deploying"
  tell_panel
}

# When this script is stopped while it deploys.
cut_off() {
  [ "$RUNNING" != null ] || return 0
  # The next round sees whether it got live.
  rm -f "${STATE:?}/hotel.failed"
  ended failed "It was cut off."
}

# --- A round.

# What tells whether another plugin is there, or another version of one.
plugins_now() {
  find "$PLUGINS" -printf '%P %s %T@\n' 2>/dev/null | sort | sha256sum | cut -d' ' -f1
}

# Whether the newest version is not to be tried again by itself yet.
held() {
  local each

  for each in failed waiting postponed; do
    [ "$(head -n 1 "$STATE/hotel.$each" 2>/dev/null || true)" = "$WANTED" ] || continue
    case "$each" in
      failed) return 0 ;;
      waiting) [ "$(sed -n 3p "$STATE/hotel.waiting")" != "$(plugins_now)" ] || return 0 ;;
      postponed) [ "$(date +%s)" -ge "$(sed -n 3p "$STATE/hotel.postponed")" ] || return 0 ;;
    esac
  done
  return 1
}

ASKED=yes NOW=no ANYWAY=no BY="" ONLY="" LOG=""

# deploy [PART...]: what is newest, or with --build what the folders of those parts have. An update that is not put
# live now though nothing failed has why in KEPT. Never called with || or in an if: `set -e` would be off inside it.
KEPT=""
deploy() {
  local part work why ended old minutes

  KEPT=""
  targets

  if [ "$ONLY" = build ]; then
    work="$*"
  elif [ "$(live_now)" = "$WANTED" ]; then
    if [ "$ASKED" = yes ]; then
      log "Nothing is new: the hotel's newest version is live. To build it again: $(if [ -n "${LISTENER:-}" ]; then echo "bash scripts/ploi/deploy.sh"; else echo "sudo turbo build"; fi)"
      [ -z "$BY" ] || ended nothing ""
    fi
    return 0
  else
    if [ "$ASKED" = no ] && held; then return 0; fi
    work="$(new_parts | paste -sd' ')"
  fi

  LOG="$(date +%Y%m%d-%H%M%S).log"
  mkdir -p "$UPDATES/logs"
  find "$UPDATES/logs" -type f -name '*.log' -printf '%f\n' | sort -r | tail -n "+$KEEP_LOGS" \
    | while read -r old; do rm -f "${UPDATES:?}/logs/${old:?}"; done
  touch "$STATE/deploying"
  # Counted as failed until it is live, however it ends: a power cut leaves no time to say so.
  printf '%s\n%s\n' "$WANTED" "It was cut off." >"$STATE/hotel.failed"
  rm -f "${STATE:?}/why" "${STATE:?}/hotel.waiting" "${STATE:?}/hotel.postponed"
  echo building >"$UPDATES/step"
  RUNNING="$(jq -nc --arg by "$BY" --arg log "$LOG" '{ since: (now | floor | todate), by: $by, log: $log }')"
  tell_panel

  # In a shell of its own, so that a part's `cd` and `exit` are its own too, and without the lock, which a
  # build's leftovers would hold. Not `if ! ( ... )`: that would switch `set -e` off inside it.
  set +e
  (
    set -e
    export TURBO_WHY="$STATE/why"
    log "Deploying the hotel ($(git -C "$SERVER" log -1 --format='%h %s' "${TARGETS[server]}"))"
    if [ "$ONLY" != build ]; then
      for part in $(hotel_parts); do advance "$part"; done
    fi
    ensure_tools
    # shellcheck disable=SC2086
    deploy_hotel $work
  ) 9>&- 2>&1 | (
    # The end of an update is not to be lost over its log.
    trap '' INT TERM HUP
    exec tee -a "$UPDATES/logs/$LOG" 9>&-
  )
  ended="${PIPESTATUS[0]}"
  set -e

  why="$(head -n 1 "$STATE/why" 2>/dev/null || true)"

  case "$ended" in
    0)
      if [ "$ONLY" != build ]; then work="$(hotel_parts)"; fi
      for part in $work; do printf '%s\n' "${TARGETS[$part]}" >"$STATE/$part.live"; done
      release_now >"$STATE/server.release"
      # The first three are from when each had its own.
      rm -f "${STATE:?}/server.failed" "${STATE:?}/panel.failed" "${STATE:?}/site.failed" "${STATE:?}/hotel.failed"
      ended updated ""
      ;;
    103)
      printf '%s\n%s\n%s\n' "$WANTED" "$why" "$(plugins_now)" >"$STATE/hotel.waiting"
      rm -f "${STATE:?}/hotel.failed"
      KEPT="$why"
      ended waiting "$why"
      ;;
    104)
      case "$why" in *"called off"*) minutes="$CALLED_OFF_MINUTES" ;; *) minutes="$CLOSED_MINUTES" ;; esac
      printf '%s\n%s\n%s\n' "$WANTED" "$why" "$(($(date +%s) + minutes * 60))" >"$STATE/hotel.postponed"
      rm -f "${STATE:?}/hotel.failed"
      KEPT="$why"
      ended postponed "$why"
      ;;
    *)
      why="${why:-It could not be built.}"
      printf '%s\n%s\n' "$WANTED" "$why" >"$STATE/hotel.failed"
      ended failed "$why"
      fail "The hotel was not updated. What was live still is, where it could be kept."
      ;;
  esac
}

# Brings the folders to what is newest, and says what that brought.
pull() {
  local part before

  targets
  for part in $(hotel_parts); do
    before="$(git -C "$(tree "$part")" rev-parse HEAD)"
    advance "$part"

    if [ "$before" = "${TARGETS[$part]}" ]; then
      log "The $part has nothing new: $(git -C "$(tree "$part")" log -1 --format='%h %s')"
    else
      log "The $part has something new. To put it live: sudo turbo build $part"
      git -C "$(tree "$part")" --no-pager log --max-count 20 --format='    %h %s' "$before..HEAD"
    fi
  done
}

# Takes what the panel asked for, once, into REQUEST: `check` or `update`.
REQUEST=""
take_request() {
  local file="$UPDATES/request.json" said

  listens && [ -f "$file" ] || return 1
  said="$(cat "$file" 2>/dev/null || true)"
  rm -f "${file:?}"

  # Nothing of what it says is used but these words, and a name to show.
  REQUEST="$(jq -r '.kind' <<<"$said" 2>/dev/null || true)"
  if [ "$REQUEST" != check ] && [ "$REQUEST" != update ]; then
    log "What the panel asks for can't be read."
    REQUEST=""
    return 1
  fi
  if [ "$(jq -r '.anyway' <<<"$said")" = true ]; then ANYWAY=yes; fi
  BY="$(jq -r '.by // "" | tostring | .[:60]' <<<"$said")"
}

# By itself: every few minutes, and at once when the panel asks.
round() {
  local reached=no part missing=""

  if fetch; then
    reached=yes
    touch "$STATE/checked"
  fi

  if [ "$REQUEST" = update ]; then
    if [ "$reached" = yes ]; then deploy; else ended failed "A repository can't be reached."; fi
    return
  fi

  # The first time without the installer, nginx has no panel or site to serve yet: they are built for the server that
  # is live.
  if [ "$reached" = yes ] && [ -n "${LISTENER:-}" ] && [ -n "$(live_commit server)" ] && [ ! -f "$STATE/hotel.failed" ]; then
    for part in $(hotel_parts); do if [ -z "$(live_commit "$part")" ]; then missing="$missing $part"; fi; done
  fi
  if [ -n "$missing" ]; then
    ONLY=build
    # shellcheck disable=SC2086
    deploy $missing
    ONLY=""
  fi

  tell_panel
  if [ "$REQUEST" = check ]; then return; fi

  ASKED=no
  # A repository that can't be reached is not a build that fails: the next round asks again.
  if [ "$reached" = yes ] && automatic && in_time; then deploy; fi
  hand_over_client
}

main() {
  local auto=no wanted="" members="" part

  [ -r "$CONF" ] || fail "There is no $CONF: install the hotel first (scripts/linux/install.sh)."
  # shellcheck disable=SC1090
  . "$CONF"

  [ "$(id -un)" = "$TURBO_USER" ] || fail "Run this as $TURBO_USER: sudo turbo deploy"

  HOME="$(getent passwd "$TURBO_USER" | cut -d: -f6)"
  export HOME PATH="$HOME/.node/bin:$HOME/.dotnet:/usr/local/bin:/usr/bin:/bin"
  export COREPACK_ENABLE_DOWNLOAD_PROMPT=0 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 GIT_TERMINAL_PROMPT=0
  # Nothing of a build stays behind, holding memory the hotel needs.
  export MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 UseSharedCompilation=false
  umask 022

  SERVER="${SERVER_DIR:-$TURBO_DIR/server}" STATE="$TURBO_DIR/state"
  DEPLOYS="${DEPLOY_DIR:-$SERVER/.deploy}"
  UPDATES="$DEPLOYS/updates" PLUGINS="${PLUGIN_DIR:-$DEPLOYS/shared/plugins}"

  while [ $# -gt 0 ]; do
    case "$1" in
      --auto) auto=yes ;;
      --pull) ONLY=pull ;;
      --build) ONLY=build ;;
      --now) NOW=yes ;;
      --anyway) ANYWAY=yes ;;
      --tools) ensure_tools; return ;;
      *)
        has "$1" "$PARTS" || fail "There is no part $1 here. Installed: $PARTS"
        wanted="$wanted $1"
        ;;
    esac
    shift
  done

  mkdir -p "$STATE"
  exec 9>"$STATE/deploy.lock"

  if [ "$auto" = yes ]; then
    # What the panel asked for is taken first, as its file is what starts this, and waits its turn.
    if take_request; then flock 9; else flock --nonblock 9 || return 0; fi
    trap cut_off EXIT
    see_release
    round
    return
  fi

  if ! flock --nonblock 9; then
    log "Another deploy is running. Waiting for it."
    flock 9
  fi
  trap cut_off EXIT
  see_release

  wanted="${wanted:-$PARTS}"
  for part in $(hotel_parts); do if has "$part" "$wanted"; then members="$members $part"; fi; done

  if [ -n "$members" ]; then
    if [ "$ONLY" != build ]; then
      has server "$wanted" || log "The server, the panel and the site are one version, so they are updated together."
      fetch || fail "Nothing was updated."
      touch "$STATE/checked"
    fi

    if [ "$ONLY" = pull ]; then
      pull
    else
      # shellcheck disable=SC2086
      deploy $members
      [ -z "$KEPT" ] || fail "The hotel was not updated now. $KEPT"
    fi
    tell_panel
  fi

  # The imager comes with it.
  if has client "$PARTS" && { has client "$wanted" || has imager "$wanted"; }; then ask_for_client; fi
}

# The whole file is read before any of it runs: a deploy of the server replaces it.
main "$@"
