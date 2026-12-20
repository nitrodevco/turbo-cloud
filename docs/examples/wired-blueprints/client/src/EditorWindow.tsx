/**
 * The editor's window, laid out as a blueprint editor is: the toolbox of the hotel's wired on the
 * left, the room's blueprints as tabs over the drawing in the middle, what is selected on the
 * right, and along the bottom what the room is running of it.
 */
import { type ClientModuleWindowProps, useApi } from '@nitrodevco/client-module-sdk';
import { Box, Frame, Region, ThemeText } from '@nitrodevco/client-module-sdk/theme';
import { type ComponentType, type ReactNode, useEffect, useMemo, useState } from 'react';

import { Canvas, CANVAS_HEIGHT, CANVAS_WIDTH, placeFromToolbox } from './Canvas';
import { type Blueprint, type BlueprintComment, type BlueprintNode, type BoxKind, NODE_WIDTH, pinsOf, type ToolboxEntry } from './model';
import { COLOR, FLOW_COLOR, KIND_COLOR, KIND_LABEL } from './palette';
import { addBlueprint, addComment, clearPicked, configure, currentOf, deleteBlueprint, type EditorState, getState, kindOf, load, openBlueprint, redo, removeComment, removeNode, renameBlueprint, select, setCommentText, setLabel, setPicking, togglePicked, undo, useEditor } from './store';

const TOOLBOX_WIDTH = 196;
const INSPECTOR_WIDTH = 214;
const TOOLBAR_HEIGHT = 28;
const STATUS_HEIGHT = 22;
const PAD = 6;
const WIDTH = TOOLBOX_WIDTH + 1 + CANVAS_WIDTH + 1 + INSPECTOR_WIDTH;
const BODY_HEIGHT = TOOLBAR_HEIGHT + CANVAS_HEIGHT;
const HEIGHT = BODY_HEIGHT + 1 + STATUS_HEIGHT;
/** What the frame's skin adds around its content. */
const FRAME_CHROME = { width: 6, height: 37 };
const INSPECTOR_INNER = INSPECTOR_WIDTH - PAD * 2;

/** The toolbox's sections, in a blueprint's reading order; the last is what a box can be pointed at. */
const SECTIONS: [ BoxKind, string ][] = [
    [ 'trigger', 'Triggers' ],
    [ 'selector', 'Selectors' ],
    [ 'condition', 'Conditions' ],
    [ 'action', 'Effects' ],
    [ 'addon', 'Add-ons' ],
    [ 'variable', 'Variables' ],
    [ 'pick', 'Room references' ],
];

/** The client's theme has more than the SDK types: a text field and a scrolling list. */
interface MoreTheme {
    TextInput: ComponentType<{ value: string; onChange: (value: string) => void; placeholder?: string; placeholderColor?: string; maxLength?: number; layout?: Record<string, unknown>; textColor?: string; backgroundColor?: string | null; focusedBackgroundColor?: string | null; caretColor?: string }>;
    ScrollArea: ComponentType<{ layout?: Record<string, unknown>; contentLayout?: Record<string, unknown>; scrollResetKey?: unknown; children?: ReactNode }>;
}

const Text = ({ text, color = COLOR.text, bold = false, width }: { text: string; color?: string; bold?: boolean; width?: number }) => (
    <ThemeText text={text} textStyle={bold ? 'u_bold' : 'u_regular'} textOptions={{ fill: color, ...(width ? { wordWrap: true, wordWrapWidth: width } : {}) }} />
);

const clip = (text: string, length: number) => (text.length > length ? `${text.slice(0, length - 1)}…` : text);

const Line = ({ vertical = false }: { vertical?: boolean }) => <Region backgroundColor={COLOR.line} layout={vertical ? { width: 1, alignSelf: 'stretch' } : { height: 1, alignSelf: 'stretch' }} />;

/** A flat button with a hairline edge, as the drawing board's own controls have. */
const Pill = ({ label, onTap, color = COLOR.raised, textColor = COLOR.text, bold = false, enabled = true, width }: { label: string; onTap: () => void; color?: string; textColor?: string; bold?: boolean; enabled?: boolean; width?: number }) => (
    <Region backgroundColor={COLOR.line} alpha={enabled ? 1 : 0.45} layout={{ padding: 1, ...(width ? { width } : {}) }} onPointerTap={() => enabled && onTap()}>
        <Region backgroundColor={color} layout={{ height: 18, flexGrow: 1, paddingLeft: 8, paddingRight: 8, alignItems: 'center', justifyContent: 'center' }}>
            <Text text={label} color={textColor} bold={bold} />
        </Region>
    </Region>
);

const Field = ({ value, onChange, placeholder, width, maxLength }: { value: string; onChange: (value: string) => void; placeholder?: string; width: number; maxLength: number }) => {
    const { TextInput } = useApi().libs.theme as unknown as MoreTheme;

    return (
        <Region backgroundColor={COLOR.line} layout={{ padding: 1 }}>
            <TextInput value={value} onChange={onChange} placeholder={placeholder} placeholderColor={COLOR.dim} maxLength={maxLength} textColor={COLOR.text} caretColor={COLOR.text} backgroundColor={COLOR.inset} focusedBackgroundColor={COLOR.inset} layout={{ width: width - 2, height: 20 }} />
        </Region>
    );
};

const Dot = ({ color, size = 8 }: { color: string; size?: number }) => <Region backgroundColor={color} layout={{ width: size, height: size }} />;

// ----- toolbox -----

const sectionOf = (entry: ToolboxEntry): BoxKind => (entry.kind === 'channel' ? 'pick' : (entry.kind as BoxKind));

const Toolbox = () => {
    const { ScrollArea } = useApi().libs.theme as unknown as MoreTheme;
    const toolbox = useEditor(editor => editor.toolbox);
    const [ open, setOpen ] = useState<Partial<Record<BoxKind, boolean>>>({ trigger: true });
    const [ search, setSearch ] = useState('');
    const words = search.trim().toLowerCase();
    const sections = useMemo(() => SECTIONS.map(([ kind, label ]) => ({
        kind,
        label,
        total: toolbox.filter(entry => sectionOf(entry) === kind).length + (kind === 'pick' ? 1 : 0),
        entries: toolbox
            .filter(entry => (sectionOf(entry) === kind) && (!words || `${entry.name} ${entry.type}`.toLowerCase().includes(words)))
            .sort((a, b) => a.name.localeCompare(b.name)),
        pick: (kind === 'pick') && (!words || 'room furni pick'.includes(words)),
    })), [ toolbox, words ]);
    const inner = TOOLBOX_WIDTH - PAD * 2;
    const row = inner - 16;

    return (
        <Box layout={{ width: TOOLBOX_WIDTH, height: BODY_HEIGHT, flexDirection: 'column', gap: 6, padding: PAD }}>
            <Field value={search} onChange={setSearch} placeholder={`Search ${toolbox.length + 1} boxes...`} width={inner} maxLength={40} />
            <ScrollArea layout={{ width: inner, flexGrow: 1, flexShrink: 1 }} contentLayout={{ flexDirection: 'column', gap: 1 }} scrollResetKey={words}>
                { sections.map(section => ((words && !section.entries.length && !section.pick) ? null : (
                    <Box key={section.kind} layout={{ flexDirection: 'column', gap: 1, width: row }}>
                        <Region backgroundColor={COLOR.line} layout={{ padding: 1, width: row, marginTop: 3 }} onPointerTap={() => setOpen({ ...open, [section.kind]: !open[section.kind] })}>
                            <Region backgroundColor={COLOR.raised} layout={{ height: 20, flexGrow: 1, flexDirection: 'row', alignItems: 'center', gap: 6, paddingLeft: 6, paddingRight: 6 }}>
                                <Dot color={KIND_COLOR[section.kind]} />
                                <Text text={section.label} color={COLOR.white} bold />
                                <Box layout={{ flexGrow: 1 }} />
                                <Text text={`${words ? section.entries.length + (section.pick ? 1 : 0) : section.total}`} color={COLOR.dim} />
                            </Region>
                        </Region>
                        { (words || open[section.kind]) ? (
                            <>
                                { section.pick ? <ToolboxRow name="Room furni (pick)" color={KIND_COLOR.pick} width={row} onPress={() => placeFromToolbox('pick')} /> : null }
                                { section.entries.map(entry => <ToolboxRow key={entry.type} name={entry.name} color={KIND_COLOR[entry.kind as BoxKind] ?? COLOR.dim} width={row} onPress={() => placeFromToolbox(entry)} />) }
                            </>
                        ) : null }
                    </Box>
                ))) }
                { (words && sections.every(section => !section.entries.length && !section.pick)) ? <Text text="Nothing matches." color={COLOR.dim} /> : null }
            </ScrollArea>
        </Box>
    );
};

const ToolboxRow = ({ name, color, width, onPress }: { name: string; color: string; width: number; onPress: () => void }) => (
    <Region backgroundColor={COLOR.panel} interactive layout={{ width, height: 18, flexDirection: 'row', alignItems: 'center', gap: 7, paddingLeft: 12 }} onPointerDown={onPress}>
        <Dot color={color} size={6} />
        <Text text={clip(name, 21)} />
    </Region>
);

// ----- tabs and tools -----

/** A comment frame around the selected node, or in the middle of what is on screen. */
const commentHere = () => {
    const editor = getState();
    const node = currentOf(editor)?.nodes.find(entry => entry.id === editor.selectedNode);
    const { view } = editor;

    if (node) addComment(node.x - 20, node.y - 44, NODE_WIDTH + 40, 190);
    else addComment(Math.round((CANVAS_WIDTH / 2 - view.x) / view.zoom - 130), Math.round((CANVAS_HEIGHT / 2 - view.y) / view.zoom - 75));
};

const Toolbar = () => {
    const blueprints = useEditor(editor => editor.blueprints);
    const currentId = useEditor(editor => editor.currentId);
    const steps = useEditor(editor => (currentId ? editor.history[currentId] : undefined));

    return (
        <Box layout={{ width: CANVAS_WIDTH, height: TOOLBAR_HEIGHT, flexDirection: 'row', alignItems: 'center', gap: 3, paddingLeft: PAD, paddingRight: PAD }}>
            { blueprints.map(blueprint => (
                <Pill key={blueprint.id} label={clip(blueprint.name || 'Unnamed', 18)} color={blueprint.id === currentId ? COLOR.board : COLOR.panel} textColor={blueprint.id === currentId ? COLOR.white : COLOR.dim} bold={blueprint.id === currentId} onTap={() => openBlueprint(blueprint.id)} />
            )) }
            <Pill label="+" textColor={COLOR.dim} color={COLOR.panel} onTap={addBlueprint} />
            <Box layout={{ flexGrow: 1 }} />
            <Pill label="Comment" onTap={commentHere} />
            <Box layout={{ width: 6 }} />
            <Pill label="Undo" enabled={!!steps?.undo.length} onTap={undo} />
            <Pill label="Redo" enabled={!!steps?.redo.length} onTap={redo} />
        </Box>
    );
};

// ----- inspector -----

const Heading = ({ text }: { text: string }) => (
    <Box layout={{ flexDirection: 'column', gap: 3, marginTop: 6, width: INSPECTOR_INNER }}>
        <Text text={text} color={COLOR.heading} bold />
        <Line />
    </Box>
);

const titleOf = (editor: EditorState, node: BlueprintNode) => (node.kind === 'pick' ? node.label || 'Room furni' : node.label || editor.names[node.type] || node.type);

/** One pin of the selected node and what its wire, if it has one, comes from or goes to. */
const PinRow = ({ color, label, other, fallback }: { color: string; label: string; other: string[]; fallback: string }) => (
    <Box layout={{ flexDirection: 'row', gap: 6, width: INSPECTOR_INNER, alignItems: 'flex-start' }}>
        <Box layout={{ marginTop: 4 }}><Dot color={color} /></Box>
        <Box layout={{ flexDirection: 'column' }}>
            <Text text={label} />
            <Text text={other.length ? other.map(name => clip(name, 26)).join(', ') : fallback} color={other.length ? COLOR.heading : COLOR.dim} width={INSPECTOR_INNER - 16} />
        </Box>
    </Box>
);

const NodeInspector = ({ node, blueprint }: { node: BlueprintNode; blueprint: Blueprint }) => {
    const editor = useEditor(state => state);
    const kind = kindOf(editor, node);
    const pins = pinsOf(kind, editor.pins[node.type]);
    const errors = (editor.errors[blueprint.id] ?? []).filter(error => error.nodeId === node.id);
    const picking = editor.picking === node.id;
    const nameOf = (id: string) => {
        const other = blueprint.nodes.find(entry => entry.id === id);

        return other ? titleOf(editor, other) : '?';
    };

    return (
        <>
            <Box layout={{ flexDirection: 'row', alignItems: 'center', gap: 6 }}>
                <Dot color={KIND_COLOR[kind]} size={10} />
                <Text text={clip(titleOf(editor, node), 24)} color={COLOR.white} bold />
            </Box>
            <Text text={node.kind === 'pick' ? 'Furni of this room, for a box\'s furni pin.' : `${KIND_LABEL[kind]} - ${node.type}`} color={COLOR.dim} width={INSPECTOR_INNER} />
            { errors.map((error, index) => <Text key={index} text={error.message} color={COLOR.bad} width={INSPECTOR_INNER} />) }

            { node.kind === 'pick' ? (
                <>
                    <Heading text="Name" />
                    <Field value={node.label} onChange={label => setLabel(node.id, label)} placeholder="Room furni" width={INSPECTOR_INNER} maxLength={20} />
                    <Heading text="Picked furni" />
                    <Box layout={{ flexDirection: 'row', width: INSPECTOR_INNER }}>
                        <Text text={picking ? 'Click furni in the room' : node.furni.length ? 'In the room' : 'None yet'} color={picking ? COLOR.select : COLOR.text} />
                        <Box layout={{ flexGrow: 1 }} />
                        <Text text={`${node.furni.length}`} color={COLOR.white} bold />
                    </Box>
                    <Box layout={{ flexDirection: 'row', gap: 4 }}>
                        <Pill label={picking ? 'Done' : 'Pick in room'} color={picking ? COLOR.select : COLOR.blue} textColor={picking ? COLOR.board : COLOR.white} bold onTap={() => setPicking(picking ? undefined : node.id)} />
                        <Pill label="Clear" enabled={!!node.furni.length} onTap={() => clearPicked(node.id)} />
                    </Box>
                </>
            ) : (
                <>
                    <Heading text="Settings" />
                    { node.kind === 'box' ? (
                        <>
                            <Text text={node.itemId ? 'The box\'s own wired form: its texts, numbers, options and what unwired pins use.' : 'This box is not built yet. It is built a moment after the drawing has no problems.'} color={COLOR.dim} width={INSPECTOR_INNER} />
                            { editor.summaries[node.id] ? (
                                <Region backgroundColor={COLOR.line} layout={{ padding: 1, width: INSPECTOR_INNER }}>
                                    <Region backgroundColor={COLOR.inset} layout={{ flexGrow: 1, padding: 5 }}>
                                        <Text text={editor.summaries[node.id]} width={INSPECTOR_INNER - 14} />
                                    </Region>
                                </Region>
                            ) : null }
                            <Pill label="Open wired form" color={COLOR.blue} textColor={COLOR.white} bold enabled={!!node.itemId} onTap={() => configure(node.id)} />
                        </>
                    ) : <Text text="Nothing to set: boxes use it by being wired to it." color={COLOR.dim} width={INSPECTOR_INNER} /> }
                </>
            ) }

            { pins.some(pin => !pin.output) ? <Heading text="Comes from" /> : null }
            { pins.filter(pin => !pin.output).map(pin => (
                <PinRow key={pin.name} color={FLOW_COLOR[pin.flow]} label={pin.label || 'Runs after'} other={blueprint.wires.filter(wire => (wire.to === node.id) && (wire.toPin === pin.name)).map(wire => nameOf(wire.from))} fallback={(pin.flow === 'furni') || (pin.flow === 'users') ? 'Not wired - as set in the wired form' : 'Not wired'} />
            )) }
            { pins.some(pin => pin.output) ? <Heading text="Goes to" /> : null }
            { pins.filter(pin => pin.output).map(pin => (
                <PinRow key={pin.name} color={FLOW_COLOR[pin.flow]} label={pin.label} other={blueprint.wires.filter(wire => (wire.from === node.id) && (wire.fromPin === pin.name)).map(wire => nameOf(wire.to))} fallback="Not wired" />
            )) }

            <Box layout={{ flexGrow: 1 }} />
            <Pill label="Remove from the blueprint" textColor={COLOR.bad} onTap={() => removeNode(node.id)} />
        </>
    );
};

const BlueprintInspector = ({ blueprint }: { blueprint: Blueprint }) => {
    const editor = useEditor(state => state);
    const [ confirming, setConfirming ] = useState(false);
    const errors = editor.errors[blueprint.id] ?? [];
    const counts = SECTIONS
        .map(([ kind, label ]) => ({ kind, label, count: blueprint.nodes.filter(node => (kindOf(editor, node) === kind) || ((kind === 'pick') && (node.kind === 'channel'))).length }))
        .filter(entry => entry.count);
    const added = Object.keys(blueprint.generated).length;
    const built = editor.built[blueprint.id];

    useEffect(() => setConfirming(false), [ blueprint.id ]);

    return (
        <>
            <Text text="Blueprint" color={COLOR.white} bold />
            <Text text="Select a node to see what it is wired to and open its settings." color={COLOR.dim} width={INSPECTOR_INNER} />
            <Heading text="Name" />
            <Field value={blueprint.name} onChange={renameBlueprint} placeholder="Unnamed" width={INSPECTOR_INNER} maxLength={24} />
            <Heading text="Drawn" />
            { counts.length ? counts.map(entry => (
                <Box key={entry.kind} layout={{ flexDirection: 'row', alignItems: 'center', gap: 6, width: INSPECTOR_INNER }}>
                    <Dot color={KIND_COLOR[entry.kind]} />
                    <Text text={entry.label} />
                    <Box layout={{ flexGrow: 1 }} />
                    <Text text={`${entry.count}`} color={COLOR.white} bold />
                </Box>
            )) : <Text text="Nothing yet. Drag a trigger in from the toolbox to start." color={COLOR.dim} width={INSPECTOR_INNER} /> }
            <Heading text="Compiles to" />
            <Region backgroundColor={COLOR.line} layout={{ padding: 1, width: INSPECTOR_INNER }}>
                <Region backgroundColor={COLOR.inset} layout={{ flexGrow: 1, flexDirection: 'column', gap: 2, padding: 6 }}>
                    <Text text={`${blueprint.owned.length} virtual wired${built ? ` in ${built.stacks} ${built.stacks === 1 ? 'stack' : 'stacks'}` : ''}`} color={COLOR.white} bold />
                    { added ? <Text text={`${added} of them added by the build to join stacks (signals, calls)`} color={COLOR.dim} width={INSPECTOR_INNER - 16} /> : null }
                </Region>
            </Region>
            <Text text="No wired furni is placed in the room. These boxes run under the same limits as placed wired." color={COLOR.dim} width={INSPECTOR_INNER} />
            { errors.length ? <Heading text="Problems" /> : null }
            { errors.map((error, index) => (
                <Region key={index} interactive layout={{ width: INSPECTOR_INNER }} onPointerTap={() => error.nodeId && select(error.nodeId)}>
                    <Text text={error.message} color={COLOR.bad} width={INSPECTOR_INNER} />
                </Region>
            )) }
            <Box layout={{ flexGrow: 1 }} />
            <Pill label={confirming ? 'Really delete? Its wired goes too' : 'Delete blueprint'} textColor={COLOR.bad} onTap={() => (confirming ? deleteBlueprint() : setConfirming(true))} />
        </>
    );
};

const CommentInspector = ({ comment }: { comment: BlueprintComment }) => (
    <>
        <Text text="Comment" color={COLOR.white} bold />
        <Text text="A frame around nodes that belong together. Drag its title to move it and the nodes inside it, its corner to resize it. Nothing is built of it." color={COLOR.dim} width={INSPECTOR_INNER} />
        <Heading text="Text" />
        <Field value={comment.text} onChange={text => setCommentText(comment.id, text)} placeholder="Comment" width={INSPECTOR_INNER} maxLength={60} />
        <Box layout={{ flexGrow: 1 }} />
        <Pill label="Remove the comment" textColor={COLOR.bad} onTap={() => removeComment(comment.id)} />
    </>
);

const Inspector = () => {
    const blueprint = useEditor(currentOf);
    const selected = useEditor(editor => editor.selectedNode);
    const selectedComment = useEditor(editor => editor.selectedComment);
    const node = blueprint?.nodes.find(entry => entry.id === selected);
    const comment = blueprint?.comments.find(entry => entry.id === selectedComment);

    return (
        <Box layout={{ width: INSPECTOR_WIDTH, height: BODY_HEIGHT, flexDirection: 'column', gap: 4, padding: PAD, overflow: 'hidden' } as never}>
            { !blueprint ? null : node ? <NodeInspector node={node} blueprint={blueprint} /> : comment ? <CommentInspector comment={comment} /> : <BlueprintInspector blueprint={blueprint} /> }
        </Box>
    );
};

// ----- status -----

const Status = () => {
    const blueprint = useEditor(currentOf);
    const errors = useEditor(editor => (blueprint && editor.errors[blueprint.id]) || undefined);
    const pending = useEditor(editor => !!(blueprint && editor.pending[blueprint.id]));
    const picking = useEditor(editor => editor.picking);
    const built = useEditor(editor => (blueprint ? editor.built[blueprint.id] : undefined));
    const first = errors?.[0];
    const [ color, text ] = first
        ? [ COLOR.bad, `${errors!.length > 1 ? `${errors!.length} problems - ` : ''}${clip(first.message, 70)}` ]
        : pending
            ? [ COLOR.select, 'Building...' ]
            : [ COLOR.good, 'Live' ];

    return (
        <Box layout={{ width: WIDTH, height: STATUS_HEIGHT, flexDirection: 'row', alignItems: 'center', gap: 6, paddingLeft: PAD + 2, paddingRight: PAD + 2 }}>
            <Region backgroundColor={color} interactive layout={{ width: 7, height: 7 }} onPointerTap={() => first?.nodeId && select(first.nodeId)} />
            <Text text={text} color={first ? COLOR.bad : COLOR.white} bold={!first} />
            { first || pending ? null : <Text text="- the room runs what is drawn" color={COLOR.dim} /> }
            { first ? null : (
                <>
                    <Box layout={{ width: 12 }} />
                    <Text text="Boxes" color={COLOR.dim} />
                    <Text text={`${blueprint?.owned.length ?? 0}`} color={COLOR.white} bold />
                    { built ? <Text text={`of ${built.roomBoxes} in the room`} color={COLOR.dim} /> : null }
                    <Box layout={{ width: 8 }} />
                    <Text text="Stacks" color={COLOR.dim} />
                    <Text text={`${built?.stacks ?? 0}`} color={COLOR.white} bold />
                </>
            ) }
            <Box layout={{ flexGrow: 1 }} />
            { picking
                ? <Text text="Pick mode: click furni in the room to add or remove - Esc to finish" color={COLOR.select} />
                : <Text text="Drag from a pin to connect, onto empty board to add - Double-click for settings - Del removes" color={COLOR.dim} /> }
        </Box>
    );
};

/** While a pick node is picking, furni clicked in the room go to it, and its furni are marked there. */
const usePicking = () => {
    const api = useApi();
    const picking = useEditor(editor => editor.picking);
    const selected = useEditor(editor => editor.selectedNode);
    const shownFor = picking ?? selected;
    const furni = useEditor(editor => currentOf(editor)?.nodes.find(node => (node.id === shownFor) && (node.kind === 'pick'))?.furni);
    const marked = useMemo(() => furni ?? [], [ furni?.join(',') ]);

    useEffect(() => (picking ? api.events.on('room.furni.clicked', ({ id, kind }) => togglePicked(kind === 'wall' ? -id : id)) : undefined), [ api, picking ]);
    useEffect(() => (marked.length ? api.room.highlightFurni(marked) : undefined), [ api, marked ]);
};

export const EditorWindow = ({ close }: ClientModuleWindowProps) => {
    const api = useApi();
    const status = useEditor(editor => editor.status);
    const room = api.state.use(state => state.room);
    const title = api.texts.get('wiredblueprints.title', 'Wired Blueprints');

    useEffect(() => {
        load();

        const entered = api.events.on('room.entered', load);

        return () => {
            entered();
            if (getState().picking) setPicking(undefined);
        };
    }, [ api ]);

    usePicking();

    return (
        <Frame id={`${api.key}-editor`} variant="3" caption={room ? `${title}  -  ${room.name}  -  room ${room.id}${room.isOwner ? '  -  editing as owner' : ''}` : title} defaultPosition={{ x: 150, y: 60 }} resizeDirection="none" onClose={close} layout={status === 'ready' ? { width: WIDTH + FRAME_CHROME.width, height: HEIGHT + FRAME_CHROME.height } : { width: 400, height: 120 }} contentLayout={{ flexDirection: 'column', padding: 0 }}>
            { status === 'ready' ? (
                <Region backgroundColor={COLOR.panel} layout={{ width: WIDTH, height: HEIGHT, flexDirection: 'column' }}>
                    <Box layout={{ flexDirection: 'row', height: BODY_HEIGHT }}>
                        <Toolbox />
                        <Line vertical />
                        <Box layout={{ flexDirection: 'column', width: CANVAS_WIDTH }}>
                            <Toolbar />
                            <Canvas />
                        </Box>
                        <Line vertical />
                        <Inspector />
                    </Box>
                    <Line />
                    <Status />
                </Region>
            ) : (
                <Box layout={{ width: 360, height: 60, alignItems: 'center', justifyContent: 'center' }}>
                    <ThemeText text={status === 'refused' ? 'You may not build virtual wired in this room: it takes the wired.virtual permission and the right to change this room\'s wired.' : 'Asking the room for its blueprints...'} textOptions={{ wordWrap: true, wordWrapWidth: 340 }} />
                </Box>
            ) }
        </Frame>
    );
};
