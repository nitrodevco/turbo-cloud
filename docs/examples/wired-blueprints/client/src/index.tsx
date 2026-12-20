/**
 * The "wiredblueprints" client module: the editor that draws a room's wired as a graph
 * (docs/examples/wired-blueprints/README.md). The server builds it from this folder.
 *
 * It opens from a toolbar icon, the `:blueprints` chat command and the `wiredblueprints/open`
 * link, for players the hotel gave `wired.virtual`; whether they may build in the room they are in
 * is the room's to say, and the window says so when it refuses.
 */
import { assetUrl, defineModule } from '@nitrodevco/client-module-sdk';

import { EditorWindow } from './EditorWindow';
import { start } from './store';

const NODE = 'wired.virtual';
const WINDOW = 'editor';

export default defineModule({
    activate(api) {
        start(api);

        api.windows.register(WINDOW, EditorWindow);
        api.links.handle('wiredblueprints', (link) => {
            if (link === 'wiredblueprints/open') api.windows.open(WINDOW);
        });
        api.chatCommands.register({
            name: 'blueprints',
            description: api.texts.get('wiredblueprints.command', 'Open the wired blueprint editor'),
            run: () => api.windows.toggle(WINDOW),
        });

        // The icon is for who may build: permissions come after the module, and change.
        let icon: (() => void) | undefined;
        const showIcon = () => {
            const allowed = api.state.hasPermission(NODE);

            if (allowed && !icon) {
                icon = api.toolbar.add({ id: WINDOW, icon: assetUrl('icon.png'), tooltip: api.texts.get('wiredblueprints.title', 'Wired blueprints'), onClick: () => api.windows.toggle(WINDOW) });
            } else if (!allowed && icon) {
                icon();
                icon = undefined;
            }
        };

        showIcon();
        api.state.subscribe(showIcon);
        api.events.on('room.entered', showIcon);
    },
});
