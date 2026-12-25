# shellcheck shell=bash
# `turbo urls`, for setup.sh: asks for the hotel's addresses again, and nothing else, and has them changed
# wherever they are: its settings, its database, the web server and the certificates. Nothing is built
# again, as no build knows an address. Until the new names have been seen to work the hotel goes on at the
# old ones.

change_urls() {
  [ -f "$DIR/state/server.live" ] || fail "The hotel isn't installed yet. To continue installing it: sudo turbo setup"
  # Another web server here is its owner's to change.
  [ -f "$DIR/caddy/hotel.caddy" ] || CADDY=no
  knows_addresses || fail "The hotel has to be updated before this works. Run this first: sudo turbo deploy server"

  # Says so when it can't be read.
  setting '.Turbo.Web.SiteUrl' >/dev/null

  say "Press Enter to keep the answer in [brackets]."
  ask_addresses

  ANSWERED="$(cat "$ANSWERS")"
  trap stay EXIT
  check_names
  first_certificates

  heading "Changing the addresses"
  with_bar move_hotel
  trap - EXIT
  check_hotel
  say_what_moved
}

move_hotel() {
  local kept moved said

  now 5 5 "Waiting for a deploy to end"
  # One that runs would put a server live with the settings it began with.
  exec 8<"$DIR/state/deploy.lock"
  flock 8

  now 20 5 "Writing the settings"
  kept="$(cat "$SETTINGS")"
  moved="$(moved_addresses)"
  write_addresses <<<"$kept"
  settings_to_release

  now 60 10 "Updating the hotel's database"
  GAME_URL="$GAME_URL" ASSETS_URL="$ASSETS_URL" MOVED="$moved" \
    jq --null-input '{ gameUrl: env.GAME_URL, assetsUrl: env.ASSETS_URL, moved: (env.MOVED | fromjson) }' | write_as_turbo "$HOTEL_FILE"
  if ! said="$(turbo_main --data none --addresses "$HOTEL_FILE" --no-owner 2>&1)"; then
    rm -f "$HOTEL_FILE"
    write_as_turbo "$SETTINGS" <<<"$kept"
    settings_to_release
    fail "$said"
  fi
  printf '%s\n' "$said"
  rm -f "$HOTEL_FILE"

  if [ "$CADDY" = yes ]; then write_caddy; fi
  remember

  now 100 15 "Restarting the hotel"
  systemctl restart turbo-server
  wait_for_server
  # It asks the server where its files are as it starts.
  if has imager "$PARTS"; then systemctl restart turbo-imager; fi
}

# It ended before the hotel moved, for whatever reason. certbot may have the names it would have had by
# now, and has to go on renewing those it keeps.
stay() {
  # A Ctrl+C at a question comes with the IFS that its `read` was given.
  local name IFS=$' \t\n'

  # Or it had moved, and only didn't start.
  [ "$(cat "$ANSWERS")" = "$ANSWERED" ] || return 0
  say ""
  say "Nothing was changed. The hotel still runs at the addresses it had."
  [ "$CADDY" = yes ] || return 0

  # shellcheck disable=SC1090
  . "$CONF"
  # shellcheck disable=SC1090
  . "$ANSWERS"
  take_caddy check
  drop_places
  for name in $(https_names); do
    if is_placeholder "$name" || covers "$LINEAGE/fullchain.pem" "$name"; then continue; fi
    say "Getting the certificates of those back"
    get_certificates --keep-until-expiring || say "  $PROBLEM"
    return 0
  done
}

# What only a person can change. A new hotel had no addresses.
say_what_moved() {
  if has_moved SITE_URL; then
    say ""
    say "If players sign in with Discord: in your application there, under OAuth2, add this redirect:"
    say ""
    say "  $(discord_redirect)"
  fi
  if has_moved PANEL_URL && [ "$(name_of "${WAS[PANEL_URL]}")" != "$(name_of "$PANEL_URL")" ]; then
    say ""
    say "Passkeys only work at the address they were made for, so all staff need a new one for the panel."
    say "Make yours with: sudo turbo owner"
    say "Then make links for the others in the panel, under Staff passkeys."
  fi
}

has_moved() { [ -n "${WAS[$1]:-}" ] && [ "${WAS[$1]}" != "${!1}" ]; }
