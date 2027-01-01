# shellcheck shell=bash
# `turbo remove`, for setup.sh, and the r on its review: takes the hotel off this server, to set up a new one
# or to leave nothing of it. Only what the setup made goes. Of the hotel's folder that is the folders below and
# not what else somebody put there, of the databases those it made and not one it was given, and no package, as
# something else here may use it. What is installed is forgotten last, so one that was cut off can be run again.

HOTEL_FOLDERS="server panel site client imager www caddy proof state home"
HOTEL_UNITS="turbo-deploy.timer turbo-deploy.path turbo-deploy.service turbo-server.service turbo-imager.service"

# Only returns when everything is kept.
remove_hotel() {
  local AFTER="" part repo branch made again=()

  made="$(made_databases)"

  heading "Remove everything"
  show_removal
  say ""
  choose AFTER "" \
    "new|Remove all of this, and set up a new hotel" \
    "none|Remove all of this, and the installer too"
  say ""
  prompt "This can't be undone. Type remove to go ahead, or press Enter to keep everything: "
  if [ "${ANSWER,,}" != remove ]; then
    say ""
    say "Nothing was removed."
    return 0
  fi

  # A new one comes from the same repositories, which may be somebody's own.
  for part in server panel site client; do
    repo="${part^^}_REPO" branch="${part^^}_BRANCH"
    again+=(--repo "$part=${!repo}" --branch "$part=${!branch}")
  done
  again+=(--dir "$DIR")

  heading "Removing everything"
  trap cut_off EXIT
  # It is over in a moment, and half a hotel is of no use to anyone.
  trap '' INT
  with_bar remove_everything
  rm -f "$LOG"
  trap - EXIT INT
  say_what_is_left

  if [ "$AFTER" = new ]; then exec bash "$HERE/setup.sh" "${again[@]}"; fi

  rm -rf /usr/local/lib/turbo
  rm -f /usr/local/bin/turbo
  say ""
  say "Everything is removed. To install a hotel again:"
  say ""
  say "  curl -fsSL https://get.nitrodev.co/install.sh | sudo bash"
  exit 0
}

line() { printf '  %-10s %s\n' "$@"; }

cut_off() {
  say ""
  say "Not everything is removed yet. To continue: sudo turbo remove"
}

show_removal() {
  say "This deletes from this server:"
  say ""
  if [ "$INSTALLED" = yes ]; then
    line Hotel "$HOTEL_NAME, with all its settings"
  else
    line Answers "everything you have entered so far"
  fi
  if [ -n "$made" ]; then line Database "${made// /, }, with every player, room and piece of furniture in it"; fi
  if [ -d "$DIR" ]; then line Files "everything of the hotel in $DIR, also what was uploaded"; fi
  if has_user; then line User "$RUN_AS"; fi
  say ""
  say "This stays:"
  say ""
  if [ -n "$DB_MADE_USER" ] && [ -z "$made" ] && database_client >/dev/null && ! start_database; then
    line Database "$DB_MADE_USER, because this server's database doesn't answer"
  fi
  if [ "$DB_WHERE" = own ] && [ -n "$DB_NAME" ] && ! has "$DB_NAME" "$made"; then
    line Database "$DB_NAME on $DB_HOST, which is your own. A new hotel needs an empty one."
  fi
  case "$ASSETS" in sftp | ftps | ftp) line Assets "what is on $ASSETS_HOST" ;; esac
  line Software "Caddy, MariaDB and other packages, which something else may use"
}

# Those the setup made that are still here.
made_databases() {
  local name names=""

  for name in $DB_MADE_USER; do names="$names${names:+, }'$name'"; done
  [ -n "$names" ] && database_client >/dev/null && start_database || return 0
  sql -e "SELECT schema_name FROM information_schema.schemata WHERE schema_name IN ($names)" | paste -sd' '
}

# For with_bar.
remove_everything() {
  local each i

  now 30 10 "Stopping the hotel"
  for each in $HOTEL_UNITS; do
    if [ -f "/etc/systemd/system/$each" ]; then
      # The deploy's own can't be enabled, so not disabled either.
      systemctl disable --quiet "$each" 2>/dev/null || true
      systemctl stop "$each"
    fi
    rm -rf "/etc/systemd/system/$each" "/etc/systemd/system/$each.d"
    systemctl reset-failed "$each" 2>/dev/null || true
  done
  systemctl daemon-reload
  # Such as a deploy in another terminal.
  if has_user && command -v pkill >/dev/null; then
    pkill -KILL -u "$RUN_AS" || true
    for ((i = 0; i < 50; i++)); do
      pgrep -u "$RUN_AS" >/dev/null || break
      sleep 0.1
    done
  fi

  now 40 5 "Deleting the database"
  for each in $made; do
    sql -e "DROP DATABASE IF EXISTS \`$each\`; DROP USER IF EXISTS '$each'@'localhost', '$each'@'127.0.0.1';"
  done

  now 45 2 "Taking the hotel out of the web server"
  leave_caddy

  now 90 20 "Deleting the files"
  # What stays is said afterwards.
  for each in $HOTEL_FOLDERS; do rm -rf --one-file-system "${DIR:?}/$each" || true; done
  rmdir "$DIR" 2>/dev/null || true
  if has_user; then
    # What builds leave there under a name of their own, which the next user can't write.
    find /tmp /var/tmp /dev/shm -xdev -depth -user "$RUN_AS" -delete || true
    userdel "$RUN_AS"
    if getent group "$RUN_AS" >/dev/null; then groupdel "$RUN_AS"; fi
  fi

  now 100 2 "Deleting the settings"
  # A new hotel may well have the same names, and Let's Encrypt gives those five certificates a week.
  if [ "$AFTER" = none ] && [ -d "$LINEAGE" ]; then certbot delete --non-interactive --cert-name turbo || true; fi
  rm -rf "$(dirname "$CONF")"
}

# A folder on a disk of its own is not gone into.
say_what_is_left() {
  local each left=""

  for each in $HOTEL_FOLDERS; do [ ! -e "$DIR/$each" ] || left="$left $DIR/$each"; done
  if [ "$AFTER" = none ] && [ -d "$LINEAGE" ]; then left="$left $LINEAGE"; fi
  [ -n "$left" ] || return 0
  say ""
  say "These could not be deleted, for example because they are on another disk:$left"
}
