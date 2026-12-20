/**
 * The editor's window: the room's blueprints as tabs, the toolbox of the hotel's wired on the
 * left, the drawing in the middle and, under it, what the last build said.
 */
import { type ClientModuleWindowProps, useApi } from '@nitrodevco/client-module-sdk';
import { Box, Button, Frame, Region, ThemeText } from '@nitrodevco/client-module-sdk/theme';
import { type ComponentType, type ReactNode, useEffect, useMemo, useState } from 'react';

import { Canvas, CANVAS_HEIGHT, CANVAS_WIDTH, placeFromToolbox } from './Canvas';
import type { ToolboxEntry } from './model';
import { addBlueprint, currentOf, deleteBlueprint, getState, load, openBlueprint, renameBlueprint, select, setPicking, togglePicked, useEditor } from './store';

const TOOLBOX_WIDTH = 176;
const ROW_HEIGHT = 20;

const CATEGORIES: [ string, string ][] = [
    [ 'trigger', 'Triggers' ],
    [ 'condition', 'Conditions' ],
    [ 'action', 'Effects' ],
    [ 'selector', 'Selectors' ],
    [ 'addon', 'Add-ons' ],
    [ 'variable', 'Variables' ],
    [ 'channel', 'Furni' ],
];

const DOT: Record<string, string> = {
    trigger: '#b23a3a',
    action: '#2f6fb5',
    condition: '#2e8b57',
    selector: '#1f8f8f',
    addon: '#7a4fb3',
    variable: '#8a6d1f',
    channel: '#9a5a1c',
};

/** The client's theme has more than the SDK types: a text field and a scrolling list. */
interface MoreTheme {
    TextInput: ComponentType<{ value: string; onChange: (value: string) => void; placeholder?: string; maxLength?: number; layout?: Record<string, unknown>; textColor?: string; backgroundColor?: string | null; border?: string }>;
    ScrollArea: ComponentType<{ layout?: Record<string, unknown>; contentLayout?: Record<string, unknown>; scrollResetKey?: unknown; children?: ReactNode }>;
}

const Text = ({ text, color = '#d7dde8', bold = false, width }: { text: string; color?: string; bold?: boolean; width?: number }) => (
    <ThemeText text={text} textStyle={bold ? 'u_bold' : 'u_regular'} textOptions={{ fill: color, ...(width ? { wordWrap: true, wordWrapWidth: width } : {}) }} />
);

const Toolbox = () => {
    const { TextInput, ScrollArea } = useApi().libs.theme as unknown as MoreTheme;
    const toolbox = useEditor(editor => editor.toolbox);
    const [ category, setCategory ] = useState('trigger');
    const [ search, setSearch ] = useState('');
    const shown = useMemo(() => {
        const words = search.trim().toLowerCase();

        return toolbox
            .filter(entry => (words ? `${entry.name} ${entry.type}`.toLowerCase().includes(words) : entry.kind === category))
            .sort((a, b) => a.name.localeCompare(b.name));
    }, [ toolbox, category, search ]);

    return (
        <Box layout={{ width: TOOLBOX_WIDTH, height: CANVAS_HEIGHT, flexDirection: 'column', gap: 4 }}>
            <TextInput value={search} onChange={setSearch} placeholder="Search wired..." maxLength={40} layout={{ width: TOOLBOX_WIDTH, height: 20 }} />
            <Box layout={{ width: TOOLBOX_WIDTH, flexDirection: 'row', flexWrap: 'wrap', gap: 2 }}>
                { CATEGORIES.map(([ kind, label ]) => (
                    <Region key={kind} backgroundColor={!search && (kind === category) ? DOT[kind] : '#3b4454'} layout={{ paddingLeft: 5, paddingRight: 5, height: 16, alignItems: 'center' }} onPointerTap={() => { setCategory(kind); setSearch(''); }}>
                        <Text text={label} color="#ffffff" />
                    </Region>
                )) }
            </Box>
            <Region backgroundColor="#4b5563" layout={{ width: TOOLBOX_WIDTH, height: ROW_HEIGHT, alignItems: 'center', paddingLeft: 6 }} onPointerDown={() => placeFromToolbox('pick')}>
                <Text text="+ Furni pick (room furni)" color="#ffffff" bold />
            </Region>
            <ScrollArea layout={{ width: TOOLBOX_WIDTH, flexGrow: 1, flexShrink: 1 }} contentLayout={{ flexDirection: 'column', gap: 1 }} scrollResetKey={`${category}/${search}`}>
                { shown.map(entry => <ToolboxRow key={entry.type} entry={entry} />) }
                { shown.length ? null : <Text text={toolbox.length ? 'Nothing matches.' : 'The hotel has no wired furni.'} color="#7d8797" /> }
            </ScrollArea>
        </Box>
    );
};

const ToolboxRow = ({ entry }: { entry: ToolboxEntry }) => (
    <Region backgroundColor="#2a303b" layout={{ width: TOOLBOX_WIDTH - 16, height: ROW_HEIGHT, flexDirection: 'row', alignItems: 'center', gap: 5, paddingLeft: 4 }} onPointerDown={() => placeFromToolbox(entry)}>
        <Region backgroundColor={DOT[entry.kind] ?? '#4b5563'} layout={{ width: 6, height: 12 }} />
        <Text text={entry.name.length > 24 ? `${entry.name.slice(0, 23)}…` : entry.name} />
    </Region>
);

const Tabs = () => {
    const { TextInput } = useApi().libs.theme as unknown as MoreTheme;
    const blueprints = useEditor(editor => editor.blueprints);
    const currentId = useEditor(editor => editor.currentId);
    const current = blueprints.find(blueprint => blueprint.id === currentId);
    const [ confirming, setConfirming ] = useState(false);

    useEffect(() => setConfirming(false), [ currentId ]);

    return (
        <Box layout={{ flexDirection: 'row', alignItems: 'center', gap: 3, height: 22 }}>
            { blueprints.map(blueprint => (
                <Region key={blueprint.id} backgroundColor={blueprint.id === currentId ? '#2f6fb5' : '#3b4454'} layout={{ paddingLeft: 8, paddingRight: 8, height: 20, alignItems: 'center' }} onPointerTap={() => openBlueprint(blueprint.id)}>
                    <Text text={blueprint.name || 'Unnamed'} color="#ffffff" bold={blueprint.id === currentId} />
                </Region>
            )) }
            <Region backgroundColor="#3b4454" layout={{ width: 20, height: 20, alignItems: 'center', justifyContent: 'center' }} onPointerTap={addBlueprint}>
                <Text text="+" color="#ffffff" bold />
            </Region>
            <Box layout={{ flexGrow: 1 }} />
            <Text text="Name" color="#7d8797" />
            <TextInput value={current?.name ?? ''} onChange={renameBlueprint} maxLength={24} layout={{ width: 130, height: 20 }} />
            <Button variant="101" layout={{ height: 20 }} onPointerTap={() => (confirming ? deleteBlueprint() : setConfirming(true))}>{ confirming ? 'Really delete?' : 'Delete' }</Button>
        </Box>
    );
};

const Status = () => {
    const blueprint = useEditor(currentOf);
    const errors = useEditor(editor => (blueprint && editor.errors[blueprint.id]) || undefined);
    const pending = useEditor(editor => !!(blueprint && editor.pending[blueprint.id]));
    const picking = useEditor(editor => editor.picking);
    const first = errors?.[0];

    if (picking) return <Text text="Picking: click furni in the room to add or remove them. Esc, or the node's button, when done." color="#ffd34d" />;
    if (first) return <Region layout={{ flexDirection: 'row', gap: 6 }} onPointerTap={() => first.nodeId && select(first.nodeId)}><Text text={`${errors!.length > 1 ? `${errors!.length} problems. ` : ''}${first.message}`} color="#ff8a8a" width={CANVAS_WIDTH + TOOLBOX_WIDTH - 10} /></Region>;
    if (pending) return <Text text="Building..." color="#7d8797" />;
    if (!blueprint?.nodes.length) return <Text text="Press a wired in the toolbox to add it, then drag from a pin to another to wire them. Drag the background to move, wheel to zoom, Delete to remove." color="#7d8797" width={CANVAS_WIDTH + TOOLBOX_WIDTH - 10} />;

    return <Text text={`Built: ${blueprint.owned.length} virtual wired running in this room. Double-click a box for its settings.`} color="#7fd18b" />;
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
        <Frame id={`${api.key}-editor`} variant="3" caption={api.texts.get('wiredblueprints.title', 'Wired blueprints')} defaultPosition={{ x: 170, y: 70 }} resizeDirection="none" onClose={close} layout={status === 'ready' ? { width: TOOLBOX_WIDTH + CANVAS_WIDTH + 30, height: CANVAS_HEIGHT + 116 } : { width: 400, height: 120 }} contentLayout={{ flexDirection: 'column', gap: 5, padding: 4 }}>
            { status === 'ready' ? (
                <>
                    <Tabs />
                    <Box layout={{ flexDirection: 'row', gap: 5 }}>
                        <Toolbox />
                        <Canvas />
                    </Box>
                    <Box layout={{ minHeight: 28, width: CANVAS_WIDTH + TOOLBOX_WIDTH }}>
                        <Status />
                    </Box>
                </>
            ) : (
                <Box layout={{ width: 360, height: 60, alignItems: 'center', justifyContent: 'center' }}>
                    <ThemeText text={status === 'refused' ? 'You may not build virtual wired in this room: it takes the wired.virtual permission and the right to change this room\'s wired.' : 'Asking the room for its blueprints...'} textOptions={{ wordWrap: true, wordWrapWidth: 340 }} />
                </Box>
            ) }
        </Frame>
    );
};
