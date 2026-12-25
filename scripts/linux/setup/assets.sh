# shellcheck shell=bash
# The asset host's own questions, for setup.sh: how the hotel sends files there, seen to work by
# sending one and loading it from the address players will.

ask_assets() {
  case "$ASSETS" in here | later) return 0 ;; esac

  step "Asset host"
  ASSETS_PORT="${ASSETS_PORT:-$([ "$ASSETS" = sftp ] && echo 22 || echo 21)}" ASSETS_SELF_SIGNED="${ASSETS_SELF_SIGNED:-no}"

  while :; do
    ask ASSETS_HOST "Its ${ASSETS^^} address"
    ask ASSETS_PORT "Its port" is_port
    ask ASSETS_USER "User"
    # The hotel has the last one, sealed: here it can't be read back.
    ask_secret ASSETS_PASSWORD "Password" "${ASSETS_PASSWORD:+keeps the last}"
    ask ASSETS_FOLDER "Folder there that $ASSETS_URL shows" is_folder

    if try_assets; then say "  It works: a file sent there loads from $ASSETS_URL."; return 0; fi
    [ "$ASKS" = yes ] || fail "The asset host: $PROBLEM"
    say "  $PROBLEM"
    say ""

    if [ "$ASSETS" = ftps ] && [ "$ASSETS_SELF_SIGNED" = no ] && [[ "$PROBLEM" == *certificate* ]] \
      && agree ASSETS_SELF_SIGNED "Its certificate isn't one anybody vouches for. Trust it all the same?" no; then
      if try_assets; then say "  It works: a file sent there loads from $ASSETS_URL."; return 0; fi
      say "  $PROBLEM"
      say ""
    fi

    ASSETS_TAKE_IT=""
    if agree ASSETS_TAKE_IT "Go on with it as it is? The panel's Publish page can put it right later." no; then return 0; fi
  done
}

is_folder() { [[ "$ANSWER" =~ ^/[^\"\\]*$ ]] || { PROBLEM="Say the whole folder, from its first /."; return 1; }; }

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
    PROBLEM="Sending a file there failed: ${answer%%$'\n'*}"
    return 1
  fi
  rm -f "$file"

  answer="$(curl -fsSL --max-time 20 "$ASSETS_URL/$name" 2>&1 || true)"

  case "$ASSETS" in
    sftp) assets_curl --insecure --quote "rm \"$path\"" "$at/" --output /dev/null >/dev/null 2>&1 || true ;;
    *) assets_curl "${options[@]}" --quote "DELE $path" "$at" --output /dev/null >/dev/null 2>&1 || true ;;
  esac

  [ "$answer" = "$word" ] && return 0
  PROBLEM="A file goes there, but $ASSETS_URL/$name doesn't show it: ${answer##*curl: }"
  # What came back may be a whole page of something else.
  [ "${#PROBLEM}" -le 300 ] || PROBLEM="A file goes there, but $ASSETS_URL shows something else in its place. Is that the right folder?"
  return 1
}

# With the password where no list of programs shows it.
assets_curl() {
  local secret="$ASSETS_USER:$ASSETS_PASSWORD"
  secret="${secret//\\/\\\\}" secret="${secret//\"/\\\"}"
  curl -sS --connect-timeout 15 --max-time 60 --config <(printf 'user = "%s"\n' "$secret") "$@"
}
