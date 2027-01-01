# shellcheck shell=bash
# The one screen with every answer, for setup.sh: before the first install, and again whenever `sudo turbo
# setup` is run. A number goes back to the questions of that part, Enter goes on.

review() {
  local number

  while :; do
    settle
    save

    heading "Check your answers"
    show_answers
    say ""
    [ "$ASKS" = yes ] || return 0
    answer r "Start over" "deletes everything first"
    say ""

    if [ "$INSTALLED" = yes ]; then
      say "Enter a number to change that part, or press Enter to save this and restart the hotel."
    else
      say "Enter a number to change that part, or press Enter to install."
    fi
    while :; do
      prompt "Your choice: "
      number="$ANSWER"
      case "$number" in "" | [1-7] | [rR]) break ;; esac
      say "  Please enter a number from 1 to 7, or r, or just press Enter."
    done
    case "$number" in
      "") return 0 ;;
      [rR]) remove_hotel ;;
      *) change "$number" ;;
    esac
  done
}

change() {
  local site="$SITE_URL" had="$PARTS"

  case "$1" in
    1) ask_database another ;;
    2)
      TELL_ALL=yes
      ask_hotel
      [ "$had" = "$PARTS" ] || ask_updates
      ;;
    3) ask_assets ;;
    4) ask_addresses ;;
    5) TELL_ALL=yes; ask_discord ;;
    6) ask_data ;;
    7) ask_updates ;;
  esac

  if [ -n "$DISCORD_ID" ] && [ -n "$site" ] && [ "$site" != "$SITE_URL" ]; then
    say ""
    say "Discord needs the new address of your website too. In your application, under OAuth2, add this redirect:"
    say ""
    say "  $(discord_redirect)"
  fi
}

# What another answer made necessary, or the password of an asset host, which is in no file.
settle() {
  if [ -z "$CONNECTION" ] && [ -z "$(setting '.Turbo.Database.ConnectionString')" ]; then ask_database; fi
  case "$ASSETS" in
    sftp | ftps | ftp) if [ "$INSTALLED" = no ] && [ -z "$ASSETS_PASSWORD" ]; then ask_assets; fi ;;
  esac
  if [ -z "$SITE_URL" ] \
    || { has client "$PARTS" && [ -z "$CLIENT_URL" ]; } \
    || { [ "$ASSETS" = here ] && [ -z "$ASSETS_URL" ]; } \
    || ! caddy_file >/dev/null; then
    ask_addresses ${DOMAIN:+more}
  fi
  if [ -n "$DISCORD_ID" ] && [ -z "$DISCORD_SECRET" ]; then ask_discord; fi
}

show_answers() {
  local without client hotel

  answer 1 Database "${DB_NAME:-the one it has}${DB_HOST:+ on $DB_HOST}"
  answer 2 "Your hotel" "$HOTEL_NAME, with furniture, clothing and texts from habbo.$HABBO"
  answer "" "Game client" "$(has client "$PARTS" && say "on this server" || say "not on this server")"
  case "$ASSETS" in
    here) answer 3 Assets "on this server" ;;
    later) answer 3 Assets "decided later, in the admin panel" ;;
    *) answer 3 Assets "on $ASSETS_HOST, over ${ASSETS^^}" ;;
  esac
  answer 4 Addresses "under $DOMAIN:"
  show_addresses | sed 's/^/   /'
  answer 5 Discord "$([ -n "$DISCORD_ID" ] && say "players can sign in to the website" || say "not set up yet, so nobody can sign in to the website")"
  without="${DATA//,-/, }" without="${without#-}"
  answer 6 "Starting data" "$([ "$DATA" = all ] && say everything || say "everything but $without")$([ "$FILL" != yes ] || say ", and what the hotel downloads from Habbo")"
  # The client's are the panel's once it is there.
  if ! has client "$PARTS"; then
    client=none
  elif [ -f "$DIR/www/client/current/index.html" ]; then
    client=panel
  else
    client="$(has client "$AUTO" && say automatic || say manual)"
  fi
  hotel="${AUTO/client/}" hotel="${hotel% }"
  case "$hotel:$client" in
    "server panel site:none" | "server panel site:automatic") answer 7 Updates automatic ;;
    "server panel site:manual") answer 7 Updates "automatic, but manual for the game client" ;;
    "server panel site:panel") answer 7 Updates "automatic; the game client's are in the admin panel" ;;
    ":automatic") answer 7 Updates "manual, but automatic for the game client" ;;
    ":panel") answer 7 Updates "manual, with: sudo turbo deploy; the game client's are in the admin panel" ;;
    :*) answer 7 Updates "manual, with: sudo turbo deploy" ;;
    *) answer 7 Updates "automatic for: $AUTO" ;;
  esac
  answer "" Startup "$([ "$BOOT" = yes ] && say "when this server starts" || say "manual, with: sudo turbo start")"
}

answer() { printf '  %1s  %-14s %s\n' "$@"; }
