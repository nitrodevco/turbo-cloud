#!/usr/bin/env bash
# Installs a hotel on an Ubuntu or Debian server (scripts/linux/README.md):
#
#   curl -fsSL https://get.nitrodev.co/install.sh | sudo bash
#
# This only fetches the rest, into a folder of root's own, and starts it: setup.sh asks everything
# about the hotel and installs it. Safe to run again, which also brings those scripts up to date.
set -euo pipefail

REPO=https://github.com/nitrodevco/turbo-cloud.git
# The newest version that passed every check. A repository without it, such as a fork, has its newest in main.
BRANCH=stable
CONF=/etc/turbo/turbo.conf
# What root runs comes from the repository by root's own hand: in the hotel's folder, whoever got to
# be the hotel's user could have changed it.
OWN=/usr/local/lib/turbo

usage() {
  cat <<'HELP'
install.sh [options]

  --answers FILE       ask nothing, and take the answers from this file (scripts/linux/answers.example)
  --repo PART=URL      take a part from another repository, such as your own fork
  --branch PART=NAME   take a part from another branch than stable, for the server, or main
  --dir FOLDER         where to install the hotel, /srv/turbo by default; only the first time

Parts: server panel site client (which the imager comes with)
HELP
}

fail() { printf '\nERROR: %s\n' "$*" >&2; exit 1; }

main() {
  local given=("$@") missing="" package fetched said answered=0

  if [ -r "$CONF" ]; then
    # shellcheck disable=SC1090
    REPO="$(. "$CONF" && printf '%s' "${SERVER_REPO:-$REPO}")" BRANCH="$(. "$CONF" && printf '%s' "${SERVER_BRANCH:-$BRANCH}")"
    # From before hotels followed `stable`, when turbo.conf had AUTO too: its main was nobody's choice (setup.sh).
    if [ ! -f /etc/systemd/system/turbo-deploy.path ] && grep -q '^AUTO=' "$CONF" \
      && [ "$REPO $BRANCH" = "https://github.com/nitrodevco/turbo-cloud.git main" ]; then BRANCH=stable; fi
  fi

  while [ $# -gt 0 ]; do
    case "$1" in
      -h | --help) usage; return ;;
      --repo) case "${2:-}" in server=?*) REPO="${2#server=}" ;; esac; shift ;;
      --branch) case "${2:-}" in server=?*) BRANCH="${2#server=}" ;; esac; shift ;;
      --answers | --dir) shift ;;
      *) usage >&2; fail "There is no option $1." ;;
    esac
    shift || fail "The last option has no value. See --help."
  done

  [ "$(id -u)" -eq 0 ] || fail "This needs root. Run it with sudo."
  command -v apt-get >/dev/null || fail "This only works on Ubuntu and Debian. For another system, follow docs/deployment.md."
  [ -d /run/systemd/system ] || fail "This needs systemd, which keeps the hotel running."
  case "$(uname -m)" in x86_64 | aarch64) ;; *) fail "There is no .NET for this processor ($(uname -m))." ;; esac

  for package in ca-certificates curl git; do
    [ "$(dpkg-query --show --showformat='${Status}' "$package" 2>/dev/null)" = "install ok installed" ] \
      || missing="$missing $package"
  done
  if [ -n "$missing" ]; then
    echo "Installing$missing"
    export DEBIAN_FRONTEND=noninteractive
    # shellcheck disable=SC2086
    said="$({ apt-get update -qq && apt-get install -y -qq --no-install-recommends $missing; } </dev/null 2>&1)" \
      || fail "Could not install$missing. $said"
  fi

  echo "Downloading the installer"
  fetched="$(mktemp -d)"
  # shellcheck disable=SC2064
  trap "rm -rf '$fetched'" EXIT
  if [ "$BRANCH" = stable ]; then
    git ls-remote --exit-code --heads "$REPO" refs/heads/stable </dev/null >/dev/null 2>&1 || answered=$?
    [ "$answered" -ne 2 ] || BRANCH=main
  fi
  said="$({
    git clone --quiet --depth 1 --filter=blob:none --sparse --branch "$BRANCH" "$REPO" "$fetched/server" \
      && git -C "$fetched/server" sparse-checkout set scripts/linux
  } </dev/null 2>&1)" || fail "Root can't read $REPO. If it is private, root needs a key for it as well. $said"
  [ -f "$fetched/server/scripts/linux/setup.sh" ] || fail "$REPO ($BRANCH) has no scripts/linux/setup.sh."

  rm -rf "$OWN"
  cp -R "$fetched/server/scripts/linux" "$OWN"
  chown -R root:root "$OWN"
  chmod -R u=rwX,go=rX "$OWN"
  ln -sf "$OWN/turbo" /usr/local/bin/turbo
  chmod 755 "$OWN/turbo"
  rm -rf "$fetched"

  exec bash "$OWN/setup.sh" "${given[@]}"
}

# The whole script is read before any of it runs: it may come through a pipe.
main "$@"
