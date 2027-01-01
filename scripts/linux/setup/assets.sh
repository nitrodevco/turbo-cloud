# shellcheck shell=bash
# The asset host, for setup.sh: this server, or another one, which is seen to work by sending a file there
# and loading it from the address players will.

ask_assets() {
  local before="$ASSETS"

  step "Assets"
  say "The furniture, clothing and pictures of the game take up several GB. Players load them from:"
  say ""
  choose ASSETS "" \
    "here|This server (recommended)" \
    "sftp|Another server, over SFTP" \
    "ftps|A web host or CDN, over FTPS" \
    "ftp|A web host or CDN, over FTP" \
    "later|Decide later, in the admin panel under Publish"

  case "$ASSETS" in
    # Its address is asked for with the others.
    here) return 0 ;;
    later) ASSETS_URL=""; return 0 ;;
  esac

  [ "$before" = "$ASSETS" ] || ASSETS_PORT=""
  ASSETS_PORT="${ASSETS_PORT:-$([ "$ASSETS" = sftp ] && echo 22 || echo 21)}" ASSETS_SELF_SIGNED="${ASSETS_SELF_SIGNED:-no}"
  ASSETS_URL="${ASSETS_URL:-${DOMAIN:+https://assets.$DOMAIN}}"

  say ""
  say "How the hotel uploads them. It tries this with a small file, which it removes again."
  say ""
  while :; do
    ask ASSETS_HOST "${ASSETS^^} host"
    ask ASSETS_PORT "Port" is_port
    ask ASSETS_USER "User"
    # The hotel has the last one, sealed: here it can't be read back.
    ask_secret ASSETS_PASSWORD "Password" "${ASSETS_PASSWORD:+keeps the last one}"
    ask ASSETS_FOLDER "Folder to upload to, such as /var/www/assets" is_folder
    ask ASSETS_URL "Web address of that folder, such as https://assets.example.com" is_address

    if try_assets; then ok "Uploaded a file, and it loads from $ASSETS_URL"; return 0; fi
    [ "$ASKS" = yes ] || fail "The asset host: $PROBLEM"
    no "$PROBLEM"
    say ""

    if [ "$ASSETS" = ftps ] && [ "$ASSETS_SELF_SIGNED" = no ] && [[ "$PROBLEM" == *certificate* ]] \
      && agree ASSETS_SELF_SIGNED "It has a certificate that nobody vouches for. Trust it anyway?" no; then
      if try_assets; then ok "Uploaded a file, and it loads from $ASSETS_URL"; return 0; fi
      no "$PROBLEM"
      say ""
    fi

    ASSETS_TAKE_IT=""
    if agree ASSETS_TAKE_IT "Continue anyway, and fix it later in the admin panel under Publish?" no; then return 0; fi
    say ""
  done
}

is_folder() { [[ "$ANSWER" =~ ^/[^\"\\]*$ ]] || { PROBLEM="Enter the whole folder, starting with a /."; return 1; }; }

try_assets() {
  local name file word at path answer options=()

  word="$(openssl rand -hex 16)" name="turbo-check-$(openssl rand -hex 4).txt" file="$(mktemp)"
  printf '%s' "$word" >"$file"
  path="${ASSETS_FOLDER%/}/$name"
  # From the top, as the hotel says it: an ftp address starts at the folder one signs in to.
  at="ftp://$ASSETS_HOST:$ASSETS_PORT/"
  [ "$ASSETS" != sftp ] || at="sftp://$ASSETS_HOST:$ASSETS_PORT"

  case "$ASSETS" in
    # The server remembers the host's key the first time it publishes; there is none to compare yet.
    sftp) options=(--insecure --ftp-create-dirs) ;;
    ftps) options=(--ssl-reqd --ftp-create-dirs) ;;
    ftp) options=(--ftp-create-dirs) ;;
  esac
  if [ "$ASSETS" = ftps ] && [ "$ASSETS_SELF_SIGNED" = yes ]; then options+=(--insecure); fi

  if ! answer="$(assets_curl "${options[@]}" --upload-file "$file" \
    "$at$(jq -rn --arg path "$path" '$path | split("/") | map(@uri) | join("/")')" 2>&1)"; then
    rm -f "$file"
    answer="${answer#*curl: }"
    PROBLEM="Uploading a file failed: ${answer%%$'\n'*}"
    return 1
  fi
  rm -f "$file"

  answer="$(curl -fsSL --max-time 20 "$ASSETS_URL/$name" 2>&1 || true)"

  case "$ASSETS" in
    sftp) assets_curl --insecure --quote "rm \"$path\"" "$at/" --output /dev/null >/dev/null 2>&1 || true ;;
    *) assets_curl "${options[@]}" --quote "DELE $path" "$at" --output /dev/null >/dev/null 2>&1 || true ;;
  esac

  [ "$answer" = "$word" ] && return 0
  PROBLEM="Uploading works, but the file doesn't load from $ASSETS_URL/$name: ${answer##*curl: }"
  # What came back may be a whole page of something else.
  [ "${#PROBLEM}" -le 300 ] || PROBLEM="Uploading works, but $ASSETS_URL shows something else. Is that the right folder?"
  return 1
}

# With the password where no list of programs shows it.
assets_curl() {
  local secret="$ASSETS_USER:$ASSETS_PASSWORD"
  secret="${secret//\\/\\\\}" secret="${secret//\"/\\\"}"
  curl -sS --connect-timeout 15 --max-time 60 --config <(printf 'user = "%s"\n' "$secret") "$@"
}
