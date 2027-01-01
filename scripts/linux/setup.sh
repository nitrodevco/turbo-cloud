#!/usr/bin/env bash
# Sets a hotel up on this server: install.sh starts it the first time, and `sudo turbo setup` any time
# after. The first time it asks everything on the terminal, step by step; from then on it shows the answers
# there are, and asks only for what is to change (setup/review.sh). It sees that the answers work, writes
# them down, builds what is missing and starts the hotel. At the end it hands out the link the hotel's owner
# makes their account on. With the word urls it is `sudo turbo urls`, for the addresses alone (setup/urls.sh),
# and with remove it is `sudo turbo remove`, which takes it all away again (setup/remove.sh).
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
# the hotel's own settings, or its database. DB_MADE_USER has every database the setup made, each with a user
# of the same name. SETUP_STATE has the QUESTIONS that were answered so far, and is
# done once the hotel is installed.
ASKED="HOTEL_USER DB_WHERE DB_HOST DB_PORT DB_NAME DB_USER DB_MADE_USER AUTO_HOTEL CLIENT AUTO_CLIENT HOTEL_NAME HABBO
  DOMAIN SITE_URL PANEL_URL CLIENT_URL IMAGER_URL GAMEDATA_URL GAME_URL ASSETS ASSETS_URL ASSETS_HOST ASSETS_PORT
  ASSETS_USER ASSETS_FOLDER ASSETS_SELF_SIGNED DISCORD_ID DATA FILL BOOT SETUP_STATE"

for part in ask bar tools database choices addresses certs caddy assets build urls review remove; do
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
    || fail "Use $1 PART=VALUE. The parts are: server panel site client (which the imager comes with)"
  # These are read back by a shell.
  case "$value" in *[!A-Za-z0-9._/:@~+-]*) fail "$value can't be used here." ;; esac
  printf -v "${part^^}_$3" '%s' "$value"
}

write_conf() {
  local part repo branch

  {
    say "# What is installed here, and where it comes from (sudo turbo setup)."
    say "TURBO_DIR=\"$DIR\""
    say "TURBO_USER=\"$RUN_AS\""
    say "PARTS=\"$PARTS\""
    # Whether the hotel is told to deploy each push to its client, once. The panel has it from then on.
    say "CLIENT_AUTO=\"$AUTO_CLIENT\""
    # The deploy.sh of a hotel that is set up again reads it here, until its first update brings the one that doesn't.
    if [ -d "$DIR/server/scripts" ] && [ ! -f "$DIR/server/scripts/ploi/restart.sh" ]; then
      say "AUTO=\"$([ "$AUTO_HOTEL" != yes ] || printf 'server panel site')$([ "$AUTO_CLIENT" != yes ] || printf ' client')\""
    fi
    for part in server panel site client; do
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

# After each step while there is no hotel yet, so that one that is stopped goes on where it was. A hotel that
# runs has what is in there, so its changes go in at the end.
save() {
  [ "$INSTALLED" = no ] || return 0
  remember
  write_conf
  save_secrets
}

# What was changed since with `turbo auto`, in the panel and with `turbo boot`. A hotel that isn't all there has
# none of it yet.
read_state() {
  local file="$DIR/server/.deploy/updates/settings.json"

  [ "$INSTALLED" = yes ] && [ -f /etc/systemd/system/turbo-server.service ] || return 0
  AUTO_HOTEL=no AUTO_CLIENT=no BOOT=no

  if [ -f /etc/systemd/system/turbo-deploy.path ]; then
    if as_turbo sh -c 'cat "$1" 2>/dev/null || true' _ "$file" | jq -e '.automatic == true' >/dev/null 2>&1; then AUTO_HOTEL=yes; fi
    if [ "$CLIENT_AUTO" = yes ]; then AUTO_CLIENT=yes; fi
  else
    # From before the panel could change it: in its turbo.conf, by part.
    if has server "$AUTO"; then AUTO_HOTEL=yes; fi
    if has client "$AUTO"; then AUTO_CLIENT=yes; fi
  fi
  if ! has client "$PARTS"; then AUTO_CLIENT=""; fi
  if systemctl is-enabled --quiet turbo-server; then BOOT=yes; fi
}

# The one that was answered before, which every save writes again.
read_secret() { DISCORD_SECRET="${DISCORD_SECRET:-$(setting '.Turbo.Web.Discord.ClientSecret')}"; }

# What the settings of an installed hotel say now, which may have been changed by hand.
read_settings() {
  local name

  [ "$INSTALLED" = yes ] || return 0
  name="$(setting '.Turbo.Web.HotelName')" HOTEL_NAME="${name:-$HOTEL_NAME}"
  name="$(setting '.Turbo.Gamedata.HabboDomain')" HABBO="${name:-$HABBO}"
  DISCORD_ID="$(setting '.Turbo.Web.Discord.ClientId')"
  if [ "$(setting '.Turbo.Gamedata.FillNewHotel')" = true ]; then FILL=yes; else FILL=no; fi
}

# Each is an ask_ function, and a step.
QUESTIONS="database hotel assets addresses discord data updates"

ask_everything() {
  local question

  # The first two are the user and the software.
  STEPS=9
  # So that what it was started with is known when it is stopped before the first answer.
  install -d -m 755 /etc/turbo
  write_conf

  heading "Turbo Cloud installer"
  if [ -n "$SETUP_STATE" ] && [ "$ASKS" = yes ]; then
    say "Welcome back. Your earlier answers are saved, and you can still change them before the hotel is built."
    say "To start over instead, press Ctrl+C and run: sudo turbo remove"
  else
    say "This installs a hotel on this server: the game server, the admin panel and the website, and the game"
    say "client if you want it. You need a domain name whose DNS records you can change."
    say ""
    say "There are $STEPS short steps. You can change any answer before the hotel is built."
    say ""
    say "  Enter     accepts the answer in [brackets]"
    say "  Ctrl+C    stops. To continue later: sudo turbo setup"
  fi

  if has_user; then STEP=1; else ask_user; fi
  check_tools
  read_secret
  for question in $QUESTIONS; do
    if [ "$ASKS" = yes ] && has "$question" "$SETUP_STATE"; then STEP=$((STEP + 1)); continue; fi
    "ask_$question"
    SETUP_STATE="${SETUP_STATE:+$SETUP_STATE }$question"
    save
  done
  STEPS=0
}

# The records and the certificates of the hotel's names, unless it has them already.
connect_domain() {
  local each name same=yes

  for each in $ADDRESSES; do
    name="${each#*=}"
    if [ "${WAS[$name]:-}" != "${!name:-}" ]; then same=no; fi
  done
  if [ "$INSTALLED$same" = yesyes ] && { [ "$CADDY" = no ] || has_certificates; }; then return 0; fi

  if [ "$INSTALLED" = yes ]; then
    ANSWERED="$(cat "$ANSWERS")"
    trap stay EXIT
  fi
  check_names
  first_certificates
  trap stopped EXIT
}

# After a Ctrl+C.
stopped() {
  [ $? -eq 130 ] || return 0
  printf '\n\n'
  if [ "$ONLY" = remove ]; then
    say "Nothing was removed."
  elif [ "$INSTALLED" = yes ]; then
    say "Stopped. To see or change the hotel's settings again: sudo turbo setup"
  else
    say "Stopped. Your answers are saved. To continue: sudo turbo setup"
  fi
}

# The link is the last thing there is to read, and in no log: whoever opens it owns the hotel.
hand_over() {
  local said link until number=2

  said="$(turbo_main --data none 2>&1)" || fail "$said"
  link="$(grep -m 1 -Eo 'https?://[^ ]+#token=[^ ]+' <<<"$said" || true)"
  until="$(sed -n 's/^Make your account.*until \(.*\)):$/\1/p' <<<"$said")"

  if [ -z "$link" ]; then
    heading "$HOTEL_NAME is running"
    say "Your changes are live. For every other command: turbo help"
    return
  fi

  heading "$HOTEL_NAME is ready"
  say "What to do now:"
  say ""
  say "  1. Make your account with this link. Whoever opens it owns the hotel, so keep it to yourself."
  say "     It works once, until $until."
  say ""
  say "     $link"
  say ""
  if [ -z "$DISCORD_ID" ]; then
    say "  $number. Set up Discord, so players can sign in to the website: sudo turbo setup, then number 5."
    number=$((number + 1))
  fi
  if [ "$FILL" = yes ]; then
    say "  $number. Wait while the hotel downloads Habbo's furniture, clothing and texts. You can see how far it is"
    say "     in the admin panel, under Sync & publish."
    number=$((number + 1))
    say "  $number. Then fill the shop:"
    say "     https://github.com/nitrodevco/turbo-cloud/blob/main/docs/first-hotel.md#the-catalog"
  else
    say "  $number. Fill the hotel with Habbo's furniture, clothing and texts, in the admin panel:"
    say "     https://github.com/nitrodevco/turbo-cloud/blob/main/docs/first-hotel.md"
  fi
  say ""
  say "Useful commands:"
  say ""
  say "  sudo turbo status    see what runs"
  say "  sudo turbo setup     change any of your answers"
  say "  sudo turbo owner     a new link, if you lose this one"
  say "  turbo help           every other command"
}

main() {
  local name each file="" given="" was_parts="" ONLY=""
  # The addresses of a hotel that is installed.
  local -A WAS=()

  case "${1:-}" in
    urls | remove)
      ONLY="$1"
      shift
      [ $# -eq 0 ] || fail "turbo $ONLY takes no options: it asks you what it needs to know."
      ;;
  esac

  ASKS=yes PARTS="server panel site" AUTO="" CLIENT_AUTO="" ALL_LATE=no CADDY=yes STEP=0 STEPS=0 INSTALLED=no TELL_ALL=yes CONNECTION=""
  for name in $ASKED; do printf -v "$name" ''; done
  DB_PASSWORD="" ASSETS_PASSWORD="" DISCORD_SECRET=""

  if [ -r "$CONF" ]; then
    # shellcheck disable=SC1090
    . "$CONF"
    DIR="$TURBO_DIR" RUN_AS="$TURBO_USER" was_parts="$PARTS"
    # From before there was `stable` (install.sh).
    if [ ! -f /etc/systemd/system/turbo-deploy.path ] && grep -q '^AUTO=' "$CONF" \
      && [ "$SERVER_REPO $SERVER_BRANCH" = "$(repo_of server) main" ]; then SERVER_BRANCH=stable; fi
  fi
  if [ -r "$ANSWERS" ]; then
    # shellcheck disable=SC1090
    . "$ANSWERS"
  fi
  # One from before SETUP_STATE has none.
  if [ "$SETUP_STATE" = "done" ] || { [ -z "$SETUP_STATE" ] && [ -f "$DIR/state/server.live" ]; }; then INSTALLED=yes; fi
  if [ "$INSTALLED" = yes ]; then
    for each in $ADDRESSES; do name="${each#*=}"; WAS[$name]="${!name:-}"; done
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
        case "$given" in /*[!A-Za-z0-9._/-]* | [!/]* | "") fail "Give --dir a whole path, of letters, digits, dots and dashes." ;; esac
        [ -z "$was_parts" ] || [ "$given" = "$DIR" ] || fail "The hotel is in $DIR already."
        DIR="$given"
        ;;
      *) fail "There is no option $1." ;;
    esac
    shift 2
  done

  [ "$(id -u)" -eq 0 ] || fail "This needs root. Run it with sudo."
  # Not where it was started: the hotel's user can't be in somebody's home folder.
  cd /

  for name in server panel site client; do
    given="${name^^}_REPO"; [ -n "${!given:-}" ] || printf -v "$given" '%s' "$(repo_of "$name")"
    given="${name^^}_BRANCH"; [ -n "${!given:-}" ] || printf -v "$given" "$([ "$name" = server ] && say stable || say main)"
  done

  if [ -n "$was_parts" ] && has_user; then
    [ "${HOTEL_USER:-$RUN_AS}" = "$RUN_AS" ] || fail "The hotel runs as the user $RUN_AS already."
    HOTEL_USER="$RUN_AS"
  fi

  SETTINGS="$DIR/server/appsettings.Production.json" HOTEL_FILE="$DIR/state/hotel.json"

  case "$ONLY" in
    urls) change_urls; return ;;
  esac

  trap stopped EXIT
  # Without this the other can't tell a Ctrl+C from the end.
  trap 'exit 130' INT
  if [ "$ONLY" = remove ]; then
    remove_hotel
    return
  fi
  if [ "$ASKS" = yes ] && { [ "$INSTALLED" = yes ] || [ "$SETUP_STATE" = "$QUESTIONS" ]; }; then
    heading "Turbo Cloud setup"
    check_tools
    read_secret
    read_settings
    if [ "$INSTALLED" = yes ]; then TELL_ALL=no; fi
  else
    ask_everything
  fi

  review
  connect_domain
  build_hotel
  check_hotel
  say_what_moved
  hand_over
}

# The whole script is read before any of it runs: setting up again may replace it.
main "$@"
