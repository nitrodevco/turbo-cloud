// Points a built client's page at its own hotel: `node client-page.mjs <dist/index.html>`.
//
// The page names the file its configuration comes from. It gets two, read in this order: the one the
// client ships with, which has every key, and the hotel's external variables, which win. Both are
// addresses on the client's own host (its web server passes /gamedata/ on to the server), so a build
// knows no address, and a hotel that moves needs no new one.
import { readFileSync, writeFileSync } from 'node:fs';

const SOURCES = ['/config/nitro-config.json', '/gamedata/external_variables/0'];
const SETTING = /(['"])nitro\.config\.url\1\s*:\s*(?:(['"]).*?\2|\[[^\]]*\])/;

const file = process.argv[2];

if (!file) throw new Error('Say which page: node client-page.mjs <dist/index.html>');

const page = readFileSync(file, 'utf8');

if (!SETTING.test(page)) throw new Error(`${file} sets no nitro.config.url, so the client would load another hotel's configuration.`);

writeFileSync(file, page.replace(SETTING, () => `'nitro.config.url': ${JSON.stringify(SOURCES)}`));
