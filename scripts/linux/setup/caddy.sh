# shellcheck shell=bash
# The hotel's sites as a file for Caddy (https://caddyserver.com/docs/caddyfile), for setup.sh, each
# https one with the certificate certs.sh has for its name. They are the same as the nginx examples a
# hotel on Ploi pastes (scripts/ploi, and those of the panel and the site), each of which says why: a rule
# that changes in one changes in the other.

WEB_HOST=127.0.0.1:8090
GAME_HOST=127.0.0.1:9001
IMAGER_HOST=127.0.0.1:3030

# What the hotel has in the server's own Caddyfile, above the import of its folder.
CADDY_NOTE="# The hotel: written by its setup (sudo turbo setup)."

# Prints the file, or fails with the reason in PROBLEM: two parts want one address for themselves.
# What is built is served when it is one of PARTS; the addresses of the rest are only allowed.
caddy_file() {
  # By address, without its path.
  local -A title=() folder=() headers=() passes=() page=() whole=()
  local -a origins=()
  local origin
  PROBLEM=""

  add_page turbo-admin "$PANEL_URL" panel \
    "Content-Security-Policy \"default-src 'self'; connect-src 'self' https:$(and_origins "$CLIENT_URL" "$GAMEDATA_URL"); img-src 'self' data: blob: https:$(and_origins "$CLIENT_URL" "$GAMEDATA_URL" "$ASSETS_URL" "$IMAGER_URL"); frame-src $(only_origins "$CLIENT_URL"); style-src 'self' 'unsafe-inline'; script-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'\"
X-Content-Type-Options \"nosniff\"
Referrer-Policy \"no-referrer\"
Permissions-Policy \"camera=(), microphone=(), geolocation=()\"" || return 1
  # The largest thing the panel takes: two packet logs.
  add_pass "" "$PANEL_URL" "/api/admin" "$WEB_HOST" "/api/admin" 513MB || return 1

  add_page turbo-web "$SITE_URL" site \
    "Content-Security-Policy \"default-src 'self'; connect-src 'self'; img-src 'self' data:$(and_origins "$IMAGER_URL"); frame-src $(only_origins "$CLIENT_URL"); style-src 'self'; script-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'\"
X-Content-Type-Options \"nosniff\"
Referrer-Policy \"strict-origin-when-cross-origin\"" || return 1
  # Never all of /api: the panel's is behind the same port.
  add_pass "" "$SITE_URL" "/api/public" "$WEB_HOST" "/api/public" 16KB || return 1
  add_pass "" "$SITE_URL" "/api/plugins" "$WEB_HOST" "/api/plugins" 16KB || return 1

  if has client "$PARTS"; then
    add_page nitro-react "$CLIENT_URL" client \
      "Content-Security-Policy \"frame-ancestors $(only_origins "$SITE_URL" "$PANEL_URL")\"" || return 1
    # Where its page looks for the hotel's configuration, when the gamedata has no address of its own.
    add_pass "" "$CLIENT_URL" /gamedata "$WEB_HOST" /gamedata || return 1
  fi

  add_pass Gamedata "$GAMEDATA_URL" "$(path_of "$GAMEDATA_URL")" "$WEB_HOST" /gamedata || return 1
  add_pass Websocket "$GAME_URL" "$(path_of "$GAME_URL")" "$GAME_HOST" "$(path_of "$GAME_URL")" || return 1
  if has imager "$PARTS"; then
    add_pass nitro-imager "$IMAGER_URL" "$(path_of "$IMAGER_URL")" "$IMAGER_HOST" "" || return 1
  fi

  if [ "$ASSETS" = here ]; then
    take_whole Assets "$ASSETS_URL" || return 1
    origin="$(origin_of "$ASSETS_URL")"
    folder[$origin]="$DIR/www/assets"
    # The client reads the files, on another address than its own.
    headers[$origin]='Access-Control-Allow-Origin "*"'
  fi

  printf '# The hotel'\''s addresses, written by its setup (sudo turbo setup), which writes it whole each time.\n'
  printf '# Anything of your own goes in /etc/caddy/Caddyfile, beside the import of this.\n'
  RANGES="${RANGES:-$(cloudflare_ranges)}"
  while read -r origin; do
    print_site "$origin"
    # Unless something else is there.
    if [[ "$origin" == https://* ]] && ! has_origin "http://$(name_of "$origin")"; then print_redirect "$origin"; fi
  done < <(printf '%s\n' "${origins[@]}" | sort)
}

# http goes to https, but for what Let's Encrypt looks for: a first certificate can't wait for itself. A
# name on two ports goes to the first.
print_redirect() {
  local name
  name="$(name_of "$1")"
  [ "$(printf '%s\n' "${origins[@]}" | sort | grep -m 1 -E "^https://$name(:|\$)")" = "$1" ] || return 0
  printf '\nhttp://%s {\n' "$name"
  print_proof
  printf '\n\thandle {\n\t\tredir %s{uri} permanent\n\t}\n}\n' "$1"
}

# What certbot puts there for Let's Encrypt, and the word a name is checked with.
print_proof() {
  cat <<CADDY

	handle /.well-known/acme-challenge/* {
		root * "$DIR/proof"
		header Turbo-Scheme {scheme}
		header Cache-Control no-store
		file_server
	}
CADDY
}

print_tls() { printf '\ttls "%s/%s.crt" "%s/%s.key"\n' "$CERTS" "$1" "$CERTS" "$1"; }

# The names that the hotel's own file doesn't answer yet, while they are checked.
check_sites() {
  local name site
  for name in $(own_names); do
    for site in "http://$name" "https://$name"; do
      if grep -qxF "$site {" "$DIR/caddy/hotel.caddy" 2>/dev/null; then continue; fi
      if [[ "$site" == https://* ]] && ! has "$name" "$(https_names | paste -sd' ')"; then continue; fi
      printf '%s {\n' "$site"
      [[ "$site" == http://* ]] || print_tls "$name"
      print_proof
      printf '}\n'
    done
  done
}

# Where Cloudflare's proxy comes from: what it says now, or what it said on 2026-12-25.
cloudflare_ranges() {
  local said
  said="$(curl -fsS --max-time 10 https://www.cloudflare.com/ips-v4 2>/dev/null && echo && curl -fsS --max-time 10 https://www.cloudflare.com/ips-v6 2>/dev/null)" || said=""
  if [ -z "$said" ] || grep -qvE '^([0-9a-f.:]+/[0-9]+)?$' <<<"$said"; then
    said="173.245.48.0/20 103.21.244.0/22 103.22.200.0/22 103.31.4.0/22 141.101.64.0/18 108.162.192.0/18 190.93.240.0/20
      188.114.96.0/20 197.234.240.0/22 198.41.128.0/17 162.158.0.0/15 104.16.0.0/13 104.24.0.0/14 172.64.0.0/13 131.0.72.0/22
      2400:cb00::/32 2606:4700::/32 2803:f800::/32 2405:b500::/32 2405:8100::/32 2a06:98c0::/29 2c0f:f248::/32"
  fi
  # shellcheck disable=SC2086
  echo $said
}

# A name for the parts of an address, once each.
title_site() {
  local origin="$1"
  has_origin "$origin" || origins+=("$origin")
  [ -z "$2" ] || title[$origin]="${title[$origin]:-}${title[$origin]:+, }$2"
}

has_origin() {
  local origin
  for origin in "${origins[@]}"; do [ "$origin" != "$1" ] || return 0; done
  return 1
}

# take_whole TITLE ADDRESS: it answers whatever no path is given for, so there is one at an address.
take_whole() {
  local origin
  origin="$(origin_of "$2")"
  if [ -n "${whole[$origin]:-}" ]; then
    PROBLEM="${whole[$origin]} and $1 can't both be at $origin. Give one of them another address."
    return 1
  fi
  whole[$origin]="$1"
  title_site "$origin" "$1"
}

add_page() {
  local origin
  take_whole "$1" "$2" || return 1
  origin="$(origin_of "$2")"
  folder[$origin]="$DIR/www/$3/current" page[$origin]=yes headers[$origin]="$4"
}

# add_pass TITLE ADDRESS PATH TO TO-PATH [LARGEST]: what comes in on the path goes to the program
# there. With another path for it than its own, the one takes the place of the other.
add_pass() {
  local origin path="$3"
  origin="$(origin_of "$2")"
  if [ -z "$path" ]; then take_whole "$1" "$2" || return 1; else title_site "$origin" "$1"; fi
  # The client's page and the gamedata at one address ask for the same twice.
  case $'\n'"${passes[$origin]:-}" in *$'\n'"$path|"*) return 0 ;; esac
  passes[$origin]="${passes[$origin]:-}$path|$4|$5|${6:-}"$'\n'
}

# The addresses there are, once each, after what else a policy allows.
and_origins() {
  local address origin seen=""
  for address in "$@"; do
    [ -n "$address" ] || continue
    origin="$(origin_of "$address")"
    has "$origin" "$seen" || { seen="$seen $origin"; printf ' %s' "$origin"; }
  done
}

only_origins() {
  local origins
  origins="$(and_origins "$@")"
  [ -n "$origins" ] || origins=" 'none'"
  printf '%s' "${origins# }"
}

print_site() {
  local origin="$1" path to to_path largest line

  printf '\n# %s\n%s {\n' "${title[$origin]}" "$origin"
  if [[ "$origin" == https://* ]]; then print_tls "$(name_of "$origin")"; fi
  printf '\theader {\n'
  while IFS= read -r line; do [ -z "$line" ] || printf '\t\t%s\n' "$line"; done <<<"${headers[$origin]:-}"
  if [ -n "${page[$origin]:-}" ] && [[ "$origin" == https://* ]]; then printf '\t\tStrict-Transport-Security "max-age=31536000"\n'; fi
  printf '\t\t-Server\n\t}\n'
  print_proof
  if [ -n "${passes[$origin]:-}" ]; then
    # The visitor's own address, which sign-ins are counted by. Cloudflare says it in a header, which is
    # ignored from anyone else.
    printf '\n\t@cloudflare {\n\t\tremote_ip %s\n\t\theader CF-Connecting-IP *\n\t}\n' "$RANGES"
    printf '\tvars visitor {client_ip}\n\tvars @cloudflare visitor {header.CF-Connecting-IP}\n'
  fi

  while IFS='|' read -r path to to_path largest; do
    [ -n "$to" ] || continue
    if [ -z "$path" ]; then
      printf '\n\thandle {\n'
    elif [ "$path" = "$to_path" ]; then
      printf '\n\thandle %s* {\n' "$path"
    else
      printf '\n\thandle %s/* {\n' "$path"
    fi
    [ -z "$largest" ] || printf '\t\trequest_body {\n\t\t\tmax_size %s\n\t\t}\n' "$largest"
    # In this order, whatever order Caddy has for them.
    printf '\t\troute {\n'
    if [ "$path" != "$to_path" ]; then
      [ -z "$path" ] || printf '\t\t\turi strip_prefix %s\n' "$path"
      [ -z "$to_path" ] || printf '\t\t\trewrite * %s{uri}\n' "$to_path"
    fi
    printf '\t\t\treverse_proxy %s {\n\t\t\t\theader_up X-Forwarded-For {vars.visitor}\n\t\t\t}\n\t\t}\n\t}\n' "$to"
  done <<<"${passes[$origin]:-}"

  if [ -n "${page[$origin]:-}" ]; then
    # What a build names after its contents a browser can keep for good; the rest it asks for again,
    # which costs an answer without a body while nothing changed. And no page in the place of a file
    # that is gone: a browser would keep it as that file.
    cat <<CADDY

	handle /assets/* {
		root * "${folder[$origin]}"
		encode zstd gzip
		@built {
			file
			path_regexp -[A-Za-z0-9_-]{8}\.(js|css|woff2)\$
		}
		@other not {
			file
			path_regexp -[A-Za-z0-9_-]{8}\.(js|css|woff2)\$
		}
		header @built Cache-Control "public, max-age=31536000, immutable"
		header @other Cache-Control no-cache
		file_server
	}

	handle {
		root * "${folder[$origin]}"
		encode zstd gzip
		header Cache-Control no-cache
		try_files {path} /index.html
		file_server
	}
CADDY
  elif [ -n "${folder[$origin]:-}" ]; then
    printf '\n\thandle {\n\t\troot * "%s"\n\t\tfile_server\n\t}\n' "${folder[$origin]}"
  fi
  printf '}\n'
}

# The hotel's own file, in the place of the one its names were checked with.
write_caddy() {
  take_caddy check
  fill_places
  caddy_file | put_caddy hotel || fail "Caddy could not be set up with the hotel's addresses. The full log is in $LOG."
  drop_places
}

# put_caddy NAME: what comes in on standard input is the hotel's file of that name from here on, or
# Caddy goes on as it was and this fails.
put_caddy() {
  local file="$DIR/caddy/$1.caddy" before=""

  # Whatever else this Caddy serves stays.
  if ! grep -qF "import $DIR/caddy/" "$CADDYFILE"; then
    printf '\n%s\nimport %s/caddy/*.caddy\n' "$CADDY_NOTE" "$DIR" >>"$CADDYFILE"
  fi

  if [ -f "$file" ]; then before="$(mktemp)"; cp "$file" "$before"; fi
  cat >"$file"
  chmod 644 "$file"

  if caddy validate --adapter caddyfile --config "$CADDYFILE" >>"$LOG" 2>&1 && systemctl reload-or-restart caddy >>"$LOG" 2>&1; then
    [ -z "$before" ] || rm -f "$before"
    return 0
  fi

  if [ -n "$before" ]; then cp "$before" "$file"; rm -f "$before"; else rm -f "$file"; fi
  systemctl reload-or-restart caddy >>"$LOG" 2>&1 || true
  return 1
}

# Caddy goes on with whatever else it serves.
leave_caddy() {
  local left
  if ! grep -qF "import $DIR/caddy/" "$CADDYFILE" 2>/dev/null; then return 0; fi
  left="$(grep -vxF -e "$CADDY_NOTE" -e "import $DIR/caddy/*.caddy" "$CADDYFILE" || true)"
  printf '%s\n' "$left" >"$CADDYFILE"
  systemctl try-reload-or-restart caddy >>"$LOG" 2>&1 || true
}

take_caddy() {
  [ -f "$DIR/caddy/$1.caddy" ] || return 0
  rm -f "$DIR/caddy/$1.caddy"
  systemctl reload-or-restart caddy >>"$LOG" 2>&1 || true
}
