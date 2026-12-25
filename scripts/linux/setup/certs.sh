# shellcheck shell=bash
# The certificates of the hotel's names, for setup.sh and `turbo cert`. The hotel has its own, with
# Cloudflare's proxy in front of it too: with SSL/TLS on Full (strict) Cloudflare checks them as a
# browser would. They are Let's Encrypt's, which opens each name over the web and has to find what certbot
# put in the hotel's proof folder: Cloudflare passes that on. certbot renews them too, by a timer of its
# own, and hands each new one over with `turbo cert take`. Caddy reads one for each name in CERTS.
#
# It needs ask.sh and addresses.sh.

CERTS=/etc/turbo/certs
LINEAGE=/etc/letsencrypt/live/turbo
# Of a certificate that only fills the place until there is a real one.
PLACEHOLDER="Turbo placeholder"

# --- What Caddy reads.

cert_says() { openssl x509 -in "$1" -noout "${@:2}" 2>/dev/null; }
is_placeholder() { [[ "$(cert_says "$CERTS/$1.crt" -subject)" == *"$PLACEHOLDER"* ]]; }
covers() { [[ "$(cert_says "$1" -checkhost "$2")" == *" does match "* ]]; }
ends() { date -d "$(cert_says "$1" -enddate | cut -d= -f2)" +%s; }

# place NAME CERTIFICATE KEY: only root and the web server read the key.
place() {
  install -m 640 -o root -g caddy "$2" "$CERTS/$1.crt.new"
  install -m 640 -o root -g caddy "$3" "$CERTS/$1.key.new"
  mv -f "$CERTS/$1.key.new" "$CERTS/$1.key"
  mv -f "$CERTS/$1.crt.new" "$CERTS/$1.crt"
}

# Caddy doesn't start on a file that isn't there, so a name without a certificate has one nobody trusts.
fill_places() {
  local name work

  install -d -m 750 -o root -g caddy "$CERTS"
  for name in $(https_names); do
    if [ -s "$CERTS/$name.crt" ] && [ -s "$CERTS/$name.key" ]; then continue; fi
    work="$(mktemp -d)"
    openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -days 3650 -subj "/CN=$PLACEHOLDER" \
      -addext "subjectAltName=DNS:$name" -keyout "$work/key" -out "$work/crt" >>"$LOG" 2>&1 || fail "openssl made no certificate. See $LOG."
    place "$name" "$work/crt" "$work/key"
    rm -rf "$work"
  done
}

# take_certificate CERTIFICATE KEY: for every name it is good for. Fails with those it isn't in PROBLEM.
take_certificate() {
  local name left=""

  for name in $(https_names); do
    if covers "$1" "$name"; then place "$name" "$1" "$2"; else left="$left $name"; fi
  done
  systemctl reload-or-restart caddy >>"$LOG" 2>&1 || true
  [ -z "$left" ] || { PROBLEM="There is no certificate for$left."; return 1; }
}

# --- Where they come from.

first_certificates() {
  local name

  [ "$CADDY" = yes ] && [ -n "$(https_names)" ] || return 0

  step "Certificates"
  say "From Let's Encrypt, for each of those names. The hotel renews them by itself. By going on you agree to"
  say "its terms: https://letsencrypt.org/repository/"
  say ""

  while :; do
    log "Getting them"
    if get_certificates --keep-until-expiring; then
      for name in $(https_names); do printf '  \033[32mok\033[0m   %s\n' "$name"; done
      return 0
    fi

    say ""
    say "  $PROBLEM"
    say ""
    if [ "$ASKS" = no ]; then say "Going on. To try again later: sudo turbo cert renew"; return 0; fi
    prompt "Press Enter to try again, or type s to go on without: "
    case "$ANSWER" in [sS]*) return 0 ;; esac
    say ""
  done
}

# get_certificates --keep-until-expiring | --force-renewal: only what is missing or ends soon, or all of
# them anew. Fails with the reason in PROBLEM.
get_certificates() {
  local said name own left="" names=()

  # Let's Encrypt lets a name fail five times an hour, so it isn't asked for one that can't work. One that
  # has a certificate stays with the others.
  own="$(own_addresses)"
  for name in $(https_names); do
    if name_leads_here "$name" "$own" || ! is_placeholder "$name"; then
      names+=(--domain "$name")
    else
      left="$left"$'\n'"    $name: $PROBLEM"
    fi
  done
  [ "${#names[@]}" -gt 0 ] || { PROBLEM="None of the names can get one yet.$left"; return 1; }

  if ! said="$(certbot certonly --non-interactive --agree-tos --register-unsafely-without-email --cert-name turbo \
    --renew-with-new-domains --allow-subset-of-names --deploy-hook "/usr/local/bin/turbo cert take" \
    --webroot --webroot-path "$DIR/proof" "$1" "${names[@]}" 2>&1 </dev/null | tee -a "$LOG")"; then
    PROBLEM="Let's Encrypt gave none.$(why_none "$said")$left"
    return 1
  fi
  systemctl enable --quiet --now certbot.timer

  take_certificate "$LINEAGE/fullchain.pem" "$LINEAGE/privkey.pem" || { PROBLEM="$PROBLEM${left:-$(why_none "$said")}"; return 1; }
}

# What it says of each name, or else its last words. The whole of it is in the log.
why_none() {
  local each
  each="$(awk '/^ *Domain: / { name = $2 } /^ *Detail: / { sub(/^ *Detail: /, ""); print "    " name ": " $0 }' <<<"$1")"
  [ -n "$each" ] || each="$(grep -v -e '^ *$' -e '^- -' -e '^Saving debug log' -e '^Ask for help' <<<"$1" | tail -n 4 | sed 's/^/    /')"
  printf '\n%s\n    All it said: %s' "$each" "$LOG"
}

# --- turbo cert.

cert_status() {
  local name file until days

  say "From Let's Encrypt, renewed by themselves well before they end. For new ones now: sudo turbo cert renew"
  say ""
  printf '%-34s %-22s %s\n' NAME "GOOD UNTIL" "OVER THE INTERNET"
  for name in $(https_names); do
    file="$CERTS/$name.crt" until="none yet"
    if [ -s "$file" ] && ! is_placeholder "$name"; then
      days=$((($(ends "$file") - $(date +%s)) / 86400))
      until="$(date -d "@$(ends "$file")" +%F) ($days days)"
    fi
    if name_is_safe "$name"; then PROBLEM="ok${BEHIND:+, through Cloudflare}"; fi
    printf '%-34s %-22s %s\n' "$name" "$until" "$PROBLEM"
  done
  say ""
  say "Cloudflare's SSL/TLS mode has to be Full (strict): it only checks these then."
}

# name_is_safe NAME: whether a browser gets this server's word there over https.
name_is_safe() {
  if fetch https "$1" && is_check_word "$BODY" && [ "$OVER" = https ] && ! is_placeholder "$1"; then return 0; fi
  if [ -n "$BEHIND" ] && [ "$CODE" != 526 ]; then is_strict "$1"; return; fi
  if is_placeholder "$1"; then PROBLEM="has no certificate yet"; else PROBLEM="$(why "$CODE")"; fi
  return 1
}

renew_certs() {
  log "Getting new ones"
  get_certificates --force-renewal || fail "$PROBLEM"
  say "They are good for $(cert_days) days, and renewed by themselves before that."
}

# The days until the first of them ends, or nothing without any.
cert_days() {
  local name first="" end
  for name in $(https_names); do
    if [ ! -s "$CERTS/$name.crt" ] || is_placeholder "$name"; then echo none; return; fi
    end="$(ends "$CERTS/$name.crt")"
    if [ -z "$first" ] || [ "$end" -lt "$first" ]; then first="$end"; fi
  done
  [ -z "$first" ] || echo $(((first - $(date +%s)) / 86400))
}
