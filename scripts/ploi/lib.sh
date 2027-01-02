# Shared by deploy.sh and start.sh. Sourced, not run.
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
  printf 'ERROR: %s\n' "$*" >&2
  exit 1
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
      export DOTNET_ROOT="$(dirname "$candidate")"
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
