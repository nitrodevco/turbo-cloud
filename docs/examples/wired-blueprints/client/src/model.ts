/**
 * A blueprint as the editor holds it and the server reads it (server/BlueprintGraph.cs, as
 * BlueprintJson writes it): nodes, wires, and what each kind of node has for pins.
 */
export type NodeKind = 'box' | 'pick' | 'channel';

/** What a box is, as the toolbox says: decides its pins and its colour. */
export type BoxKind = 'trigger' | 'action' | 'condition' | 'selector' | 'addon' | 'variable' | 'channel' | 'pick';

export interface BlueprintNode {
    id: string;
    kind: NodeKind;
    type: string;
    itemId: number;
    furni: number[];
    label: string;
    x: number;
    y: number;
}

export interface BlueprintWire {
    from: string;
    fromPin: string;
    to: string;
    toPin: string;
}

/** A frame with a line of text behind the nodes it is about; nothing is built of it. */
export interface BlueprintComment {
    id: string;
    text: string;
    x: number;
    y: number;
    width: number;
    height: number;
}

export const COMMENT_HEADER = 24;

export interface Blueprint {
    id: string;
    name: string;
    nodes: BlueprintNode[];
    wires: BlueprintWire[];
    comments: BlueprintComment[];
    generated: Record<string, number>;
    owned: number[];
}

export interface ToolboxEntry {
    type: string;
    kind: string;
    name: string;
}

export interface TypePins {
    type: string;
    furni: number;
    users: number;
}

export interface BlueprintError {
    nodeId: string;
    code: string;
    message: string;
}

/** What a pin carries: only pins that carry the same are wired together. */
export type PinFlow = 'exec' | 'selector' | 'addon' | 'furni' | 'users';

export interface Pin {
    name: string;
    label: string;
    flow: PinFlow;
    output: boolean;
}

export const NODE_WIDTH = 176;
export const HEADER_HEIGHT = 22;
export const PIN_ROW = 18;
export const PIN_RADIUS = 5;
/** How far inside its node's edge a pin sits; its wire runs under the node to it. */
export const PIN_INSET = 12;
/** A dark inset row under a node's pins: what a pick node holds. */
export const CHIP_ROW = 24;

const input = (name: string, label: string, flow: PinFlow): Pin => ({ name, label, flow, output: false });
const output = (name: string, label: string, flow: PinFlow): Pin => ({ name, label, flow, output: true });

const dataPins = (pins: TypePins | undefined): Pin[] => [
    ...Array.from({ length: pins?.furni ?? 0 }, (_, slot) => input(`furni:${slot}`, pins!.furni > 1 ? `Furni ${slot + 1}` : 'Furni', 'furni')),
    ...Array.from({ length: pins?.users ?? 0 }, (_, slot) => input(`users:${slot}`, pins!.users > 1 ? `Users ${slot + 1}` : 'Users', 'users')),
];

/**
 * The pins of a node, inputs and outputs, each top to bottom. Add-ons are a stack's, not a box's,
 * so only the trigger, which stands for its stack, takes them.
 */
export const pinsOf = (kind: BoxKind, pins: TypePins | undefined): Pin[] => {
    switch (kind) {
        case 'trigger':
            return [ output('then', 'Then', 'exec'), input('addons', 'Add-ons', 'addon'), ...dataPins(pins) ];
        case 'action':
            return [ input('exec', '', 'exec'), output('then', 'Then', 'exec'), ...dataPins(pins) ];
        case 'condition':
            return [ input('exec', '', 'exec'), output('true', 'True', 'exec'), output('false', 'False', 'exec'), ...dataPins(pins) ];
        case 'selector':
            return [ input('in', 'After', 'selector'), output('out', 'Selection', 'selector'), ...dataPins(pins) ];
        case 'addon':
            return [ output('attach', 'Attach', 'addon') ];
        case 'channel':
        case 'pick':
            return [ output('out', 'Furni', 'furni') ];
        default:
            return [];
    }
};

/** A selector's output feeds the next selector and any furni or user pin. */
export const canWire = (from: Pin, to: Pin): boolean => {
    if (!from.output || to.output) return false;
    if (from.flow === 'selector') return (to.flow === 'selector') || (to.flow === 'furni') || (to.flow === 'users');

    return from.flow === to.flow;
};

export interface PinPlace {
    pin: Pin;
    x: number;
    y: number;
}

export const nodeHeight = (pins: Pin[], extraRows = 0): number => {
    const inputs = pins.filter(pin => !pin.output).length;
    const outputs = pins.length - inputs;

    return HEADER_HEIGHT + Math.max(inputs, outputs, 1) * PIN_ROW + extraRows * CHIP_ROW + 8;
};

/** Where each pin of a node sits, in the canvas's own coordinates. */
export const placePins = (node: BlueprintNode, pins: Pin[]): PinPlace[] => {
    let inputs = 0;
    let outputs = 0;

    return pins.map((pin) => {
        const row = pin.output ? outputs++ : inputs++;

        return { pin, x: node.x + (pin.output ? NODE_WIDTH - PIN_INSET : PIN_INSET), y: node.y + HEADER_HEIGHT + 4 + row * PIN_ROW + PIN_ROW / 2 };
    });
};

export const newId = (): string => Math.random().toString(36).slice(2, 10) + Date.now().toString(36).slice(-4);

export const emptyBlueprint = (name: string): Blueprint => ({ id: newId(), name, nodes: [], wires: [], comments: [], generated: {}, owned: [] });

/** A blueprint out of the server's JSON; `undefined` for text that is none. */
export const readBlueprint = (json: string): Blueprint | undefined => {
    try {
        const data = JSON.parse(json) as Partial<Blueprint>;

        if (!data || (typeof data.id !== 'string')) return undefined;

        return {
            id: data.id,
            name: data.name ?? '',
            nodes: (data.nodes ?? []).map(node => ({ ...node, furni: node.furni ?? [], label: node.label ?? '', type: node.type ?? '', itemId: node.itemId ?? 0 })),
            wires: data.wires ?? [],
            comments: data.comments ?? [],
            generated: data.generated ?? {},
            owned: data.owned ?? [],
        };
    } catch {
        return undefined;
    }
};
