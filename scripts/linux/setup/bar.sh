# shellcheck shell=bash
# The bar that shows how far an install is, for setup.sh. What it runs says on descriptor 3 where it
# is; all it prints goes in the log, and what went wrong comes on the screen once it has ended.

# with_bar FUNCTION [ARGUMENT...]: in a shell of its own, so what it sets is gone after it.
with_bar() {
  local said ended

  said="$(mktemp)"
  # Bash puts the terminal's width in COLUMNS after a command, though not in a pipe's shell. Not stty:
  # until setup asks its first question sudo has it in the terminal's background, where Ubuntu 26.04
  # stops stty, and then never wakes it.
  shopt -s checkwinsize
  (:)
  # Not `if ! ...`: that would switch `set -e` off inside it.
  set +e
  {
    (set -e; "$@")
    ended=$?
    # Not left to the end of the pipe: something it started may hold that open.
    if [ "$ended" -eq 0 ]; then echo "done" >&3; else echo failed >&3; fi
    exit "$ended"
  } 3>&1 >>"$LOG" 2>"$said" </dev/null | show_bar
  ended="${PIPESTATUS[0]}"
  set -e

  if [ "$ended" -ne 0 ]; then
    if [ -s "$said" ]; then cat "$said" >&2; else printf '\nERROR: It stopped. The whole log: %s\n' "$LOG" >&2; fi
    rm -f "$said"
    exit 1
  fi
  cat "$said" >>"$LOG"
  rm -f "$said"
}

# now PERCENT SECONDS WHAT: what it does from here, where the bar is after it, and how long that
# takes, about: the bar moves by the clock where nothing says how far it is.
now() {
  log "$3"
  printf 'now:%s:%s:%s\n' "$1" "$2" "$3" >&3
}

# doing WHAT: the same step, at something else.
doing() {
  log "$1"
  printf 'doing:::%s\n' "$1" >&3
}

# Draws it from what comes in: the lines above, and those of apt (install_packages), which are such as
#   dlstatus:3:12.5:Retrieving file 3 of 40     pmstatus:caddy:62.5:Unpacking caddy
show_bar() {
  local full="####################" empty="--------------------"
  local kind a b text from=0 to=0 takes=1 since=0 at=0 percent known=no base=0 share=0 what="" detail="" wide line last="" held=""

  # A file or a pipe has no line that changes.
  if [ ! -t 1 ]; then
    while IFS=: read -r kind a b text; do
      case "$kind" in now | doing) log "$text" ;; done | failed) return ;; esac
    done
    return
  fi

  wide="${COLUMNS:-}"
  [[ "$wide" =~ ^[1-9][0-9]+$ ]] || wide=80

  while :; do
    kind=""
    if IFS= read -r -t 1 text; then
      IFS=: read -r kind a b text <<<"$held$text"
      held=""
    elif [ $? -gt 128 ]; then
      # The second was up, which can be in the middle of a line.
      held="$held$text"
    else
      printf '\n'
      return
    fi

    case "$kind" in
      now) from=$to to=$a takes=$b what="$text" detail="" since=$SECONDS known=no percent=0 ;;
      doing) what="$text" ;;
      # Of installing packages, the lists are the first tenth, and downloading goes up to half.
      lists) known=yes base=0 share=10 ;;
      packages) base=10 share=40 ;;
      dlstatus)
        percent=$((base + ${b%%.*} * share / 100))
        if [ "$base" -gt 0 ] && [[ "$text" =~ ([0-9]+)\ of\ ([0-9]+) ]]; then detail=": downloading ${BASH_REMATCH[1]} of ${BASH_REMATCH[2]}"; fi
        ;;
      pmstatus)
        percent=$((50 + ${b%%.*} / 2))
        [ "$a" = dpkg-exec ] || detail=": $a"
        ;;
      done) at=100 what="Done" detail="" ;;
      failed) printf '\n'; return ;;
    esac

    if [ "$known" = no ]; then
      percent=$(((SECONDS - since) * 90 / takes))
      [ "$percent" -le 90 ] || percent=90
    fi
    percent=$((from + (to - from) * percent / 100))
    [ "$percent" -le "$at" ] || at=$percent

    line="$what$detail"
    printf -v line '  [%s%s] %3d%%  %s' "${full:0:at/5}" "${empty:at/5}" "$at" "${line:0:wide-32}"
    [ "$line" = "$last" ] || printf '\r\033[K%s' "$line"
    last="$line"
    [ "$kind" != "done" ] || { printf '\n'; return; }
  done
}
