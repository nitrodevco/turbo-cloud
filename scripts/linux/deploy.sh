#!/usr/bin/env bash
# Builds the hotel's parts from their repositories and puts them live, as the user the hotel runs
# as. `turbo deploy` and the timer behind `turbo auto` run it (scripts/linux/README.md):
#
#   deploy.sh [part...]   the parts named, or every installed one, whatever is live now
#   deploy.sh --pull ...  only bring their folders to what is newest
#   deploy.sh --build ... only build what is in their folders, and put it live
#   deploy.sh --auto      only the parts that deploy themselves, and only what is new
#   deploy.sh --tools     only .NET and Node.js, which the builds need
#
# The client and its imager are the hotel's own to build and publish: this only asks it to
# (docs/client-releases.md).
# A part goes live once it has built whole. One that fails leaves what is live as it is, ends the
# round, as the parts after it may need it, and is not tried again by itself until its repository
# has something newer.
set -euo pipefail

CONF="${TURBO_CONF:-/etc/turbo/turbo.conf}"
# In this order: the panel and the site may need what the new server answers, and the client is asked
# of it.
ALL_PARTS="server panel site client"
NODE_MAJOR=24
KEEP_BUILDS=3

log() { printf '==> %s\n' "$*"; }
fail() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
has() { case " $2 " in *" $1 "*) return 0 ;; *) return 1 ;; esac; }

# A part's own setting in turbo.conf: `setting client BRANCH` is CLIENT_BRANCH.
setting() {
  local name="${1^^}_$2"
  printf '%s' "${!name:-}"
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
  rm -f "$script"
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
  rm -rf "$HOME/.node"
  mv "$work/node" "$HOME/.node"
  rm -rf "$work"
}

ensure_tools() {
  ensure_dotnet
  [ "$PARTS" = server ] || ensure_node
}

# --- Each part.

deploy_server() {
  local tree="$1" root="$1/.deploy" before after

  before="$(readlink -f "$root/current" 2>/dev/null || true)"
  if bash "$tree/scripts/ploi/deploy.sh"; then return; fi

  after="$(readlink -f "$root/current" 2>/dev/null || true)"

  # It built, but the hotel didn't come up on it: the one before may still.
  if [ -n "$before" ] && [ -d "$before" ] && [ "$before" != "$after" ]; then
    log "Putting $(basename "$before") back"
    ln -sfn "$before" "$root/current.tmp"
    mv -Tf "$root/current.tmp" "$root/current"
    pkill -TERM -u "$(id -u)" -f "Turbo\.Main\.dll" || true
  fi

  return 1
}

deploy_panel() {
  bash "$1/scripts/ploi/deploy.sh"
  publish panel "$1"
}

deploy_site() {
  bash "$1/scripts/ploi/deploy.sh"
  publish site "$1"
}

# The hotel is told what its client is built from and where it goes, unless the panel has that already,
# and builds and publishes what is newest within a minute or so, with its imager where that is installed.
ask_for_client() {
  local auto="$1" only="$2" state="$TURBO_DIR/state" folder="$TURBO_DIR/www/client/current" pushes=false imager=false said

  if [ "$only" = pull ]; then
    log "The hotel pulls the client itself when it builds it. To have that done: sudo turbo deploy client"
    return
  fi
  # Each push is the hotel's own to deploy. Only a client that an earlier version of this script built is
  # handed to it, once, when its server can take it.
  [ "$auto" = no ] || { [ -f "$state/client.live" ] && [ ! -f "$state/server.failed" ]; } || return 0
  rm -f "$state/client.live" "$state/client.failed"

  log "Asking the hotel for its client"
  ensure_tools
  # There may be a link there, to a build from before.
  mkdir -p "$folder"
  if has client "$AUTO"; then pushes=true; fi
  # Once: whether it is built with the client is the panel's from then on.
  if has imager "$PARTS" && [ ! -f "$state/imager.given" ]; then imager=true; fi
  jq --null-input --arg repository "$CLIENT_REPO" --arg branch "$CLIENT_BRANCH" --arg folder "$folder" \
    --argjson deployOnPush "$pushes" --argjson imager "$imager" '$ARGS.named' >"$state/client.json"

  if ! said="$(bash "$TURBO_DIR/server/scripts/ploi/setup.sh" --data none --no-owner --client "$state/client.json" 2>&1)"; then
    printf '%s\n' "$said" >&2
    fail "The hotel was not asked for its client."
  fi
  rm -f "$state/client.json"
  # A server from before this has no such option.
  grep "^The running server builds the client" <<<"$said" || fail "This server can't build its client yet. Update it first: sudo turbo deploy server"

  if [ "$imager" = true ]; then
    touch "$state/imager.given"
    rm -f "$state/imager.live" "$state/imager.failed"
    # One that these scripts built, started again as what the hotel can hand another to (imager-start.sh).
    pkill -TERM -u "$(id -u)" -f "$TURBO_DIR/imager/packages/nitro-imager/dist/main.js" || true
  fi
}

# Copies a built site to where the web server has it, under a name of its own, then points
# `current` there: whoever is loading it meanwhile gets the old one or the new one, never half.
publish() {
  local part="$1" dist="$2/dist" to="$TURBO_DIR/www/$1" name old

  [ -f "$dist/index.html" ] || fail "The build left no page in $dist."

  name="$(date +%Y%m%d%H%M%S)-$(git -C "$2" rev-parse --short HEAD)"
  mkdir -p "$to"
  cp -a "$dist" "$to/$name"
  chmod -R a+rX "$to/$name"
  ln -sfn "$name" "$to/current.tmp"
  mv -Tf "$to/current.tmp" "$to/current"

  find "$to" -mindepth 1 -maxdepth 1 -type d -printf '%f\n' | sort -r | tail -n "+$((KEEP_BUILDS + 1))" \
    | while read -r old; do rm -rf "${to:?}/$old"; done

  log "The $part is live: $name"
}

# --- A round.

# Brings a part's folder to its repository's newest commit. Never over changes made in it.
update() {
  local part="$1" tree="$2" branch="$3"

  git -C "$tree" merge --quiet --ff-only "origin/$branch" || fail \
    "$tree can't follow its repository: it has changes or commits of its own, or the repository's history was rewritten. Look with: git -C $tree status"
}

# Brings a part's folder to what is newest, and says what that brought.
pull_part() {
  local part="$1" tree="$TURBO_DIR/$1" branch before

  branch="$(setting "$part" BRANCH)" before="$(git -C "$tree" rev-parse HEAD)"
  timeout 300 git -C "$tree" fetch --quiet origin "+refs/heads/$branch:refs/remotes/origin/$branch" \
    || fail "Can't reach the $part's repository ($(setting "$part" REPO))."
  update "$part" "$tree" "$branch"

  if [ "$before" = "$(git -C "$tree" rev-parse HEAD)" ]; then
    log "The $part has nothing new: $(git -C "$tree" log -1 --format='%h %s')"
  else
    log "The $part has something new. To put it live: sudo turbo build $part"
    git -C "$tree" --no-pager log --max-count 20 --format='    %h %s' "$before..HEAD"
  fi
}

# deploy_part PART yes|no [build]: by itself or because somebody asked; and only what its folder has.
deploy_part() {
  local part="$1" auto="$2" only="${3:-}" tree="$TURBO_DIR/$1" state="$TURBO_DIR/state/$1" branch newest

  branch="$(setting "$part" BRANCH)"

  if [ "$only" != build ] && ! timeout 300 git -C "$tree" fetch --quiet origin "+refs/heads/$branch:refs/remotes/origin/$branch"; then
    # A repository that can't be reached is not a build that fails: the next round asks again.
    [ "$auto" = no ] || { log "Can't reach the $part's repository now."; return 0; }
    fail "Can't reach the $part's repository ($(setting "$part" REPO))."
  fi

  newest="$(git -C "$tree" rev-parse "$([ "$only" = build ] && echo HEAD || echo "origin/$branch")")"

  if [ "$auto" = yes ]; then
    [ "$newest" != "$(cat "$state.live" 2>/dev/null || true)" ] || return 0
    [ "$newest" != "$(cat "$state.failed" 2>/dev/null || true)" ] || return 0
  fi

  log "Deploying the $part ($(git -C "$tree" log -1 --format='%h %s' "$newest"))"

  # Counted as failed until it is live, however it ends. In a shell of its own, so that a part's
  # `cd` and `exit` are its own too, and without the lock, which a build's leftovers would hold.
  printf '%s\n' "$newest" >"$state.failed"
  printf '%s\n' "$part" >"$TURBO_DIR/state/deploying"
  # Not `if ! ( ... )`: that would switch `set -e` off inside it.
  set +e
  (
    set -e
    [ "$only" = build ] || update "$part" "$tree" "$branch"
    ensure_tools
    "deploy_$part" "$tree"
  ) 9>&-
  local ended=$?
  set -e

  [ "$ended" -eq 0 ] || fail "The $part was not deployed. What was live still is, where it could be kept."

  mv -f "$state.failed" "$state.live"
}

main() {
  local auto=no only="" wanted="" part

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

  while [ $# -gt 0 ]; do
    case "$1" in
      --auto) auto=yes ;;
      --pull) only=pull ;;
      --build) only=build ;;
      --tools) ensure_tools; return ;;
      *)
        has "$1" "$PARTS" || fail "There is no part $1 here. Installed: $PARTS"
        wanted="$wanted $1"
        ;;
    esac
    shift
  done

  if [ "$auto" = yes ]; then wanted="$AUTO"; fi
  [ -n "$wanted" ] || wanted="$PARTS"
  # It comes with the client.
  if has imager "$wanted"; then wanted="$wanted client"; fi

  mkdir -p "$TURBO_DIR/state"
  exec 9>"$TURBO_DIR/state/deploy.lock"

  if ! flock --nonblock 9; then
    [ "$auto" = no ] || return 0
    log "Another deploy is running. Waiting for it."
    flock 9
  fi

  for part in $ALL_PARTS; do
    if ! has "$part" "$wanted" || ! has "$part" "$PARTS"; then continue; fi
    if [ "$part" = client ]; then
      ask_for_client "$auto" "$only"
    elif [ "$only" = pull ]; then
      pull_part "$part"
    else
      deploy_part "$part" "$auto" "$only"
    fi
  done
}

# The whole file is read before any of it runs: a deploy of the server replaces it.
main "$@"
