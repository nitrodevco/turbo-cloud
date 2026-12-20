/**
 * The editor's state: the room's blueprints, the one being drawn, what is selected, and the
 * exchange with the plugin (`wiredblueprints.*`, server/BlueprintMessages.cs). Every change to a
 * drawing is sent to be built a moment later, so the room always runs what is drawn; a drawing
 * that does not compile keeps the last one that did, and says which node to look at.
 */
import type { ClientModuleApi } from '@nitrodevco/client-module-sdk';
import { useSyncExternalStore } from 'react';

import { arrange } from './arrange';
import { type Blueprint, type BlueprintComment, type BlueprintError, type BlueprintNode, type BlueprintWire, type BoxKind, emptyBlueprint, newId, readBlueprint, type ToolboxEntry, type TypePins } from './model';

export const OPEN = 'wiredblueprints.open';
export const LIST = 'wiredblueprints.list';
export const SAVE = 'wiredblueprints.save';
export const DELETE = 'wiredblueprints.delete';
export const CONFIGURE = 'wiredblueprints.configure';
export const BUILT = 'wiredblueprints.built';
export const DESCRIBE = 'wiredblueprints.describe';
export const DESCRIBED = 'wiredblueprints.described';
export const WATCH = 'wiredblueprints.watch';
export const ACTIVITY = 'wiredblueprints.activity';
export const TEST = 'wiredblueprints.test';
export const TESTED = 'wiredblueprints.tested';

const SAVE_DELAY_MS = 450;
const WATCH_MS = 90_000;
const WATCH_EVERY_MS = 2500;
/** How often the room is asked which boxes ran while the editor is open, and how long a node that ran stays lit. */
const ACTIVITY_EVERY_MS = 1000;
const LIT_MS = 700;
/** When the room is asked again after a test run, to show what ran without waiting a second. */
const TEST_ASK_MS = [ 250, 600 ];

export interface EditorState {
    /** `loading` until the room answers; `refused` when the player may not build there. */
    status: 'loading' | 'refused' | 'ready';
    toolbox: ToolboxEntry[];
    kinds: Record<string, string>;
    names: Record<string, string>;
    pins: Record<string, TypePins>;
    blueprints: Blueprint[];
    currentId: string | undefined;
    errors: Record<string, BlueprintError[]>;
    /** Blueprints with a change not yet answered by the server. */
    pending: Record<string, boolean>;
    selectedNode: string | undefined;
    selectedWire: number | undefined;
    selectedComment: string | undefined;
    /** What each node's box is set to, in a line, as the server last read it. */
    summaries: Record<string, string>;
    /** Per blueprint: the stacks its boxes stand in, and the virtual wired of the whole room. */
    built: Record<string, { stacks: number; roomBoxes: number }>;
    /** The pick node furni clicked in the room are added to. */
    picking: string | undefined;
    view: { x: number; y: number; zoom: number };
    /** What undo and redo go back and forward to, per blueprint. */
    history: Record<string, { undo: Snapshot[]; redo: Snapshot[] }>;
    /** How often each node's box has run since the room loaded, as last heard; unset until first heard. */
    activity: Record<string, number> | undefined;
    /** The nodes whose box ran a moment ago. */
    lit: Record<string, boolean>;
    /** The last test run: the trigger node, whether the room took it, and how often each node ran in it. */
    test: { nodeId: string; started: boolean | undefined; before: Record<string, number>; ran: Record<string, number> } | undefined;
    /** A node copied, for paste. */
    copied: BlueprintNode | undefined;
}

/** A drawing as undo keeps it: what was drawn, not what the server built of it. */
interface Snapshot {
    name: string;
    nodes: BlueprintNode[];
    wires: BlueprintWire[];
    comments: BlueprintComment[];
}

const HISTORY_LIMIT = 100;
const MERGE_MS = 1500;

const initial = (): EditorState => ({
    status: 'loading',
    toolbox: [],
    kinds: {},
    names: {},
    pins: {},
    blueprints: [],
    currentId: undefined,
    errors: {},
    pending: {},
    selectedNode: undefined,
    selectedWire: undefined,
    selectedComment: undefined,
    summaries: {},
    built: {},
    picking: undefined,
    view: { x: 40, y: 30, zoom: 1 },
    history: {},
    activity: undefined,
    lit: {},
    test: undefined,
    copied: undefined,
});

let state = initial();
let api: ClientModuleApi | undefined;
const listeners = new Set<() => void>();
const timers = new Map<string, ReturnType<typeof setTimeout>>();

const set = (patch: Partial<EditorState>) => {
    state = { ...state, ...patch };
    listeners.forEach(listener => listener());
};

export const getState = () => state;

export const subscribe = (listener: () => void) => {
    listeners.add(listener);

    return () => listeners.delete(listener);
};

export const useEditor = <T>(selector: (state: EditorState) => T): T => useSyncExternalStore(subscribe, () => selector(state));

export const currentOf = (from: EditorState): Blueprint | undefined => from.blueprints.find(blueprint => blueprint.id === from.currentId);

/** What a node is for drawing: its toolbox kind, or a pick. */
export const kindOf = (from: EditorState, node: BlueprintNode): BoxKind => {
    if (node.kind === 'pick') return 'pick';
    if (node.kind === 'channel') return 'channel';

    return (from.kinds[node.type] as BoxKind | undefined) ?? 'variable';
};

/** Habbo names every wired furni "WIRED Trigger: Furni Is Used": the kind is the toolbox's to show. */
const shortName = (name: string) => name.replace(/^\s*(ancient\s+)?wired\s+(trigger|effect|condition|selector|add-?on|extra|variable|action)s?\s*[:\-]\s*/i, '').trim() || name;

const withPins = (pins: TypePins[]) => ({ ...state.pins, ...Object.fromEntries(pins.map(pin => [ pin.type, pin ])) });

/** Sends the drawing to be built once it has been still for a moment. */
const scheduleSave = (id: string) => {
    clearTimeout(timers.get(id));
    timers.set(id, setTimeout(() => {
        timers.delete(id);

        const blueprint = state.blueprints.find(entry => entry.id === id);

        if (blueprint) api?.messages?.send(SAVE, { graph: JSON.stringify(blueprint) });
    }, SAVE_DELAY_MS));
};

let lastStep: { id: string; key: string; at: number } | undefined;

const withStep = (blueprint: Blueprint, key?: string): EditorState['history'] => {
    const now = Date.now();
    const merges = !!key && (lastStep?.id === blueprint.id) && (lastStep.key === key) && (now - lastStep.at < MERGE_MS);

    lastStep = { id: blueprint.id, key: key ?? '', at: now };

    if (merges) return state.history;

    const { undo } = state.history[blueprint.id] ?? { undo: [] };

    return { ...state.history, [blueprint.id]: { undo: [ ...undo, { name: blueprint.name, nodes: blueprint.nodes, wires: blueprint.wires, comments: blueprint.comments } ].slice(-HISTORY_LIMIT), redo: [] } };
};

/**
 * Changes the blueprint being drawn, and remembers what it was for undo. `step` is `false` for a
 * change that is part of one already remembered (each move of a drag), or a name under which
 * changes made one after the other are one step (the letters of a name being typed).
 */
const edit = (change: (blueprint: Blueprint) => Blueprint, patch: Partial<EditorState> = {}, step: string | boolean = true) => {
    const current = currentOf(state);

    if (!current) return;

    const next = change(current);

    if (next === current) return;

    const history = step === false ? state.history : withStep(current, step === true ? undefined : step);

    set({ ...patch, history, blueprints: state.blueprints.map(blueprint => (blueprint.id === next.id ? next : blueprint)), pending: { ...state.pending, [next.id]: true } });
    scheduleSave(next.id);
};

/** Remembers the drawing as it is, before a change made in many small ones (a node being dragged). */
export const checkpoint = () => {
    const current = currentOf(state);

    if (current) set({ history: withStep(current) });
};

const travel = (back: boolean) => {
    const current = currentOf(state);
    const { undo, redo } = (current && state.history[current.id]) || { undo: [], redo: [] };
    const to = back ? undo[undo.length - 1] : redo[redo.length - 1];

    if (!current || !to) return;

    const here: Snapshot = { name: current.name, nodes: current.nodes, wires: current.wires, comments: current.comments };
    // The boxes the room has built stay with their nodes: a node that comes back is built anew.
    const items = new Map(current.nodes.map(node => [ node.id, node.itemId ]));
    const next: Blueprint = { ...current, name: to.name, wires: to.wires, comments: to.comments, nodes: to.nodes.map(node => ({ ...node, itemId: items.get(node.id) ?? 0 })) };

    lastStep = undefined;
    set({
        history: { ...state.history, [current.id]: back ? { undo: undo.slice(0, -1), redo: [ ...redo, here ] } : { undo: [ ...undo, here ], redo: redo.slice(0, -1) } },
        blueprints: state.blueprints.map(blueprint => (blueprint.id === next.id ? next : blueprint)),
        pending: { ...state.pending, [next.id]: true },
        selectedNode: undefined,
        selectedWire: undefined,
        selectedComment: undefined,
        picking: undefined,
    });
    scheduleSave(next.id);
};

export const undo = () => travel(true);

export const redo = () => travel(false);

export const start = (moduleApi: ClientModuleApi) => {
    api = moduleApi;

    api.messages?.on(LIST, (data) => {
        const { allowed, graphs, pins } = data as { allowed: boolean; toolbox: ToolboxEntry[]; graphs: string[]; pins: TypePins[] };
        const toolbox = (data as { toolbox: ToolboxEntry[] }).toolbox.map(entry => ({ ...entry, name: shortName(entry.name) }));

        if (!allowed) return set({ ...initial(), status: 'refused' });

        const kindOfType = Object.fromEntries(toolbox.map(entry => [ entry.type, entry.kind ]));
        const blueprints = graphs.map(readBlueprint).filter((blueprint): blueprint is Blueprint => !!blueprint).map(blueprint => ({
            ...blueprint,
            // Add-ons were once wired to any box; only a trigger has the pin now.
            wires: blueprint.wires.filter(wire => (wire.toPin !== 'addons') || (kindOfType[blueprint.nodes.find(node => node.id === wire.to)?.type ?? ''] === 'trigger')),
        }));

        if (!blueprints.length) blueprints.push(emptyBlueprint('Blueprint 1'));

        set({
            ...initial(),
            status: 'ready',
            toolbox,
            kinds: kindOfType,
            names: Object.fromEntries(toolbox.map(entry => [ entry.type, entry.name ])),
            pins: Object.fromEntries(pins.map(pin => [ pin.type, pin ])),
            blueprints,
            currentId: blueprints[0].id,
        });

        describe();
    });

    api.messages?.on(DESCRIBED, (data) => {
        const { id, stacks, roomBoxes, summaries } = data as { id: string; stacks: number; roomBoxes: number; summaries: { nodeId: string; text: string }[] };
        const blueprint = state.blueprints.find(entry => entry.id === id);

        if (!blueprint) return;

        // The lines of this blueprint's nodes are replaced whole: a box whose text was emptied has none.
        const kept = Object.fromEntries(Object.entries(state.summaries).filter(([ nodeId ]) => !blueprint.nodes.some(node => node.id === nodeId)));
        const next = { ...kept, ...Object.fromEntries(summaries.map(entry => [ entry.nodeId, entry.text ])) };
        const same = (Object.keys(next).length === Object.keys(state.summaries).length) && Object.entries(next).every(([ nodeId, text ]) => state.summaries[nodeId] === text);
        const was = state.built[id];

        if (same && (was?.stacks === stacks) && (was.roomBoxes === roomBoxes)) return;

        set({ summaries: same ? state.summaries : next, built: { ...state.built, [id]: { stacks, roomBoxes } } });
    });

    api.messages?.on(ACTIVITY, (data) => {
        const { id, nodes } = data as { id: string; nodes: { nodeId: string; count: number }[] };

        heardActivity(id, nodes);
    });

    api.messages?.on(TESTED, (data) => {
        const { nodeId, started } = data as { nodeId: string; started: boolean };

        if (state.test?.nodeId === nodeId) set({ test: { ...state.test, started } });
    });

    api.messages?.on(BUILT, (data) => {
        const { id, graph, errors, pins } = data as { id: string; graph: string; errors: BlueprintError[]; pins: TypePins[] };
        const built = graph ? readBlueprint(graph) : undefined;
        const pending = { ...state.pending };

        // A change made since this build was asked for is still to be answered.
        if (!timers.has(id)) delete pending[id];

        if (!built) return set({ errors: { ...state.errors, [id]: errors }, pending });

        // The server knows the items; where the nodes sit and what was drawn since is ours.
        const items = new Map(built.nodes.map(node => [ node.id, node.itemId ]));

        set({
            pins: withPins(pins),
            errors: { ...state.errors, [id]: errors },
            pending,
            blueprints: state.blueprints.map(blueprint => (blueprint.id !== id ? blueprint : {
                ...blueprint,
                generated: built.generated,
                owned: built.owned,
                nodes: blueprint.nodes.map(node => ({ ...node, itemId: items.get(node.id) ?? node.itemId })),
            })),
        });

        if (id === state.currentId) describe();
    });
};

const unlight = new Map<string, ReturnType<typeof setTimeout>>();

/** The room's answer to WATCH: nodes whose count rose since the last one are lit for a moment. */
const heardActivity = (id: string, nodes: { nodeId: string; count: number }[]) => {
    if (id !== state.currentId) return;

    const activity = Object.fromEntries(nodes.map(entry => [ entry.nodeId, entry.count ]));
    const was = state.activity;
    const rose = was ? nodes.filter(entry => entry.count > (was[entry.nodeId] ?? 0)).map(entry => entry.nodeId) : [];
    const test = state.test && { ...state.test, ran: Object.fromEntries(nodes.map(entry => [ entry.nodeId, entry.count - (state.test!.before[entry.nodeId] ?? 0) ] as const).filter(([ , count ]) => count > 0)) };

    if (was && !rose.length && (Object.keys(was).length === nodes.length)) return;

    for (const nodeId of rose) {
        clearTimeout(unlight.get(nodeId));
        unlight.set(nodeId, setTimeout(() => {
            unlight.delete(nodeId);
            set({ lit: Object.fromEntries(Object.entries(state.lit).filter(([ key ]) => key !== nodeId)) });
        }, LIT_MS));
    }

    set({ activity, test, lit: rose.length ? { ...state.lit, ...Object.fromEntries(rose.map(nodeId => [ nodeId, true ])) } : state.lit });
};

const askActivity = () => {
    const current = currentOf(state);

    if (current?.nodes.some(node => node.itemId)) api?.messages?.send(WATCH, { id: current.id });
};

let asking: ReturnType<typeof setInterval> | undefined;

/** While the editor is open the room is asked which boxes ran; returns what stops it. */
export const watchActivity = () => {
    clearInterval(asking);
    asking = setInterval(askActivity, ACTIVITY_EVERY_MS);

    return () => clearInterval(asking);
};

/**
 * A test run: the stack of a trigger node runs as though the trigger had fired for the player.
 * What ran is what the room counts from here on.
 */
export const testRun = (nodeId: string) => {
    const current = currentOf(state);
    const node = current?.nodes.find(entry => entry.id === nodeId);

    if (!current || !node?.itemId) return;

    set({ test: { nodeId, started: undefined, before: state.activity ?? {}, ran: {} } });
    api?.messages?.send(TEST, { id: current.id, nodeId });
    TEST_ASK_MS.forEach(wait => setTimeout(askActivity, wait));
};

/** Asks what the room holds of the blueprint being drawn: its stacks, and what each box is set to. */
export const describe = () => {
    const current = currentOf(state);

    if (current) api?.messages?.send(DESCRIBE, { id: current.id });
};

let watching: ReturnType<typeof setInterval> | undefined;

/**
 * A box's wired form is the client's own window, and a module is not told when it saves: for a
 * while after one is opened, the room is asked again what its boxes are set to.
 */
const watchSettings = () => {
    const until = Date.now() + WATCH_MS;

    clearInterval(watching);
    watching = setInterval(() => {
        if (Date.now() > until) clearInterval(watching);

        describe();
    }, WATCH_EVERY_MS);
};

/** Asks the room for its blueprints: as the editor opens, and in each room entered while it is open. */
export const load = () => {
    timers.forEach(timer => clearTimeout(timer));
    timers.clear();
    clearInterval(watching);
    set(initial());
    api?.messages?.send(OPEN, {});
};

/**
 * Opens the wired form of a node's box: the server has the client open it as it opens a placed
 * box. A node not built yet (just dropped, or the blueprint has an error on it) has no box to open.
 */
export const configure = (nodeId: string) => {
    const current = currentOf(state);
    const node = current?.nodes.find(entry => entry.id === nodeId);

    if (!current || !node?.itemId || (node.kind !== 'box')) return false;

    api?.messages?.send(CONFIGURE, { id: current.id, nodeId });
    watchSettings();

    return true;
};

export const setView = (view: EditorState['view']) => set({ view });

export const select = (node: string | undefined, wire?: number, comment?: string) => set({ selectedNode: node, selectedWire: wire, selectedComment: comment, picking: state.picking === node ? state.picking : undefined });

export const setPicking = (node: string | undefined) => set({ picking: node, selectedNode: node ?? state.selectedNode });

export const openBlueprint = (id: string) => {
    set({ currentId: id, selectedNode: undefined, selectedWire: undefined, selectedComment: undefined, picking: undefined, view: initial().view, activity: undefined, lit: {}, test: undefined });
    describe();
};

export const addBlueprint = () => {
    let number = state.blueprints.length + 1;

    while (state.blueprints.some(blueprint => blueprint.name === `Blueprint ${number}`)) number++;

    const blueprint = emptyBlueprint(`Blueprint ${number}`);

    set({ blueprints: [ ...state.blueprints, blueprint ], currentId: blueprint.id, selectedNode: undefined, selectedWire: undefined, selectedComment: undefined, picking: undefined, view: initial().view });
};

export const renameBlueprint = (name: string) => edit(blueprint => ({ ...blueprint, name }), {}, 'name');

/** Takes the blueprint being drawn, and all it built, out of the room. */
export const deleteBlueprint = () => {
    const current = currentOf(state);

    if (!current) return;

    clearTimeout(timers.get(current.id));
    timers.delete(current.id);
    api?.messages?.send(DELETE, { id: current.id });

    const blueprints = state.blueprints.filter(blueprint => blueprint.id !== current.id);

    if (!blueprints.length) blueprints.push(emptyBlueprint('Blueprint 1'));

    set({ blueprints, currentId: blueprints[0].id, selectedNode: undefined, selectedWire: undefined, selectedComment: undefined, picking: undefined });
};

/** Adds a node and gives its id; `picking` is false for one added to be wired at once. */
export const addNode = (entry: ToolboxEntry | 'pick', x: number, y: number, picking = true): string => {
    const node: BlueprintNode = entry === 'pick'
        ? { id: newId(), kind: 'pick', type: '', itemId: 0, furni: [], label: '', x, y }
        : { id: newId(), kind: entry.kind === 'channel' ? 'channel' : 'box', type: entry.type, itemId: 0, furni: [], label: '', x, y };

    edit(blueprint => ({ ...blueprint, nodes: [ ...blueprint.nodes, node ] }), { selectedNode: node.id, selectedWire: undefined, selectedComment: undefined, picking: picking && (entry === 'pick') ? node.id : undefined });

    return node.id;
};

/** Remembers a node for `paste`. */
export const copyNode = (id: string) => {
    const node = currentOf(state)?.nodes.find(entry => entry.id === id);

    if (node) set({ copied: node });
};

/**
 * A copy of the node last copied, a little down and right of it (or of the last copy): the same
 * box, name and picked furni. A box's settings are its item's, so the copy starts with none.
 */
export const paste = () => {
    const from = state.copied;

    if (!from || !currentOf(state)) return;

    const node: BlueprintNode = { ...from, id: newId(), itemId: 0, furni: [ ...from.furni ], x: from.x + 24, y: from.y + 24 };

    edit(blueprint => ({ ...blueprint, nodes: [ ...blueprint.nodes, node ] }), { selectedNode: node.id, selectedWire: undefined, selectedComment: undefined, picking: undefined, copied: node });
};

/** A step of a drag: `checkpoint` remembered where the node was. */
export const moveNode = (id: string, x: number, y: number) => edit(blueprint => ({ ...blueprint, nodes: blueprint.nodes.map(node => (node.id === id ? { ...node, x, y } : node)) }), {}, false);

export const removeNode = (id: string) => edit(blueprint => ({
    ...blueprint,
    nodes: blueprint.nodes.filter(node => node.id !== id),
    wires: blueprint.wires.filter(wire => (wire.from !== id) && (wire.to !== id)),
}), { selectedNode: undefined, selectedWire: undefined, picking: state.picking === id ? undefined : state.picking });

const sameWire = (a: BlueprintWire, b: BlueprintWire) => (a.from === b.from) && (a.fromPin === b.fromPin) && (a.to === b.to) && (a.toPin === b.toPin);

export const addWire = (wire: BlueprintWire) => edit(blueprint => (blueprint.wires.some(other => sameWire(other, wire)) ? blueprint : { ...blueprint, wires: [ ...blueprint.wires, wire ] }));

export const removeWire = (index: number) => edit(blueprint => ({ ...blueprint, wires: blueprint.wires.filter((_, at) => at !== index) }), { selectedWire: undefined });

/** A furni clicked in the room while picking: added to the pick, or taken out of it. */
export const togglePicked = (furniId: number) => {
    const picking = state.picking;

    if (!picking) return;

    edit(blueprint => ({
        ...blueprint,
        nodes: blueprint.nodes.map(node => (node.id !== picking ? node : { ...node, furni: node.furni.includes(furniId) ? node.furni.filter(id => id !== furniId) : [ ...node.furni, furniId ] })),
    }));
};

/** The name a pick node is given, so the drawing says which furni it holds. */
export const setLabel = (id: string, label: string) => edit(blueprint => ({ ...blueprint, nodes: blueprint.nodes.map(node => (node.id === id ? { ...node, label } : node)) }), {}, `label:${id}`);

export const clearPicked = (id: string) => edit(blueprint => ({ ...blueprint, nodes: blueprint.nodes.map(node => ((node.id === id) && node.furni.length ? { ...node, furni: [] } : node)) }));

/** Lays the drawing out left to right, as `arrange` says; one step to undo. */
export const tidy = (heightOf: (node: BlueprintNode) => number) => edit(blueprint => arrange(blueprint, heightOf));

const COMMENT_MIN = { width: 120, height: 70 };

/** A comment frame: around the selected node when there is one, else where `x`, `y` say. */
export const addComment = (x: number, y: number, width = 260, height = 150) => {
    const comment: BlueprintComment = { id: newId(), text: 'Comment', x, y, width, height };

    edit(blueprint => ({ ...blueprint, comments: [ ...blueprint.comments, comment ] }), { selectedNode: undefined, selectedWire: undefined, selectedComment: comment.id });
};

/** A step of a drag, as `moveNode` is: the frame moved or, with `width`, resized. */
export const placeComment = (id: string, place: { x?: number; y?: number; width?: number; height?: number }) => edit(blueprint => ({
    ...blueprint,
    comments: blueprint.comments.map(comment => (comment.id !== id ? comment : {
        ...comment,
        ...place,
        width: Math.max(COMMENT_MIN.width, place.width ?? comment.width),
        height: Math.max(COMMENT_MIN.height, place.height ?? comment.height),
    })),
}), {}, false);

export const setCommentText = (id: string, text: string) => edit(blueprint => ({ ...blueprint, comments: blueprint.comments.map(comment => (comment.id === id ? { ...comment, text } : comment)) }), {}, `comment:${id}`);

export const removeComment = (id: string) => edit(blueprint => ({ ...blueprint, comments: blueprint.comments.filter(comment => comment.id !== id) }), { selectedComment: undefined });
