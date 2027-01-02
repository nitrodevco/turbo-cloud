#!/usr/bin/env bash
# Updates a hotel that scripts/linux didn't install, such as one on Ploi: the server with the panel and the site, as
# one version. scripts/linux/deploy.sh does the work, and this tells it where things are, from the site's .env. Run it
# as the user the daemon of start.sh runs as.
#
#   update.sh            puts the newest version live, as the deploy script of the server's site in Ploi
#   update.sh --now      without warning players
#   update.sh --anyway   also when the new server would not load a plugin that is installed, or deletes data
#   update.sh --listen   a daemon: does what the panel's Updates page asks for, and looks for what is new every five
#                        minutes, which goes live by itself when the hotel is set to
#
# The panel and the site are built in .deploy/panel and .deploy/site, and nginx serves .deploy/www/panel/current and
# .deploy/www/site/current.
set -euo pipefail

# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

DEPLOY="$TURBO_SITE_DIR/scripts/linux/deploy.sh"
ROUND_SECONDS=300
RETRY_SECONDS=60

# What deploy.sh goes by, which a hotel of the installer's has in /etc/turbo/turbo.conf. Nothing else of .env: a build
# has no use for the hotel's passwords.
settings() {
  local parts="" part repo branch

  turbo_load_env
  mkdir -p "$TURBO_DEPLOY_ROOT/state"
  TURBO_DEPLOY_ROOT="$(cd "$TURBO_DEPLOY_ROOT" && pwd)"
  [ "${TURBO_ADMIN_ENABLED:-}" != true ] || parts="panel"
  [ "${TURBO_WEB_ENABLED:-}" != true ] || parts="$parts site"

  say TURBO_USER "$(id -un)"
  say TURBO_DIR "$TURBO_DEPLOY_ROOT"
  say SERVER_DIR "$TURBO_SITE_DIR"
  say DEPLOY_DIR "$TURBO_DEPLOY_ROOT"
  say PLUGIN_DIR "$TURBO_PLUGIN_PATH"
  # Held by the daemon.
  say LISTENER "$TURBO_DEPLOY_ROOT/state/listener.lock"
  say PARTS "server ${TURBO_UPDATE_PARTS-$parts}"

  # It is only shown, so without the key that Ploi may have put in it.
  say SERVER_REPO "$(git -C "$TURBO_SITE_DIR" remote get-url origin | sed -E 's#//[^/@]*@#//#')"
  say SERVER_BRANCH "${TURBO_UPDATE_BRANCH:-$(git -C "$TURBO_SITE_DIR" symbolic-ref --quiet --short HEAD || echo stable)}"
  for part in PANEL=turbo-admin SITE=turbo-web; do
    repo="TURBO_${part%%=*}_REPO" branch="TURBO_${part%%=*}_BRANCH"
    say "${part%%=*}_REPO" "${!repo:-$(git config --file "$TURBO_SITE_DIR/.gitmodules" "submodule.${part#*=}.url")}"
    say "${part%%=*}_BRANCH" "${!branch:-main}"
  done
}

say() { printf '%s=%q\n' "$1" "$2"; }

# Beside this script rather than in front of it, so that a daemon that is stopped does so at once: an update under way
# is left to end, with what it holds of its own (the lock in deploy.sh).
aside() {
  "$@" 7>&- &
  wait "$!"
}

# The panel is not to ask one that isn't there.
gone() {
  local status="$DEPLOY_DIR/updates/status.json"

  exec 7>&-
  [ -f "$status" ] || return 0
  if jq '.listens = false' "$status" >"$status.gone"; then mv -f "$status.gone" "$status"; else rm -f "${status:?}.gone"; fi
}

listen() {
  local request="$DEPLOY_DIR/updates/request.json" since until failed=no

  exec 7>>"$LISTENER"
  flock --nonblock 7 || turbo_fail "Another daemon like this one runs already, and the hotel needs one."
  trap gone EXIT
  trap 'exit 0' INT TERM HUP

  aside nice -n 10 bash "$DEPLOY" --auto || failed=yes

  # One that could not even be taken is not to be tried over and over.
  since=$SECONDS until=$((SECONDS + ROUND_SECONDS))
  [ "$failed" = no ] || [ ! -f "$request" ] || since=$((SECONDS + RETRY_SECONDS))
  while [ "$SECONDS" -lt "$until" ]; do
    if [ -f "$request" ] && [ "$SECONDS" -ge "$since" ]; then break; fi
    aside sleep 2
  done

  # As the file is now: an update may have brought another.
  exec bash "$TURBO_SITE_DIR/scripts/ploi/update.sh" --listen
}

main() {
  local listen=no option tool said code=0

  for option in "$@"; do
    case "$option" in
      --listen) listen=yes ;;
      --now | --anyway) ;;
      *) turbo_fail "There is no option $option. See the top of scripts/ploi/update.sh." ;;
    esac
  done

  for tool in git jq curl xz flock; do
    command -v "$tool" >/dev/null || turbo_fail "$tool is needed for this, and isn't installed. On Ubuntu: sudo apt install git jq curl xz-utils util-linux"
  done

  # nginx may run as another user.
  umask 022
  # Supervisor does not always set it (start.sh).
  HOME="$(getent passwd "$(id -un)" | cut -d: -f6)"
  export HOME

  # Not with ||, which would switch `set -e` off inside it.
  set +e
  said="$(set -e; settings)"
  code=$?
  set -e
  if [ "$code" -ne 0 ]; then
    # Supervisor gives up on a daemon that ends at once a few times.
    [ "$listen" = no ] || sleep "$RETRY_SECONDS"
    exit 1
  fi
  eval "$said"

  export TURBO_CONF="$TURBO_DIR/state/hotel.conf"
  # A repository's address may have a key in it.
  (umask 077 && printf '%s\n' "$said" >"$TURBO_CONF.new")
  mv -f "$TURBO_CONF.new" "$TURBO_CONF"

  if [ "$listen" = yes ]; then listen; fi
  exec bash "$DEPLOY" "$@"
}

# The whole file is read before any of it runs: an update may replace it.
main "$@"
