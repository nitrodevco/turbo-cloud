# shellcheck shell=bash
# Shared by deploy.sh, restart.sh, start.sh and setup.sh. Sourced, not run.
#
# Loads the site's .env (the file Ploi's "Environment" tab edits) and turns its TURBO_* settings
# into the configuration keys the emulator reads. Program.cs adds environment variables with the
# "TURBO__" prefix, which is stripped, so TURBO__Turbo__Database__ConnectionString sets
# Turbo:Database:ConnectionString. Only settings present in .env are exported; anything left out
# falls back to appsettings.json / appsettings.Production.json. A hotel scripts/linux set up has no
# .env: all of its settings are in the latter.

TURBO_SITE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

turbo_log() {
  printf '==> %s\n' "$*"
}

turbo_fail() {
  turbo_end 1 "$*"
}

# turbo_end CODE WHY: scripts/linux/deploy.sh, which runs deploy.sh, keeps why in TURBO_WHY.
turbo_end() {
  printf 'ERROR: %s\n' "$2" >&2
  [ -z "${TURBO_WHY:-}" ] || printf '%s\n' "$2" >"$TURBO_WHY"
  exit "$1"
}

turbo_load_env() {
  local env_file="${TURBO_ENV_FILE:-$TURBO_SITE_DIR/.env}"

  if [ -f "$env_file" ]; then
    set -a
    # shellcheck disable=SC1090
    . "$env_file"
    set +a
  elif [ ! -f "$TURBO_SITE_DIR/appsettings.Production.json" ]; then
    turbo_fail "Missing $env_file. Copy scripts/ploi/turbo.env.example into the site's Environment tab in Ploi and fill it in, or have the settings in appsettings.Production.json."
  fi

  TURBO_DEPLOY_ROOT="${TURBO_DEPLOY_ROOT:-$TURBO_SITE_DIR/.deploy}"
  TURBO_PID_FILE="$TURBO_DEPLOY_ROOT/turbo.pid"
  TURBO_PLUGIN_PATH="${TURBO_PLUGIN_PATH:-$TURBO_DEPLOY_ROOT/shared/plugins}"
  TURBO_PACKS_PATH="${TURBO_PACKS_PATH:-$TURBO_DEPLOY_ROOT/shared/packs}"
  TURBO_ASSETS_PATH="${TURBO_ASSETS_PATH:-$TURBO_DEPLOY_ROOT/shared/assets}"
  TURBO_CAMERA_PATH="${TURBO_CAMERA_PATH:-$TURBO_DEPLOY_ROOT/shared/camera}"
  TURBO_CLIENT_RELEASES_PATH="${TURBO_CLIENT_RELEASES_PATH:-$TURBO_DEPLOY_ROOT/shared/client-releases}"
  # What the server and these scripts leave each other (Turbo.Operations/Updates).
  TURBO_UPDATES_PATH="$TURBO_DEPLOY_ROOT/updates"
}

# Moves the asset bundles a release kept in its own folder (before TURBO_ASSETS_PATH existed)
# into the shared one, once: from the kept release holding the most of them, moved rather than
# copied so a hotel's tens of thousands of bundles are not doubled on disk.
turbo_adopt_assets() {
  local release best="" best_count=0 count

  if [ -d "$TURBO_ASSETS_PATH/bundled" ]; then
    return
  fi

  for release in "$TURBO_DEPLOY_ROOT"/releases/*/; do
    [ -d "${release}assets/bundled" ] || continue
    count="$(find "${release}assets/bundled" -type f -name '*.nitro' | wc -l)"

    if [ "$count" -gt "$best_count" ]; then
      best="${release}assets"
      best_count="$count"
    fi
  done

  if [ -n "$best" ]; then
    turbo_log "Moving $best_count asset bundles from $best to $TURBO_ASSETS_PATH"
    mkdir -p "$(dirname "$TURBO_ASSETS_PATH")"
    rmdir "$TURBO_ASSETS_PATH" 2>/dev/null || true

    if [ -e "$TURBO_ASSETS_PATH" ]; then
      cp -a "$best/." "$TURBO_ASSETS_PATH/" && rm -rf "$best"
    else
      mv "$best" "$TURBO_ASSETS_PATH"
    fi
  fi

  mkdir -p "$TURBO_ASSETS_PATH"
}

# Gathers the camera's photos, room thumbnails and starter room pictures the releases kept in
# their own folders (before TURBO_CAMERA_PATH existed, each release had its own and a deploy
# started with none) into the shared one, once. Copied oldest release first, so a room's newest
# thumbnail is the one kept.
turbo_adopt_camera() {
  local release kind

  if [ -d "$TURBO_CAMERA_PATH/photos" ]; then
    return
  fi

  # Release folders are named by their time, and a glob is sorted: oldest first.
  for release in "$TURBO_DEPLOY_ROOT"/releases/*/; do
    for kind in photos thumbnails starter-rooms; do
      [ -d "${release}camera/$kind" ] || continue
      turbo_log "Copying the camera's $kind from $release"
      mkdir -p "$TURBO_CAMERA_PATH/$kind"
      cp -a "${release}camera/$kind/." "$TURBO_CAMERA_PATH/$kind/"
    done
  done

  mkdir -p "$TURBO_CAMERA_PATH/photos"
}

# Ploi runs deploy scripts and daemons with a minimal PATH, so a user-level install from
# dotnet-install.sh (~/.dotnet) is not on it.
turbo_find_dotnet() {
  local candidate

  for candidate in "${DOTNET_ROOT:-}/dotnet" "$HOME/.dotnet/dotnet" /usr/share/dotnet/dotnet /usr/lib/dotnet/dotnet /usr/bin/dotnet; do
    if [ -x "$candidate" ]; then
      TURBO_DOTNET="$candidate"
      DOTNET_ROOT="$(dirname "$candidate")"
      export DOTNET_ROOT
      export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"
      return
    fi
  done

  if command -v dotnet >/dev/null 2>&1; then
    TURBO_DOTNET="$(command -v dotnet)"
    return
  fi

  turbo_fail "dotnet was not found. Install the .NET 11 SDK on the server (see scripts/ploi/README.md)."
}

# The connection string from TURBO_DB_CONNECTION_STRING, or built from the TURBO_DB_* parts.
# The password is double-quoted (quotes inside doubled) so a ';' or '=' in it survives.
turbo_connection_string() {
  if [ -n "${TURBO_DB_CONNECTION_STRING:-}" ]; then
    printf '%s' "$TURBO_DB_CONNECTION_STRING"
    return
  fi

  if [ -z "${TURBO_DB_DATABASE:-}" ]; then
    return
  fi

  local password="${TURBO_DB_PASSWORD:-}"
  password="${password//\"/\"\"}"

  printf 'server=%s;port=%s;user=%s;password="%s";database=%s' \
    "${TURBO_DB_HOST:-127.0.0.1}" \
    "${TURBO_DB_PORT:-3306}" \
    "${TURBO_DB_USERNAME:-root}" \
    "$password" \
    "$TURBO_DB_DATABASE"
}

# Exports "<prefix><key>" when the named .env setting is present. The prefix defaults to TURBO__.
turbo_map() {
  local setting="$1"
  local key="$2"
  local prefix="${3-TURBO__}"

  if [ -n "${!setting+x}" ]; then
    export "$prefix$key=${!setting}"
  fi
}

turbo_export_app_env() {
  export DOTNET_ENVIRONMENT="${TURBO_ENVIRONMENT:-Production}"
  export DOTNET_CLI_TELEMETRY_OPTOUT=1

  local connection_string
  connection_string="$(turbo_connection_string)"

  if [ -n "$connection_string" ]; then
    export "TURBO__Turbo__Database__ConnectionString=$connection_string"
  fi

  turbo_map TURBO_DB_LOGGING Turbo__Database__LoggingEnabled
  turbo_map TURBO_DB_MIGRATE Turbo__Database__Migrate
  turbo_map TURBO_DB_ALLOW_DESTRUCTIVE_MIGRATIONS Turbo__Database__AllowDestructiveMigrations
  turbo_map TURBO_DB_MIGRATION_LOCK_SECONDS Turbo__Database__MigrationLockSeconds
  turbo_map TURBO_DB_SERVER_VERSION Turbo__Database__ServerVersion

  # SuperSocket builds its own host per server, which reads plain environment variables and
  # not the TURBO__ prefixed ones, so the listeners take the unprefixed key.
  turbo_map TURBO_WS_HOST serverOptions__WebSocketServer__listeners__0__ip ""
  turbo_map TURBO_WS_PORT serverOptions__WebSocketServer__listeners__0__port ""
  turbo_map TURBO_TCP_HOST serverOptions__TcpServer__listeners__0__ip ""
  turbo_map TURBO_TCP_PORT serverOptions__TcpServer__listeners__0__port ""
  turbo_map TURBO_TCP_ENABLED Turbo__Networking__TcpEnabled

  turbo_map TURBO_SILO_ADDRESS Turbo__Orleans__SiloAddress
  turbo_map TURBO_SILO_PORT Turbo__Orleans__SiloPort
  turbo_map TURBO_GATEWAY_PORT Turbo__Orleans__GatewayPort

  turbo_map TURBO_CRYPTO_ENABLED Turbo__Crypto__Enabled
  turbo_map TURBO_CRYPTO_ENCRYPTION Turbo__Crypto__EnableServerToClientEncryption

  turbo_map TURBO_BADGE_ASSET_URL Turbo__Achievements__BadgeAssetUrl

  turbo_map TURBO_WEBAPI_URL Turbo__WebApi__Url

  turbo_map TURBO_ADMIN_ENABLED Turbo__Admin__Enabled
  turbo_map TURBO_ADMIN_PANEL_URL Turbo__Admin__PanelUrl
  turbo_map TURBO_ADMIN_PASSKEY_RP_ID Turbo__Admin__PasskeyRpId
  turbo_map TURBO_ADMIN_CLIENT_LOGIN_URL Turbo__Admin__ClientLoginUrl
  turbo_map TURBO_ADMIN_CLIENT_PREVIEW_URL Turbo__Admin__ClientPreviewUrl
  turbo_map TURBO_ADMIN_IMAGER_URL Turbo__Admin__ImagerUrl

  turbo_map TURBO_WEB_ENABLED Turbo__Web__Enabled
  turbo_map TURBO_WEB_SITE_URL Turbo__Web__SiteUrl
  turbo_map TURBO_WEB_HOTEL_NAME Turbo__Web__HotelName
  turbo_map TURBO_WEB_CLIENT_URL Turbo__Web__ClientUrl
  turbo_map TURBO_WEB_AVATAR_IMAGE_URL Turbo__Web__AvatarImageUrl
  turbo_map TURBO_WEB_REGISTRATION_OPEN Turbo__Web__RegistrationOpen
  turbo_map TURBO_DISCORD_CLIENT_ID Turbo__Web__Discord__ClientId
  turbo_map TURBO_DISCORD_CLIENT_SECRET Turbo__Web__Discord__ClientSecret

  turbo_map TURBO_GAMEDATA_ENABLED Turbo__Gamedata__Enabled
  turbo_map TURBO_GAMEDATA_PUBLIC_URL Turbo__Gamedata__PublicUrl
  turbo_map TURBO_GAMEDATA_HABBO_DOMAIN Turbo__Gamedata__HabboDomain
  turbo_map TURBO_GAMEDATA_RELEASE_CHECK_MINUTES Turbo__Gamedata__ReleaseCheckMinutes

  turbo_map TURBO_UPDATE_COUNTDOWN_MINUTES Turbo__Updates__CountdownMinutes

  turbo_map TURBO_LOG_LEVEL Logging__LogLevel__Turbo

  # Plugins live outside the release folders so a deploy does not drop them.
  export "TURBO__Turbo__Plugin__PluginFolderPath=$TURBO_PLUGIN_PATH"
  export "TURBO__Turbo__Plugin__HotReloadEnabled=${TURBO_PLUGIN_HOT_RELOAD:-false}"

  # So do the files of the content packs staff installed: what waits in one is given from them.
  export "TURBO__Turbo__Packs__Directory=$TURBO_PACKS_PATH"

  # And the asset bundles: synced and uploaded ones are kept here, and published from here.
  export "TURBO__Turbo__Assets__Directory=$TURBO_ASSETS_PATH"

  # And what the camera made: photos players bought, room thumbnails, starter room pictures.
  export "TURBO__Turbo__Camera__StoragePath=$TURBO_CAMERA_PATH"
  export "TURBO__Turbo__Onboarding__PictureDirectory=$TURBO_CAMERA_PATH/starter-rooms"

  # And the client it publishes, with the code that is built from.
  export "TURBO__Turbo__ClientUpdate__Directory=$TURBO_CLIENT_RELEASES_PATH"

  # Where deploy.sh and restart.sh ask the server to warn players and stop.
  export "TURBO__Turbo__Updates__Directory=$TURBO_UPDATES_PATH"

  # Daemon output goes to a log file, where colour codes are noise.
  export "TURBO__Logging__Console__FormatterOptions__UseAnsiColor=${TURBO_LOG_COLOR:-false}"
}

# Pid of the running emulator, if the daemon started one that is still alive.
turbo_running_pid() {
  local pid

  [ -f "$TURBO_PID_FILE" ] || return 1
  pid="$(cat "$TURBO_PID_FILE")"
  [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null || return 1
  grep -q "Turbo.Main" "/proc/$pid/cmdline" 2>/dev/null || return 1

  printf '%s' "$pid"
}

turbo_port_open() {
  (exec 3<>"/dev/tcp/$1/$2") 2>/dev/null
}

# Holds back whatever else would start, stop or replace the server, until turbo_unlock or the end of the script.
# What is started meanwhile is not to have it: 8>&-.
turbo_lock() {
  exec 8>>"$TURBO_DEPLOY_ROOT/switch.lock"
  flock 8
}

turbo_unlock() {
  exec 8>&-
}

# turbo_run RELEASE ARG...: a command of that release, from its folder, whose appsettings it reads.
turbo_run() {
  (
    cd "$1" || exit
    shift
    exec "$TURBO_DOTNET" Turbo.Main.dll "$@"
  ) 8>&-
}

# turbo_point LINK TARGET: at once, so that whoever follows the link gets the old one or the new one.
turbo_point() {
  ln -sfn "$2" "$1.tmp"
  mv -Tf "$1.tmp" "$1"
}

# turbo_kept_assets BACKUP: where the artwork is kept as it was when that backup of the database was made. It is in
# the artwork's own folder, as hard links: they take hardly any room, and only work on one disk.
turbo_kept_assets() {
  printf '%s' "$TURBO_ASSETS_PATH/.before-updates/$(basename "$1" .sql.gz)"
}

# turbo_keep_assets BACKUP: a server may put its artwork in other folders as it starts (ImageLibraryMove), and the
# version before it doesn't look there. Replacing or deleting a file leaves the kept one alone; writing into one, as
# the media library does with its tags, doesn't.
turbo_keep_assets() {
  local kept

  kept="$(turbo_kept_assets "$1")"
  mkdir -p "$(dirname "$kept")" && rm -rf "${kept:?}.new" && mkdir "$kept.new" || return
  find "$TURBO_ASSETS_PATH/" -mindepth 1 -maxdepth 1 ! -name .before-updates -exec cp -al -t "$kept.new" {} + \
    && mv "$kept.new" "$kept" && return
  rm -rf "${kept:?}.new"
  return 1
}

# turbo_put_back_assets BACKUP: what is gone or another file now, and only then what came since, so that nothing is
# missing when this is cut off. Does nothing when none was kept.
turbo_put_back_assets() {
  local kept

  kept="$(turbo_kept_assets "$1")"
  [ -d "$kept" ] || return 0

  turbo_log "Putting back the artwork"
  cp -al --remove-destination "$kept/." "$TURBO_ASSETS_PATH/" || return
  LC_ALL=C comm -z -23 <(turbo_list_assets "$TURBO_ASSETS_PATH") <(turbo_list_assets "$kept") \
    | LC_ALL=C sort -rz | (cd "$TURBO_ASSETS_PATH" && xargs -0r rm -df --)
}

turbo_list_assets() {
  (cd "$1" && find . -mindepth 1 -path ./.before-updates -prune -o -print0) | LC_ALL=C sort -z
}

# A deploy notes here how to go back before it changes the database, and takes the note away when the new version
# is in place. Each line is a word, a space and the rest: `backup FILE` (the artwork kept with it goes back too),
# `with RELEASE` (which restores it) and `link LINK TARGET`.
turbo_undo_note() {
  printf '%s' "$TURBO_DEPLOY_ROOT/undo"
}

# Puts back what the note says, if there is one: deploy.sh does when the new version doesn't work, and start.sh
# when a deploy was cut off, by a power cut for instance. The note goes last, so that one that is cut off itself
# is done again.
turbo_undo() {
  local note word rest backup="" release=""

  note="$(turbo_undo_note)"
  [ -f "$note" ] || return 0

  turbo_log "Going back to the version before"
  while read -r word rest; do
    case "$word" in
      backup) backup="$rest" ;;
      with) release="$rest" ;;
    esac
  done <"$note"

  if [ -n "$backup" ]; then
    turbo_run "$release" restore "$backup" \
      || turbo_fail "The database could not be restored from $backup, and the hotel stays closed until it is. See docs/deployment.md, Going back."
    # The hotel can do without some of its pictures, so it isn't kept closed for them.
    turbo_put_back_assets "$backup" \
      || turbo_log "Not all artwork could be put back. As it was, it is in $(turbo_kept_assets "$backup")"
  fi

  while read -r word rest; do
    [ "$word" != link ] || turbo_point "${rest%% *}" "${rest#* }"
  done <"$note"

  rm -f "$note"
}

# turbo_stop PID update|restart auto|asked yes|no: stops the running server, for another to start. Players are
# warned with the hotel's restart countdown first, unless the last is yes. Called with the lock, which keeps the
# next one from starting. Ends the script with 4 when staff call it off or the hotel is closing already.
turbo_stop() {
  local pid="$1" what="$2" who="$3" now="$4" folder="$TURBO_UPDATES_PATH"
  local id said at told=0 since=$SECONDS until=0 timeout="${TURBO_STOP_TIMEOUT:-60}"

  if [ "$now" = no ]; then
    id="$(date +%s)-$$"
    mkdir -p "$folder"
    # Without it the server calls its countdown off.
    trap 'rm -f "$TURBO_UPDATES_PATH/restart"' EXIT
    turbo_ask_restart "$id $what $who"

    while kill -0 "$pid" 2>/dev/null; do
      said="$(cat "$folder/restart.answer" 2>/dev/null || true)"

      case "$said" in
        "$id counting "*)
          until="${said##* }"
          # Said again when staff move it, not when it only begins to close.
          at=$((until - told))
          if [ "${at#-}" -gt 2 ]; then
            told="$until"
            turbo_say_countdown "$((until - $(date +%s)))"
          fi
          [ "$(date +%s)" -le "$((until + timeout))" ] \
            || turbo_fail "Turbo (pid $pid) did not stop within ${timeout}s of its countdown."
          ;;
        "$id called-off")
          turbo_end 4 "The restart was called off."
          ;;
        "$id refused "*)
          turbo_end 4 "The hotel can't restart now: ${said#"$id refused "}."
          ;;
        *)
          # A server that was starting may have taken it for one left from before.
          [ -f "$folder/restart" ] || turbo_ask_restart "$id $what $who"
          if [ $((SECONDS - since)) -ge 20 ]; then
            turbo_log "The server doesn't answer, as one from before this version doesn't. Stopping it without a warning."
            now=yes
            break
          fi
          ;;
      esac
      sleep 1
    done

    rm -f "$folder/restart"
    trap - EXIT
  fi

  [ "$now" = yes ] || { turbo_log "Turbo has stopped"; return 0; }

  turbo_log "Stopping Turbo (pid $pid)"
  kill -TERM "$pid" 2>/dev/null || true
  turbo_gone "$pid" "$timeout" || turbo_fail "Turbo (pid $pid) did not stop within ${timeout}s."
}

turbo_ask_restart() {
  printf '%s\n' "$1" >"$TURBO_UPDATES_PATH/restart.new"
  mv -f "$TURBO_UPDATES_PATH/restart.new" "$TURBO_UPDATES_PATH/restart"
}

turbo_say_countdown() {
  if [ "$1" -le 5 ]; then
    turbo_log "The hotel stops now"
  else
    turbo_log "Players are warned. The hotel stops at $(date -d "+$1 seconds" +%H:%M:%S). To call it off: the admin panel, or :shutdown cancel"
  fi
}

# turbo_gone PID SECONDS
turbo_gone() {
  local i

  for ((i = 0; i < $2; i++)); do
    kill -0 "$1" 2>/dev/null || return 0
    sleep 1
  done
  ! kill -0 "$1" 2>/dev/null
}

# Waits for the daemon to bring the server back. Returns 0 once it listens, and still does a few seconds later; 1
# when it starts but doesn't get there; and 2 when nothing starts it. The pid file has to be gone first.
turbo_wait_up() {
  local host="${TURBO_WS_HOST:-127.0.0.1}" port="${TURBO_WS_PORT:-9001}" pid="" last="" tries=0 since=$SECONDS

  [ "$host" = "0.0.0.0" ] && host="127.0.0.1"
  turbo_log "Waiting for the daemon to bring Turbo back on $host:$port"

  while [ $((SECONDS - since)) -lt "${TURBO_START_TIMEOUT:-300}" ]; do
    last="$(cat "$TURBO_PID_FILE" 2>/dev/null || true)"

    if [ -n "$last" ] && [ "$last" != "$pid" ]; then
      pid="$last" tries=$((tries + 1))
      # It ended that often before it listened.
      [ "$tries" -le 3 ] || return 1
    fi

    if [ -z "$pid" ] && [ $((SECONDS - since)) -ge 60 ]; then return 2; fi

    if turbo_running_pid >/dev/null && turbo_port_open "$host" "$port"; then
      sleep 5
      if [ "$(turbo_running_pid || true)" = "$pid" ] && turbo_port_open "$host" "$port"; then
        turbo_log "Turbo is up (pid $pid)"
        return 0
      fi
    fi
    sleep 1
  done

  return 1
}
