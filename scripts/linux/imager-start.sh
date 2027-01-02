#!/usr/bin/env bash
# What the imager's service runs (systemd/turbo-imager.service), with the Node.js of the hotel's user:
# scripts/imager/serve.mjs, which draws with the imager the hotel builds with its client.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
folder="$root/server/.deploy/shared/client-releases/imager"
before="$root/imager/packages/nitro-imager"

HOME="$(getent passwd "$(id -un)" | cut -d: -f6)"
export HOME PATH="$HOME/.node/bin:/usr/bin:/bin"

# An imager these scripts built, before the hotel did: it draws until the hotel's first takes over, and what
# was set for it goes along.
if [ -f "$before/dist/main.js" ] && [ ! -f "$folder/wanted.json" ]; then
  mkdir -p "$folder"
  [ ! -f "$root/imager/.env" ] || cp "$root/imager/.env" "$folder/.env"
  # The hotel adds what it draws from (ClientImager.RefreshAsync), and the service runs it from then on.
  jq --null-input --arg request before --arg build "$before" \
    --arg commit "$(git -C "$root/imager" rev-parse --short=12 HEAD)" '$ARGS.named' >"$folder/wanted.json.new"
  mv -f "$folder/wanted.json.new" "$folder/wanted.json"
fi

exec node "$here/../imager/serve.mjs" "$folder"
