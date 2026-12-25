#!/usr/bin/env bash
# Sets up a new hotel, once, after the first deploy: fills in what it starts with and makes its owner.
# Run it by hand, as the user the daemon runs as:
#
#   bash /home/ploi/<site>/scripts/ploi/setup.sh
#
# Takes the options of `Turbo.Main setup` (docs/installation.md), such as --owner <name>. Runs the
# release .deploy/current points at, with the .env settings applied.
set -euo pipefail

# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

turbo_load_env
turbo_find_dotnet
turbo_export_app_env

current="$TURBO_DEPLOY_ROOT/current"
[ -f "$current/Turbo.Main.dll" ] || turbo_fail "No release at $current. Run a deploy first."

# The host's content root is the working directory, where the release's appsettings live.
cd "$(readlink -f "$current")"

exec "$TURBO_DOTNET" Turbo.Main.dll setup "$@"
