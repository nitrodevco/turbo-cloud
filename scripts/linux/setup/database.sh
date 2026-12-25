# shellcheck shell=bash
# The hotel's database, for setup.sh: one made here, or one there is. Sets CONNECTION, which is empty
# when the hotel keeps the one it has.

# Runs SQL as the database's own root, whom it knows by the system's.
sql() { "$(database_client)" --batch --skip-column-names "$@"; }

database_client() { command -v mariadb || command -v mysql; }

ask_database() {
  step "Database"
  CONNECTION=""

  if [ -n "$(setting '.Turbo.Database.ConnectionString')" ]; then
    KEEP_DATABASE=""
    if agree KEEP_DATABASE "The hotel has the database ${DB_NAME:-it was set up with}. Keep it?" yes; then return; fi
  fi

  choose DB_WHERE "" \
    "here|Setup the database for me" \
    "own|Enter details manually"

  if [ "$DB_WHERE" = here ]; then make_database; else use_database; fi

  # A password's own quotes doubled, as the connection string has them.
  CONNECTION="server=$DB_HOST;port=$DB_PORT;user=$DB_USER;password=\"${DB_PASSWORD//\"/\"\"}\";database=$DB_NAME"
}

# Asks nothing: it is the hotel's alone, whatever it is called.
make_database() {
  local i=1

  # A server of either kind that is already here is used, never replaced.
  if ! command -v mariadbd >/dev/null && ! command -v mysqld >/dev/null; then
    with_bar install_packages 100 30 "Installing MariaDB" mariadb-server mariadb-client
  fi
  systemctl start mariadb 2>/dev/null || systemctl start mysql 2>/dev/null || true
  sql -e 'SELECT 1' >/dev/null 2>&1 \
    || fail "The database server here doesn't let root in without a password. Make a database and a user for the hotel yourself, run this again, and enter their details."

  DB_NAME=turbo
  until is_free_database "$DB_NAME"; do i=$((i + 1)) DB_NAME="turbo_$i"; done
  DB_USER="$DB_NAME" DB_PASSWORD="$(openssl rand -hex 24)"

  sql <<SQL
CREATE DATABASE IF NOT EXISTS \`$DB_NAME\` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
CREATE USER IF NOT EXISTS '$DB_USER'@'localhost', '$DB_USER'@'127.0.0.1';
ALTER USER '$DB_USER'@'localhost' IDENTIFIED BY '$DB_PASSWORD', '$DB_USER'@'127.0.0.1' IDENTIFIED BY '$DB_PASSWORD';
GRANT ALL PRIVILEGES ON \`$DB_NAME\`.* TO '$DB_USER'@'localhost';
GRANT ALL PRIVILEGES ON \`$DB_NAME\`.* TO '$DB_USER'@'127.0.0.1';
SQL
  DB_MADE_USER="$DB_USER" DB_HOST=127.0.0.1 DB_PORT="$(sql -e 'SELECT @@port')"

  try_database || fail "The database was made, but the hotel can't use it: $PROBLEM"
  say ""
  say "Created, and the hotel can use it:"
  say ""
  say "  Host       $DB_HOST"
  say "  Port       $DB_PORT"
  say "  Database   $DB_NAME"
  say "  User       $DB_USER"
  say "  Password   $DB_PASSWORD"
  say ""
  say "Copy these if you need them. The hotel keeps them in $SETTINGS."
}

# is_free_database NAME: neither a database nor a user has it, or an earlier run made both and nothing
# came in it.
is_free_database() {
  local databases tables users

  read -r databases tables users < <(sql -e "SELECT
    (SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name = '$1'),
    (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = '$1'),
    (SELECT COUNT(*) FROM mysql.user WHERE User = '$1')")
  [ "$databases$users" = 00 ] || { [ "$1" = "${DB_MADE_USER:-}" ] && [ "$tables" = 0 ]; }
}

use_database() {
  if ! database_client >/dev/null; then
    with_bar install_packages 100 10 "Installing a database client" mariadb-client
  fi

  DB_HOST="${DB_HOST:-127.0.0.1}" DB_PORT="${DB_PORT:-3306}"

  while :; do
    ask DB_HOST "Its address"
    ask DB_PORT "Its port" is_port
    ask DB_NAME "Name of the database"
    ask DB_USER "Name of its user"
    ask_secret DB_PASSWORD "Its password" "${DB_PASSWORD:+keeps the last}"
    if try_database; then break; fi
    [ "$ASKS" = yes ] || fail "The hotel can't use that database: $PROBLEM"
    say "  The hotel can't use it: $PROBLEM"
    say ""
  done

  say "  It works: the hotel can use the database $DB_NAME."
}

# As the hotel will: signs in, and makes and drops a table.
try_database() {
  # What the client says is one line with the reason in it.
  if PROBLEM="$(MYSQL_PWD="$DB_PASSWORD" "$(database_client)" --no-defaults --loose-skip-ssl-verify-server-cert \
    --connect-timeout=10 --protocol=tcp --host="$DB_HOST" --port="$DB_PORT" --user="$DB_USER" "$DB_NAME" \
    --execute='CREATE TABLE turbo_setup_try (id INT); DROP TABLE turbo_setup_try;' 2>&1 </dev/null)"; then
    return 0
  fi
  PROBLEM="${PROBLEM##*$'\n'}"
  return 1
}
