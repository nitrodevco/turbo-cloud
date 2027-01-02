// The imager's service: runs the imager the hotel built with its client (docs/client-releases.md, "The
// imager"), which draws avatars, badges, pets and furniture over HTTP.
//
//   node serve.mjs [folder]
//
// The folder is the one the hotel keeps its imagers in, `imager` in Turbo:ClientUpdate:Directory; by
// default where scripts/ploi has it. The two only meet there, so each runs and stops without the other:
//
//   wanted.json   the hotel's word: which build to run, or none for now (`run`), the settings to run it
//                 with, and a request that is new each time
//   state.json    this service's: that it is there, what it runs, what became of the last request, its log
//   .env          yours: any setting of nitro-imager's .env.example, over what the hotel says
//
// Another build is started beside the one that runs, on the same port (node:cluster), and takes over once
// it answers. One that doesn't is stopped, and the one before goes on. One that ends is started again.
import cluster from 'node:cluster';
import { mkdir, readFile, rename, writeFile } from 'node:fs/promises';
import { dirname, join, resolve } from 'node:path';
import { createInterface } from 'node:readline';
import { setTimeout as sleep } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';
import { parseEnv } from 'node:util';

/** How often the hotel's word is looked at. */
const LOOK_MS = 1000;
/** How often the state is written, by which the hotel knows that the service is there (ClientImager.SILENT). */
const BEAT_MS = 5000;
/** How long an imager may take to answer: it loads the avatar data, badge parts and furniture first. */
const START_MS = 120_000;
/** How often this service looks whether an update brought another version of itself. */
const RENEW_MS = 10_000;
/** How long one that was replaced has to finish what it was asked for. */
const LEAVE_MS = 10_000;
/** How long to wait after one that failed, or ended within a minute, before the next try: twice as long each time it fails. */
const RETRY_MS = 10_000;
const RETRY_MAX_MS = 60_000;
const SETTLED_MS = 60_000;
const LOG_LINES = 200;

const here = dirname(fileURLToPath(import.meta.url));
const shared = process.env.TURBO_CLIENT_RELEASES_PATH || join(here, '../../.deploy/shared/client-releases');
const folder = resolve(process.argv[2] ?? join(shared, 'imager'));
const wantedFile = join(folder, 'wanted.json');
const stateFile = join(folder, 'state.json');

/** What the hotel reads. `last` is the build that last answered, to go back to. */
const state = { seenAt: null, request: null, failed: null, running: null, last: null, log: [] };

/** The imager that answers now, and the one being started. */
let worker = null;
let starting = null;
let notBefore = 0;
let failures = 0;
let stopping = false;
let writing = Promise.resolve();

const log = line => {
    console.log(line);
    state.log.push(`${new Date().toISOString().slice(11, 19)} ${line}`);
    state.log.splice(0, state.log.length - LOG_LINES);
};

const read = async file => {
    const text = await readFile(file, 'utf8').catch(() => null);

    try {
        return text === null ? null : JSON.parse(text);
    } catch {
        return null;
    }
};

/** Writes the state beside itself and moves it there, so that nobody reads half of one. */
const save = () => {
    writing = writing
        .then(async () => {
            await writeFile(`${stateFile}.new`, JSON.stringify({ ...state, seenAt: stopping ? null : new Date().toISOString() }));
            await rename(`${stateFile}.new`, stateFile);
        })
        .catch(err => console.error(`The state can't be written: ${err.message}`));

    return writing;
};

/** What an imager is started with: the hotel's settings, over them the folder's .env, and over that this service's own environment. */
const environmentOf = async (settings) => {
    const file = await readFile(join(folder, '.env'), 'utf8').catch(() => '');
    const own = Object.entries(process.env).filter(([ name ]) => name.startsWith('IMAGER_'));

    return { ...settings, ...parseEnv(file), ...Object.fromEntries(own) };
};

/** Starts a build and gives its process once it listens; throws in words when it doesn't. */
const start = async ({ build, commit }, settings) => {
    log(`Starting the imager of ${commit}`);

    const path = resolve(folder, build);
    const environment = await environmentOf(settings);
    const said = [];

    cluster.setupPrimary({ exec: join(path, 'dist/main.js'), args: [], execArgv: [ '--enable-source-maps' ], cwd: path, silent: true });
    starting = cluster.fork(environment);

    const next = starting;

    for (const stream of [ next.process.stdout, next.process.stderr ])
        createInterface({ input: stream }).on('line', (line) => {
            if (said.length < LOG_LINES) said.push(line);

            log(line);
        });

    const timeout = new AbortController();

    try {
        return await Promise.race([
            new Promise((done, failed) => {
                next.once('listening', ({ address, port }) => done({ process: next, address: `${address ?? '0.0.0.0'}:${port}` }));
                next.once('error', err => failed(new Error(`It did not start: ${err.message}`)));
                // What it said comes in just after.
                next.once('exit', code => setTimeout(() => failed(new Error(said.find(line => /error/i.test(line)) ?? `It ended as it started, with exit code ${code}.`)), 100));
            }),
            sleep(START_MS, null, { signal: timeout.signal }).then(() => {
                throw new Error(`It did not answer within ${START_MS / 1000} seconds.`);
            }),
        ]);
    } catch (err) {
        next.process.kill('SIGKILL');
        throw err;
    } finally {
        timeout.abort();
        starting = null;
    }
};

/** Lets one that was replaced finish what it is drawing, and ends it. */
const retire = (old) => {
    const late = setTimeout(() => old.process.kill('SIGKILL'), LEAVE_MS);

    old.once('exit', () => clearTimeout(late));
    old.once('disconnect', () => old.process.kill());
    old.disconnect();
};

/** The build answers: it is what runs from here on. */
const takeOver = ({ process: next, address }, { build, commit }) => {
    const before = worker;
    const since = Date.now();

    worker = next;
    state.last = { build, commit };
    state.running = { build, commit, address, since: new Date(since).toISOString() };
    log(`The imager of ${commit} answers at ${address}`);

    next.once('exit', (code, signal) => {
        if (worker !== next || stopping) return;

        worker = null;
        state.running = null;
        log(`The imager ended by itself (${signal ?? code}). Starting it again.`);

        if (Date.now() - since < SETTLED_MS) notBefore = Date.now() + RETRY_MS;

        void save();
    });

    if (before) retire(before);
};

/** Does what the hotel asks; with nothing running, the build that last answered is next. */
const serve = async (wanted) => {
    const isNew = wanted.request !== state.request;
    const last = worker || state.last?.build === wanted.build ? null : state.last;

    if (isNew) failures = 0;

    // One that failed when it was asked for is not tried first each time the other has to start again.
    for (const build of (isNew ? [ wanted, last ] : [ last, wanted ]).filter(Boolean)) {
        try {
            takeOver(await start(build, wanted.settings), build);
            failures = 0;

            if (build.build === wanted.build) state.failed = null;

            break;
        } catch (err) {
            if (stopping) return;

            log(`The imager of ${build.commit} does not run. ${err.message}`);

            if (build.build === wanted.build) state.failed = err.message;
        }
    }

    state.request = wanted.request;

    if (!worker) notBefore = Date.now() + Math.min(RETRY_MS * 2 ** failures++, RETRY_MAX_MS);

    await save();
};

/** Turned off: what runs finishes what it was asked for, and nothing takes its place. */
const rest = async ({ request }) => {
    const before = worker;

    worker = null;
    Object.assign(state, { request, failed: null, running: null });

    if (before) {
        log('The imager was turned off.');
        retire(before);
    }

    await save();
};

/** What this service is made of. */
const source = () => readFile(fileURLToPath(import.meta.url), 'utf8');

/** Ends when the server was updated and this service with it: what keeps it running starts the new one. */
const renew = async (before) => {
    if (await source().catch(() => before) === before) return;

    log('An update brought another version of this service. Starting again with that.');
    await stop();
};

const stop = async () => {
    if (stopping) return;

    stopping = true;
    state.running = null;
    worker?.process.kill();
    starting?.process.kill();
    await save();
    process.exit(0);
};

const main = async () => {
    process.on('SIGTERM', stop);
    process.on('SIGINT', stop);
    await mkdir(folder, { recursive: true });

    const before = await read(stateFile);

    for (const name of [ 'request', 'failed', 'last', 'log' ]) state[name] = before?.[name] ?? state[name];

    log(`The imager's service runs what the hotel builds in ${folder}`);

    // Before the first build there is nothing to run; the hotel sees that the service waits for it.
    setInterval(save, BEAT_MS);

    const made = await source();

    setInterval(() => renew(made), RENEW_MS);
    await save();

    while (!stopping) {
        const wanted = await read(wantedFile);
        const isNew = wanted !== null && wanted.request !== state.request;

        // One without settings is of a server that did not give them yet: the one that does asks again as it starts.
        if (wanted?.run === false) {
            if (isNew) await rest(wanted);
        } else if (wanted?.settings && (isNew || (!worker && Date.now() >= notBefore))) {
            await serve(wanted);
        }

        await sleep(LOOK_MS);
    }
};

await main();
