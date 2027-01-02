# shellcheck shell=bash
# What the hotel is called and where its parts are on the internet, for setup.sh: their addresses are
# asked for, and their names are seen to lead to this server before anything is built on them.

# Each address, with what the questions call it.
ADDRESSES="turbo-web=SITE_URL turbo-admin=PANEL_URL nitro-react=CLIENT_URL nitro-imager=IMAGER_URL Gamedata=GAMEDATA_URL
  Websocket=GAME_URL Assets=ASSETS_URL"

ask_hotel() {
  local had="$PARTS"

  step "Your hotel"

  HOTEL_NAME="${HOTEL_NAME:-Turbo}" HABBO="${HABBO:-com}"
  ask HOTEL_NAME "What is your hotel called?"
  say ""
  choose HABBO "Which Habbo should its furniture, clothing and texts come from?" \
    "com|habbo.com (English)" \
    "com.br|habbo.com.br (Portuguese)" \
    "com.tr|habbo.com.tr (Turkish)" \
    "de|habbo.de (German)" \
    "es|habbo.es (Spanish)" \
    "fi|habbo.fi (Finnish)" \
    "fr|habbo.fr (French)" \
    "it|habbo.it (Italian)" \
    "nl|habbo.nl (Dutch)"

  # What runs stays.
  if [ -f "$DIR/www/client/current/index.html" ]; then
    has client "$PARTS" || PARTS="$PARTS client imager"
    return 0
  fi
  say ""
  PARTS="server panel site"
  if agree CLIENT "Install the game client (nitro-react and nitro-imager) on this server too?" yes; then
    PARTS="$PARTS client imager"
  elif has client "$had"; then
    # The addresses are of the one that would have been here.
    CLIENT_URL="" IMAGER_URL=""
  fi
}

# After the addresses, as Discord sends people back to one.
ask_discord() {
  step "Discord sign-in"
  say "Players sign in to your website with Discord. To set that up:"
  say ""
  say "  1. Create an application at https://discord.com/developers/applications"
  say "  2. On its OAuth2 page, add this redirect:"
  say ""
  say "     $(discord_redirect)"
  say ""
  say "  3. Copy the client ID and the client secret from that page to here"
  say ""
  ask DISCORD_ID "Client ID ($([ -n "$DISCORD_ID" ] && say "- to remove it" || say "Enter to skip this for now"))" is_discord_id
  if [ -n "$DISCORD_ID" ]; then
    ask_secret DISCORD_SECRET "Client secret" "$([ -z "$(setting '.Turbo.Web.Discord.ClientSecret')" ] || say "keeps the last one")" is_discord_secret
  else
    DISCORD_SECRET=""
  fi
}

discord_redirect() { say "$SITE_URL/api/public/auth/discord/callback"; }

is_discord_id() {
  is_optional
  [ -z "$ANSWER" ] || [[ "$ANSWER" =~ ^[0-9]{15,22}$ ]] || { PROBLEM="A client ID is a number of about 18 digits."; return 1; }
}

is_discord_secret() {
  [ -n "$ANSWER" ] || ANSWER="$(setting '.Turbo.Web.Discord.ClientSecret')"
  is_given
}

# --- Addresses.

# ask_addresses [more]: from the domain on, or only for what another answer added.
ask_addresses() {
  local before

  step "Addresses"
  if [ -n "${1:-}" ]; then
    say "With that change, the addresses are:"
    propose_addresses
  else
    say "The parts of the hotel each get a web address under your domain."
    say ""
    ask_domain
  fi
  # What the answers have for them is checked as if it was typed.
  [ "$ASKS" = yes ] || ask_each_address

  while :; do
    say ""
    # Into a file: the reason would stay behind in a shell of its own.
    if caddy_file >/dev/null; then
      show_addresses
      say ""
      if [ "$ONLY" = urls ]; then
        say "The hotel restarts to use these, and stops answering at any other. Ctrl+C leaves everything as it is."
      fi
      USE_THEM=""
      if agree USE_THEM "Use these addresses? (n to change them)" yes; then break; fi
    else
      [ "$ASKS" = yes ] || fail "$PROBLEM"
      no "$PROBLEM"
    fi

    say ""
    before="$DOMAIN"
    ask_domain
    # Another domain changes them all, and may be all that was wrong.
    [ "$before" != "$DOMAIN" ] || ask_each_address
  done

  case "$PANEL_URL" in
    https://* | http://localhost* | http://*.localhost*) ;;
    *) say ""; say "Note: staff sign in to the panel with a passkey, and browsers only allow those on https:// addresses." ;;
  esac
}

ask_domain() {
  local was="${DOMAIN:-}" name

  ask DOMAIN "Your domain, such as example.com" is_domain

  # What is under the domain it had moves with it, but not what another server has.
  if [ -n "$was" ] && [ "$was" != "$DOMAIN" ]; then
    for name in SITE_URL PANEL_URL CLIENT_URL GAMEDATA_URL GAME_URL IMAGER_URL ASSETS_URL; do
      if [ "$name" = ASSETS_URL ] && ! asks_assets_url; then continue; fi
      printf -v "$name" '%s' "${!name//$was/$DOMAIN}"
    done
  fi

  propose_addresses
}

# One under the domain for each part that has none.
propose_addresses() {
  SITE_URL="${SITE_URL:-https://$DOMAIN}" PANEL_URL="${PANEL_URL:-https://admin.$DOMAIN}"
  GAMEDATA_URL="${GAMEDATA_URL:-$SITE_URL/gamedata}" GAME_URL="${GAME_URL:-ws${SITE_URL#http}/ws}"
  if has client "$PARTS"; then CLIENT_URL="${CLIENT_URL:-https://play.$DOMAIN}" IMAGER_URL="${IMAGER_URL:-https://imager.$DOMAIN}"; fi
  if [ "$ASSETS" = here ]; then ASSETS_URL="${ASSETS_URL:-https://assets.$DOMAIN}"; fi
}

# Another server's is asked for with how to reach that (assets.sh), unless only addresses are.
asks_assets_url() { [ "$ASSETS" = here ] || { [ "$ONLY" = urls ] && [ "$ASSETS" != later ]; }; }

ask_each_address() {
  local site="$SITE_URL"

  ask SITE_URL "turbo-web" is_page_address
  # What is under it goes along.
  if [ "$GAMEDATA_URL" = "$site/gamedata" ]; then GAMEDATA_URL="$SITE_URL/gamedata"; fi
  if [ "$GAME_URL" = "ws${site#http}/ws" ]; then GAME_URL="ws${SITE_URL#http}/ws"; fi

  ask PANEL_URL "turbo-admin" is_page_address
  if has client "$PARTS"; then
    ask CLIENT_URL "nitro-react" is_page_address
    ask IMAGER_URL "nitro-imager" is_address
  else
    ask CLIENT_URL "nitro-react, if you have it elsewhere ($([ -n "$CLIENT_URL" ] && say "- for none" || say "Enter for none"))" is_optional_address
    ask IMAGER_URL "nitro-imager, if you have it elsewhere ($([ -n "$IMAGER_URL" ] && say "- for none" || say "Enter for none"))" is_optional_address
  fi
  ask GAMEDATA_URL "Gamedata" is_address
  ask GAME_URL "Websocket" is_game_address
  if [ "$ASSETS" = here ]; then
    ask ASSETS_URL "Assets" is_page_address
  elif asks_assets_url; then
    ask ASSETS_URL "Assets" is_address
  fi
}

# With the one the hotel has now, where that is another.
show_addresses() {
  local each name was

  for each in $ADDRESSES; do
    name="${each#*=}" was=""
    if has_moved "$name"; then was="${WAS[$name]}"; fi
    printf '  %-14s %s\n' "${each%%=*}" "${!name:-none}${was:+  (was $was)}"
  done
}

# --- Whether they lead here.

# What this server is reached by, one a line: what the internet has for it first.
own_addresses() {
  local own public

  public="$(curl -4 -fsS --max-time 5 https://checkip.amazonaws.com 2>/dev/null || true)"
  own="$(ip -o addr show scope global 2>/dev/null | awk '{ sub("/.*", "", $4); print $4 }')"
  if [[ "$public" =~ ^[0-9.]+$ ]]; then printf '%s\n' "$public"; fi
  printf '%s\n' "$own"
}

# Every address this server has to answer at.
own_urls() {
  printf '%s\n' "$SITE_URL" "$PANEL_URL" "$GAMEDATA_URL" "$GAME_URL"
  if has client "$PARTS"; then say "$CLIENT_URL"; fi
  if has imager "$PARTS"; then say "$IMAGER_URL"; fi
  if [ "$ASSETS" = here ]; then say "$ASSETS_URL"; fi
}

# The names in them, once each; and those that have an https address, which need a certificate. Without
# this computer's own, which lead here already, and bare addresses, for which there is none. With sed, as
# grep fails when there is no https address, which ends the setup.
own_names() { own_urls | names_in; }
https_names() { own_urls | sed -nE '/^(https|wss):/p' | names_in; }

names_in() {
  local address name seen=""

  while read -r address; do
    name="$(name_of "$address")"
    case "$name" in "" | localhost | *.localhost) continue ;; esac
    [[ ! "$name" =~ ^[0-9.]+$ ]] || continue
    has "$name" "$seen" || { seen="$seen $name"; printf '%s\n' "$name"; }
  done
}

check_names() {
  local names name own first failed note
  # Whether to go on with a name that doesn't work yet.
  SKIPPED=no

  names="$(own_names)"
  [ -n "$names" ] || return 0
  own="$(own_addresses)"

  heading "Connect your domain"
  say "Add these DNS records to your domain (on Cloudflare: your domain, DNS, Records):"
  say ""
  printf '  %-6s %-34s %s\n' TYPE NAME CONTENT
  first="$(head -n 1 <<<"$own")"
  while read -r name; do
    printf '  %-6s %-34s %s\n' "$(case "$first" in *:*) echo AAAA ;; *) echo A ;; esac)" "$name" "$first"
  done <<<"$names"
  say ""
  say "On Cloudflare, leave them \"Proxied\" (the orange cloud), which hides this server's address."
  if gets_certificates; then
    strict_notice
    say ""
    say "Each name then gets a free certificate from Let's Encrypt, which renews by itself. By continuing you"
    say "agree to its terms: https://letsencrypt.org/repository/"
  fi
  say ""

  [ "$ASKS" = no ] || prompt "Press Enter when you have added the records: "
  say ""
  say "Checking them"
  say ""

  if [ "$CADDY" = yes ]; then
    fill_places
    make_check_word
    check_sites | put_caddy check || fail "Caddy could not be set up to check your addresses. The full log is in $LOG."
    open_web_ports
  fi

  while :; do
    failed=no
    while read -r name; do
      if name_leads_here "$name" "$own" && { note="$BEHIND"; [ -z "$note" ] || is_strict "$name"; }; then
        ok "$(printf '%-30s %s' "$name" "${note:+through Cloudflare}")"
      else
        failed=yes
        no "$(printf '%-30s %s' "$name" "$PROBLEM")"
      fi
    done <<<"$names"

    [ "$failed" = yes ] || break
    say ""
    if [ "$ASKS" = no ]; then say "Continuing without. When they work, run: sudo turbo cert renew"; break; fi
    say "A new record can take a few minutes to work."
    prompt "Press Enter to check again, or type s to skip it: "
    case "$ANSWER" in [sS]*) SKIPPED=yes; break ;; esac
    say ""
  done
}

strict_notice() {
  say ""
  printf '\033[1;33m  Set Cloudflare'\''s SSL/TLS mode to Full (strict)\033[0m\n'
  say "  How: https://developers.cloudflare.com/ssl/origin-configuration/ssl-modes/full-strict/"
}

# --- What a name gives over the internet.

# Caddy gives a word of this server's at every name, so a name leads here when it gives that back,
# whatever is in between. It is where Let's Encrypt looks too, as Cloudflare may treat that path as another.
CHECK_PATH=/.well-known/acme-challenge/turbo-check

make_check_word() {
  install -d -m 755 "$DIR/proof" "$(dirname "$DIR/proof$CHECK_PATH")"
  openssl rand -hex 16 >"$DIR/proof$CHECK_PATH"
}

is_check_word() { [ -n "$1" ] && [ "$1" = "$(cat "$DIR/proof$CHECK_PATH" 2>/dev/null)" ]; }

# fetch SCHEME NAME [option of curl's]: what the name gives for the word, in CODE and BODY. OVER is how
# it got to Caddy, TO where it sends one, and BEHIND says cloudflare when that is in between.
fetch() {
  local said headers
  CODE=000 BODY="" OVER="" TO="" BEHIND=""

  # Never one that something in between has kept.
  said="$(curl -sSi --http1.1 --max-time 10 "${@:3}" "$1://$2$CHECK_PATH?$RANDOM$RANDOM" 2>/dev/null | tr -d '\r')" || return 1
  headers="${said%%$'\n\n'*}" BODY="${said:${#headers}}" BODY="${BODY#$'\n\n'}"
  CODE="$(awk 'NR == 1 { print $2 }' <<<"$headers")"
  OVER="$(header_of turbo-scheme "$headers")" TO="$(header_of location "$headers")"
  if [ -n "$(header_of cf-ray "$headers")" ]; then BEHIND=cloudflare; fi
}

header_of() { awk -v name="$1:" 'tolower($1) == name { print $2; exit }' <<<"$2"; }

# name_leads_here NAME OWN-ADDRESSES: also for Let's Encrypt, which goes the same way.
name_leads_here() {
  local name="$1" found address
  BEHIND=""

  if [ "$CADDY" = yes ]; then
    fetch http "$name" || true
    if is_check_word "$BODY"; then return 0; fi

    # Cloudflare may send everything to https itself, where it refuses this server until that has a
    # certificate: the first one can't get here then.
    if [[ "$TO" == https://* ]]; then
      fetch https "$name" --insecure || true
      if is_check_word "$BODY"; then return 0; fi
      if [ "$CODE" = 526 ]; then
        PROBLEM="turn \"Always Use HTTPS\" off on Cloudflare (SSL/TLS, Edge Certificates) until it has its certificate"
        return 1
      fi
    fi

    if [ -n "$BEHIND" ]; then
      case "$CODE" in
        52[1-4]) PROBLEM="$(why "$CODE")" ;;
        30?) PROBLEM="redirects to $TO" ;;
        *) PROBLEM="goes through Cloudflare to another server than this one (it answered $CODE)" ;;
      esac
      return 1
    fi
  fi

  # Not only what this server remembers: an answer of a minute ago may be that there is none.
  found="$(getent ahosts "$name" | awk '{print $1}' | sort -u)"
  if [ -z "$found" ]; then
    found="$(curl -fsS --max-time 10 -H 'accept: application/dns-json' "https://cloudflare-dns.com/dns-query?name=$name&type=A" 2>/dev/null \
      | jq -r '.Answer[]? | select(.type == 1) | .data' 2>/dev/null || true)"
  fi
  if [ -z "$found" ]; then PROBLEM="has no record yet"; return 1; fi

  for address in $found; do
    # It does; this server may only not reach itself by its own address, as in some clouds.
    if grep -qxF "$address" <<<"$2"; then return 0; fi
  done

  PROBLEM="points to $(paste -sd' ' <<<"$found"), not to this server"
  return 1
}

# is_strict NAME: whether Cloudflare comes here over https, and checks the certificate it finds. That it
# checks shows only while this server has one nobody trusts.
is_strict() {
  local mode="make Cloudflare's SSL/TLS mode Full (strict)"
  has "$1" "$(https_names | paste -sd' ')" || return 0

  if ! fetch https "$1"; then
    BEHIND=cloudflare
    PROBLEM="Cloudflare has no certificate to show players for it yet. A new domain takes up to a day, and its free one covers the domain and one level under it, no deeper"
    return 1
  fi

  if [ "$CODE" = 526 ] && is_placeholder "$1"; then return 0; fi
  if is_check_word "$BODY" && [ "$OVER" = https ]; then
    is_placeholder "$1" || return 0
    PROBLEM="$mode: it is Full, which takes any certificate"
  elif is_check_word "$BODY" || [[ "$TO" == http*"://$1$CHECK_PATH"* ]]; then
    PROBLEM="$mode: it is Flexible or Off, which comes here without https"
  else
    PROBLEM="$(why "$CODE")"
  fi
  return 1
}

# What an answer that isn't the right one means.
why() {
  case "$1" in
    000) say "nothing answers there from this server" ;;
    30?) say "redirects for ever: is Cloudflare's SSL/TLS mode Full (strict)?" ;;
    52[1-4]) say "Cloudflare can't reach this server: is its address in the record, and are ports 80 and 443 open?" ;;
    525 | 526) say "Cloudflare doesn't take this server's certificate (error $1): sudo turbo cert" ;;
    *) say "answered $1" ;;
  esac
}

# A firewall that is on lets nobody in otherwise. One that is off stays off: of the hotel, only Caddy
# listens to anyone but this server itself.
open_web_ports() { if has_ufw; then quietly ufw allow 80,443/tcp; fi; }
