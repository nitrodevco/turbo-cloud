// Prints the imager's settings, read from the hotel it draws for:
//
//   node imager-env.mjs <nitro-config.json> <the server's web host>
//
// The imager loads what the client loads (nitro-imager's .env.example), and where that is is in the
// client's configuration: the file it ships with, and over it the hotel's external variables. Read
// each time the imager starts, so it follows a hotel that publishes its own clothing. Fails while the
// server doesn't answer, and systemd tries again.
import { readFileSync } from 'node:fs';

const [shippedFile, host] = process.argv.slice(2);
const shipped = JSON.parse(readFileSync(shippedFile, 'utf8'));

const response = await fetch(`${host}/gamedata/external_variables/0`).catch(() => null);

if (!response) {
    console.error(`The server doesn't answer at ${host} yet.`);
    process.exit(1);
}

// A hotel that doesn't serve its gamedata has the client's own configuration, and nothing over it.
if (!response.ok && response.status !== 404) throw new Error(`The hotel's external variables answered ${response.status}.`);

const hotel = response.ok ? await response.json() : {};
const config = { ...shipped, ...hotel };

// The hotel's own files, from the server itself, by the address that is always the newest: the one in
// the variables is of one build, and goes out through the web server and back.
const OWN_FILE = /\/(furnidata_json|figuredata_json|figuremap_json|effectmap_json)\/[^/]*$/;

const address = url => {
    if (!url) return '';

    const own = OWN_FILE.exec(url);

    if (response.ok && own && hotelNames(url)) return `${host}/gamedata/${own[1]}/0`;

    return url.startsWith('//') ? `https:${url}` : new URL(url, host).href;
};

const hotelNames = url => Object.values(hotel).includes(url);

// A map is built from the hotel's own bundles. One that has none of a kind draws from where the
// client's own configuration has them, and so needs the map that goes with those.
const mapOf = async key => {
    const url = address(config[key]);

    if (!url.startsWith(host)) return url;

    const map = await fetch(url).then(answer => (answer.ok ? answer.json() : {}));
    const isEmpty = !Object.values(map).some(entries => Array.isArray(entries) ? entries.length : Object.keys(entries ?? {}).length);

    return isEmpty ? address(shipped[key]) : url;
};

const settings = {
    IMAGER_TEMPLATES_URL: address(config['asset.bundles.templates']),
    IMAGER_FIGURE_BUNDLE_URL: address(config['asset.bundles.avatar']),
    IMAGER_EFFECT_BUNDLE_URL: address(config['asset.bundles.effects']),
    IMAGER_PET_BUNDLE_URL: address(config['asset.bundles.pets']),
    IMAGER_PET_TYPES: (config['renderer.petTypes'] ?? []).join(','),
    IMAGER_FURNITURE_BUNDLE_URL: address(config['asset.bundles.furni']),
    IMAGER_FIGUREMAP_URL: await mapOf('figuremap.url'),
    IMAGER_FIGUREDATA_URL: address(config['figuredata.url']),
    IMAGER_EFFECTMAP_URL: await mapOf('effectmap.url'),
    IMAGER_FURNIDATA_URL: address(config['furnituredata.url']),
    IMAGER_BADGE_PART_URL: address(config['image.library.badgepart.url']),
    IMAGER_BADGE_PARTS: response.ok ? `${host}/gamedata/badgeparts_json/0` : '',
};

for (const [name, value] of Object.entries(settings)) if (value) console.log(`${name}=${value}`);
