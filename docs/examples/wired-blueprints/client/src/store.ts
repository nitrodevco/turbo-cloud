/**
 * The editor's state: the room's blueprints, the one being drawn, what is selected, and the
 * exchange with the plugin (`wiredblueprints.*`, server/BlueprintMessages.cs). Every change to a
 * drawing is sent to be built a moment later, so the room always runs what is drawn; a drawing
 * that does not compile keeps the last one that did, and says which node to look at.
 */
import type { ClientModuleApi } from '@nitrodevco/client-module-sdk';
import { useSyncExternalStore } from 'react';

import { type Blueprint, type BlueprintError, type BlueprintNode, type BlueprintWire, type BoxKind, emptyBlueprint, newId, readBlueprint, type ToolboxEntry, type TypePins } from './model';

export const OPEN = 'wiredblueprints.open';
export const LIST = 'wiredblueprints.list';
export const SAVE = 'wiredblueprints.save';
export const DELETE = 'wiredblueprints.delete';
export const CONFIGURE = 'wiredblueprints.configure';
export const BUILT = 'wiredblueprints.built';

const SAVE_DELAY_MS = 450;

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
    /** The pick node furni clicked in the room are added to. */
    picking: string | undefined;
    view: { x: number; y: number; zoom: number };
    /** What undo and redo go back and forward to, per blueprint. */
    history: Record<string, { undo: Snapshot[]; redo: Snapshot[] }>;
}

/** A drawing as undo keeps it: what was drawn, not what the server built of it. */
interface Snapshot {
    name: string;
    nodes: BlueprintNode[];
    wires: BlueprintWire[];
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
    picking: undefined,
    view: { x: 40, y: 30, zoom: 1 },
    history: {},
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

    return { ...state.history, [blueprint.id]: { undo: [ ...undo, { name: blueprint.name, nodes: blueprint.nodes, wires: blueprint.wires } ].slice(-HISTORY_LIMIT), redo: [] } };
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

    const here: Snapshot = { name: current.name, nodes: current.nodes, wires: current.wires };
    // The boxes the room has built stay with their nodes: a node that comes back is built anew.
    const items = new Map(current.nodes.map(node => [ node.id, node.itemId ]));
    const next: Blueprint = { ...current, name: to.name, wires: to.wires, nodes: to.nodes.map(node => ({ ...node, itemId: items.get(node.id) ?? 0 })) };

    lastStep = undefined;
    set({
        history: { ...state.history, [current.id]: back ? { undo: undo.slice(0, -1), redo: [ ...redo, here ] } : { undo: [ ...undo, here ], redo: redo.slice(0, -1) } },
        blueprints: state.blueprints.map(blueprint => (blueprint.id === next.id ? next : blueprint)),
        pending: { ...state.pending, [next.id]: true },
        selectedNode: undefined,
        selectedWire: undefined,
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

        const blueprints = graphs.map(readBlueprint).filter((blueprint): blueprint is Blueprint => !!blueprint);

        if (!blueprints.length) blueprints.push(emptyBlueprint('Blueprint 1'));

        set({
            ...initial(),
            status: 'ready',
            toolbox,
            kinds: Object.fromEntries(toolbox.map(entry => [ entry.type, entry.kind ])),
            names: Object.fromEntries(toolbox.map(entry => [ entry.type, entry.name ])),
            pins: Object.fromEntries(pins.map(pin => [ pin.type, pin ])),
            blueprints,
            currentId: blueprints[0].id,
        });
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
    });
};

/** Asks the room for its blueprints: as the editor opens, and in each room entered while it is open. */
export const load = () => {
    timers.forEach(timer => clearTimeout(timer));
    timers.clear();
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

    return true;
};

export const setView = (view: EditorState['view']) => set({ view });

export const select = (node: string | undefined, wire?: number) => set({ selectedNode: node, selectedWire: wire, picking: state.picking === node ? state.picking : undefined });

export const setPicking = (node: string | undefined) => set({ picking: node, selectedNode: node ?? state.selectedNode });

export const openBlueprint = (id: string) => set({ currentId: id, selectedNode: undefined, selectedWire: undefined, picking: undefined, view: initial().view });

export const addBlueprint = () => {
    let number = state.blueprints.length + 1;

    while (state.blueprints.some(blueprint => blueprint.name === `Blueprint ${number}`)) number++;

    const blueprint = emptyBlueprint(`Blueprint ${number}`);

    set({ blueprints: [ ...state.blueprints, blueprint ], currentId: blueprint.id, selectedNode: undefined, selectedWire: undefined, picking: undefined, view: initial().view });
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

    set({ blueprints, currentId: blueprints[0].id, selectedNode: undefined, selectedWire: undefined, picking: undefined });
};

export const addNode = (entry: ToolboxEntry | 'pick', x: number, y: number) => {
    const node: BlueprintNode = entry === 'pick'
        ? { id: newId(), kind: 'pick', type: '', itemId: 0, furni: [], label: '', x, y }
        : { id: newId(), kind: entry.kind === 'channel' ? 'channel' : 'box', type: entry.type, itemId: 0, furni: [], label: '', x, y };

    edit(blueprint => ({ ...blueprint, nodes: [ ...blueprint.nodes, node ] }), { selectedNode: node.id, selectedWire: undefined, picking: entry === 'pick' ? node.id : undefined });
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
