# shellcheck shell=bash
# Saying and asking, for setup.sh. An answer goes in the variable of its name, and what that already
# holds (the last answer, or what is proposed) is taken for a plain Enter. With --answers nothing is
# asked: what the variables hold is the answer, and one that can't be used ends it.

say() { printf '%s\n' "$*"; }
step() { printf '\n\033[1m%s\033[0m\n\n' "$*"; }
log() { printf '==> %s\n' "$*"; }
fail() { printf '\nERROR: %s\n' "$*" >&2; exit 1; }
has() { case " $2 " in *" $1 "*) return 0 ;; *) return 1 ;; esac; }

# Everything a command says goes in the log; here only when it fails.
quietly() {
  "$@" >>"$LOG" 2>&1 </dev/null || fail "This failed: $*
$(tail -n 30 "$LOG")

The whole log: $LOG. Once that is solved, run this again: it goes on where it ended."
}

# On the terminal, as a pipe the script came through may be what standard input has.
prompt() {
  printf '%s' "$1" >/dev/tty
  IFS= read -r ANSWER </dev/tty || fail "Nobody is here to answer. Run it on a terminal, or with --answers (see --help)."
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

# The same for something nobody should read over a shoulder. "$3" is what a plain Enter does.
ask_secret() {
  local name="$1" question="$2" check="${4:-is_given}"

  while :; do
    ANSWER=""
    if [ "$ASKS" = yes ]; then
      printf '%s%s: ' "$question" "${3:+ [Enter $3]}" >/dev/tty
      IFS= read -rs ANSWER </dev/tty || fail "Nobody is here to answer."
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
    [ "$ASKS" = yes ] || fail "$name in the answers: say yes or no."
    say "  Say y or n."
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
    if [ "$ASKS" = yes ]; then prompt "Which [$now]: "; else ANSWER="$now"; fi
    ANSWER="${ANSWER:-$now}"
    if [[ "$ANSWER" =~ ^[0-9]+$ ]] && [ "$ANSWER" -ge 1 ] && [ "$ANSWER" -le $# ]; then break; fi
    say "  Say a number, 1 to $#."
  done

  [ "$ASKS" = yes ] || [ -z "${!name:-}" ] || [ "${!name}" = "${!ANSWER%%|*}" ] || fail "$name in the answers can't be ${!name}."
  option="${!ANSWER}"
  printf -v "$name" '%s' "${option%%|*}"
}

# --- Checks.

is_given() { [ -n "$ANSWER" ] || { PROBLEM="This is needed."; return 1; }; }

# A dash takes away what was there.
is_optional() { [ "$ANSWER" != - ] || ANSWER=""; }

is_port() { [[ "$ANSWER" =~ ^[0-9]{1,5}$ ]] && [ "$ANSWER" -ge 1 ] && [ "$ANSWER" -le 65535 ] || { PROBLEM="That is no port."; return 1; }; }

is_domain() {
  ANSWER="${ANSWER,,}" ANSWER="${ANSWER#http*://}" ANSWER="${ANSWER%%/*}"
  [[ "$ANSWER" =~ ^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$ ]] \
    || { PROBLEM="Say a domain, such as example.com."; return 1; }
}

# As a browser has it. One typed without https:// has it.
is_address() {
  case "$ANSWER" in "" | *://*) ;; *) ANSWER="https://$ANSWER" ;; esac
  while [[ "$ANSWER" == */ ]]; do ANSWER="${ANSWER%/}"; done
  [[ "$ANSWER" =~ ^(https?)://([A-Za-z0-9.-]+)(:[0-9]+)?(/[A-Za-z0-9._~/-]*)?$ ]] \
    || { PROBLEM="Say a web address, such as https://example.com."; return 1; }
  ANSWER="${BASH_REMATCH[1]}://${BASH_REMATCH[2],,}${BASH_REMATCH[3]}${BASH_REMATCH[4]}"
}

is_optional_address() { is_optional; [ -z "$ANSWER" ] || is_address; }

# The part that is there has the address for itself.
is_page_address() {
  is_address || return 1
  [ -z "$(path_of "$ANSWER")" ] || { PROBLEM="It needs an address of its own, without anything after the name: $(origin_of "$ANSWER")"; return 1; }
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
    || { PROBLEM="Say an address that starts with wss://, such as wss://example.com/ws."; return 1; }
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
