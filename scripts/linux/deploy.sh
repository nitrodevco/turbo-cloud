#!/usr/bin/env bash
# Builds the hotel's parts from their repositories and puts them live, as the user the hotel runs
# as. `turbo deploy`, the timer behind `turbo auto` and the panel's Updates page run it
# (scripts/linux/README.md):
#
#   deploy.sh [part...]   the parts named, or every installed one, when there is something new
#   deploy.sh --pull ...  only bring their folders to what is newest
#   deploy.sh --build ... only build what is in their folders, and put it live
#   deploy.sh --auto      what the panel asked for, or else the parts that deploy themselves
#   deploy.sh --tools     only .NET and Node.js, which the builds need
#
#   --now                 restart the hotel without warning players
#   --anyway              also when the new server would not load a plugin that is installed, or deletes data
#
# The server, the panel and the site are one version, `hotel` below: the server's repository has the
# commits of the other two it goes with (its submodules), and the three go live together or not at all
# (scripts/ploi/deploy.sh). A part goes live once it has built whole. One that fails leaves what is live
# as it is, ends the round, as the parts after it may need it, and is not tried again by itself until
# its repository has something newer.
#
# What the panel shows of it, and asks for, is in files the server reads and writes (.deploy/updates,
# Turbo.Operations/Updates). It names a part there, and nothing of where that comes from: that is in
# turbo.conf, which is root's.
set -euo pipefail

CONF="${TURBO_CONF:-/etc/turbo/turbo.conf}"
# In this order: the client may need what the new server answers.
ALL_GROUPS="hotel client imager"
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
has_any() { local each; for each in $1; do if has "$each" "$2"; then return 0; fi; done; return 1; }

# A line of an .env file, such as the client's.
env_line() { sed -n "s/^$2=//p" "$1" 2>/dev/null | tail -n 1 | tr -d "\"'\r"; }

# A part's own setting in turbo.conf: `setting client BRANCH` is CLIENT_BRANCH.
setting() {
  local name="${1^^}_$2"
  printf '%s' "${!name:-}"
}

# Writes what is on stdin whole, or not at all.
write() {
  cat >"$1.new"
  mv -f "$1.new" "$1"
}

# --- What the builds need. In this user's own folder, so a deploy can bring a newer one by itself.

# The .NET SDK global.json names, unless one it accepts is there. By its exact version, from
# Microsoft's own script.
ensure_dotnet() {
  local tree="$TURBO_DIR/server" version script

  if (cd "$tree" && "$HOME/.dotnet/dotnet" --version) >/dev/null 2>&1; then return; fi

  version="$(sed -n 's/.*"version": *"\([^"]*\)".*/\1/p' "$tree/global.json" | head -n 1)"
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
        bash "$TURBO_DIR/server/scripts/ploi/deploy.sh" --build
      else
        bash "$TURBO_DIR/$part/scripts/ploi/deploy.sh"
        stage "$part" "$TURBO_DIR/$part"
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
    bash "$TURBO_DIR/server/scripts/ploi/deploy.sh" --live "${options[@]}" || exit $((100 + $?))
  else
    for part in "${with[@]}"; do point "${part%%=*}" "${part#*=}"; done
  fi

  for part in "${with[@]}"; do went_live "${part%%=*}" "${part#*=}"; done
  rm -f "${STATE:?}/hotel.built"
}

# Built with the packet ids the hotel wants its next client to speak, which the build asks it for as
# the client's .env says, and told of once players load it: the hotel then speaks them.
deploy_client() {
  cd "$1"
  corepack yarn workspaces focus @nitrodevco/nitro-react
  corepack yarn workspace @nitrodevco/nitro-react build
  node "$TURBO_DIR/server/scripts/linux/client-page.mjs" "$1/packages/nitro-react/dist/index.html"
  stage client "$1" "$1/packages/nitro-react/dist"
  point client "$STAGED"
  went_live client "$STAGED"
  [ -z "$(env_line "$1/.env" TURBO_MANIFEST_URL)" ] || corepack yarn packets:activate
}

# The name of those ids, or nothing for a client that has none of a hotel (docs/packet-ids.md).
packet_revision() {
  local url token answer code

  url="$(env_line "$1/.env" TURBO_MANIFEST_URL)" token="$(env_line "$1/.env" TURBO_BUILD_TOKEN)"
  [ -n "$url" ] || return 0

  # A server that was just started takes a moment.
  answer="$(curl -sS --max-time 20 --retry 20 --retry-delay 1 --retry-connrefused -w '\n%{http_code}' \
    --config <(printf 'header = "Authorization: Bearer %s"\n' "$token") "$url" 2>&1 || true)"
  code="${answer##*$'\n'}"

  case "$code" in
    200) jq -er .revision <<<"${answer%$'\n'*}" ;;
    401)
      log "The hotel refuses the client's build token. Has the panel made a new one? Then put that in $1/.env, after TURBO_BUILD_TOKEN=" >&2
      return 1
      ;;
    *)
      log "The hotel doesn't say which packet ids to build the client with ($url: ${answer%%$'\n'*}). Does it run? See: sudo turbo status" >&2
      return 1
      ;;
  esac
}

# It restarts the running one itself.
deploy_imager() {
  bash "$1/packages/nitro-imager/deploy/ploi-deploy.sh"
}

# stage PART TREE [DIST]: copies a built site to where the web server has it, under a name of its own, which is in
# STAGED then. Nothing is served from there until `point`.
STAGED=""
stage() {
  local part="$1" dist="${3:-$2/dist}" to="$TURBO_DIR/www/$1"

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

group_of() { if has "$1" "$HOTEL"; then echo hotel; else echo "$1"; fi; }

# The installed parts of a group: the hotel's three, or the one that is its own.
parts_of() {
  local part
  for part in server panel site client imager; do
    if [ "$(group_of "$part")" = "$1" ] && has "$part" "$PARTS"; then echo "$part"; fi
  done
}

# The one whose version a group goes by. The server is always there.
main_part() { if [ "$1" = hotel ]; then echo server; else echo "$1"; fi; }

# Gets a part's repository. One without the branch `stable`, as a fork may be, has its newest in main.
declare -A BRANCHES=()
fetch_part() {
  local part="$1" tree="$TURBO_DIR/$1" branch answered=0

  branch="$(setting "$part" BRANCH)"
  if [ "$branch" = stable ]; then
    timeout 60 git -C "$tree" ls-remote --exit-code --heads origin refs/heads/stable >/dev/null 2>&1 || answered=$?
    [ "$answered" -ne 2 ] || branch=main
  fi
  BRANCHES[$part]="$branch"

  timeout 300 git -C "$tree" fetch --quiet origin "+refs/heads/$branch:refs/remotes/origin/$branch"
}

fetch_group() {
  local part
  for part in $(parts_of "$1"); do
    fetch_part "$part" || { log "Can't reach the $part's repository ($(setting "$part" REPO))."; return 1; }
  done
}

branch_of() { printf '%s' "${BRANCHES[$1]:-$(setting "$1" BRANCH)}"; }

name_of() {
  case "$1" in
    server) echo turbo-cloud ;;
    panel) echo turbo-admin ;;
    site) echo turbo-web ;;
    *) echo nitro-next ;;
  esac
}

plain_url() { local url="${1,,}"; url="${url%/}"; printf '%s' "${url%.git}"; }

# pinned PART VERSION: the commit of the panel or the site that a version of the server goes with. Nothing for
# one that is from somewhere else than that version says, or from a branch of somebody's choice: it is followed.
pinned() {
  local part="$1" version="$2" name url
  name="$(name_of "$part")"

  [ "$(setting "$part" BRANCH)" = main ] || return 0
  url="$(git -C "$TURBO_DIR/server" config --blob "$version:.gitmodules" "submodule.$name.url" 2>/dev/null || true)"
  [ -n "$url" ] && [ "$(plain_url "$url")" = "$(plain_url "$(setting "$part" REPO)")" ] || return 0
  git -C "$TURBO_DIR/server" ls-tree "$version" "$name" | awk '$2 == "commit" { print $3 }'
}

# target PART [SERVER]: the commit a part goes to, which is what its folder has when that is newer still: its
# branch may be behind it, and a hotel's database can't go back.
target() {
  local part="$1" tree="$TURBO_DIR/$1" wanted=""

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

# targets GROUP: into TARGETS, by part. WANTED names all of it, for the files in state.
declare -A TARGETS=()
WANTED=""
targets() {
  local part named=""

  for part in $(parts_of "$1"); do
    TARGETS[$part]="$(target "$part" "${TARGETS[server]:-}")"
    named="$named $part=${TARGETS[$part]}"
  done

  if [ "$1" = hotel ]; then WANTED="${named# }"; else WANTED="${TARGETS[$1]}"; fi
}

# The client's has the packet ids it was built with behind it.
live_commit() { cut -d' ' -f1 "$STATE/$1.live" 2>/dev/null || true; }

# What is live of a group, named as WANTED is.
live_now() {
  local part named=""

  if [ "$1" != hotel ]; then live_commit "$1"; return; fi
  for part in $(parts_of hotel); do named="$named $part=$(live_commit "$part")"; done
  printf '%s' "${named# }"
}

# The parts of the hotel that have to be built for what TARGETS has.
new_parts() {
  local part live

  for part in $(parts_of hotel); do
    live="$(live_commit "$part")"
    if [ "$live" = "${TARGETS[$part]}" ]; then continue; fi
    if [ "$part" = server ] && ! changes_server "$live" "${TARGETS[server]}"; then continue; fi
    echo "$part"
  done
}

# Whether the server is another one between two of its versions: the hotel restarts only for that. The guides in docs/
# are in the kit for plugins (Turbo.Plugins/Sdk), where newer ones can wait for the next server.
changes_server() {
  git -C "$TURBO_DIR/server" cat-file -e "$1^{commit}" 2>/dev/null || return 0
  ! git -C "$TURBO_DIR/server" diff --quiet "$1" "$2" -- . ':!turbo-admin' ':!turbo-web' ':!docs' ':!docs-site' \
    ':!scripts/linux' ':!scripts/tests' ':!Turbo.Tests' ':!.github' ':!.claude' ':(exclude,glob)*.md'
}

# Brings a part's folder to its target. Never over changes made in it.
advance() {
  git -C "$TURBO_DIR/$1" merge --quiet --ff-only "${TARGETS[$1]}" || fail \
    "$TURBO_DIR/$1 can't follow its repository: it has changes or commits of its own, or the repository's history was rewritten. Look with: git -C $TURBO_DIR/$1 status"
}

# --- What the panel is told and asks for.

# Root's part of it (turbo-deploy.path) starts this when the panel asks. A hotel whose setup is older has none, and
# its turbo.conf says what deploys by itself.
listens() { [ -f /etc/systemd/system/turbo-deploy.path ]; }

# The groups that deploy by themselves.
automatic() {
  local group

  for group in $ALL_GROUPS; do
    if listens; then
      jq -e --arg group "$group" 'any(.automatic[]?; . == $group)' "$UPDATES/settings.json" >/dev/null 2>&1 || continue
    else
      # Of the hotel's three the server decides: it is the one that restarts.
      has "$(main_part "$group")" "${AUTO:-}" || continue
    fi
    echo "$group"
  done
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
  git -C "$TURBO_DIR/$1" log --no-merges --max-count=500 --format='%H%x1f%ct%x1f%s' "$2..$3" -- "${@:4}" 2>/dev/null \
    | jq -cR --arg repository "$(name_of "$1")" \
      'split("\u001f") | { repository: $repository, commit: .[0], at: (.[1] | tonumber | todate), title: .[2] }' || true
}

# How a group's newest stands, and on a second line why.
state_of() {
  local each

  if [ "$(live_now "$1")" = "$WANTED" ]; then echo current; return; fi

  for each in failed waiting postponed; do
    case "$(head -n 1 "$STATE/$1.$each" 2>/dev/null || true)" in
      # A client that failed has its packet ids behind it.
      "$WANTED" | "$WANTED "*) echo "$each"; sed -n 2p "$STATE/$1.$each"; return ;;
    esac
  done
  echo available
}

# A group as the panel shows it (Turbo.Primitives/Updates/Snapshots/HotelUpdatePartSnapshot.cs).
describe() {
  local group="$1" main part live said why="" restarts=false

  main="$(main_part "$group")"
  targets "$group"
  said="$(state_of "$group")"
  case "$said" in *$'\n'*) why="${said#*$'\n'}" said="${said%%$'\n'*}" ;; esac
  if [ "$group" = hotel ] && has server "$(new_parts | paste -sd' ')"; then restarts=true; fi

  for part in $(parts_of "$group"); do
    live="$(live_commit "$part")"
    if [ -z "$live" ]; then continue; fi
    if [ "$part" = server ]; then
      # What only moves the other two there is theirs to tell.
      commits server "$live" "${TARGETS[server]}" . ':!turbo-admin' ':!turbo-web'
    else
      commits "$part" "$live" "${TARGETS[$part]}"
    fi
  done | jq -s --arg part "$group" --arg state "$said" --arg message "$why" --argjson restarts "$restarts" \
    --arg branch "$(branch_of "$main")" --arg live "$(live_commit "$main")" --arg newest "${TARGETS[$main]}" \
    --argjson liveAt "$(stat -c %Y "$STATE/$main.live" 2>/dev/null || echo null)" \
    --argjson newestAt "$(git -C "$TURBO_DIR/$main" log -1 --format=%ct "${TARGETS[$main]}")" \
    '{ part: $part, state: $state, branch: $branch, live: $live, liveAt: ($liveAt | if . then todate else null end),
       newest: $newest, newestAt: ($newestAt | todate), commits: (sort_by(.at) | reverse | .[:30]), commitCount: length,
       restarts: $restarts, message: $message }'
}

# The update under way, for the panel.
RUNNING=null
tell_panel() {
  local group

  mkdir -p "$UPDATES"
  for group in $ALL_GROUPS; do
    if [ -n "$(parts_of "$group")" ]; then describe "$group"; fi
  done | jq -s --argjson listens "$(if listens; then echo true; else echo false; fi)" --argjson running "$RUNNING" \
    --argjson checkedAt "$(stat -c %Y "$STATE/checked" 2>/dev/null || echo null)" \
    --argjson last "$(cat "$STATE/last.json" 2>/dev/null || echo null)" \
    '{ listens: $listens, checkedAt: ($checkedAt | if . then todate else null end), parts: ., running: $running, last: $last }' \
    | write "$UPDATES/status.json"
}

# ended GROUP OUTCOME WHY: nothing is under way any more.
ended() {
  jq -n --arg part "$1" --arg outcome "$2" --arg message "$3" --arg by "$BY" --arg log "$LOG" \
    '{ part: $part, outcome: $outcome, at: (now | floor | todate), by: $by, message: $message, log: $log }' \
    | write "$STATE/last.json"
  RUNNING=null
  rm -f "${UPDATES:?}/step" "${STATE:?}/deploying"
  tell_panel
}

# When this script is stopped while it deploys.
cut_off() {
  [ "$RUNNING" != null ] || return 0
  # The next round sees whether it got live.
  rm -f "${STATE:?}/${DEPLOYING:?}.failed"
  ended "$DEPLOYING" failed "It was cut off."
}

# --- A round.

# What tells whether another plugin is there, or another version of one.
plugins_now() {
  find "$TURBO_DIR/server/.deploy/shared/plugins" -printf '%P %s %T@\n' 2>/dev/null | sort | sha256sum | cut -d' ' -f1
}

# Whether the newest of a group is not to be tried again by itself yet.
held() {
  local each

  for each in failed waiting postponed; do
    [ "$(head -n 1 "$STATE/$1.$each" 2>/dev/null || true)" = "$WANTED" ] || continue
    case "$each" in
      failed) return 0 ;;
      waiting) [ "$(sed -n 3p "$STATE/$1.waiting")" != "$(plugins_now)" ] || return 0 ;;
      postponed) [ "$(date +%s)" -ge "$(sed -n 3p "$STATE/$1.postponed")" ] || return 0 ;;
    esac
  done
  return 1
}

ASKED=yes NOW=no ANYWAY=no BY="" ONLY="" LOG="" DEPLOYING=""

# deploy GROUP [PART...]: its newest, or with --build what the folders of those parts have. One that is not put live
# now though nothing failed has why in KEPT. Never called with || or in an if: `set -e` would be off inside it.
KEPT=""
deploy() {
  local group="$1" part work revision="" live why ended old minutes
  shift

  KEPT=""
  targets "$group"
  live="$(live_now "$group")"

  # The same client is another build once the hotel has other packet ids for it: they were shuffled in
  # the panel, or the server's update brought some.
  if [ "$group" = client ]; then
    if ! revision="$(packet_revision "$TURBO_DIR/client")"; then
      if [ "$ASKED" = no ]; then return 0; fi
      why="The hotel doesn't say which packet ids to build the client with."
      [ -z "$BY" ] || ended client failed "$why"
      fail "$why"
    fi
    WANTED="$WANTED${revision:+ $revision}" live="$(cat "$STATE/client.live" 2>/dev/null || true)"
  fi

  if [ "$ONLY" = build ]; then
    work="$*"
  elif [ "$live" = "$WANTED" ]; then
    # A hotel that was restarted while it counted down to these ids still waits for a client with
    # them. One that speaks them already does nothing.
    [ -z "$revision" ] || (cd "$TURBO_DIR/client" && corepack yarn packets:activate >/dev/null) \
      || log "The hotel could not be told that its client has the packet ids $revision."
    if [ "$ASKED" = yes ]; then
      log "Nothing is new: the $group's newest version is live. To build it again: sudo turbo build"
      [ -z "$BY" ] || ended "$group" nothing ""
    fi
    return 0
  else
    if [ "$ASKED" = no ] && held "$group"; then return 0; fi
    if [ "$group" = hotel ]; then work="$(new_parts | paste -sd' ')"; else work="$group"; fi
  fi

  part="$(main_part "$group")"
  LOG="$(date +%Y%m%d-%H%M%S)-$group.log" DEPLOYING="$group"
  mkdir -p "$UPDATES/logs"
  find "$UPDATES/logs" -type f -name '*.log' -printf '%f\n' | sort -r | tail -n "+$KEEP_LOGS" \
    | while read -r old; do rm -f "${UPDATES:?}/logs/${old:?}"; done
  printf '%s\n' "$group" >"$STATE/deploying"
  # Counted as failed until it is live, however it ends: a power cut leaves no time to say so.
  printf '%s\n%s\n' "$WANTED" "It was cut off." >"$STATE/$group.failed"
  rm -f "${STATE:?}/why" "${STATE:?}/$group.waiting" "${STATE:?}/$group.postponed"
  echo building >"$UPDATES/step"
  RUNNING="$(jq -nc --arg part "$group" --arg by "$BY" --arg log "$LOG" \
    '{ part: $part, since: (now | floor | todate), by: $by, log: $log }')"
  # It reads what is newest of every group, this one too.
  (tell_panel)

  # In a shell of its own, so that a part's `cd` and `exit` are its own too, and without the lock, which a
  # build's leftovers would hold. Not `if ! ( ... )`: that would switch `set -e` off inside it.
  set +e
  (
    set -e
    export TURBO_WHY="$STATE/why"
    log "Deploying the $group ($(git -C "$TURBO_DIR/$part" log -1 --format='%h %s' "${TARGETS[$part]}"))"
    if [ "$ONLY" != build ]; then
      for part in $(parts_of "$group"); do advance "$part"; done
    fi
    ensure_tools
    # shellcheck disable=SC2086
    if [ "$group" = hotel ]; then deploy_hotel $work; else "deploy_$group" "$TURBO_DIR/$group"; fi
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
      if [ "$group" = hotel ]; then
        if [ "$ONLY" != build ]; then work="$(parts_of hotel)"; fi
        for part in $work; do printf '%s\n' "${TARGETS[$part]}" >"$STATE/$part.live"; done
        # From when each of the three had its own.
        rm -f "${STATE:?}/server.failed" "${STATE:?}/panel.failed" "${STATE:?}/site.failed"
      else
        printf '%s\n' "$WANTED" >"$STATE/$group.live"
      fi
      rm -f "${STATE:?}/$group.failed"
      ended "$group" updated ""
      ;;
    103)
      printf '%s\n%s\n%s\n' "$WANTED" "$why" "$(plugins_now)" >"$STATE/$group.waiting"
      rm -f "${STATE:?}/$group.failed"
      KEPT="$why"
      ended "$group" waiting "$why"
      ;;
    104)
      case "$why" in *"called off"*) minutes="$CALLED_OFF_MINUTES" ;; *) minutes="$CLOSED_MINUTES" ;; esac
      printf '%s\n%s\n%s\n' "$WANTED" "$why" "$(($(date +%s) + minutes * 60))" >"$STATE/$group.postponed"
      rm -f "${STATE:?}/$group.failed"
      KEPT="$why"
      ended "$group" postponed "$why"
      ;;
    *)
      why="${why:-It could not be built.}"
      printf '%s\n%s\n' "$WANTED" "$why" >"$STATE/$group.failed"
      ended "$group" failed "$why"
      fail "The $group was not updated. What was live still is, where it could be kept."
      ;;
  esac
}

# Brings a group's folders to what is newest, and says what that brought.
pull_group() {
  local part before

  targets "$1"
  for part in $(parts_of "$1"); do
    before="$(git -C "$TURBO_DIR/$part" rev-parse HEAD)"
    advance "$part"

    if [ "$before" = "${TARGETS[$part]}" ]; then
      log "The $part has nothing new: $(git -C "$TURBO_DIR/$part" log -1 --format='%h %s')"
    else
      log "The $part has something new. To put it live: sudo turbo build $part"
      git -C "$TURBO_DIR/$part" --no-pager log --max-count 20 --format='    %h %s' "$before..HEAD"
    fi
  done
}

# Takes what the panel asked for, once, into REQUEST: `check`, or the group to update.
REQUEST=""
take_request() {
  local file="$UPDATES/request.json" said

  listens && [ -f "$file" ] || return 1
  said="$(cat "$file" 2>/dev/null || true)"
  rm -f "${file:?}"

  # Nothing of what it says is used but these words, and a name to show.
  REQUEST="$(jq -r 'if .kind == "update" then .part else .kind end' <<<"$said" 2>/dev/null || true)"
  if [ "$REQUEST" != check ] && ! has "$REQUEST" "$ALL_GROUPS"; then
    log "What the panel asks for can't be read."
    REQUEST=""
    return 1
  fi
  if [ "$(jq -r '.anyway' <<<"$said")" = true ]; then ANYWAY=yes; fi
  BY="$(jq -r '.by // "" | tostring | .[:60]' <<<"$said")"
}

# By itself: every few minutes, and at once when the panel asks.
round() {
  local group reached=""

  for group in $ALL_GROUPS; do
    if [ -n "$(parts_of "$group")" ] && fetch_group "$group"; then reached="$reached $group"; fi
  done
  [ -z "$reached" ] || touch "$STATE/checked"

  if [ -z "$REQUEST" ]; then
    tell_panel
    ASKED=no
    for group in $(automatic); do
      # A repository that can't be reached is not a build that fails: the next round asks again.
      if has "$group" "$reached" && in_time; then deploy "$group"; fi
    done
  elif [ "$REQUEST" = check ]; then
    tell_panel
  elif has "$REQUEST" "$reached"; then
    deploy "$REQUEST"
  else
    ended "$REQUEST" failed "Its repository can't be reached, or it isn't installed here."
  fi
}

main() {
  local auto=no wanted="" group members part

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

  STATE="$TURBO_DIR/state" UPDATES="$TURBO_DIR/server/.deploy/updates"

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
    round
    return
  fi

  if ! flock --nonblock 9; then
    log "Another deploy is running. Waiting for it."
    flock 9
  fi
  trap cut_off EXIT

  wanted="${wanted:-$PARTS}"
  if [ "$ONLY" != build ] && has_any "$HOTEL" "$wanted" && ! has server "$wanted"; then
    log "The server, the panel and the site are one version, so they are updated together."
  fi

  for group in $ALL_GROUPS; do
    members=""
    for part in $(parts_of "$group"); do if has "$part" "$wanted"; then members="$members $part"; fi; done
    if [ -z "$members" ]; then continue; fi

    if [ "$ONLY" != build ]; then
      fetch_group "$group" || fail "Nothing was updated."
      touch "$STATE/checked"
    fi

    if [ "$ONLY" = pull ]; then
      pull_group "$group"
    else
      # shellcheck disable=SC2086
      deploy "$group" $members
      [ -z "$KEPT" ] || fail "The $group was not updated now. $KEPT"
    fi
  done
  tell_panel
}

# The whole file is read before any of it runs: a deploy of the server replaces it.
main "$@"
