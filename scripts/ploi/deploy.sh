#!/usr/bin/env bash
# Ploi deploy script for Turbo. Call it from the site's deploy script after the git pull:
#
#   cd {SITE_DIRECTORY}
#   git pull origin {BRANCH}
#   bash scripts/ploi/deploy.sh
#
# It builds a new release beside the running one, sees that the installed plugins load on it and that it
# deletes no data, warns players with the restart countdown and waits for the hotel to close. Then it
# backs up the database, migrates it, points .deploy/current at the release and waits for the daemon
# (scripts/ploi/start.sh) to start it. A release that doesn't come up is taken back, with the database and
# the artwork as they were.
#
#   --now       restart without the countdown
#   --anyway    go on when the new version would not load a plugin that is installed, or would delete data
#
# scripts/linux/deploy.sh, which builds the panel and the site in between, uses these too. It may be from
# another version than this file is, so they stay as they are:
#
#   --build                only build the release
#   --live                 only put the one built last live
#   --with LINK=TARGET     with --live: a link to switch together with .deploy/current, or back
#   --auto                 nobody asked for it: leave a hotel that is in maintenance alone
#
# It ends with 0 when the release is live, 1 when it failed and what was live still is, 3 when it needs
# --anyway, and 4 when the restart was called off.
set -euo pipefail

# shellcheck source=lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

NOW=no ANYWAY=no WHO=asked
# LINK=TARGET each.
LINKS=()
# Why it needs --anyway, and what the release's migrations need then.
WAITS="" ALLOW=()

# What the admin panel shows of an update (Turbo.Primitives/Updates/Enums/HotelUpdateStep.cs).
step() {
  mkdir -p "$TURBO_UPDATES_PATH"
  printf '%s\n' "$1" >"$TURBO_UPDATES_PATH/step"
}

live_release() { readlink -f "$TURBO_DEPLOY_ROOT/current" 2>/dev/null || true; }

build() {
  local version name release

  version="$("$TURBO_DOTNET" --version | tr -d '\r')"
  case "$version" in
    11.*) turbo_log "Using .NET SDK $version" ;;
    *) turbo_fail ".NET SDK 11.x is required, found '$version'." ;;
  esac

  step building
  name="$(date +%Y%m%d%H%M%S)-$(git rev-parse --short HEAD 2>/dev/null || echo manual)"
  release="$TURBO_DEPLOY_ROOT/releases/$name"

  turbo_log "Publishing release $name"
  if ! "$TURBO_DOTNET" publish Turbo.Main/Turbo.Main.csproj \
    --configuration Release \
    --output "$release" \
    --nologo; then
    rm -rf "$release"
    turbo_fail "The server could not be built."
  fi

  printf '%s\n' "$name" >"$TURBO_DEPLOY_ROOT/built"
  drop_old "$TURBO_DEPLOY_ROOT/releases" "${TURBO_KEEP_RELEASES:-5}" "$(basename "$(live_release)")"
}

# drop_old FOLDER KEEP [NAME]: all but the newest, whose names begin with their time, and the one named.
drop_old() {
  local old

  find "$1" -mindepth 1 -maxdepth 1 -printf '%f\n' | sort -r | tail -n "+$(($2 + 1))" \
    | while read -r old; do
        [ "$old" = "${3:-}" ] || rm -rf "${1:?}/$old"
      done
}

# The plugins the new version would not load, without those the live one doesn't either: a line each.
check_plugins() {
  local old="$1" release="$2" code=0 refused

  turbo_log "Checking the installed plugins against the new version"
  turbo_run "$release" check-plugins --known "$old/plugins.refused" --out "$release/plugins.refused" || code=$?

  case "$code" in
    0) return ;;
    2) ;;
    *) turbo_fail "The plugins could not be checked against the new version." ;;
  esac

  refused="$(
    awk -F '\t' 'FILENAME == ARGV[1] { known[tolower($1)] = 1; next }
      !(tolower($1) in known) { printf "%s%s (%s)", (n++ ? "; " : ""), $1, $2 }' \
      "$([ -f "$old/plugins.refused" ] && echo "$old/plugins.refused" || echo /dev/null)" "$release/plugins.refused"
  )"
  WAITS="It would not load: $refused. "
}

# Before the hotel closes for it, rather than after: a database it can't migrate, and data that it would delete.
check_database() {
  local release="$1" code=0

  turbo_log "Checking the database against the new version"
  turbo_run "$release" migrate --status || code=$?

  case "$code" in
    0 | 2) ;;
    3)
      WAITS="${WAITS}It deletes data that it has no use for any more: the log says which. "
      ALLOW=(--allow-destructive)
      ;;
    *) turbo_fail "The database can't be migrated to the new version." ;;
  esac
}

live() {
  local name release old backup="" pid link up=0

  name="$(cat "$TURBO_DEPLOY_ROOT/built" 2>/dev/null || true)"
  release="$TURBO_DEPLOY_ROOT/releases/$name"
  [ -n "$name" ] && [ -f "$release/Turbo.Main.dll" ] || turbo_fail "No release is built. Build one first: bash scripts/ploi/deploy.sh --build"

  # They may have changed since it was built.
  [ ! -f appsettings.Production.json ] || cp -p appsettings.Production.json "$release/"

  old="$(live_release)"
  LINKS+=("$TURBO_DEPLOY_ROOT/current=$release")

  # A hotel's first release has nothing to go back to.
  if [ -n "$old" ] && [ -d "$old" ]; then
    step checking
    (umask 077 && mkdir -p "$TURBO_DEPLOY_ROOT/backups")
    backup="$TURBO_DEPLOY_ROOT/backups/$(date +%Y%m%d%H%M%S)-before-$name.sql.gz"
    turbo_run "$release" backup "$backup" --check || turbo_fail "The database can't be backed up, so the update doesn't begin."
    check_plugins "$old" "$release"
    check_database "$release"
    if [ -n "$WAITS" ] && [ "$ANYWAY" = no ]; then
      turbo_end 3 "The new version needs your yes. ${WAITS}To go on: --anyway, or Update anyway in the admin panel."
    fi
  fi

  turbo_lock
  pid="$(turbo_running_pid || true)"
  if [ -n "$pid" ]; then
    step counting
    turbo_stop "$pid" update "$WHO" "$NOW"
  fi

  # From here on the hotel is closed, and it has to end one way or the other.
  trap '' INT TERM HUP
  rm -f "$TURBO_PID_FILE"

  if [ -n "$backup" ]; then
    step backingUp
    turbo_log "Backing up the database"
    drop_old "$TURBO_DEPLOY_ROOT/backups" "$((${TURBO_KEEP_BACKUPS:-3} - 1))"
    turbo_run "$release" backup "$backup" || went_wrong "$pid" "The database could not be backed up."
    keep_assets "$backup"
    note_undo "$backup" "$release"
  fi

  # The release migrates its own database: the same lock, the same refusals (a database from a
  # newer version, a migration that would delete data) and the same report as when the server
  # starts itself.
  step migrating
  turbo_log "Applying database migrations"
  turbo_run "$release" migrate "${ALLOW[@]}" || went_wrong "$pid" "The database could not be migrated."

  turbo_log "Activating release $name"
  for link in "${LINKS[@]}"; do turbo_point "${link%%=*}" "${link#*=}"; done
  [ -z "$backup" ] || mv -f "$(turbo_undo_note)" "$(turbo_undo_note).done"
  turbo_unlock

  if [ -z "$pid" ]; then
    turbo_log "Turbo was not running, so there is nothing to restart."
    return
  fi

  step starting
  turbo_wait_up || up=$?

  case "$up" in
    0)
      rm -f "$(turbo_undo_note).done"
      turbo_log "Release $name is live"
      ;;
    2) turbo_fail "Release $name is in place, but nothing started Turbo again within a minute. Is its daemon on?" ;;
    *)
      # The daemon may be at it right now.
      turbo_lock
      pid="$(turbo_running_pid || true)"
      if [ -n "$pid" ]; then
        kill -TERM "$pid" 2>/dev/null || true
        turbo_gone "$pid" "${TURBO_STOP_TIMEOUT:-60}" || kill -KILL "$pid" 2>/dev/null || true
      fi
      rm -f "$TURBO_PID_FILE"
      [ -z "$backup" ] || mv -f "$(turbo_undo_note).done" "$(turbo_undo_note)"
      went_wrong yes "The hotel did not come up on the new version."
      ;;
  esac
}

# The artwork goes with the backup, and is kept as long. An update doesn't fail for it: a disk may have no hard links.
keep_assets() {
  mkdir -p "$TURBO_ASSETS_PATH/.before-updates"
  drop_old "$TURBO_ASSETS_PATH/.before-updates" "$((${TURBO_KEEP_BACKUPS:-3} - 1))"
  turbo_keep_assets "$1" \
    || turbo_log "The artwork can't be kept as it is now. If this version fails, pictures that it moved stay where it put them."
}

# What turbo_undo goes by. The links are switched together, so they go back together.
note_undo() {
  local link target

  {
    printf 'backup %s\nwith %s\n' "$1" "$2"
    for link in "${LINKS[@]}"; do
      target="$(readlink "${link%%=*}" || true)"
      [ -z "$target" ] || printf 'link %s %s\n' "${link%%=*}" "$target"
    done
  } >"$(turbo_undo_note).new"
  mv -f "$(turbo_undo_note).new" "$(turbo_undo_note)"
}

# went_wrong RUNS WHY: puts back what was live, and starts it if the hotel ran.
went_wrong() {
  turbo_log "$2"
  step restoring
  turbo_undo
  turbo_unlock

  [ -n "$1" ] || turbo_fail "$2"
  turbo_wait_up || turbo_fail "$2 The version before it is back in place, but doesn't come up either. See its log: the daemon's on Ploi, or: sudo turbo logs"
  turbo_fail "$2 The version before it is live again, with the database as it was."
}

main() {
  local only=""

  while [ $# -gt 0 ]; do
    case "$1" in
      --build) only=build ;;
      --live) only=live ;;
      --with) shift; LINKS+=("${1:?}") ;;
      --now) NOW=yes ;;
      --anyway) ANYWAY=yes ;;
      --auto) WHO=auto ;;
      *) turbo_fail "There is no option $1. See the top of scripts/ploi/deploy.sh." ;;
    esac
    shift
  done

  turbo_load_env
  turbo_find_dotnet
  turbo_export_app_env
  cd "$TURBO_SITE_DIR"

  if [ -z "$(turbo_connection_string)" ] && ! grep -qs '"ConnectionString"' appsettings.Production.json; then
    turbo_fail "Set TURBO_DB_DATABASE (and the other TURBO_DB_* settings) or TURBO_DB_CONNECTION_STRING in .env."
  fi

  mkdir -p "$TURBO_DEPLOY_ROOT/releases" "$TURBO_PLUGIN_PATH"
  turbo_adopt_assets
  turbo_adopt_camera

  [ "$only" = live ] || build
  [ "$only" = build ] || live
}

# The whole file is read before any of it runs: a git pull may replace it.
main "$@"
