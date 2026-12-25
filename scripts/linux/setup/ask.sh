# shellcheck shell=bash
# Saying and asking, for setup.sh. An answer goes in the variable of its name, and what that already
# holds (the last answer, or what is proposed) is taken for a plain Enter. With --answers nothing is
# asked: what the variables hold is the answer, and one that can't be used ends it.

say() { printf '%s\n' "$*"; }
heading() { printf '\n\033[1;36m%s\033[0m\n\n' "$*"; }
ok() { printf '  \033[32mok\033[0m   %s\n' "$*"; }
no() { printf '  \033[31mno\033[0m   %s\n' "$*"; }
log() { printf '==> %s\n' "$*"; }
fail() { printf '\nERROR: %s\n' "$*" >&2; exit 1; }
has() { case " $2 " in *" $1 "*) return 0 ;; *) return 1 ;; esac; }

# The heading of a question, with its number while all STEPS of them are asked.
step() {
  if [ "${STEPS:-0}" -eq 0 ]; then heading "$1"; return; fi
  STEP=$((STEP + 1))
  heading "Step $STEP of $STEPS: $1"
}

# Everything a command says goes in the log; here only when it fails.
quietly() {
  "$@" >>"$LOG" 2>&1 </dev/null || fail "This command failed: $*
$(tail -n 30 "$LOG")

The full log is in $LOG. Once it is fixed, continue with: sudo turbo setup"
}

# On the terminal, as a pipe the script came through may be what standard input has.
prompt() {
  printf '%s' "$1" >/dev/tty
  IFS= read -r ANSWER </dev/tty || fail "There is no terminal to ask you anything on. Run this in one, or with --answers (see --help)."
  ANSWER="${ANSWER#"${ANSWER%%[![:space:]]*}"}"
  ANSWER="${ANSWER%"${ANSWER##*[![:space:]]}"}"
}

# ask NAME "question" [check]: until the check takes the answer. A check is given it in ANSWER, may
# put it right there, and says in PROBLEM why not.
ask() {
  local name="$1" question="$2" check="${3:-is_given}"

  while :; do
    if [ "$ASKS" = yes ]; then prompt "$question${!name:+ [${!name}]}: "; else ANSWER=""; fi
    ANSWER="${ANSWER:-${!name:-}}" PROBLEM=""
    if "$check"; then break; fi
    [ "$ASKS" = yes ] || fail "$name in the answers: $PROBLEM"
    say "  $PROBLEM"
  done

  printf -v "$name" '%s' "$ANSWER"
}

# The same for something nobody should read over a shoulder. "$3" is what a plain Enter does, if anything.
ask_secret() {
  local name="$1" question="$2" check="${4:-is_given}"

  while :; do
    ANSWER=""
    if [ "$ASKS" = yes ]; then
      printf '%s (hidden while you type%s): ' "$question" "${3:+, Enter $3}" >/dev/tty
      IFS= read -rs ANSWER </dev/tty || fail "There is no terminal to ask you anything on."
      printf '\n' >/dev/tty
    fi
    ANSWER="${ANSWER:-${!name:-}}" PROBLEM=""
    if "$check"; then break; fi
    [ "$ASKS" = yes ] || fail "$name in the answers: $PROBLEM"
    say "  $PROBLEM"
  done

  printf -v "$name" '%s' "$ANSWER"
}

# agree NAME "question" yes|no: true for yes. The last word is what is proposed the first time.
agree() {
  local name="$1" proposed="${!1:-$3}" hint="[Y/n]"

  [ "$proposed" = yes ] || hint="[y/N]"

  while :; do
    if [ "$ASKS" = yes ]; then prompt "$2 $hint "; else ANSWER=""; fi
    case "${ANSWER:-$proposed}" in
      [yY] | [yY][eE][sS]) printf -v "$name" yes; return 0 ;;
      [nN] | [nN][oO]) printf -v "$name" no; return 1 ;;
    esac
    [ "$ASKS" = yes ] || fail "$name in the answers has to be yes or no."
    say "  Please answer y or n."
  done
}

# choose NAME "question" "word|what it is"...: a number on the terminal, the word in the answers.
choose() {
  local name="$1" question="$2" option i=0 now=1
  shift 2

  [ -z "$question" ] || say "$question"
  for option in "$@"; do
    i=$((i + 1))
    if [ "${option%%|*}" = "${!name:-}" ]; then now=$i; fi
    say "  $i) ${option#*|}"
  done

  while :; do
    if [ "$ASKS" = yes ]; then prompt "Enter a number [$now]: "; else ANSWER="$now"; fi
    ANSWER="${ANSWER:-$now}"
    if [[ "$ANSWER" =~ ^[0-9]+$ ]] && [ "$ANSWER" -ge 1 ] && [ "$ANSWER" -le $# ]; then break; fi
    say "  Please enter a number from 1 to $#."
  done

  [ "$ASKS" = yes ] || [ -z "${!name:-}" ] || [ "${!name}" = "${!ANSWER%%|*}" ] || fail "$name in the answers can't be ${!name}."
  option="${!ANSWER}"
  printf -v "$name" '%s' "${option%%|*}"
}

# tick NAME "word|what it is|always, yes or no"...: one list, in which the space bar puts what isn't
# always there on or off. NAME gets the words that are on.
tick() {
  local name="$1" words=() texts=() states=() free=() longest=0 now=-1 i key rest
  shift

  for i in "$@"; do
    words+=("${i%%|*}") states+=("${i##*|}")
    i="${i#*|}" texts+=("${i%|*}")
    [ "${#words[-1]}" -le "$longest" ] || longest=${#words[-1]}
    [ "${states[-1]}" = always ] || free+=("$((${#words[@]} - 1))")
  done
  measure

  if [ "$ASKS" = yes ] && [ "${#free[@]}" -gt 0 ]; then
    now=0
    say "Tab or the arrow keys move, the space bar checks or unchecks, Enter continues."
    say ""
    show_ticks
    while :; do
      IFS= read -rsn1 key </dev/tty || fail "There is no terminal to ask you anything on."
      # The arrows are three characters, as is Shift and Tab.
      if [ "$key" = $'\e' ]; then IFS= read -rsn2 -t 0.2 rest </dev/tty || true; key="$key$rest"; fi
      case "$key" in
        "") break ;;
        " ") i=${free[now]}; if [ "${states[i]}" = yes ]; then states[i]=no; else states[i]=yes; fi ;;
        $'\t' | $'\e[B' | $'\eOB') now=$(((now + 1) % ${#free[@]})) ;;
        $'\e[Z' | $'\e[A' | $'\eOA') now=$(((now + ${#free[@]} - 1) % ${#free[@]})) ;;
        *) continue ;;
      esac
      printf '\033[%dA\033[J' "${#words[@]}"
      show_ticks
    done
    now=-1
    printf '\033[%dA\033[J' "${#words[@]}"
  fi
  show_ticks

  printf -v "$name" ''
  for i in "${free[@]}"; do [ "${states[i]}" = no ] || printf -v "$name" '%s' "${!name}${!name:+ }${words[i]}"; done
}

# The list of `tick` as it is, each on one line: it is drawn over by going up as many.
show_ticks() {
  local i box line

  for i in "${!words[@]}"; do
    case "${states[i]}" in yes) box="[*]" ;; no) box="[ ]" ;; *) box="" ;; esac
    printf -v line '%-3s %-*s  %s' "$box" "$longest" "${words[i]}" "${texts[i]}"
    line="${line:0:WIDE-3}"
    if [ "$now" -ge 0 ] && [ "$i" = "${free[now]}" ]; then printf '> \033[7m%s\033[0m\n' "$line"; else printf '  %s\n' "$line"; fi
  done
}

# How wide the terminal is, in WIDE. Bash puts that in COLUMNS after a command, though not in a pipe's
# shell. Not stty: until setup asks its first question sudo has it in the terminal's background, where
# Ubuntu 26.04 stops stty, and then never wakes it.
measure() {
  shopt -s checkwinsize
  (:)
  WIDE="${COLUMNS:-}"
  [[ "$WIDE" =~ ^[1-9][0-9]+$ ]] || WIDE=80
}

# --- Checks.

is_given() { [ -n "$ANSWER" ] || { PROBLEM="This can't be empty."; return 1; }; }

# A dash takes away what was there.
is_optional() { [ "$ANSWER" != - ] || ANSWER=""; }

is_port() { [[ "$ANSWER" =~ ^[0-9]{1,5}$ ]] && [ "$ANSWER" -ge 1 ] && [ "$ANSWER" -le 65535 ] || { PROBLEM="A port is a number from 1 to 65535."; return 1; }; }

is_domain() {
  ANSWER="${ANSWER,,}" ANSWER="${ANSWER#http*://}" ANSWER="${ANSWER%%/*}"
  [[ "$ANSWER" =~ ^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$ ]] \
    || { PROBLEM="That isn't a domain. Enter one such as example.com."; return 1; }
}

# As a browser has it. One typed without https:// has it.
is_address() {
  case "$ANSWER" in "" | *://*) ;; *) ANSWER="https://$ANSWER" ;; esac
  while [[ "$ANSWER" == */ ]]; do ANSWER="${ANSWER%/}"; done
  [[ "$ANSWER" =~ ^(https?)://([A-Za-z0-9.-]+)(:[0-9]+)?(/[A-Za-z0-9._~/-]*)?$ ]] \
    || { PROBLEM="That isn't a web address. Enter one such as https://example.com."; return 1; }
  ANSWER="${BASH_REMATCH[1]}://${BASH_REMATCH[2],,}${BASH_REMATCH[3]}${BASH_REMATCH[4]}"
}

is_optional_address() { is_optional; [ -z "$ANSWER" ] || is_address; }

# The part that is there has the address for itself.
is_page_address() {
  is_address || return 1
  [ -z "$(path_of "$ANSWER")" ] || { PROBLEM="This one can't have a path. Enter one such as $(origin_of "$ANSWER")"; return 1; }
}

is_game_address() {
  case "$ANSWER" in
    wss://* | ws://*) ;;
    https://*) ANSWER="wss://${ANSWER#https://}" ;;
    http://*) ANSWER="ws://${ANSWER#http://}" ;;
    *://*) ;;
    ?*) ANSWER="wss://$ANSWER" ;;
  esac
  [[ "$ANSWER" =~ ^wss?://[A-Za-z0-9.-]+(:[0-9]+)?(/[A-Za-z0-9._~/-]*)?$ ]] \
    || { PROBLEM="A websocket address starts with wss://, such as wss://example.com/ws."; return 1; }
}

# --- Addresses.

# Without the path, and https for a wss one: https://play.example.com
origin_of() {
  local address="${1/#ws/http}" scheme rest
  scheme="${address%%://*}" rest="${address#*://}"
  printf '%s://%s' "$scheme" "${rest%%/*}"
}

# After the name, without a last /; nothing when there is none.
path_of() {
  local rest="${1#*://}"
  case "$rest" in */*) rest="/${rest#*/}"; printf '%s' "${rest%/}" ;; esac
}

name_of() {
  local rest="${1#*://}"
  rest="${rest%%/*}"
  printf '%s' "${rest%%:*}"
}
