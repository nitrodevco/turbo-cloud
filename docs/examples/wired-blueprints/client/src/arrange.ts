import { type Blueprint, type BlueprintNode, COMMENT_HEADER, NODE_WIDTH } from './model';

/** The room between two columns of nodes (where the wires run), and between two nodes of a column. */
const COLUMN_GAP = 56;
const ROW_GAP = 36;
const GROUP_GAP = 72;
const FRAME_PAD = 20;

const EXEC_OUT = new Set([ 'then', 'true', 'false' ]);

/**
 * The drawing laid out as a blueprint reads: what runs flows left to right, one column a step,
 * and what feeds a box (picked furni, selectors, add-ons) stands in the column before it, under
 * the boxes that run. Each group of wired boxes is a band of its own, top to bottom, and a comment
 * frame is drawn again around the boxes that stood in it.
 */
export const arrange = (blueprint: Blueprint, heightOf: (node: BlueprintNode) => number): Blueprint => {
    const { nodes, wires } = blueprint;

    if (!nodes.length) return blueprint;

    const byId = new Map(nodes.map(node => [ node.id, node ]));
    const live = wires.filter(wire => byId.has(wire.from) && byId.has(wire.to));
    const runs = live.filter(wire => EXEC_OUT.has(wire.fromPin));
    const feeds = live.filter(wire => !EXEC_OUT.has(wire.fromPin));

    // The column of each box that runs: the longest way to it from a box nothing runs into.
    const column = new Map<string, number>();
    const running = new Set(runs.flatMap(wire => [ wire.from, wire.to ]));

    for (const id of running) column.set(id, 0);

    for (let pass = 0, moved = true; moved && (pass < nodes.length); pass++) {
        moved = false;

        for (const wire of runs) {
            const next = column.get(wire.from)! + 1;

            if (next > column.get(wire.to)!) {
                column.set(wire.to, next);
                moved = true;
            }
        }
    }

    // What feeds a box stands one column before the first box it feeds.
    for (let pass = 0, moved = true; moved && (pass < nodes.length); pass++) {
        moved = false;

        for (const wire of feeds) {
            if (running.has(wire.from) || !column.has(wire.to)) continue;

            const before = column.get(wire.to)! - 1;

            if (!column.has(wire.from) || (before < column.get(wire.from)!)) {
                column.set(wire.from, before);
                moved = true;
            }
        }
    }

    // The groups: boxes a wire joins, in the order they stand now.
    const group = new Map<string, string>();
    const find = (id: string): string => {
        let root = id;

        while (group.get(root) !== root) root = group.get(root)!;

        return root;
    };

    for (const node of nodes) group.set(node.id, node.id);
    for (const wire of live) group.set(find(wire.from), find(wire.to));

    const groups = new Map<string, BlueprintNode[]>();

    for (const node of nodes) {
        const root = find(node.id);

        groups.set(root, [ ...(groups.get(root) ?? []), node ]);
    }

    const left = Math.min(...nodes.map(node => node.x));
    const top = Math.min(...nodes.map(node => node.y));
    const topOf = (members: BlueprintNode[]) => Math.min(...members.map(node => node.y));
    const place = new Map<string, { x: number; y: number }>();
    let y = top;

    for (const members of [ ...groups.values() ].sort((a, b) => topOf(a) - topOf(b))) {
        const first = Math.min(...members.map(node => column.get(node.id) ?? 0));
        const columns = new Map<number, BlueprintNode[]>();

        for (const node of members) {
            const at = (column.get(node.id) ?? 0) - first;

            columns.set(at, [ ...(columns.get(at) ?? []), node ]);
        }

        let bottom = y;

        for (const [ at, stack ] of columns) {
            // The boxes that run on top, then what feeds; each as it stood.
            stack.sort((a, b) => (Number(!running.has(a.id)) - Number(!running.has(b.id))) || (a.y - b.y) || (a.x - b.x));

            let next = y;

            for (const node of stack) {
                place.set(node.id, { x: left + at * (NODE_WIDTH + COLUMN_GAP), y: next });
                next += heightOf(node) + ROW_GAP;
            }

            bottom = Math.max(bottom, next - ROW_GAP);
        }

        y = bottom + GROUP_GAP;
    }

    const inside = (comment: Blueprint['comments'][number], node: BlueprintNode) => (node.x + NODE_WIDTH / 2 >= comment.x) && (node.x + NODE_WIDTH / 2 <= comment.x + comment.width) && (node.y >= comment.y) && (node.y <= comment.y + comment.height);

    return {
        ...blueprint,
        nodes: nodes.map(node => ({ ...node, ...place.get(node.id)! })),
        comments: blueprint.comments.map((comment) => {
            const held = nodes.filter(node => inside(comment, node));

            if (!held.length) return comment;

            const spots = held.map(node => ({ ...place.get(node.id)!, height: heightOf(node) }));
            const x = Math.min(...spots.map(spot => spot.x)) - FRAME_PAD;
            const frameTop = Math.min(...spots.map(spot => spot.y)) - FRAME_PAD - COMMENT_HEADER;

            return {
                ...comment,
                x,
                y: frameTop,
                width: Math.max(...spots.map(spot => spot.x + NODE_WIDTH)) + FRAME_PAD - x,
                height: Math.max(...spots.map(spot => spot.y + spot.height)) + FRAME_PAD - frameTop,
            };
        }),
    };
};
