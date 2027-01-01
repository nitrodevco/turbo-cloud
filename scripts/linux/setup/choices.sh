# shellcheck shell=bash
# What setup.sh asks about the hotel's upkeep and its first rows.

ask_updates() {
  step "Automatic updates"
  choose AUTO_HOTEL "For turbo-cloud, turbo-admin and turbo-web:" \
    "yes|Updates are automatically pulled and deployed, and the hotel restarts by itself" \
    "no|Manual updates, with: sudo turbo deploy"

  if has client "$PARTS"; then
    say ""
    if [ -f "$DIR/www/client/current/index.html" ]; then
      say "nitro-react's are in the admin panel: Client > Releases > Auto deploy."
      choose AUTO_CLIENT "For nitro-imager:" \
        "yes|Updates are automatically pulled and deployed" \
        "no|Manual updates, with: sudo turbo deploy imager"
    else
      choose AUTO_CLIENT "For nitro-react and nitro-imager:" \
        "yes|Updates are automatically pulled and deployed, and whoever is in the game is reconnected" \
        "no|Manual updates, with: sudo turbo deploy client imager"
    fi
  fi

  AUTO=""
  if [ "$AUTO_HOTEL" = yes ]; then AUTO="server panel site"; fi
  if has client "$PARTS" && [ "$AUTO_CLIENT" = yes ]; then AUTO="$AUTO client imager"; fi
  AUTO="${AUTO# }"

  say ""
  agree BOOT "Start the hotel automatically when this server starts?" yes || true
}

# The rows a new hotel starts with, a file for each group of them (docs/database.md), and whether the server
# takes in Habbo's own by itself, which it does as it runs (Turbo:Gamedata:FillNewHotel).
ask_data() {
  local file name about state each needed=() optional=() wanted out=""

  step "Starting data"
  say "A new hotel starts with this. The ones with a box are optional. What a hotel has already stays as it is."

  for file in "$DIR"/server/scripts/sql/fresh-start/*.sql; do
    name="$(basename "$file" .sql)" about="$(about_data "$file")"
    if [[ "$about" == *Optional:* ]]; then
      about="${about%% Optional:*}" state=yes
      if has "-$name" "${DATA//,/ }"; then state=no; fi
      optional+=("$name|${about%.}|$state")
    else
      # Its first sentence, without the name that may be before it: "Pets: the breeds of each type".
      about="${about%%. *}" about="${about#*: }" about="${about^}"
      needed+=("$name|${about%.}|always")
    fi
  done
  # Not proposed for a hotel that runs already: whoever has it may have filled it another way.
  if [ -z "$FILL" ]; then FILL="$([ "$INSTALLED" = yes ] && say no || say yes)"; fi
  tick wanted "${needed[@]}" "${optional[@]}" "habbo|Habbo's furniture, clothing, texts and pictures, downloaded while the hotel runs|$FILL"

  if has habbo "$wanted"; then FILL=yes; else FILL=no; fi
  for each in "${optional[@]}"; do
    name="${each%%|*}"
    has "$name" "$wanted" || out="$out,-$name"
  done
  DATA="${out#,}"
  DATA="${DATA:-all}"
}

# The first paragraph of a file's comments.
about_data() { awk '/^-- / { sub(/^-- /, ""); text = text (text == "" ? "" : " ") $0; next } { exit } END { print text }' "$1"; }
