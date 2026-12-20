/**
 * The editor's colours: a dark drawing board, each kind of wired in the colour its toolbox
 * section, its nodes' headers and the minimap share, and each kind of pin in the colour of what
 * it carries.
 */
import type { BoxKind, PinFlow } from './model';

export const COLOR = {
    board: '#171a20',
    grid: '#20252e',
    gridStrong: '#262c37',
    panel: '#1e222a',
    raised: '#262b35',
    inset: '#14171c',
    line: '#343b47',
    text: '#d7dde8',
    dim: '#7d8797',
    heading: '#8fd0ff',
    white: '#ffffff',
    select: '#ffd34d',
    good: '#57c26a',
    bad: '#ff6b6b',
    blue: '#2f76c2',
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
    exec: '#ffffff',
    selector: '#35d0c0',
    furni: '#f2a23a',
    users: '#4fb3ff',
    addon: '#b48cf0',
};

/** `#rrggbb` as the number Pixi's graphics take. */
export const hex = (color: string): number => parseInt(color.slice(1), 16);
