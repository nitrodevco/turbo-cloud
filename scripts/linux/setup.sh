#!/usr/bin/env bash
# Sets a hotel up on this server: install.sh starts it the first time, and `sudo turbo setup` any time
# after. It asks everything on the terminal, each with what is there already for a plain Enter, sees
# that the answers work, writes them down, builds what is missing and starts the hotel. At the end it
# hands out the link the hotel's owner makes their account on.
#
# It runs as root, from root's own copy of this folder. What is the hotel's is done as its own user.
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ORG=https://github.com/nitrodevco
CONF=/etc/turbo/turbo.conf
ANSWERS=/etc/turbo/answers
CADDYFILE=/etc/caddy/Caddyfile
LOG=/var/log/turbo-install.log
DIR=/srv/turbo
RUN_AS=turbo

# Everything asked for that is no secret: kept, so the next time it is proposed. The passwords are in
# the hotel's own settings, or its database.
ASKED="HOTEL_USER DB_WHERE DB_HOST DB_PORT DB_NAME DB_USER DB_MADE_USER AUTO_HOTEL CLIENT AUTO_CLIENT HOTEL_NAME HABBO
  DOMAIN SITE_URL PANEL_URL CLIENT_URL IMAGER_URL GAMEDATA_URL GAME_URL ASSETS ASSETS_URL ASSETS_HOST ASSETS_PORT
  ASSETS_USER ASSETS_FOLDER ASSETS_SELF_SIGNED DISCORD_ID DATA BOOT"

for part in ask bar tools database choices addresses certs caddy assets build; do
  # shellcheck source=/dev/null
  . "$HERE/setup/$part.sh"
done

as_turbo() {
  runuser -u "$RUN_AS" -- env -i HOME="$DIR/home" PATH=/usr/local/bin:/usr/bin:/bin LANG=C.UTF-8 \
    TERM="${TERM:-dumb}" GIT_TERMINAL_PROMPT=0 "$@" </dev/null 3>&-
}

repo_of() {
  case "$1" in
    server) say "$ORG/turbo-cloud.git" ;;
    panel) say "$ORG/turbo-admin.git" ;;
    site) say "$ORG/turbo-web.git" ;;
    client) say "$ORG/nitro-next.git" ;;
  esac
}

set_part() {
  local part="${2%%=*}" value="${2#*=}"

  has "$part" "server panel site client" && [ "$part" != "$2" ] && [ -n "$value" ] \
    || fail "Say $1 as PART=VALUE, with a part of: server panel site client (which the imager comes with)"
  # These are read back by a shell.
  case "$value" in *[!A-Za-z0-9._/:@~+-]*) fail "$value can't be used here." ;; esac
  printf -v "${part^^}_$3" '%s' "$value"
}

write_conf() {
  local part repo branch

  {
    say "# What is installed here (sudo turbo setup). \`turbo auto\` changes AUTO."
    say "TURBO_DIR=\"$DIR\""
    say "TURBO_USER=\"$RUN_AS\""
    say "PARTS=\"$PARTS\""
    say "AUTO=\"$AUTO\""
    for part in server panel site client imager; do
      repo="${part^^}_REPO" branch="${part^^}_BRANCH"
      say "$repo=\"${!repo}\""
      say "$branch=\"${!branch}\""
    done
  } >"$CONF.new"
  chmod 644 "$CONF.new"
  mv -f "$CONF.new" "$CONF"
}

remember() {
  local name

  (
    umask 077
    {
      say "# What was answered the last time (sudo turbo setup), which it proposes the next."
      for name in $ASKED; do printf '%s=%q\n' "$name" "${!name:-}"; done
    } >"$ANSWERS.new"
  )
  mv -f "$ANSWERS.new" "$ANSWERS"
}

# What was changed since with `turbo auto` and `turbo boot`.
read_state() {
  [ -f /etc/systemd/system/turbo-server.service ] || return 0
  AUTO_HOTEL=no AUTO_CLIENT=no BOOT=no
  if has server "$AUTO"; then AUTO_HOTEL=yes; fi
  if has client "$AUTO"; then AUTO_CLIENT=yes; fi
  if systemctl is-enabled --quiet turbo-server; then BOOT=yes; fi
}

summary() {
  step "Ready"
  say "  Hotel          $HOTEL_NAME, with Habbo's $HABBO data"
  say "  Database       ${DB_NAME:-the one it has}${DB_HOST:+ on $DB_HOST}"
  say "  turbo-web      $SITE_URL"
  say "  turbo-admin    $PANEL_URL"
  say "  nitro-react    ${CLIENT_URL:-none yet}"
  say "  nitro-imager   ${IMAGER_URL:-none yet}"
  say "  Gamedata       $GAMEDATA_URL"
  say "  Websocket      $GAME_URL"
  say "  Assets         ${ASSETS_URL:-none yet}"
  say "  Updates        $([ -n "$AUTO" ] && say "automatic ($AUTO)" || say "manual, with: sudo turbo deploy")"
  say "  Starts         $([ "$BOOT" = yes ] && say "with this server" || say "sudo turbo start")"
  say ""
}

# The link is the last thing there is to read, and in no log: whoever opens it owns the hotel.
hand_over() {
  local said

  said="$(turbo_main --data none 2>&1)" || fail "$said"

  step "$HOTEL_NAME runs"
  sed -n -e "s/Turbo\.Main setup --data none --owner/sudo turbo owner/" -e "/^Make your account/,\$p;/^The hotel's owner is/,\$p" <<<"$said"
  say ""
  say "How it does, and every other command: sudo turbo status, turbo help"
}

main() {
  local name file="" given="" was_parts=""

  ASKS=yes PARTS="server panel site" AUTO="" ALL_LATE=no CADDY=yes
  for name in $ASKED; do printf -v "$name" ''; done
  DB_PASSWORD="" ASSETS_PASSWORD="" DISCORD_SECRET=""

  if [ -r "$CONF" ]; then
    # shellcheck disable=SC1090
    . "$CONF"
    DIR="$TURBO_DIR" RUN_AS="$TURBO_USER" was_parts="$PARTS"
  fi
  if [ -r "$ANSWERS" ]; then
    # shellcheck disable=SC1090
    . "$ANSWERS"
  fi
  read_state

  while [ $# -gt 0 ]; do
    case "$1" in
      --answers)
        file="${2:-}"
        [ -f "$file" ] || fail "There is no file $file."
        ASKS=no
        # shellcheck disable=SC1090
        . "$file"
        ;;
      --repo) set_part --repo "${2:-}" REPO ;;
      --branch) set_part --branch "${2:-}" BRANCH ;;
      --dir)
        given="${2:-}"
        case "$given" in /*[!A-Za-z0-9._/-]* | [!/]* | "") fail "Say the folder as a whole path, of letters, digits, dots and dashes." ;; esac
        [ -z "$was_parts" ] || [ "$given" = "$DIR" ] || fail "The hotel is in $DIR already."
        DIR="$given"
        ;;
      *) fail "There is no option $1." ;;
    esac
    shift 2
  done

  [ "$(id -u)" -eq 0 ] || fail "Run this as root: with sudo."
  # Not where it was started: the hotel's user can't be in somebody's home folder.
  cd /

  for name in server panel site client; do
    given="${name^^}_REPO"; [ -n "${!given:-}" ] || printf -v "$given" '%s' "$(repo_of "$name")"
    given="${name^^}_BRANCH"; [ -n "${!given:-}" ] || printf -v "$given" main
  done
  IMAGER_REPO="$CLIENT_REPO" IMAGER_BRANCH="$CLIENT_BRANCH"

  if [ -n "$was_parts" ]; then
    [ "${HOTEL_USER:-$RUN_AS}" = "$RUN_AS" ] || fail "The hotel is the user $RUN_AS's already."
    HOTEL_USER="$RUN_AS"
  fi

  SETTINGS="$DIR/server/appsettings.Production.json" HOTEL_FILE="$DIR/state/hotel.json"

  say "Turbo: a hotel on this server. Press Enter for what is between [ ]."

  [ -n "$was_parts" ] || ask_user
  check_tools
  ask_database
  remember
  ask_updates
  write_conf
  ask_hotel
  ask_addresses
  remember
  check_names
  first_certificates
  ask_discord
  ask_assets
  ask_data
  ask_service
  remember

  summary
  GO_ON=""
  agree GO_ON "Install it like this?" yes || { say "Your answers are kept. To go on: sudo turbo setup"; return; }

  build_hotel
  check_hotel
  hand_over
}

# The whole script is read before any of it runs: setting up again may replace it.
main "$@"
