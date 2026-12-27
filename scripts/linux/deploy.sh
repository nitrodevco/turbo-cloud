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
# A part goes live once it has built whole. One that fails leaves what is live as it is, ends the
# round, as the parts after it may need it, and is not tried again by itself until its repository
# has something newer.
set -euo pipefail

CONF="${TURBO_CONF:-/etc/turbo/turbo.conf}"
# In this order: the panel, the site and the client may need what the new server answers.
ALL_PARTS="server panel site client imager"
NODE_MAJOR=24
KEEP_BUILDS=3

log() { printf '==> %s\n' "$*"; }
fail() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
has() { case " $2 " in *" $1 "*) return 0 ;; *) return 1 ;; esac; }

# A line of an .env file, such as the client's.
env_line() { sed -n "s/^$2=//p" "$1" 2>/dev/null | tail -n 1 | tr -d "\"'\r"; }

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

# Built with the packet ids the hotel wants its next client to speak, which the build asks it for as
# the client's .env says, and told of once players load it: the hotel then speaks them.
deploy_client() {
  cd "$1"
  corepack yarn workspaces focus @nitrodevco/nitro-react
  corepack yarn workspace @nitrodevco/nitro-react build
  node "$TURBO_DIR/server/scripts/linux/client-page.mjs" "$1/packages/nitro-react/dist/index.html"
  publish client "$1" "$1/packages/nitro-react/dist"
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

# Copies a built site to where the web server has it, under a name of its own, then points
# `current` there: whoever is loading it meanwhile gets the old one or the new one, never half.
publish() {
  local part="$1" dist="${3:-$2/dist}" to="$TURBO_DIR/www/$1" name old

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
  local part="$1" auto="$2" only="${3:-}" tree="$TURBO_DIR/$1" state="$TURBO_DIR/state/$1" branch newest build revision=""

  branch="$(setting "$part" BRANCH)"

  if [ "$only" != build ] && ! timeout 300 git -C "$tree" fetch --quiet origin "+refs/heads/$branch:refs/remotes/origin/$branch"; then
    # A repository that can't be reached is not a build that fails: the next round asks again.
    [ "$auto" = no ] || { log "Can't reach the $part's repository now."; return 0; }
    fail "Can't reach the $part's repository ($(setting "$part" REPO))."
  fi

  newest="$(git -C "$tree" rev-parse "$([ "$only" = build ] && echo HEAD || echo "origin/$branch")")" build="$newest"

  # The same client is another build once the hotel has other packet ids for it: they were shuffled in
  # the panel, or the server's update brought some.
  if [ "$part" = client ]; then
    if ! revision="$(packet_revision "$tree")"; then
      [ "$auto" = no ] || return 0
      fail "The client was not deployed."
    fi
    build="$newest${revision:+ $revision}"
  fi

  if [ "$auto" = yes ]; then
    if [ "$build" = "$(cat "$state.live" 2>/dev/null || true)" ]; then
      # A hotel that was restarted while it counted down to these ids still waits for a client with
      # them. One that speaks them already does nothing.
      [ -z "$revision" ] || (cd "$tree" && corepack yarn packets:activate >/dev/null) \
        || log "The hotel could not be told that its client has the packet ids $revision."
      return 0
    fi
    [ "$build" != "$(cat "$state.failed" 2>/dev/null || true)" ] || return 0
  fi

  log "Deploying the $part ($(git -C "$tree" log -1 --format='%h %s' "$newest"))"

  # Counted as failed until it is live, however it ends. In a shell of its own, so that a part's
  # `cd` and `exit` are its own too, and without the lock, which a build's leftovers would hold.
  printf '%s\n' "$build" >"$state.failed"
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

  mkdir -p "$TURBO_DIR/state"
  exec 9>"$TURBO_DIR/state/deploy.lock"

  if ! flock --nonblock 9; then
    [ "$auto" = no ] || return 0
    log "Another deploy is running. Waiting for it."
    flock 9
  fi

  for part in $ALL_PARTS; do
    if ! has "$part" "$wanted" || ! has "$part" "$PARTS"; then continue; fi
    if [ "$only" = pull ]; then pull_part "$part"; else deploy_part "$part" "$auto" "$only"; fi
  done
}

# The whole file is read before any of it runs: a deploy of the server replaces it.
main "$@"
