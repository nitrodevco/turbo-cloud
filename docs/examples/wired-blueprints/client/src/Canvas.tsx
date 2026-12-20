/**
 * The drawing: nodes, their pins and the wires between them, panned by dragging the background and
 * zoomed with the wheel. Everything is drawn by hand on Pixi graphics, and every press is told
 * apart here (a pin, a node, a wire, the background) rather than by a Pixi target per part: a
 * hundred nodes are then three graphics, not a thousand containers.
 */
import { Box } from '@nitrodevco/client-module-sdk/theme';
import { useEffect, useMemo, useRef, useState } from 'react';

import { type BlueprintNode, type BoxKind, canWire, HEADER_HEIGHT, NODE_WIDTH, nodeHeight, type Pin, PIN_RADIUS, PIN_ROW, type PinFlow, type PinPlace, pinsOf, placePins, type ToolboxEntry } from './model';
import { addNode, addWire, configure, currentOf, type EditorState, getState, kindOf, moveNode, removeNode, removeWire, select, setPicking, setView, useEditor } from './store';

export const CANVAS_WIDTH = 720;
export const CANVAS_HEIGHT = 470;

const MIN_ZOOM = 0.4;
const MAX_ZOOM = 1.6;
const GRID = 24;

const HEADER: Record<BoxKind, number> = {
    trigger: 0xb23a3a,
    action: 0x2f6fb5,
    condition: 0x2e8b57,
    selector: 0x1f8f8f,
    addon: 0x7a4fb3,
    variable: 0x8a6d1f,
    channel: 0x9a5a1c,
    pick: 0x4b5563,
};

const FLOW: Record<PinFlow, number> = {
    exec: 0xffffff,
    selector: 0x35d0c0,
    furni: 0x35d0c0,
    users: 0xf2a23a,
    addon: 0xb48cf0,
};

const KIND_LABEL: Record<BoxKind, string> = {
    trigger: 'Trigger',
    action: 'Effect',
    condition: 'Condition',
    selector: 'Selector',
    addon: 'Add-on',
    variable: 'Variable',
    channel: 'Channel',
    pick: 'Furni pick',
};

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
}

type Drag =
    | { type: 'pan'; fromX: number; fromY: number; viewX: number; viewY: number; moved: boolean }
    | { type: 'node'; id: string; offsetX: number; offsetY: number }
    | { type: 'wire'; from: Laid; pin: PinPlace };

/** The furni row a pick node has under its pins: how many furni, and the button that picks them. */
const PICK_ROWS = 1;

const layOut = (state: EditorState): Laid[] => (currentOf(state)?.nodes ?? []).map((node) => {
    const kind = kindOf(state, node);
    const pins = pinsOf(kind, state.pins[node.type]);

    return { node, kind, pins, places: placePins(node, pins), height: nodeHeight(pins, kind === 'pick' ? PICK_ROWS : 0) };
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
    const laid = useMemo(() => layOut(state), [ state.blueprints, state.currentId, state.pins, state.kinds ]);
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

        if (!node || (node.node.id === from.node.id)) return;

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
            moveNode(active.id, Math.round(at.x - active.offsetX), Math.round(at.y - active.offsetY));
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

        const at = toWorld(event);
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
            if ((node.kind === 'pick') && (at.y >= node.node.y + node.height - PIN_ROW - 6)) return setPicking(getState().picking === node.node.id ? undefined : node.node.id);

            select(node.node.id);

            const before = tapped.current;

            tapped.current = { id: node.node.id, at: performance.now() };

            if ((before?.id === node.node.id) && (tapped.current.at - before.at < DOUBLE_PRESS_MS)) {
                tapped.current = undefined;

                if (configure(node.node.id)) return;
            }

            return begin({ type: 'node', id: node.node.id, offsetX: at.x - node.node.x, offsetY: at.y - node.node.y }, event);
        }

        const wire = wireAt(at.x, at.y);

        if (wire !== undefined) return select(undefined, wire);

        begin({ type: 'pan', fromX: at.cx, fromY: at.cy, viewX: getState().view.x, viewY: getState().view.y, moved: false }, event);
    };

    const onWheel = (event: PointerLike) => {
        const at = toWorld(event);
        const { view: from } = getState();
        const zoom = Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, from.zoom * ((event.deltaY ?? 0) > 0 ? 0.9 : 1.1)));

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
            const { selectedNode, selectedWire, picking } = getState();

            if ((event.key === 'Escape') && picking) return setPicking(undefined);
            if (!pressed.current || ((event.key !== 'Delete') && (event.key !== 'Backspace'))) return;

            if (selectedNode) removeNode(selectedNode);
            else if (selectedWire !== undefined) removeWire(selectedWire);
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
        g.clear().rect(0, 0, CANVAS_WIDTH, CANVAS_HEIGHT).fill({ color: 0x1b1f27 });

        const step = GRID * view.zoom;

        for (let x = ((view.x % step) + step) % step; x < CANVAS_WIDTH; x += step) g.moveTo(x, 0).lineTo(x, CANVAS_HEIGHT);
        for (let y = ((view.y % step) + step) % step; y < CANVAS_HEIGHT; y += step) g.moveTo(0, y).lineTo(CANVAS_WIDTH, y);

        g.stroke({ color: 0x262c37, width: 1 });
    };

    const drawWires = (g: Graphics) => {
        g.clear();

        (blueprint?.wires ?? []).forEach((_, index) => {
            const ends = wireEnds(index);

            if (!ends) return;

            wireCurve(g, ends.from.x, ends.from.y, ends.to.x, ends.to.y);
            g.stroke({ color: index === state.selectedWire ? 0xffd34d : FLOW[ends.from.pin.flow], width: index === state.selectedWire ? 3 : 2 });
        });

        if (loose) {
            wireCurve(g, loose.pin.x, loose.pin.y, loose.x, loose.y);
            g.stroke({ color: FLOW[loose.pin.pin.flow], width: 2, alpha: 0.7 });
        }
    };

    const drawNodes = (g: Graphics) => {
        g.clear();

        for (const { node, kind, places, height } of laid) {
            const failed = errors.some(error => error.nodeId === node.id);
            const edge = node.id === state.selectedNode ? 0xffd34d : failed ? 0xff5252 : 0x0b0d11;

            g.roundRect(node.x + 2, node.y + 3, NODE_WIDTH, height, 6).fill({ color: 0x000000, alpha: 0.35 });
            g.roundRect(node.x, node.y, NODE_WIDTH, height, 6).fill({ color: 0x2a303b }).stroke({ color: edge, width: (edge === 0x0b0d11) ? 1 : 2 });
            g.roundRect(node.x + 1, node.y + 1, NODE_WIDTH - 2, HEADER_HEIGHT, 5).fill({ color: HEADER[kind] });
            g.rect(node.x + 1, node.y + HEADER_HEIGHT - 5, NODE_WIDTH - 2, 6).fill({ color: HEADER[kind] });

            if (kind === 'pick') {
                const picking = state.picking === node.id;

                g.roundRect(node.x + 8, node.y + height - PIN_ROW - 5, NODE_WIDTH - 16, PIN_ROW, 4).fill({ color: picking ? 0xffd34d : 0x3b4454 });
            }

            for (const place of places) {
                const color = FLOW[place.pin.flow];
                const wired = (blueprint?.wires ?? []).some(wire => (place.pin.output ? (wire.from === node.id) && (wire.fromPin === place.pin.name) : (wire.to === node.id) && (wire.toPin === place.pin.name)));

                if (place.pin.flow === 'exec') {
                    // An arrow, as a blueprint's flow pins are.
                    g.poly([ place.x - 5, place.y - 5, place.x + 1, place.y - 5, place.x + 6, place.y, place.x + 1, place.y + 5, place.x - 5, place.y + 5 ]);
                } else {
                    g.circle(place.x, place.y, PIN_RADIUS);
                }

                g.fill({ color: wired ? color : 0x1b1f27 }).stroke({ color, width: 1.5 });
            }
        }
    };

    const title = (entry: Laid) => (entry.kind === 'pick' ? 'Furni pick' : entry.node.label || state.names[entry.node.type] || entry.node.type);

    return (
        <Box layout={{ width: CANVAS_WIDTH, height: CANVAS_HEIGHT, overflow: 'hidden' } as never}>
            <pixiGraphics ref={background} eventMode="static" cursor="default" draw={drawBackground} onPointerDown={onPointerDown} onWheel={onWheel} />
            <pixiContainer x={view.x} y={view.y} scale={view.zoom} eventMode="none">
                <pixiGraphics draw={drawWires} />
                <pixiGraphics draw={drawNodes} />
                { laid.map(entry => (
                    <pixiContainer key={entry.node.id} x={entry.node.x} y={entry.node.y}>
                        <pixiText text={clip(title(entry), 24)} x={8} y={4} resolution={2} style={TITLE} />
                        { entry.places.map(place => (place.pin.label ? (
                            <pixiText
                                key={place.pin.name}
                                text={place.pin.label}
                                anchor={{ x: place.pin.output ? 1 : 0, y: 0.5 }}
                                x={place.pin.output ? NODE_WIDTH - 11 : 11}
                                y={place.y - entry.node.y}
                                resolution={2}
                                style={LABEL} />
                        ) : null)) }
                        { entry.kind === 'pick' ? (
                            <pixiText
                                text={state.picking === entry.node.id ? `Click furni in the room (${entry.node.furni.length})` : `${entry.node.furni.length} furni - pick`}
                                anchor={{ x: 0.5, y: 0.5 }}
                                x={NODE_WIDTH / 2}
                                y={entry.height - PIN_ROW / 2 - 5}
                                resolution={2}
                                style={state.picking === entry.node.id ? LABEL_DARK : LABEL} />
                        ) : (
                            <pixiText text={KIND_LABEL[entry.kind]} anchor={{ x: 1, y: 0 }} x={NODE_WIDTH - 8} y={entry.height - 15} resolution={2} style={FAINT} />
                        ) }
                    </pixiContainer>
                )) }
            </pixiContainer>
        </Box>
    );
};

const clip = (text: string, length: number) => (text.length > length ? `${text.slice(0, length - 1)}…` : text);

const FONT = 'Ubuntu, Arial, sans-serif';
const TITLE = { fontFamily: FONT, fontSize: 12, fontWeight: 'bold', fill: 0xffffff };
const LABEL = { fontFamily: FONT, fontSize: 11, fill: 0xd7dde8 };
const LABEL_DARK = { fontFamily: FONT, fontSize: 11, fill: 0x1b1f27 };
const FAINT = { fontFamily: FONT, fontSize: 9, fill: 0x7d8797 };
