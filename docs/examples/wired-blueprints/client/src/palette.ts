/**
 * The editor's colours, on Illumina's light greys: a pale drawing board, each kind of wired in the colour its toolbox
 * section, its nodes' headers and the minimap share, and each kind of pin in the colour of what
 * it carries.
 */
import type { BoxKind, PinFlow } from './model';

export const COLOR = {
    /** The drawing board and its grid: a sheet lighter than the window it lies in. */
    board: '#f1f1f1',
    grid: '#e6e6e6',
    gridStrong: '#d6d6d6',
    /** The window (`IlluminaWiredStyle.backgroundColor`) and its darker band (`advancedBackgroundColor`). */
    panel: '#e2e2e2',
    band: '#cccccc',
    /** A node's body, and what is set into it. */
    raised: '#fafafa',
    inset: '#ffffff',
    edge: '#7a7a7a',
    line: '#aaaaaa',
    text: '#2e2e2e',
    dim: '#666666',
    heading: '#494949',
    link: '#1f6fb5',
    select: '#1f8fe0',
    picking: '#ffe08a',
    good: '#3d9a41',
    warn: '#b45f06',
    bad: '#ed3033',
} as const;

export const KIND_COLOR: Record<BoxKind, string> = {
    trigger: '#b8423a',
    selector: '#1f9c84',
    condition: '#c08a1e',
    action: '#2f76c2',
    addon: '#8a63c9',
    variable: '#4f9d3a',
    channel: '#a86ad1',
    pick: '#b07d1e',
};

export const KIND_LABEL: Record<BoxKind, string> = {
    trigger: 'Trigger',
    selector: 'Selector',
    condition: 'Condition',
    action: 'Effect',
    addon: 'Add-on',
    variable: 'Variable',
    channel: 'Channel',
    pick: 'Room furni',
};

export const FLOW_COLOR: Record<PinFlow, string> = {
    exec: '#3e3e3e',
    selector: '#17957f',
    furni: '#dd7f1d',
    users: '#2a82cf',
    addon: '#8a63c9',
};

/** `#rrggbb` as the number Pixi's graphics take. */
export const hex = (color: string): number => parseInt(color.slice(1), 16);
