# shellcheck shell=bash
# What the hotel needs on the server, for setup.sh: a user of its own is made, then .NET, Node.js and
# Caddy are looked for, and what is missing is installed. deploy.sh has the exact versions of the first
# two and installs those.

# What a build of the client needs, with the hotel running beside it.
MEMORY_MB=3800
DISK_GB=12

is_installed() { [ "$(dpkg-query --show --showformat='${Status}' "$1" 2>/dev/null)" = "install ok installed" ]; }
has_ufw() { command -v ufw >/dev/null && [[ "$(ufw status)" == "Status: active"* ]]; }

# tool_line NAME "what is here" [what else there is to say]
tool_line() { printf '  %-12s %-12s %s\n' "$1" "${2:-missing}" "${3:-}"; }

# Once: everything of an installed hotel is that user's.
ask_user() {
  step "The hotel's user"
  say "Create a non-root user to run the hotel under"
  say ""

  HOTEL_USER="${HOTEL_USER:-turbo}"
  ask HOTEL_USER "Its name" is_free_user
  RUN_AS="$HOTEL_USER"

  if ! id "$RUN_AS" >/dev/null 2>&1; then
    useradd --system --user-group --home-dir "$DIR/home" --no-create-home --shell /usr/sbin/nologin "$RUN_AS" \
      || fail "The user $RUN_AS could not be made."
  fi
  printf '  \033[32mok\033[0m   %s\n' "$RUN_AS"

  install -d -m 755 /etc/turbo
  remember
}

# One nobody has, or one an earlier run made here.
is_free_user() {
  [[ "$ANSWER" =~ ^[a-z_][a-z0-9_-]{0,30}$ ]] \
    || { PROBLEM="Say a name of small letters, digits, - and _, which starts with a letter."; return 1; }
  if id "$ANSWER" >/dev/null 2>&1; then
    [ "$(getent passwd "$ANSWER" | cut -d: -f6)" = "$DIR/home" ] || { PROBLEM="There is a user $ANSWER already. The hotel needs one of its own."; return 1; }
  elif getent group "$ANSWER" >/dev/null; then
    PROBLEM="There is a group $ANSWER already. Say another name."
    return 1
  fi
}

check_tools() {
  local package dotnet node port_users free memory missing="" swap=no install_caddy=no

  step "What the hotel needs"

  free="$(df --output=avail -BG "$(dirname "$DIR")" | tail -n 1 | tr -dc '0-9')"
  [ "$free" -ge "$DISK_GB" ] || [ -d "$DIR/server" ] \
    || fail "$(dirname "$DIR") has $free GB free. The hotel, what builds it and the client need $DISK_GB."

  # The hotel's own, which are all it uses (deploy.sh), and its user's to run: that user can write them.
  dotnet="$(cd / && as_turbo "$DIR/home/.dotnet/dotnet" --list-sdks 2>/dev/null | sed -n 's/^\(11\.[^ ]*\).*/\1/p' | tail -n 1 || true)"
  node="$(cd / && as_turbo "$DIR/home/.node/bin/node" --version 2>/dev/null || true)"
  tool_line ".NET SDK 11" "$dotnet"
  case "$node" in
    v2[4-9].* | v[3-9][0-9].*) ;;
    *) node="" ;;
  esac
  tool_line "Node.js 24" "$node"

  port_users="$({ ss -Hltnp '( sport = :80 or sport = :443 )' 2>/dev/null || true; } \
    | sed -n 's/.*users:(("\([^"]*\)".*/\1/p' | { grep -vx caddy || true; } | sort -u | paste -sd' ')"
  if [ -n "$port_users" ]; then
    CADDY=no
    tool_line Caddy "" "left out: $port_users has port 80 or 443 here, and stays the web server"
  elif is_installed caddy; then
    CADDY=yes
    tool_line Caddy "$(caddy version 2>/dev/null | cut -d' ' -f1)"
  else
    CADDY=yes install_caddy=yes
    tool_line Caddy ""
  fi

  for package in ca-certificates curl git iproute2 jq openssl procps xz-utils $([ "$CADDY" = no ] || echo certbot); do
    is_installed "$package" || missing="$missing $package"
  done
  [ -z "$missing" ] || tool_line Packages "" "${missing# }"

  memory="$(awk '/^(MemTotal|SwapTotal):/ { total += $2 } END { print int(total / 1024) }' /proc/meminfo)"
  if [ "$memory" -lt "$MEMORY_MB" ] && [ ! -e /swapfile ]; then
    swap=yes
    tool_line Memory "$memory MB" "2 GB of swap will be added: a build of the client takes more"
  fi

  if [ -z "$dotnet" ] || [ -z "$node" ] || [ "$install_caddy$swap" != nono ] || [ -n "$missing" ]; then
    say ""
    GO_ON=""
    agree GO_ON "Install?" yes || fail "The hotel can't run without these. Nothing was installed."
  fi

  : >>"$LOG"
  chmod 600 "$LOG"

  [ "$swap" = no ] || add_swap
  say ""
  # shellcheck disable=SC2086
  with_bar install_tools "$install_caddy" $missing
}

# install_tools yes|no PACKAGE...: with Caddy or without.
install_tools() {
  if [ "$1" = yes ]; then
    add_caddy_repository
    set -- "$@" caddy
  fi
  shift
  # .NET's own dependency has another name in every release: apt takes a pattern for it.
  dpkg-query --show 'libicu[0-9]*' >/dev/null 2>&1 || set -- "$@" '^libicu[0-9]+$'
  [ $# -eq 0 ] || install_packages 50 30 "Installing packages" "$@"

  make_folders
  write_conf
  now 60 5 "Cloning turbo-cloud"
  clone server
  now 100 25 "Installing .NET and Node.js"
  quietly as_turbo bash "$DIR/server/scripts/linux/deploy.sh" --tools
}

# Caddy has packages of its own: https://caddyserver.com/docs/install
add_caddy_repository() {
  local from=https://dl.cloudsmith.io/public/caddy/stable key=/usr/share/keyrings/caddy-stable-archive-keyring.asc

  quietly curl -fsSL --retry 3 -o "$key" "$from/gpg.key"
  say "deb [signed-by=$key] $from/deb/debian any-version main" >/etc/apt/sources.list.d/caddy-stable.list
  chmod a+r "$key" /etc/apt/sources.list.d/caddy-stable.list
}

# install_packages PERCENT SECONDS WHAT PACKAGE...: for with_bar, which apt tells how far it is.
install_packages() {
  local apt=(env DEBIAN_FRONTEND=noninteractive apt-get -o APT::Status-Fd=3)

  now "$1" "$2" "$3"
  shift 3
  echo lists >&3
  quietly "${apt[@]}" update
  echo packages >&3
  quietly "${apt[@]}" install -y --no-install-recommends "$@"
}

add_swap() {
  log "Adding 2 GB of swap"
  if fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile >/dev/null && swapon /swapfile; then
    grep -q '^/swapfile ' /etc/fstab || say "/swapfile none swap sw 0 0" >>/etc/fstab
  else
    rm -f /swapfile
    say "This server doesn't let one be added. Going on without: a build may run out of memory."
  fi
}

make_folders() {
  # Root's, so that the hotel's user can't put anything in the place of what is in it, nor say what
  # the web server does.
  install -d -m 755 "$DIR" "$DIR/caddy" /etc/turbo
  # What the web server reads is open to it. The rest, with the hotel's passwords, is its own.
  install -d -m 755 -o "$RUN_AS" -g "$RUN_AS" "$DIR/www" "$DIR/www/assets"
  install -d -m 750 -o "$RUN_AS" -g "$RUN_AS" "$DIR/home" "$DIR/state"
}

# What a part is called where it comes from.
project_of() {
  case "$1" in
    server) say turbo-cloud ;;
    panel) say turbo-admin ;;
    site) say turbo-web ;;
    client) say nitro-next ;;
  esac
}

# clone PART...: those that aren't here yet.
clone() {
  local part repo branch

  for part in "$@"; do
    repo="${part^^}_REPO" branch="${part^^}_BRANCH"

    install -d -m 750 -o "$RUN_AS" -g "$RUN_AS" "$DIR/$part"
    if [ -e "$DIR/$part/.git" ]; then
      as_turbo git -C "$DIR/$part" remote set-url origin "${!repo}"
      continue
    fi

    # The client's repository has the imager too: a second folder of that clone, on a branch of its own,
    # as each build leaves only the packages it needs itself in its folder.
    if [ "$part" = imager ]; then
      quietly as_turbo git -C "$DIR/client" worktree prune
      quietly as_turbo git -C "$DIR/client" worktree add --quiet --track -B imager "$DIR/imager" "origin/${!branch}"
      continue
    fi

    doing "Cloning $(project_of "$part") from: ${!repo}"
    quietly as_turbo git clone --quiet --branch "${!branch}" "${!repo}" "$DIR/$part"
  done
}
