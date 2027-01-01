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

# Whether the hotel's user was made, and is not somebody else's of that name.
has_user() { [ "$(getent passwd "$RUN_AS" | cut -d: -f6)" = "$DIR/home" ]; }

# Once: everything of an installed hotel is that user's.
ask_user() {
  step "Server user"
  say "Create a non-root user to run the hotel under. Nobody can sign in with it."
  say ""

  HOTEL_USER="${HOTEL_USER:-turbo}"
  ask HOTEL_USER "User name" is_free_user
  RUN_AS="$HOTEL_USER"

  if ! id "$RUN_AS" >/dev/null 2>&1; then
    useradd --system --user-group --home-dir "$DIR/home" --no-create-home --shell /usr/sbin/nologin "$RUN_AS" \
      || fail "The user $RUN_AS could not be made."
  fi
  ok "$RUN_AS"

  install -d -m 755 /etc/turbo
  write_conf
}

# One nobody has, or one an earlier run made here.
is_free_user() {
  [[ "$ANSWER" =~ ^[a-z_][a-z0-9_-]{0,30}$ ]] \
    || { PROBLEM="A user name starts with a small letter, and has only small letters, digits, - and _."; return 1; }
  if id "$ANSWER" >/dev/null 2>&1; then
    [ "$(getent passwd "$ANSWER" | cut -d: -f6)" = "$DIR/home" ] || { PROBLEM="This server already has a user $ANSWER. Enter a new name."; return 1; }
  elif getent group "$ANSWER" >/dev/null; then
    PROBLEM="This server already has a group $ANSWER. Enter another name."
    return 1
  fi
}

check_tools() {
  local package dotnet node port_users free memory found missing="" swap=no install_caddy=no

  free="$(df --output=avail -BG "$(dirname "$DIR")" | tail -n 1 | tr -dc '0-9')"
  [ "$free" -ge "$DISK_GB" ] || [ -d "$DIR/server" ] \
    || fail "This server has $free GB of disk space left, and a hotel needs $DISK_GB GB."

  # The hotel's own, which are all it uses (deploy.sh), and its user's to run: that user can write them.
  dotnet="$(cd / && as_turbo "$DIR/home/.dotnet/dotnet" --list-sdks 2>/dev/null | sed -n 's/^\(11\.[^ ]*\).*/\1/p' | tail -n 1 || true)"
  node="$(cd / && as_turbo "$DIR/home/.node/bin/node" --version 2>/dev/null || true)"
  found="$(tool_line ".NET SDK 11" "$dotnet")"
  case "$node" in
    v2[4-9].* | v[3-9][0-9].*) ;;
    *) node="" ;;
  esac
  found+=$'\n'"$(tool_line "Node.js 24" "$node")"

  port_users="$({ ss -Hltnp '( sport = :80 or sport = :443 )' 2>/dev/null || true; } \
    | sed -n 's/.*users:(("\([^"]*\)".*/\1/p' | { grep -vx caddy || true; } | sort -u | paste -sd' ')"
  if [ -n "$port_users" ]; then
    CADDY=no
    found+=$'\n'"$(tool_line Caddy "not needed" "$port_users is this server's web server already")"
  elif is_installed caddy; then
    CADDY=yes
    found+=$'\n'"$(tool_line Caddy "$(caddy version 2>/dev/null | cut -d' ' -f1)")"
  else
    CADDY=yes install_caddy=yes
    found+=$'\n'"$(tool_line Caddy "")"
  fi

  for package in ca-certificates curl git iproute2 jq openssl procps xz-utils $([ "$CADDY" = no ] || echo certbot); do
    is_installed "$package" || missing="$missing $package"
  done
  [ -z "$missing" ] || found+=$'\n'"$(tool_line Packages "" "${missing# }")"

  memory="$(awk '/^(MemTotal|SwapTotal):/ { total += $2 } END { print int(total / 1024) }' /proc/meminfo)"
  if [ "$memory" -lt "$MEMORY_MB" ] && [ ! -e /swapfile ]; then
    swap=yes
    found+=$'\n'"$(tool_line Memory "$memory MB" "low, so 2 GB of swap is added for building the client")"
  fi

  if [ -z "$dotnet" ] || [ -z "$node" ] || [ "$install_caddy$swap" != nono ] || [ -n "$missing" ]; then
    step "Required software"
    say "$found"
    say ""
    GO_ON=""
    agree GO_ON "Install what is missing?" yes || fail "The hotel can't run without it, so this stops here. Nothing was installed."
  elif [ "$STEPS" -gt 0 ] && [ -z "$SETUP_STATE" ]; then
    step "Required software"
    say "$found"
  else
    STEP=$((STEP + 1))
    say ""
    say "Checking the software the hotel needs"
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
    say "This server doesn't allow swap. Continuing without it, so building the client may run out of memory."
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
  local part repo branch answered

  for part in "$@"; do
    repo="${part^^}_REPO" branch="${part^^}_BRANCH" answered=0
    branch="${!branch}"

    install -d -m 750 -o "$RUN_AS" -g "$RUN_AS" "$DIR/$part"
    if [ -e "$DIR/$part/.git" ]; then
      as_turbo git -C "$DIR/$part" remote set-url origin "${!repo}"
      continue
    fi

    # The client's repository has the imager too: a second folder of that clone, on a branch of its own,
    # as each build leaves only the packages it needs itself in its folder.
    if [ "$part" = imager ]; then
      quietly as_turbo git -C "$DIR/client" worktree prune
      quietly as_turbo git -C "$DIR/client" worktree add --quiet --track -B imager "$DIR/imager" "origin/$branch"
      continue
    fi

    doing "Cloning $(project_of "$part") from: ${!repo}"
    # A repository without the branch stable, such as a fork, has its newest in main (deploy.sh).
    if [ "$branch" = stable ]; then
      as_turbo git ls-remote --exit-code --heads "${!repo}" refs/heads/stable >/dev/null 2>&1 || answered=$?
      [ "$answered" -ne 2 ] || branch=main
    fi
    quietly as_turbo git clone --quiet --branch "$branch" "${!repo}" "$DIR/$part"
  done
}
