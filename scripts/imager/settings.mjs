// The imager's settings, read from the hotel it draws for. It loads what the client loads
// (nitro-imager's .env.example), and where that is is in the client's configuration: the file it ships
// with, and over it the hotel's external variables. Read each time an imager starts, so it follows a
// hotel that publishes its own clothing.

/** How long the hotel has to answer. */
const ANSWER_MS = 30_000;

// The hotel's own files, from the server itself, by the address that is always the newest: the one in
// the variables is of one build, and goes out through the web server and back.
const OWN_FILE = /\/(furnidata_json|figuredata_json|figuremap_json|effectmap_json)\/[^/]*$/;

const get = url => fetch(url, { signal: AbortSignal.timeout(ANSWER_MS) });

/**
 * The environment an imager is started with.
 *
 * @param shipped The client's own configuration (`nitro-config.json`), of the same commit.
 * @param host Where the server's web host answers, such as `http://127.0.0.1:8090`.
 */
export const settingsOf = async (shipped, host) => {
    const response = await get(`${host}/gamedata/external_variables/0`).catch(() => null);

    if (!response) throw new Error(`The hotel doesn't answer at ${host}.`);

    // A hotel that doesn't serve its gamedata has the client's own configuration, and nothing over it.
    if (!response.ok && response.status !== 404) throw new Error(`The hotel's external variables answered ${response.status}.`);

    const hotel = response.ok ? await response.json() : {};
    const config = { ...shipped, ...hotel };
    const hotelNames = url => Object.values(hotel).includes(url);

    const address = url => {
        if (!url) return '';

        const own = OWN_FILE.exec(url);

        if (response.ok && own && hotelNames(url)) return `${host}/gamedata/${own[1]}/0`;

        return url.startsWith('//') ? `https:${url}` : new URL(url, host).href;
    };

    // A map is built from the hotel's own bundles. One that has none of a kind draws from where the
    // client's own configuration has them, and so needs the map that goes with those.
    const mapOf = async key => {
        const url = address(config[key]);

        if (!url.startsWith(host)) return url;

        const map = await get(url).then(answer => (answer.ok ? answer.json() : {}));
        const isEmpty = !Object.values(map).some(entries => (Array.isArray(entries) ? entries.length : Object.keys(entries ?? {}).length));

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

    return Object.fromEntries(Object.entries(settings).filter(([ , value ]) => value));
};
