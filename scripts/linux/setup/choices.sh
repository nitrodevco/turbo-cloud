# shellcheck shell=bash
# What setup.sh asks about the hotel's upkeep and its first rows.

ask_updates() {
  step "Automatic updates"
  choose AUTO_HOTEL "For turbo-cloud, turbo-admin and turbo-web:" \
    "yes|Updates are automatically pulled and deployed, and the hotel restarts by itself" \
    "no|Manual updates, with: sudo turbo deploy"

  # What is installed stays.
  if ! has client "$PARTS"; then
    say ""
    if agree CLIENT "Also install the game client (nitro-react) and its imager (nitro-imager)?" yes; then
      PARTS="$PARTS client imager"
    fi
  fi

  if has client "$PARTS"; then
    say ""
    choose AUTO_CLIENT "For nitro-react and nitro-imager:" \
      "yes|Updates are automatically pulled and deployed" \
      "no|Manual updates, with: sudo turbo deploy client imager"
  fi

  AUTO=""
  if [ "$AUTO_HOTEL" = yes ]; then AUTO="server panel site"; fi
  if has client "$PARTS" && [ "$AUTO_CLIENT" = yes ]; then AUTO="$AUTO client imager"; fi
  AUTO="${AUTO# }"
}

ask_service() {
  step "Running"
  say "The hotel is a service of this server: it is started again whenever it stops, and after each update."
  agree BOOT "Also start it by itself whenever this server starts?" yes || true
}

# The rows a new hotel starts with, a file for each group of them (docs/database.md).
ask_data() {
  local file name about out="" proposed

  step "What the hotel starts with"
  say "These are always filled in, where the hotel has none yet:"
  for file in "$DIR"/server/scripts/sql/fresh-start/*.sql; do
    name="$(basename "$file" .sql)" about="$(about_data "$file")"
    [[ "$about" == *Optional:* ]] || say "  $name"
  done
  say ""

  for file in "$DIR"/server/scripts/sql/fresh-start/*.sql; do
    name="$(basename "$file" .sql)" about="$(about_data "$file")"
    [[ "$about" == *Optional:* ]] || continue
    proposed=yes
    if has "-$name" "${DATA//,/ }"; then proposed=no; fi
    WANTS=""
    agree WANTS "${about%% Optional:*} Fill in $name?" "$proposed" || out="$out,-$name"
  done

  DATA="${out#,}"
  DATA="${DATA:-all}"
}

# The first paragraph of a file's comments.
about_data() { awk '/^-- / { sub(/^-- /, ""); text = text (text == "" ? "" : " ") $0; next } { exit } END { print text }' "$1"; }
