#!/usr/bin/env bash
# Restarts the running server with the countdown players are warned by, as the panel's Restart does:
#
#   bash scripts/ploi/restart.sh [--now]
#
# --now restarts it at once. Run it as the user the daemon runs as; `sudo turbo restart` does. Ctrl+C calls the
# countdown off.
set -euo pipefail

# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

main() {
  local now=no pid

  case "${1:-}" in
    "") ;;
    --now) now=yes ;;
    *) turbo_fail "There is no option $1. Use: restart.sh [--now]" ;;
  esac

  turbo_load_env

  exec 8>>"$TURBO_DEPLOY_ROOT/switch.lock"
  flock --nonblock 8 || turbo_fail "The server is being replaced or started right now. Try again in a moment."

  pid="$(turbo_running_pid)" || turbo_fail "Turbo is not running. Start its daemon."
  turbo_stop "$pid" restart asked "$now"
  rm -f "$TURBO_PID_FILE"
  turbo_unlock

  turbo_wait_up || turbo_fail "Turbo did not come back. Check its log: the daemon's on Ploi, or: sudo turbo logs."
}

main "$@"
