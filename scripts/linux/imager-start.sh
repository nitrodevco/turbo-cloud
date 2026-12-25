#!/usr/bin/env bash
# What the imager's service runs (systemd/turbo-imager.service): the build in the imager's folder,
# with the settings of the hotel (imager-env.mjs). A line in the folder's own .env wins over them.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
tree="$root/imager"
imager="$tree/packages/nitro-imager"

HOME="$(getent passwd "$(id -un)" | cut -d: -f6)"
export HOME PATH="$HOME/.node/bin:/usr/bin:/bin"

[ -f "$imager/dist/main.js" ] || { echo "The imager isn't built. Run: sudo turbo deploy imager" >&2; exit 1; }

# Where the server's web host listens.
web="$(node -p "JSON.parse(fs.readFileSync(process.argv[1], 'utf8')).Turbo?.WebApi?.Url ?? ''" "$root/server/appsettings.Production.json")"
hotel="$root/state/imager.env"

node "$here/imager-env.mjs" "$tree/packages/nitro-react/public/config/nitro-config.json" "${web:-http://127.0.0.1:8090}" >"$hotel.new"
mv -f "$hotel.new" "$hotel"

cd "$imager"
exec node --enable-source-maps --env-file="$hotel" --env-file="$tree/.env" "$imager/dist/main.js"
