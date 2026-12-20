/**
 * Pixi's elements as a module names them (nitro-next docs/client-modules.md, "Shared libraries"):
 * the client registers them, and the module bundles no Pixi, so they are typed loosely here.
 */
import 'react';

declare module 'react' {
    namespace JSX {
        interface IntrinsicElements {
            pixiContainer: Record<string, unknown>;
            pixiGraphics: Record<string, unknown>;
            pixiText: Record<string, unknown>;
        }
    }
}
