/**
 * The drawing: nodes, their pins and the wires between them, panned by dragging the background and
 * zoomed with the wheel. Everything is drawn by hand on Pixi graphics, and every press is told
 * apart here (a pin, a node, a wire, the background) rather than by a Pixi target per part: a
 * hundred nodes are then three graphics, not a thousand containers.
 */
import { Box, Region } from '@nitrodevco/client-module-sdk/theme';
import { memo, useEffect, useMemo, useRef, useState } from 'react';

import { type BlueprintNode, type BoxKind, canWire, CHIP_ROW, COMMENT_HEADER, HEADER_HEIGHT, NODE_WIDTH, nodeHeight, type Pin, PIN_RADIUS, PIN_ROW, type PinPlace, pinsOf, placePins, type ToolboxEntry } from './model';
import { Dot, Field, Text } from './kit';
import { COLOR, FLOW_COLOR, hex, KIND_COLOR } from './palette';
import { addNode, addWire, checkpoint, configure, copyNode, currentOf, type EditorState, getState, kindOf, moveNode, paste, placeComment, redo, removeComment, removeNode, removeWire, select, setPicking, setView, tidy, undo, useEditor } from './store';

export const CANVAS_WIDTH = 860;
export const CANVAS_HEIGHT = 540;

const MIN_ZOOM = 0.4;
const MAX_ZOOM = 1.6;
const GRID = 24;
/** Every this many grid lines is a stronger one. */
const GRID_STRONG = 4;
/** A dragged node stops on half a grid square, so that nodes line up. */
const snap = (value: number) => Math.round(value / (GRID / 2)) * (GRID / 2);

/** The zoom buttons, bottom left: where each is and what it does to the zoom. */
const CONTROL_Y = CANVAS_HEIGHT - 30;
const CONTROL_HEIGHT = 20;
const CONTROLS = [
    { id: 'out', x: 10, width: 22, label: '-' },
    { id: 'reset', x: 36, width: 46, label: '' },
    { id: 'in', x: 86, width: 22, label: '+' },
    { id: 'fit', x: 112, width: 34, label: 'Fit' },
] as const;

/** The minimap, bottom right: the whole drawing, and the part of it on screen. */
const MAP = { x: CANVAS_WIDTH - 160, y: CANVAS_HEIGHT - 104, width: 150, height: 94 };

/** The little of Pixi the canvas uses. */
interface Graphics {
    clear(): Graphics;
    rect(x: number, y: number, width: number, height: number): Graphics;
    roundRect(x: number, y: number, width: number, height: number, radius: number): Graphics;
    circle(x: number, y: number, radius: number): Graphics;
    poly(points: number[]): Graphics;
    moveTo(x: number, y: number): Graphics;
    lineTo(x: number, y: number): Graphics;
    bezierCurveTo(ax: number, ay: number, bx: number, by: number, x: number, y: number): Graphics;
    fill(style: unknown): Graphics;
    stroke(style: unknown): Graphics;
    toLocal(point: { x: number; y: number }): { x: number; y: number };
    on(event: string, handler: (event: PointerLike) => void): void;
    off(event: string, handler: (event: PointerLike) => void): void;
}

interface PointerLike {
    global: { x: number; y: number };
    button?: number;
    deltaY?: number;
    stopPropagation?: () => void;
    preventDefault?: () => void;
}

interface Laid {
    node: BlueprintNode;
    kind: BoxKind;
    pins: Pin[];
    places: PinPlace[];
    height: number;
    /** What the node's box is set to, in a line: shown in a row under its pins. */
    summary: string;
}

type Drag =
    | { type: 'pan'; fromX: number; fromY: number; viewX: number; viewY: number; moved: boolean }
    | { type: 'node'; id: string; offsetX: number; offsetY: number; moved: boolean }
    | { type: 'wire'; from: Laid; pin: PinPlace }
    | { type: 'comment'; id: string; offsetX: number; offsetY: number; moved: boolean; inside: { id: string; dx: number; dy: number }[] }
    | { type: 'resize'; id: string; moved: boolean };

/** A wire let go over the empty canvas: what could be added there to take it. */
interface QuickAdd {
    x: number;
    y: number;
    cx: number;
    cy: number;
    from: string;
    pin: Pin;
}

const QUICK_WIDTH = 190;
const QUICK_ROWS = 7;

/** The row a pick node has under its pin: how many furni it holds, and the button that picks them. */
const PICK_ROWS = 1;

const layOut = (state: EditorState): Laid[] => (currentOf(state)?.nodes ?? []).map((node) => {
    const kind = kindOf(state, node);
    const pins = pinsOf(kind, state.pins[node.type]);

    const summary = kind === 'pick' ? '' : state.summaries[node.id] ?? '';

    return { node, kind, pins, places: placePins(node, pins), height: nodeHeight(pins, (kind === 'pick') || summary ? PICK_ROWS : 0), summary };
});

const wireCurve = (g: Graphics, ax: number, ay: number, bx: number, by: number) => {
    const bend = Math.max(40, Math.abs(bx - ax) * 0.5);

    g.moveTo(ax, ay).bezierCurveTo(ax + bend, ay, bx - bend, by, bx, by);
};

/** How near a point is to a wire, by walking its curve. */
const wireDistance = (x: number, y: number, ax: number, ay: number, bx: number, by: number): number => {
    const bend = Math.max(40, Math.abs(bx - ax) * 0.5);
    let nearest = Infinity;

    for (let step = 0; step <= 24; step++) {
        const t = step / 24;
        const u = 1 - t;
        const px = u * u * u * ax + 3 * u * u * t * (ax + bend) + 3 * u * t * t * (bx - bend) + t * t * t * bx;
        const py = u * u * u * ay + 3 * u * u * t * ay + 3 * u * t * t * by + t * t * t * by;

        nearest = Math.min(nearest, Math.hypot(px - x, py - y));
    }

    return nearest;
};

/** The drawing's extent, with the part of it on screen: what the minimap shows and "Fit" frames. */
const extent = (laid: Laid[], view?: EditorState['view']) => {
    const comments = currentOf(getState())?.comments ?? [];
    let left = Infinity;
    let top = Infinity;
    let right = -Infinity;
    let bottom = -Infinity;

    for (const { node, height } of laid) {
        left = Math.min(left, node.x);
        top = Math.min(top, node.y);
        right = Math.max(right, node.x + NODE_WIDTH);
        bottom = Math.max(bottom, node.y + height);
    }

    for (const comment of comments) {
        left = Math.min(left, comment.x);
        top = Math.min(top, comment.y);
        right = Math.max(right, comment.x + comment.width);
        bottom = Math.max(bottom, comment.y + comment.height);
    }

    if (view) {
        left = Math.min(left, -view.x / view.zoom);
        top = Math.min(top, -view.y / view.zoom);
        right = Math.max(right, (CANVAS_WIDTH - view.x) / view.zoom);
        bottom = Math.max(bottom, (CANVAS_HEIGHT - view.y) / view.zoom);
    }

    return Number.isFinite(left) ? { left, top, width: Math.max(1, right - left), height: Math.max(1, bottom - top) } : undefined;
};

/** How the minimap maps the drawing onto itself. */
const mapScale = (laid: Laid[], view: EditorState['view']) => {
    const all = extent(laid, view)!;
    const scale = Math.min((MAP.width - 8) / all.width, (MAP.height - 8) / all.height);

    return { scale, x: MAP.x + (MAP.width - all.width * scale) / 2 - all.left * scale, y: MAP.y + (MAP.height - all.height * scale) / 2 - all.top * scale };
};

const clampZoom = (zoom: number) => Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, zoom));

/** Zooms about the middle of the canvas. */
const zoomTo = (zoom: number) => {
    const { view } = getState();
    const next = clampZoom(zoom);
    const cx = (CANVAS_WIDTH / 2 - view.x) / view.zoom;
    const cy = (CANVAS_HEIGHT / 2 - view.y) / view.zoom;

    setView({ zoom: next, x: CANVAS_WIDTH / 2 - cx * next, y: CANVAS_HEIGHT / 2 - cy * next });
};

const fit = (laid: Laid[]) => {
    const all = extent(laid);

    if (!all) return setView({ x: 40, y: 30, zoom: 1 });

    const zoom = clampZoom(Math.min((CANVAS_WIDTH - 80) / all.width, (CANVAS_HEIGHT - 110) / all.height, 1));

    setView({ zoom, x: (CANVAS_WIDTH - all.width * zoom) / 2 - all.left * zoom, y: (CANVAS_HEIGHT - 30 - all.height * zoom) / 2 - all.top * zoom });
};

/** The toolbar's "Tidy": the drawing laid out left to right, and all of it in view. */
export const tidyDrawing = () => {
    const heights = new Map(layOut(getState()).map(entry => [ entry.node.id, entry.height ]));

    tidy(node => heights.get(node.id) ?? 0);
    fit(layOut(getState()));
};

/** A toolbox entry pressed: the canvas places it where the pointer is let go, or in its middle. */
let beginPlacing: ((entry: ToolboxEntry | 'pick') => void) | undefined;

export const placeFromToolbox = (entry: ToolboxEntry | 'pick') => beginPlacing?.(entry);

const DOUBLE_PRESS_MS = 350;

export const Canvas = () => {
    const state = useEditor(editor => editor);
    const background = useRef<Graphics | null>(null);
    const drag = useRef<Drag | undefined>(undefined);
    /** Whether the last press anywhere was on the canvas: its keys (Delete) are listened to only then. */
    const pressed = useRef(false);
    /** The node last pressed and when: a second press soon after opens its wired form. */
    const tapped = useRef<{ id: string; at: number } | undefined>(undefined);
    const [ loose, setLoose ] = useState<{ pin: PinPlace; x: number; y: number } | undefined>(undefined);
    const [ quick, setQuick ] = useState<QuickAdd | undefined>(undefined);
    const laid = useMemo(() => layOut(state), [ state.blueprints, state.currentId, state.pins, state.kinds, state.summaries ]);
    const latest = useRef({ laid, state });

    latest.current = { laid, state };

    const blueprint = currentOf(state);
    const errors = (blueprint && state.errors[blueprint.id]) || [];
    const { view } = state;

    const toWorld = (event: PointerLike) => {
        const local = background.current!.toLocal(event.global);
        const { view: at } = getState();

        return { cx: local.x, cy: local.y, x: (local.x - at.x) / at.zoom, y: (local.y - at.y) / at.zoom };
    };

    const pinAt = (x: number, y: number): { laid: Laid; place: PinPlace } | undefined => {
        for (const entry of [ ...latest.current.laid ].reverse()) {
            for (const place of entry.places) {
                if (Math.hypot(place.x - x, place.y - y) <= PIN_RADIUS + 5) return { laid: entry, place };
            }
        }

        return undefined;
    };

    const nodeAt = (x: number, y: number): Laid | undefined => [ ...latest.current.laid ].reverse().find(entry => (x >= entry.node.x) && (x <= entry.node.x + NODE_WIDTH) && (y >= entry.node.y) && (y <= entry.node.y + entry.height));

    const wireEnds = (index: number) => {
        const wire = currentOf(latest.current.state)?.wires[index];
        const from = wire && latest.current.laid.find(entry => entry.node.id === wire.from)?.places.find(place => place.pin.output && (place.pin.name === wire.fromPin));
        const to = wire && latest.current.laid.find(entry => entry.node.id === wire.to)?.places.find(place => !place.pin.output && (place.pin.name === wire.toPin));

        return from && to ? { from, to } : undefined;
    };

    const wireAt = (x: number, y: number): number | undefined => {
        const wires = currentOf(latest.current.state)?.wires ?? [];

        for (let index = wires.length - 1; index >= 0; index--) {
            const ends = wireEnds(index);

            if (ends && (wireDistance(x, y, ends.from.x, ends.from.y, ends.to.x, ends.to.y) <= 6)) return index;
        }

        return undefined;
    };

    const connect = (from: Laid, pin: PinPlace, x: number, y: number) => {
        const hit = pinAt(x, y);
        const node = hit?.laid ?? nodeAt(x, y);

        if (!node) {
            // Let go over nothing: offer what could stand there and take this wire.
            const { view: at } = getState();

            return setQuick({ x, y, cx: x * at.zoom + at.x, cy: y * at.zoom + at.y, from: from.node.id, pin: pin.pin });
        }

        if (node.node.id === from.node.id) return;

        // Let go on a pin, or anywhere on a node: its first pin that takes this wire.
        const target = hit && canWire(pin.pin, hit.place.pin) ? hit.place : node.places.find(place => canWire(pin.pin, place.pin));

        if (target) addWire({ from: from.node.id, fromPin: pin.pin.name, to: node.node.id, toPin: target.pin.name });
    };

    const onMove = (event: PointerLike) => {
        const active = drag.current;

        if (!active) return;

        const at = toWorld(event);

        if (active.type === 'pan') {
            active.moved ||= Math.hypot(at.cx - active.fromX, at.cy - active.fromY) > 3;
            setView({ ...getState().view, x: active.viewX + at.cx - active.fromX, y: active.viewY + at.cy - active.fromY });
        } else if (active.type === 'node') {
            if (!active.moved) checkpoint();

            active.moved = true;
            moveNode(active.id, snap(at.x - active.offsetX), snap(at.y - active.offsetY));
        } else if (active.type === 'comment') {
            if (!active.moved) checkpoint();

            active.moved = true;

            const x = Math.round(at.x - active.offsetX);
            const y = Math.round(at.y - active.offsetY);

            // The nodes that stood inside the frame go where it goes.
            placeComment(active.id, { x, y });
            active.inside.forEach(node => moveNode(node.id, x + node.dx, y + node.dy));
        } else if (active.type === 'resize') {
            const comment = currentOf(getState())?.comments.find(entry => entry.id === active.id);

            if (!comment) return;
            if (!active.moved) checkpoint();

            active.moved = true;
            placeComment(active.id, { width: Math.round(at.x - comment.x), height: Math.round(at.y - comment.y) });
        } else {
            setLoose({ pin: active.pin, x: at.x, y: at.y });
        }
    };

    const last = useRef<PointerLike | undefined>(undefined);
    const track = (event: PointerLike) => {
        last.current = event;
        onMove(event);
    };

    const stop = () => {
        const active = drag.current;

        drag.current = undefined;
        background.current?.off('globalpointermove', track);
        window.removeEventListener('pointerup', stop);

        if (!active) return;

        if ((active.type === 'pan') && !active.moved) select(undefined);

        if ((active.type === 'wire') && last.current) {
            const at = toWorld(last.current);

            connect(active.from, active.pin, at.x, at.y);
        }

        setLoose(undefined);
    };

    const begin = (next: Drag, event: PointerLike) => {
        drag.current = next;
        last.current = event;
        background.current?.on('globalpointermove', track);
        window.addEventListener('pointerup', stop);
    };

    const onPointerDown = (event: PointerLike) => {
        if (event.button) return;

        pressed.current = true;
        setQuick(undefined);

        const at = toWorld(event);

        if ((at.cy >= CONTROL_Y) && (at.cy <= CONTROL_Y + CONTROL_HEIGHT)) {
            const control = CONTROLS.find(entry => (at.cx >= entry.x) && (at.cx <= entry.x + entry.width));

            if (control?.id === 'out') return zoomTo(getState().view.zoom - 0.1);
            if (control?.id === 'in') return zoomTo(getState().view.zoom + 0.1);
            if (control?.id === 'reset') return zoomTo(1);
            if (control?.id === 'fit') return fit(latest.current.laid);
        }

        if (latest.current.laid.length && (at.cx >= MAP.x) && (at.cx <= MAP.x + MAP.width) && (at.cy >= MAP.y) && (at.cy <= MAP.y + MAP.height)) {
            // A press on the minimap brings that part of the drawing to the middle.
            const { view: from } = getState();
            const map = mapScale(latest.current.laid, from);

            return setView({ ...from, x: CANVAS_WIDTH / 2 - ((at.cx - map.x) / map.scale) * from.zoom, y: CANVAS_HEIGHT / 2 - ((at.cy - map.y) / map.scale) * from.zoom });
        }

        const pin = pinAt(at.x, at.y);

        if (pin?.place.pin.output) {
            setLoose({ pin: pin.place, x: at.x, y: at.y });

            return begin({ type: 'wire', from: pin.laid, pin: pin.place }, event);
        }

        if (pin) {
            // A wired input pin gives its wire back to the pointer, to move or drop it.
            const wires = currentOf(getState())?.wires ?? [];
            const index = wires.findLastIndex(wire => (wire.to === pin.laid.node.id) && (wire.toPin === pin.place.pin.name));
            const ends = index >= 0 ? wireEnds(index) : undefined;
            const source = ends && latest.current.laid.find(entry => entry.node.id === wires[index].from);

            if (ends && source) {
                removeWire(index);
                setLoose({ pin: ends.from, x: at.x, y: at.y });

                return begin({ type: 'wire', from: source, pin: ends.from }, event);
            }

            return;
        }

        const node = nodeAt(at.x, at.y);

        if (node) {
            // A pick node's last row is its button: picking in the room on and off.
            if ((node.kind === 'pick') && (at.y >= node.node.y + node.height - CHIP_ROW - 4)) return setPicking(getState().picking === node.node.id ? undefined : node.node.id);

            select(node.node.id);

            const before = tapped.current;

            tapped.current = { id: node.node.id, at: performance.now() };

            if ((before?.id === node.node.id) && (tapped.current.at - before.at < DOUBLE_PRESS_MS)) {
                tapped.current = undefined;

                if (configure(node.node.id)) return;
            }

            return begin({ type: 'node', id: node.node.id, offsetX: at.x - node.node.x, offsetY: at.y - node.node.y, moved: false }, event);
        }

        const wire = wireAt(at.x, at.y);

        if (wire !== undefined) return select(undefined, wire);

        // A comment is taken by its title bar (the frame and the nodes in it move) or its corner.
        const comments = currentOf(getState())?.comments ?? [];
        const comment = [ ...comments ].reverse().find(entry => (at.x >= entry.x) && (at.x <= entry.x + entry.width) && (at.y >= entry.y) && (at.y <= entry.y + entry.height));

        if (comment && (at.x >= comment.x + comment.width - 14) && (at.y >= comment.y + comment.height - 14)) {
            select(undefined, undefined, comment.id);

            return begin({ type: 'resize', id: comment.id, moved: false }, event);
        }

        if (comment && (at.y <= comment.y + COMMENT_HEADER)) {
            const inside = latest.current.laid
                .filter(entry => (entry.node.x >= comment.x) && (entry.node.y >= comment.y) && (entry.node.x + NODE_WIDTH <= comment.x + comment.width) && (entry.node.y + entry.height <= comment.y + comment.height))
                .map(entry => ({ id: entry.node.id, dx: entry.node.x - comment.x, dy: entry.node.y - comment.y }));

            select(undefined, undefined, comment.id);

            return begin({ type: 'comment', id: comment.id, offsetX: at.x - comment.x, offsetY: at.y - comment.y, moved: false, inside }, event);
        }

        begin({ type: 'pan', fromX: at.cx, fromY: at.cy, viewX: getState().view.x, viewY: getState().view.y, moved: false }, event);
    };

    const onWheel = (event: PointerLike) => {
        const at = toWorld(event);
        const { view: from } = getState();
        const zoom = clampZoom(from.zoom * ((event.deltaY ?? 0) > 0 ? 0.9 : 1.1));

        // What is under the pointer stays under it.
        setView({ zoom, x: at.cx - at.x * zoom, y: at.cy - at.y * zoom });
        event.stopPropagation?.();
        event.preventDefault?.();
    };

    useEffect(() => {
        beginPlacing = (entry) => {
            const from = last.current = undefined;
            const follow = (event: PointerLike) => { last.current = event; };
            const drop = () => {
                background.current?.off('globalpointermove', follow);
                window.removeEventListener('pointerup', drop);

                const { view: at, blueprints, currentId } = getState();
                const count = blueprints.find(entry => entry.id === currentId)?.nodes.length ?? 0;
                const local = last.current && background.current ? background.current.toLocal(last.current.global) : from;
                const inside = local && (local.x >= 0) && (local.y >= 0) && (local.x <= CANVAS_WIDTH) && (local.y <= CANVAS_HEIGHT);
                // Let go over the canvas: there. Only clicked: in the middle, each a little off the last.
                const cx = inside ? local.x : CANVAS_WIDTH / 2 - (NODE_WIDTH * at.zoom) / 2 + (count % 6) * 18;
                const cy = inside ? local.y : CANVAS_HEIGHT / 3 + (count % 6) * 18;

                addNode(entry, Math.round((cx - at.x) / at.zoom), Math.round((cy - at.y) / at.zoom));
            };

            background.current?.on('globalpointermove', follow);
            window.addEventListener('pointerup', drop);
        };

        // The client's chat field holds the keyboard whenever nothing else does, so "is a field
        // focused" says nothing: the keys are the canvas's while the last press was on it.
        const onAnyPress = () => { pressed.current = false; };
        const onKey = (event: KeyboardEvent) => {
            const { selectedNode, selectedWire, selectedComment, picking } = getState();

            if (event.key === 'Escape') setQuick(undefined);
            if ((event.key === 'Escape') && picking) return setPicking(undefined);
            if (!pressed.current) return;

            if ((event.ctrlKey || event.metaKey) && ((event.key === 'z') || (event.key === 'Z') || (event.key === 'y'))) {
                if ((event.key === 'y') || event.shiftKey) redo();
                else undo();

                return event.preventDefault();
            }

            if ((event.ctrlKey || event.metaKey) && [ 'c', 'v', 'd' ].includes(event.key.toLowerCase())) {
                const key = event.key.toLowerCase();

                // Copy, paste, and both at once.
                if ((key !== 'v') && selectedNode) copyNode(selectedNode);
                if ((key === 'v') || ((key === 'd') && selectedNode)) paste();

                return event.preventDefault();
            }

            if ((event.key !== 'Delete') && (event.key !== 'Backspace')) return;

            if (selectedNode) removeNode(selectedNode);
            else if (selectedWire !== undefined) removeWire(selectedWire);
            else if (selectedComment) removeComment(selectedComment);
            else return;

            event.preventDefault();
        };

        window.addEventListener('keydown', onKey);
        window.addEventListener('pointerdown', onAnyPress, true);

        return () => {
            beginPlacing = undefined;
            window.removeEventListener('keydown', onKey);
            window.removeEventListener('pointerdown', onAnyPress, true);
            window.removeEventListener('pointerup', stop);
        };
    }, []);

    const drawBackground = (g: Graphics) => {
        g.clear().rect(0, 0, CANVAS_WIDTH, CANVAS_HEIGHT).fill({ color: hex(COLOR.board) });

        const lines = (step: number, color: string) => {
            for (let x = ((view.x % step) + step) % step; x < CANVAS_WIDTH; x += step) g.moveTo(x, 0).lineTo(x, CANVAS_HEIGHT);
            for (let y = ((view.y % step) + step) % step; y < CANVAS_HEIGHT; y += step) g.moveTo(0, y).lineTo(CANVAS_WIDTH, y);

            g.stroke({ color: hex(color), width: 1 });
        };

        if (view.zoom >= 0.7) lines(GRID * view.zoom, COLOR.grid);

        lines(GRID * GRID_STRONG * view.zoom, COLOR.gridStrong);
    };

    const drawComments = (g: Graphics) => {
        g.clear();

        for (const comment of blueprint?.comments ?? []) {
            const chosen = comment.id === state.selectedComment;

            g.roundRect(comment.x, comment.y, comment.width, comment.height, 4).fill({ color: 0x000000, alpha: 0.035 }).stroke({ color: hex(chosen ? COLOR.select : COLOR.line), width: chosen ? 2 : 1 });
            g.roundRect(comment.x + 1, comment.y + 1, comment.width - 2, COMMENT_HEADER, 3).fill({ color: 0x000000, alpha: 0.07 });
            // The corner it is resized by.
            g.poly([ comment.x + comment.width - 3, comment.y + comment.height - 12, comment.x + comment.width - 3, comment.y + comment.height - 3, comment.x + comment.width - 12, comment.y + comment.height - 3 ]).fill({ color: hex(chosen ? COLOR.select : COLOR.line) });
        }
    };

    const drawWires = (g: Graphics) => {
        g.clear();

        const draw = (ax: number, ay: number, bx: number, by: number, color: number, width: number, alpha = 1) => {
            // A dark line under each wire keeps crossing wires apart.
            wireCurve(g, ax, ay, bx, by);
            g.stroke({ color: hex(COLOR.board), width: width + 3, alpha: 0.9 * alpha });
            wireCurve(g, ax, ay, bx, by);
            g.stroke({ color, width, alpha });
        };

        (blueprint?.wires ?? []).forEach((_, index) => {
            const ends = wireEnds(index);

            if (!ends) return;

            const flow = ends.from.pin.flow;
            const chosen = index === state.selectedWire;

            draw(ends.from.x, ends.from.y, ends.to.x, ends.to.y, hex(chosen ? COLOR.select : FLOW_COLOR[flow]), (flow === 'exec' ? 3 : 2) + (chosen ? 1 : 0));
        });

        if (loose) draw(loose.pin.x, loose.pin.y, loose.x, loose.y, hex(FLOW_COLOR[loose.pin.pin.flow]), 2, 0.7);
    };

    const drawOverlay = (g: Graphics) => {
        g.clear();

        for (const control of CONTROLS) {
            g.rect(control.x, CONTROL_Y, control.width, CONTROL_HEIGHT).fill({ color: hex(COLOR.raised) }).stroke({ color: hex(COLOR.edge), width: 1 });
        }

        if (!laid.length) return;

        const map = mapScale(laid, view);

        g.rect(MAP.x, MAP.y, MAP.width, MAP.height).fill({ color: hex(COLOR.inset), alpha: 0.92 }).stroke({ color: hex(COLOR.line), width: 1 });

        for (const { node, kind, height } of laid) {
            g.rect(map.x + node.x * map.scale, map.y + node.y * map.scale, Math.max(3, NODE_WIDTH * map.scale), Math.max(2, height * map.scale)).fill({ color: hex(node.id === state.selectedNode ? COLOR.select : KIND_COLOR[kind]) });
        }

        g.rect(map.x + (-view.x / view.zoom) * map.scale, map.y + (-view.y / view.zoom) * map.scale, (CANVAS_WIDTH / view.zoom) * map.scale, (CANVAS_HEIGHT / view.zoom) * map.scale).stroke({ color: hex(COLOR.text), width: 1, alpha: 0.8 });
    };

    const wired = useMemo(() => {
        const ends = new Set<string>();

        for (const wire of blueprint?.wires ?? []) ends.add(`${wire.from}>${wire.fromPin}`).add(`${wire.to}<${wire.toPin}`);

        return ends;
    }, [ blueprint?.wires ]);

    return (
        <Box layout={{ width: CANVAS_WIDTH, height: CANVAS_HEIGHT, overflow: 'hidden' } as never}>
            <pixiGraphics ref={background} eventMode="static" cursor="default" draw={drawBackground} onPointerDown={onPointerDown} onWheel={onWheel} />
            <pixiContainer x={view.x} y={view.y} scale={view.zoom} eventMode="none">
                <pixiGraphics draw={drawComments} />
                { (blueprint?.comments ?? []).map(comment => (
                    <pixiText key={comment.id} text={clip(comment.text, Math.max(4, Math.floor(comment.width / 7.5)))} x={comment.x + 9} y={comment.y + 5} resolution={2} style={COMMENT} />
                )) }
                <pixiGraphics draw={drawWires} />
                { laid.map(entry => (
                    <NodeView
                        key={entry.node.id}
                        entry={entry}
                        title={entry.kind === 'pick' ? entry.node.label || 'Room furni' : entry.node.label || state.names[entry.node.type] || entry.node.type}
                        selected={entry.node.id === state.selectedNode}
                        failed={errors.some(error => error.nodeId === entry.node.id)}
                        picking={state.picking === entry.node.id}
                        lit={!!state.lit[entry.node.id]}
                        wired={wired} />
                )) }
            </pixiContainer>
            <pixiContainer eventMode="none">
                <pixiGraphics draw={drawOverlay} />
                { CONTROLS.map(control => (
                    <pixiText key={control.id} text={control.label || `${Math.round(view.zoom * 100)}%`} anchor={0.5} x={control.x + control.width / 2} y={CONTROL_Y + CONTROL_HEIGHT / 2} resolution={2} style={LABEL} />
                )) }
            </pixiContainer>
            { quick ? <QuickAddList quick={quick} close={() => setQuick(undefined)} /> : null }
        </Box>
    );
};

/**
 * What a wire let go over the empty canvas may be given: the boxes with a pin that takes it,
 * searched by name. The one pressed is added there, wired.
 */
const QuickAddList = ({ quick, close }: { quick: QuickAdd; close: () => void }) => {
    const toolbox = useEditor(editor => editor.toolbox);
    const pins = useEditor(editor => editor.pins);
    const [ search, setSearch ] = useState('');
    const words = search.trim().toLowerCase();
    const fitting = useMemo(() => toolbox
        .map(entry => ({ entry, pin: pinsOf(entry.kind as BoxKind, pins[entry.type]).find(pin => canWire(quick.pin, pin)) }))
        .filter(({ entry, pin }) => pin && (!words || entry.name.toLowerCase().includes(words)))
        .sort((a, b) => a.entry.name.localeCompare(b.entry.name)), [ toolbox, pins, quick, words ]);
    const height = 58 + Math.max(1, Math.min(QUICK_ROWS, fitting.length)) * 19;

    const place = (entry: ToolboxEntry, pin: Pin) => {
        const id = addNode(entry, Math.round(quick.x), Math.round(quick.y - HEADER_HEIGHT - PIN_ROW / 2), false);

        addWire({ from: quick.from, fromPin: quick.pin.name, to: id, toPin: pin.name });
        close();
    };

    return (
        <Region backgroundColor={COLOR.edge} interactive layout={{ position: 'absolute', left: Math.min(quick.cx, CANVAS_WIDTH - QUICK_WIDTH - 6), top: Math.min(quick.cy, CANVAS_HEIGHT - height - 6), width: QUICK_WIDTH, padding: 1 } as never}>
            <Region backgroundColor={COLOR.panel} layout={{ flexGrow: 1, flexDirection: 'column', gap: 3, padding: 5 }}>
                <Field value={search} onChange={setSearch} focused placeholder="Search..." width={QUICK_WIDTH - 12} maxLength={30} />
                <Text text={fitting.length ? 'Boxes that fit this pin' : 'Nothing fits this pin'} color={COLOR.dim} />
                { fitting.slice(0, QUICK_ROWS).map(({ entry, pin }) => (
                    <Region key={entry.type} backgroundColor={COLOR.raised} interactive layout={{ width: QUICK_WIDTH - 12, height: 18, flexDirection: 'row', alignItems: 'center', gap: 6, paddingLeft: 6 }} onPointerTap={() => place(entry, pin!)}>
                        <Dot color={KIND_COLOR[entry.kind as BoxKind] ?? COLOR.dim} size={6} />
                        <Text text={clip(entry.name, 24)} />
                    </Region>
                )) }
                <Text text={fitting.length > QUICK_ROWS ? `${fitting.length - QUICK_ROWS} more - type to narrow. Esc cancels` : 'Press one to add it - Esc cancels'} color={COLOR.dim} />
            </Region>
        </Region>
    );
};

interface NodeViewProps {
    entry: Laid;
    title: string;
    selected: boolean;
    failed: boolean;
    picking: boolean;
    /** Its box ran a moment ago. */
    lit: boolean;
    wired: Set<string>;
}

/** One node: its own graphics and texts, so a node over another hides it whole. */
const NodeView = memo(({ entry, title, selected, failed, picking, lit, wired }: NodeViewProps) => {
    const { node, kind, places, height, summary } = entry;
    const built = (node.kind === 'pick') || !!node.itemId;

    const draw = (g: Graphics) => {
        const edge = selected ? COLOR.select : failed ? COLOR.bad : COLOR.edge;

        g.clear();

        if (lit) g.roundRect(-6, -6, NODE_WIDTH + 12, height + 12, 9).fill({ color: hex(COLOR.picking), alpha: 0.85 }).stroke({ color: hex(COLOR.warn), width: 1 });
        else if (selected) g.roundRect(-4, -4, NODE_WIDTH + 8, height + 8, 7).fill({ color: hex(COLOR.select), alpha: 0.18 });

        g.roundRect(2, 3, NODE_WIDTH, height, 4).fill({ color: 0x000000, alpha: 0.16 });
        // One shape: the header's colour to the node's own edge, the body under it, one outline.
        g.roundRect(0, 0, NODE_WIDTH, height, 4).fill({ color: hex(KIND_COLOR[kind]) });
        g.roundRect(0, HEADER_HEIGHT, NODE_WIDTH, height - HEADER_HEIGHT, 4).fill({ color: hex(COLOR.raised) });
        g.rect(0, HEADER_HEIGHT, NODE_WIDTH, 5).fill({ color: hex(COLOR.raised) });
        g.roundRect(0, 0, NODE_WIDTH, height, 4).stroke({ color: hex(edge), width: selected || failed ? 2 : 1 });

        if ((kind === 'pick') || summary) g.roundRect(8, height - CHIP_ROW - 2, NODE_WIDTH - 16, CHIP_ROW - 4, 3).fill({ color: hex(picking ? COLOR.picking : COLOR.inset) }).stroke({ color: hex(picking ? COLOR.warn : COLOR.line), width: 1 });

        for (const place of places) {
            const x = place.x - node.x;
            const y = place.y - node.y;
            const color = hex(FLOW_COLOR[place.pin.flow]);
            const joined = wired.has(place.pin.output ? `${node.id}>${place.pin.name}` : `${node.id}<${place.pin.name}`);

            if (place.pin.flow === 'exec') {
                // An arrow, as a blueprint's flow pins are.
                g.poly([ x - 4, y - 6, x + 5, y, x - 4, y + 6 ]).fill({ color: joined ? color : hex(COLOR.raised) }).stroke({ color, width: 1.5 });
            } else {
                g.circle(x, y, PIN_RADIUS).fill({ color: joined ? color : hex(COLOR.inset) }).stroke({ color, width: 2 });
            }
        }
    };

    return (
        <pixiContainer x={node.x} y={node.y} alpha={built ? 1 : 0.75}>
            <pixiGraphics draw={draw} />
            <pixiText text={clip(title, kind === 'pick' ? 20 : 25)} x={8} y={4} resolution={2} style={TITLE} />
            { kind === 'pick' ? <pixiText text={`x${node.furni.length}`} anchor={{ x: 1, y: 0 }} x={NODE_WIDTH - 8} y={4} resolution={2} style={TITLE} /> : null }
            { places.map(place => (place.pin.label ? (
                <pixiText
                    key={place.pin.name}
                    text={place.pin.label}
                    anchor={{ x: place.pin.output ? 1 : 0, y: 0.5 }}
                    x={place.pin.output ? NODE_WIDTH - 23 : 23}
                    y={place.y - node.y}
                    resolution={2}
                    style={LABEL} />
            ) : null)) }
            { kind === 'pick' ? (
                <pixiText
                    text={picking ? 'Click furni in the room - Esc' : node.furni.length ? 'Pick in room' : 'Pick furni in the room'}
                    anchor={0.5}
                    x={NODE_WIDTH / 2}
                    y={height - CHIP_ROW / 2 - 4}
                    resolution={2}
                    style={LABEL} />
            ) : summary ? (
                <pixiText text={clip(summary, 26)} anchor={{ x: 0, y: 0.5 }} x={14} y={height - CHIP_ROW / 2 - 4} resolution={2} style={LABEL} />
            ) : null }
        </pixiContainer>
    );
});

const clip = (text: string, length: number) => (text.length > length ? `${text.slice(0, length - 1)}…` : text);

const FONT = 'Ubuntu, Arial, sans-serif';
const TITLE = { fontFamily: FONT, fontSize: 12, fontWeight: 'bold', fill: 0xffffff, dropShadow: { color: 0x000000, alpha: 0.4, distance: 1, angle: Math.PI / 2, blur: 0 } };
const LABEL = { fontFamily: FONT, fontSize: 11, fill: hex(COLOR.text) };
const COMMENT = { fontFamily: FONT, fontSize: 12, fontWeight: 'bold', fill: hex(COLOR.heading) };
