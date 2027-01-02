# shellcheck shell=bash
# What setup.sh does once everything is answered: writes the hotel's settings, builds it, starts it
# and sees that its addresses answer.

# In the hotel's own folder, by its own user: what is there may be a link somewhere else.
write_as_turbo() {
  # Nothing comes in when what should write it failed: the file stays then.
  # shellcheck disable=SC2016
  runuser -u "$RUN_AS" -- bash -c 'umask 077 && cat >"$1.new" && [ -s "$1.new" ] && mv -f "$1.new" "$1"' _ "$1"
}

# A setting the hotel has in its file, or nothing.
setting() {
  [ -s "$SETTINGS" ] || return 0
  jq -r "$1 // empty" "$SETTINGS" 2>/dev/null || fail "$SETTINGS can't be read. It has to be plain JSON, without comments. Fix it, then run this again."
}

# The passwords that were answered, which are in no other file.
save_secrets() {
  local before
  [ -d "$DIR/server" ] || return 0
  before="$([ -s "$SETTINGS" ] && cat "$SETTINGS" || echo '{}')"

  BEFORE="$before" CONNECTION="$CONNECTION" DISCORD_SECRET="$DISCORD_SECRET" \
    jq --null-input --indent 4 '
      (env.BEFORE | fromjson) * { Turbo: {
        Database: (if env.CONNECTION == "" then {} else { ConnectionString: env.CONNECTION } end),
        Web: { Discord: { ClientSecret: env.DISCORD_SECRET } }
      } }' | write_as_turbo "$SETTINGS"
}

write_settings() {
  local before

  before="$([ -s "$SETTINGS" ] && cat "$SETTINGS" || echo '{}')"

  # Nothing of it is on a command line, where a list of programs would show it.
  BEFORE="$before" CONNECTION="$CONNECTION" \
    WEB_HOST="$WEB_HOST" GAME_HOST="$GAME_HOST" HOTEL_NAME="$HOTEL_NAME" HABBO="$HABBO" \
    DISCORD_ID="$DISCORD_ID" DISCORD_SECRET="$DISCORD_SECRET" FILL="$FILL" \
    jq --null-input '
      (env.BEFORE | fromjson) * {
        serverOptions: { WebSocketServer: { listeners: [{
          ip: (env.GAME_HOST | split(":")[0]), port: (env.GAME_HOST | split(":")[1] | tonumber)
        }] } },
        Turbo: {
          Database: ({ LoggingEnabled: false }
            + if env.CONNECTION == "" then {} else { ConnectionString: env.CONNECTION } end),
          Networking: { TcpEnabled: false },
          WebApi: { Url: ("http://" + env.WEB_HOST) },
          Admin: { Enabled: true },
          Web: {
            Enabled: true, HotelName: env.HOTEL_NAME,
            Discord: { ClientId: env.DISCORD_ID, ClientSecret: env.DISCORD_SECRET }
          },
          Gamedata: { Enabled: true, HabboDomain: env.HABBO, FillNewHotel: (env.FILL == "yes") }
        }
      }
      # From when the client was built beside the hotel, and asked it for its packet ids.
      | del(.Turbo.ClientUpdate.BuildToken)' | write_addresses
}

# The settings that come in are the hotel's, with its addresses in them.
write_addresses() {
  SITE_URL="$SITE_URL" PANEL_URL="$PANEL_URL" CLIENT_URL="$CLIENT_URL" GAMEDATA_URL="$GAMEDATA_URL" IMAGER_URL="$IMAGER_URL" \
    jq --indent 4 '
      def client: if env.CLIENT_URL == "" then "" else env.CLIENT_URL + "/?sso={ticket}" end;
      . * {
        Turbo: {
          Admin: { PanelUrl: env.PANEL_URL, ClientLoginUrl: client, ImagerUrl: env.IMAGER_URL },
          Web: {
            SiteUrl: env.SITE_URL, ClientUrl: client,
            AvatarImageUrl: (if env.IMAGER_URL == "" then "" else env.IMAGER_URL + "/avatar?figure={figure}&size=l" end)
          },
          Gamedata: { PublicUrl: env.GAMEDATA_URL }
        }
      }' | write_as_turbo "$SETTINGS"
}

# Each address its settings still have that is another one now, with the new one: whatever else the hotel
# told its client to load from there goes along. The asset host's is in the database.
moved_addresses() {
  { if [ -s "$SETTINGS" ]; then cat "$SETTINGS"; else echo '{}'; fi; } \
    | SITE_URL="$SITE_URL" PANEL_URL="$PANEL_URL" CLIENT_URL="$CLIENT_URL" GAMEDATA_URL="$GAMEDATA_URL" IMAGER_URL="$IMAGER_URL" \
      jq --compact-output '
        [
          [.Turbo.Web.SiteUrl, env.SITE_URL], [.Turbo.Admin.PanelUrl, env.PANEL_URL],
          [(.Turbo.Admin.ClientLoginUrl // "" | sub("/[?]sso=.*"; "")), env.CLIENT_URL],
          [.Turbo.Gamedata.PublicUrl, env.GAMEDATA_URL], [.Turbo.Admin.ImagerUrl, env.IMAGER_URL]
        ]
        | map(select((.[0] // "") != "" and .[1] != "" and .[0] != .[1]) | { key: .[0], value: .[1] }) | from_entries'
}

# A release that is live reads its settings beside itself.
settings_to_release() {
  as_turbo sh -c '[ ! -d "$1/.deploy/current/" ] || cp -p "$1/appsettings.Production.json" "$1/.deploy/current/"' _ "$DIR/server"
}

# What the server keeps in its database and not in that file: where the client connects, and the
# asset host. For `Turbo.Main setup --hotel` (docs/installation.md).
write_hotel_file() {
  ASSETS="$ASSETS" ASSETS_URL="$ASSETS_URL" ASSETS_HOST="${ASSETS_HOST:-}" ASSETS_PORT="${ASSETS_PORT:-0}" ASSETS_USER="${ASSETS_USER:-}" \
    ASSETS_PASSWORD="${ASSETS_PASSWORD:-}" ASSETS_FOLDER="${ASSETS_FOLDER:-}" ASSETS_SELF_SIGNED="${ASSETS_SELF_SIGNED:-no}" \
    HERE="$DIR/www/assets" GAME_URL="$GAME_URL" MOVED="$MOVED" \
    jq --null-input '{
      gameUrl: env.GAME_URL,
      moved: (env.MOVED | fromjson),
      assets: (
        if env.ASSETS == "later" then null
        elif env.ASSETS == "here" then { protocol: "folder", folder: env.HERE, publicUrl: env.ASSETS_URL }
        else {
          protocol: env.ASSETS, host: env.ASSETS_HOST, port: (env.ASSETS_PORT | tonumber), user: env.ASSETS_USER,
          password: (if env.ASSETS_PASSWORD == "" then null else env.ASSETS_PASSWORD end),
          folder: env.ASSETS_FOLDER, publicUrl: env.ASSETS_URL, allowSelfSigned: (env.ASSETS_SELF_SIGNED == "yes")
        } end
      )
    }' | write_as_turbo "$HOTEL_FILE"
}

install_services() {
  local unit

  for unit in turbo-server.service turbo-imager.service turbo-deploy.service turbo-deploy.timer turbo-deploy.path; do
    has imager "$PARTS" || [ "$unit" != turbo-imager.service ] || continue
    sed -e "s|@DIR@|$DIR|g" -e "s|@USER@|$RUN_AS|g" "$HERE/systemd/$unit" >"/etc/systemd/system/$unit"
  done
  systemctl daemon-reload
}

# Whether the hotel updates by itself, and when, for deploy.sh and the panel, which change it too (`turbo auto`, Server → Updates).
write_automatic() {
  local file="$DIR/server/.deploy/updates/settings.json" old=/etc/systemd/system/turbo-deploy.timer.d at=""

  at="$(as_turbo sh -c 'cat "$1" 2>/dev/null || true' _ "$file" | jq -r '.at // empty' 2>/dev/null || true)"
  # Where `turbo auto at` put it before the panel had it.
  if [ -f "$old/at.conf" ]; then at="$(sed -n 's/^OnCalendar=\*-\*-\* \(..:..\).*/\1/p' "$old/at.conf")"; fi

  as_turbo mkdir -p "$(dirname "$file")"
  jq --null-input --compact-output --arg automatic "$AUTO_HOTEL" --arg at "$at" \
    '{ automatic: ($automatic == "yes"), at: (if $at == "" then null else $at end) }' | write_as_turbo "$file"
  rm -rf /etc/systemd/system/turbo-deploy.timer.d
}

# The server, the panel and the site, which are one version (deploy.sh), unless they are live.
build() {
  local part live=yes

  for part in server panel site; do
    if [ ! -f "$DIR/state/$part.live" ]; then live=no; fi
  done
  if [ "$live" = yes ]; then return 0; fi

  now "$1" 180 "Building turbo-cloud, turbo-admin and turbo-web"
  quietly as_turbo bash "$DIR/server/scripts/linux/deploy.sh" server
}

# The hotel builds its client and the imager itself, once it is asked to. One that can't be built doesn't keep the rest
# from being installed: the panel is where it is put right (check_client says so).
build_client() {
  local began i

  has client "$PARTS" && { ! has_client || [ -f "$DIR/state/client.live" ]; } || return 0
  now "$1" 200 "Building nitro-react and nitro-imager"
  began="$(date +%s)"
  if ! as_turbo bash "$DIR/server/scripts/linux/deploy.sh" client >>"$LOG" 2>&1; then return 0; fi

  # Its first build takes some minutes. It goes on with one that takes longer.
  for ((i = 0; i < 300; i++)); do
    if has_client; then return 0; fi
    if journalctl --unit turbo-server --since "@$began" --output cat --no-pager | grep -E "$CLIENT_FAILED" >/dev/null; then return 0; fi
    sleep 5
  done
}

# What the server says when a build of its client ends without one.
CLIENT_FAILED="The client job .* ended (Failed|Canceled)|The commit .* was not built"

has_client() { [ -f "$DIR/www/client/current/index.html" ]; }

check_client() {
  has client "$PARTS" && ! has_client || return 0
  no "The game client isn't there yet. To see why, open Client in the admin panel, or run: sudo turbo logs"
  say "       To try again: sudo turbo deploy client"
}

# It runs once it has something to draw from, which is what the hotel published.
check_imager() {
  has imager "$PARTS" && has_client || return 0
  if jq -e '.settings | .IMAGER_TEMPLATES_URL and .IMAGER_FIGURE_BUNDLE_URL' \
    "$DIR/server/.deploy/shared/client-releases/imager/wanted.json" >/dev/null 2>&1; then
    answers "$IMAGER_URL" "200 400 404" /avatar
  else
    say "  $IMAGER_URL draws once you publish the hotel's assets: Gamedata > Sync & publish in the admin panel."
  fi
}

build_hotel() {
  if [ "$INSTALLED" = yes ]; then
    heading "Saving your changes"
  else
    heading "Installing your hotel"
    say "This takes 5 to 15 minutes. If it is interrupted, continue with: sudo turbo setup"
    say ""
  fi

  write_conf
  remember
  with_bar install_hotel
  SETUP_STATE="done"
  remember
}

# Whether the server that is here can be told only the addresses.
knows_addresses() {
  local said
  said="$(turbo_main --help 2>&1)" || fail "$said"
  [[ "$said" == *"--addresses <file>"* ]]
}

install_hotel() {
  local MOVED tell=--hotel

  now 8 20 "Cloning the projects"
  # shellcheck disable=SC2086
  clone $PARTS

  now 10 5 "Writing the settings"
  # What the panel has over the name and Discord stays, unless those were asked for.
  if [ "$TELL_ALL" = no ] && knows_addresses; then tell=--addresses; fi
  MOVED="$(moved_addresses)"
  write_settings
  write_automatic
  install_services
  if [ "$CADDY" = yes ]; then
    systemctl enable --quiet caddy
    write_caddy
    open_web_ports
  fi

  settings_to_release
  build 73

  now 76 15 "Setting up the database"
  write_hotel_file
  turbo_main --data "$DATA" "$tell" "$HOTEL_FILE" --no-owner >>"$LOG" 2>&1 || { rm -f "$HOTEL_FILE"; fail "$(tail -n 30 "$LOG")

The full log is in $LOG. Once it is fixed, continue with: sudo turbo setup"; }
  rm -f "$HOTEL_FILE"

  now 79 10 "Starting the hotel"
  if [ "$BOOT" = yes ]; then systemctl enable --quiet turbo-server; else systemctl disable --quiet turbo-server; fi
  systemctl restart turbo-server
  wait_for_server

  # Before the client's first build: it waits for what the hotel hands it.
  if has imager "$PARTS"; then
    if [ "$BOOT" = yes ]; then systemctl enable --quiet turbo-imager; else systemctl disable --quiet turbo-imager; fi
    systemctl restart turbo-imager
  fi
  build_client 98

  now 100 5 "Starting everything"
  # Also when nothing updates by itself: the panel shows what is new, and can ask for it.
  systemctl enable --quiet --now turbo-deploy.timer turbo-deploy.path
}

turbo_main() { as_turbo bash "$DIR/server/scripts/ploi/setup.sh" "$@"; }

wait_for_server() {
  local i
  for ((i = 0; i < 120; i++)); do
    if curl -fsS --max-time 5 -o /dev/null "http://$WEB_HOST/gamedata/external_variables/0" 2>/dev/null; then return 0; fi
    sleep 1
  done
  fail "The hotel started, but doesn't answer. The last it said:
$(journalctl --unit turbo-server --lines 40 --no-pager --output cat)"
}

# --- Whether it all answers.

check_hotel() {
  heading "Checking the addresses"

  if [ "$CADDY" = no ]; then
    say "This server has a web server of its own, which you set up yourself. It has to serve:"
    say ""
    say "  $PANEL_URL    $DIR/www/panel/current, and /api/admin/ from http://$WEB_HOST"
    say "  $SITE_URL    $DIR/www/site/current, and /api/public/ and /api/plugins/ from http://$WEB_HOST"
    if has client "$PARTS"; then say "  $CLIENT_URL    $DIR/www/client/current, and /gamedata/ from http://$WEB_HOST"; fi
    say "  $GAMEDATA_URL    http://$WEB_HOST/gamedata"
    say "  $GAME_URL    http://$GAME_HOST, a WebSocket"
    if has imager "$PARTS"; then say "  $IMAGER_URL    http://$IMAGER_HOST"; fi
    if [ "$ASSETS" = here ]; then say "  $ASSETS_URL    $DIR/www/assets"; fi
    say ""
    say "There are examples for nginx in docs/deployment.md."
    check_client
    return 0
  fi

  if [ "$ASSETS" = here ]; then as_turbo sh -c 'echo ok >"$1/turbo-check.txt"' _ "$DIR/www/assets"; fi

  answers "$SITE_URL" 200
  answers "$PANEL_URL" 200
  if has client "$PARTS" && has_client; then answers "$CLIENT_URL" 200; fi
  check_client
  answers "$GAMEDATA_URL" 200 /external_variables/0
  answers "$GAME_URL" 101
  check_imager
  if [ "$ASSETS" = here ]; then
    answers "$ASSETS_URL" 200 /turbo-check.txt
    as_turbo rm -f "$DIR/www/assets/turbo-check.txt"
  fi

  if [ "$ALL_LATE" = yes ]; then
    say ""
    say "The hotel runs, but not every address works yet. To see why: sudo turbo cert"
  fi
}

# answers ADDRESS CODES [PATH]: what was just started can take a moment.
answers() {
  local address="${1/#ws/http}" options=() code i

  if [ "$2" = 101 ]; then
    options=(--http1.1 -H 'Connection: Upgrade' -H 'Upgrade: websocket' -H 'Sec-WebSocket-Version: 13' -H 'Sec-WebSocket-Key: dHVyYm8tc2V0dXAtdHJ5IQ==')
  fi

  for ((i = 0; i < 12; i++)); do
    # A WebSocket stays open once it is answered, until the time is up.
    code="$(curl -sL --max-redirs 5 --max-time 5 -o /dev/null -w '%{http_code}' "${options[@]}" "$address${3:-}" 2>/dev/null || true)"
    if has "$code" "$2"; then ok "$1"; return 0; fi
    [ "$ALL_LATE" = no ] || break
    sleep 5
  done

  ALL_LATE=yes
  no "$(printf '%-40s %s' "$1" "$(why "$code")")"
}
