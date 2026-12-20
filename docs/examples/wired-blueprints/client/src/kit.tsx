/**
 * The editor's controls, in the client's Illumina style as the wired setup uses it
 * (nitro-next `IlluminaWiredStyle`): the light frame, `il_*` texts, the 102 button, the 105 border
 * around a white field, the two-line ruler. The skins are the client's own, so a hotel's theme
 * that restyles the wired setup restyles the editor with it.
 */
import { useApi } from '@nitrodevco/client-module-sdk';
import { Box, Region, ThemeText } from '@nitrodevco/client-module-sdk/theme';
import type { ComponentType, ReactNode } from 'react';

import { COLOR } from './palette';

type Loose = ComponentType<Record<string, unknown> & { children?: ReactNode }>;

/** The parts of the client's theme the SDK does not type. */
export const useIllumina = () => useApi().libs.theme as unknown as { Button: Loose; Border: Loose; ScrollArea: Loose; TextInput: Loose; Frame: Loose };

/** The wired setup's frame template: its skin, tint, shadow and the margins around its content. */
export const FRAME = {
    variant: '102',
    tintColor: '#e2e2e2',
    dropShadow: { distance: 4, angle: 0, alpha: 0.35, blur: 20 },
    margins: [ 6, 25, 6, 7 ] as const,
};

export const Text = ({ text, color, bold = false, width }: { text: string; color?: string; bold?: boolean; width?: number }) => (
    <ThemeText text={text} textStyle="il_regular" textOptions={{ ...(color ? { fill: color } : {}), ...(bold ? { fontWeight: 'bold' } : {}), ...(width ? { wordWrap: true, wordWrapWidth: width } : {}) } as never} />
);

/** The style's ruler: a dark line over a light one. */
export const Ruler = ({ vertical = false }: { vertical?: boolean }) => (
    <Box layout={vertical ? { flexDirection: 'row', width: 2, alignSelf: 'stretch' } : { flexDirection: 'column', height: 2, alignSelf: 'stretch' }}>
        <Region backgroundColor={COLOR.line} layout={vertical ? { width: 1, alignSelf: 'stretch' } : { height: 1, alignSelf: 'stretch' }} />
        <Region backgroundColor="#ffffff" alpha={0.69} layout={vertical ? { width: 1, alignSelf: 'stretch' } : { height: 1, alignSelf: 'stretch' }} />
    </Box>
);

export const Btn = ({ label, onTap, enabled = true, pressed = false, width }: { label: string; onTap: () => void; enabled?: boolean; pressed?: boolean; width?: number }) => {
    const { Button } = useIllumina();

    return (
        <Box alpha={enabled ? 1 : 0.5} layout={{ flexShrink: 0 }}>
            <Button variant="102" textStyle="il_button" disabled={!enabled} pressed={pressed} selected={pressed} onPointerTap={() => enabled && onTap()} layout={{ height: 22, minHeight: 22, minWidth: width ?? 30, ...(width ? { width } : {}) }}>
                { label }
            </Button>
        </Box>
    );
};

/** A white field in the style's input border. */
export const Field = ({ value, onChange, placeholder, width, maxLength, focused }: { value: string; onChange: (value: string) => void; placeholder?: string; width: number; maxLength: number; focused?: boolean }) => {
    const { Border, TextInput } = useIllumina();

    return (
        <Box layout={{ position: 'relative', width, height: 21, flexShrink: 0 }}>
            <Border variant="105" layout={{ position: 'absolute', left: 0, top: 0, right: 0, bottom: 0 }} />
            <Box layout={{ position: 'absolute', left: 4, top: 2, right: 4, bottom: 3, flexDirection: 'row' }}>
                <TextInput value={value} onChange={onChange} placeholder={placeholder} placeholderColor={COLOR.dim} maxLength={maxLength} textStyle="il_regular" textColor="#4a4a4a" backgroundColor={null} focusedBackgroundColor={null} {...(focused ? { focused: true } : {})} layout={{ width: width - 8, height: 16 }} />
            </Box>
        </Box>
    );
};

/** A box set into the window, in the style's border. */
export const Inset = ({ width, children }: { width: number; children?: ReactNode }) => {
    const { Border } = useIllumina();

    return (
        <Box layout={{ position: 'relative', width, flexShrink: 0 }}>
            <Border variant="105" tintColor="#dadada" layout={{ position: 'absolute', left: 0, top: 0, right: 0, bottom: 0 }} />
            <Box layout={{ flexDirection: 'column', gap: 2, padding: 6, width }}>
                { children }
            </Box>
        </Box>
    );
};

export const Dot = ({ color, size = 8 }: { color: string; size?: number }) => <Region backgroundColor={color} layout={{ width: size, height: size }} />;

export const clip = (text: string, length: number) => (text.length > length ? `${text.slice(0, length - 1)}…` : text);
