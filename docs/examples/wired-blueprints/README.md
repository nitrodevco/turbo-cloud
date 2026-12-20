# Wired blueprints: wired drawn as a graph

A room's wired as a drawing instead of stacks of furni: nodes are wired boxes, wires say what runs
after what and where each box takes its furni and users from. The plugin compiles a drawing to
wired stacks and builds them as **virtual wired** (`docs/rules/wired.md`): boxes on no tile, which
the room runs exactly as it runs placed ones. Nothing is placed in the room.

The plugin has two halves: the server (`server/`: the graph, the compiler, the build, the
messages and the table drawings are kept in) and the editor (`client/`: a client module the server
bundles and nitro-next loads, `docs/client-modules.md` there).

It is a source-only plugin (`docs/plugin-loading.md`); the server compiles `server/**/*.cs` and
bundles `client/src/index.tsx`.

| File | What it is |
| --- | --- |
| `server/BlueprintGraph.cs` | the drawing: nodes, wires, pin names |
| `server/BlueprintCompiler.cs` | drawing to stacks; pure, no room needed |
| `server/BlueprintPlan.cs` | what a drawing compiles to, and the errors |
| `server/BlueprintBuilder.cs` | stands the plan in a room and wires the boxes |
| `server/IBlueprintRoom.cs`, `server/GrainBlueprintRoom.cs` | the room as the build sees it, over `IRoomGrain` |
| `server/BlueprintMessages.cs`, `server/BlueprintHandlers.cs` | the editor's messages (`docs/plugin-messages.md`) |
| `server/BlueprintCatalog.cs` | the toolbox (the hotel's `wf_*` furni by kind) and each box's pins |
| `server/IBlueprintStore.cs`, `server/DbBlueprintStore.cs` | where drawings are kept |
| `server/Database/` | the plugin's table, `wiredblueprints_blueprints`, and its migration (`docs/database.md`) |
| `client/src/model.ts` | the drawing as the editor holds it, and which pins may be wired |
| `client/src/store.ts` | the editor's state, and saving to the server |
| `client/src/kit.tsx` | the editor's controls in the client's Illumina style, as the wired setup forms use it: the frame, buttons, fields, rulers and inset boxes |
| `client/src/palette.ts` | the colours of each kind of wired and each kind of pin |
| `client/src/arrange.ts` | "Tidy": the drawing laid out left to right |
| `client/src/Canvas.tsx` | the canvas: nodes, pins, wires, pan and zoom, minimap |
| `client/src/EditorWindow.tsx` | the window: toolbox, tabs, inspector, status bar, picking furni in the room |
| `client/src/index.tsx` | the module: window, toolbar icon, `:blueprints` |
| `tests/BlueprintCompilerTests.cs` | what each shape of drawing compiles to |

`Turbo.Tests/Plugins/WiredBlueprintsExampleTests.cs` builds drawings in a live room and runs them.

## The editor

Whoever holds `wired.virtual` gets a toolbar icon; `:blueprints` and the link
`wiredblueprints/open` open the editor too. A room has any number of blueprints, one tab each.

The window is laid out as a blueprint editor is: the toolbox on the left (a section per kind of
wired, each in its colour, and a search over all of them), the blueprints as tabs over the drawing
in the middle, the inspector on the right and a status bar along the bottom.

- Drag a box from the toolbox onto the canvas. Drag from an output pin to an input pin to wire;
  drag a wire off its input pin to move or drop it. Only pins that fit take a wire. Flow pins are
  white arrows; furni pins are orange, user pins blue, a selector's selection teal, add-ons purple.
- Drag the background to pan, scroll to zoom; the buttons at the bottom left zoom and fit the
  drawing, and the minimap at the bottom right shows all of it (press it to go there).
- Let a wire go over the empty board and a list offers the boxes with a pin that takes it,
  searched by name: the one pressed is added there, wired.
- **Tidy** lays the drawing out as a blueprint reads: what runs goes left to right, a column a
  step; what feeds a box (picked furni, selectors, add-ons) stands in the column before it, under
  the boxes that run; comment frames are drawn again around their boxes. A dragged node stops on
  half a grid square, so nodes line up.
- **Comment** puts a frame with a line of text behind the nodes that belong together (around the
  selected node, or in the middle of the board). Its title bar moves it with the nodes inside it,
  its corner resizes it. Nothing is built of a comment.
- A box whose wired form holds a text (a message, a keyword) shows its first line under its pins.
- Undo and Redo (Ctrl+Z, Ctrl+Y) step through what was drawn; Delete removes what is selected.
- Ctrl+C copies the selected node, Ctrl+V pastes it a little down and right, Ctrl+D does both.
  The copy is the same box with the same name and picked furni; a box's settings are its item's,
  so the copy starts with none.
- **A node lights up when its box runs.** A virtual box flashes for nobody, so while the editor
  is open it asks the room once a second how often each box has run
  (`IRoomGrain.GetVirtualWiredActivityAsync`) and lights the nodes whose count rose.
- **Test run**, with a built trigger selected, runs that trigger's stack as though it had fired
  for you (`IRoomGrain.TestWiredTriggerAsync`): the trigger is not asked what it heard, the
  selectors, add-ons and conditions decide as for any firing, and the effects really run. The
  inspector lists the boxes that ran, and says so when nothing ran after the trigger.
- The inspector shows the selected node: what each pin comes from and goes to, its problems, and
  the button that opens its settings. With nothing selected it shows the blueprint: its name,
  what is drawn, how many virtual wired it compiles to, and the button that deletes it.
- **Room furni** is a node holding furni of the room: press its button, click furni in the room
  (again to take one out), Escape to finish. The furni of the selected node light up, and the
  inspector names the node so the drawing says what it holds.
- **Double-click a box** (or the inspector's button) for its settings: the hotel's own wired form for that box, opened and
  saved exactly as for a placed one (the server sends the client `OpenEventMessageComposer` for
  the node's virtual item). What a wire gives a pin wins over what the form picked for it at the
  next build; a pin with no wire keeps the form's choice.
- Every change is saved a moment later, and saving builds: the status bar says what runs in the
  room or lists what is wrong, and the nodes at fault are outlined. There is no separate "apply".
- A box's furni and user pins are its logic's source slots; the server tells the editor how many
  a kind of box has once the first one is built, so a new kind of node gains its pins a moment
  after it is dropped.

The editor talks to the server with twelve messages (`docs/plugin-messages.md`):

| Message | Direction | What |
| --- | --- | --- |
| `wiredblueprints.open` | client | asks for the room's blueprints |
| `wiredblueprints.list` | server | whether the player may build here, the toolbox, the blueprints, pins |
| `wiredblueprints.save` | client | one blueprint; the server builds it |
| `wiredblueprints.delete` | client | removes a blueprint and what it built |
| `wiredblueprints.configure` | client | open the wired form of a node's box |
| `wiredblueprints.describe` | client | asks what the room holds of a blueprint |
| `wiredblueprints.described` | server | the stacks its boxes stand in, the room's virtual wired, a line per box with a text |
| `wiredblueprints.watch` | client | asks how often each box of a blueprint has run |
| `wiredblueprints.activity` | server | the count per node whose box has run since the room loaded |
| `wiredblueprints.test` | client | run the stack of a trigger node |
| `wiredblueprints.tested` | server | whether the room took the run |
| `wiredblueprints.built` | server | the blueprint as built (item ids), its errors, pins |

## The drawing

A node is one of:

- **Box**: a wired box, named by its furni (`wf_trg_says_something`). Its settings (text, numbers,
  variables) live in its virtual item and are edited with the box's own wired form, opened on the
  node's `itemId`; the drawing holds none of them.
- **Pick**: furni of the room, by id, for a box's furni pin.
- **Channel**: a virtual antenna or Wired Link that boxes pick for what it is.

A blueprint also keeps its **comments** (`BlueprintComment`: a frame and a text), which the
compiler never reads.

A wire runs from an output pin to an input pin:

| From | Pin | To | Pin | Means |
| --- | --- | --- | --- | --- |
| trigger, effect | `then` | condition, effect | `exec` | runs next |
| condition | `true` / `false` | condition, effect | `exec` | runs when it holds / fails |
| selector | `out` | selector | `in` | the next selector of the chain |
| selector | `out` | box | `furni:n` / `users:n` | slot *n* takes the stack's selection |
| pick, channel | `out` | box | `furni:n` | slot *n* takes these furni |
| add-on | `attach` | trigger | `addons` | changes that trigger's stack |

A slot with no wire keeps the source set in the box's form (the triggering user, and so on).

## How a drawing becomes stacks

A wired stack is triggers, then selectors, add-ons and conditions, then effects; all conditions
are checked before any effect. A drawing is freer than that, so the compiler splits it:

- A trigger, the conditions straight after it and the effects after those are **one stack**.
  Triggers wired to the very same nodes share it.
- **A condition's False side** is a second stack. The first gets a negative Call Stacks
  (`wf_act_neg_call_stacks`) that runs it when the condition fails.
- **A condition after an effect**, or one of several things a node fans out to, starts a stack of
  its own. The build joins the two with a signal: a Send Signal at the end of the first, a Receive
  Signal on the second, and an antenna between them. The send forwards the triggering furni and
  user, and unwired slots in the second stack are moved from "triggering" to "signal" so they
  still mean who started the flow.
- A selector stands in the stack of what it is wired to. An add-on is a stack's, not a box's: it
  is wired to the trigger, the one node with an Add-ons pin, and stands in that trigger's stack.
- A node no flow reaches is parked on a stack of its own, so what was set on it is kept.

The boxes the build adds are in `BlueprintGraph.Generated`, by what they are for, and are reused
by the next build. They count against the room's virtual wired limit.

## Errors

Every error names a node (`BlueprintError.NodeId`) and has a code:

| Code | When |
| --- | --- |
| `flow.merge` | two flows meet at a node (only triggers starting the same flow may share it) |
| `flow.loop` | the flow comes back to a node |
| `selector.shared` | a selector feeds nodes in different stacks |
| `selector.conflict` | two unchained selectors feed one stack: their selections would merge |
| `pin.mixed`, `pin.none`, `pin.source`, `pin.picks` | a pin wired with what it cannot take |
| `wire.*`, `node.*` | a wire or node that makes no sense |
| `box.refused` | the box's own validation refused what is wired to it |
| `room.refused` | the player may not build virtual wired in this room |

A drawing that does not compile is still kept, and its nodes still get their items (so they can
be set up), but the stacks stay as the last good build left them.

## Who may build

The room decides on every call: the `wired.virtual` node together with the room's right to change
wired (`docs/permissions.md`). A build only ever moves or removes items the blueprint itself made
(`BlueprintGraph.Owned`, kept by the server and never taken from the client).

## Not here yet

- An add-on for a stack the build splits off (a condition's False side, a condition after an
  effect): those have no trigger of their own in the drawing to attach it to.
- More of a box's settings on its node than its text (a delay, a team, a variable), and being
  told when a form is saved: a module is not, so the editor asks again for a while after one opens.
- Copying a box's settings with it, copying more than one node at a time.
- A test run that stands in for what the trigger would have heard (a keyword said, a signal's
  furni): it runs with you as the triggering user and nothing else.
- The room's limit on virtual wired in the status bar (a plugin cannot read `WiredConfig`).
- Editing stacks placed in the room, and importing them into a drawing.
- A cap on the size of one drawing, beyond the room's virtual wired limit.
