# Wired blueprints: wired drawn as a graph

A room's wired as a drawing instead of stacks of furni: nodes are wired boxes, wires say what runs
after what and where each box takes its furni and users from. The plugin compiles a drawing to
wired stacks and builds them as **virtual wired** (`docs/rules/wired.md`): boxes on no tile, which
the room runs exactly as it runs placed ones. Nothing is placed in the room.

This folder is the server half: the graph, the compiler, the build and the messages an editor
talks to it with. The editor itself (a client module) is not written yet.

It is a source-only plugin (`docs/plugin-loading.md`); the server compiles `server/*.cs`.

| File | What it is |
| --- | --- |
| `server/BlueprintGraph.cs` | the drawing: nodes, wires, pin names |
| `server/BlueprintCompiler.cs` | drawing to stacks; pure, no room needed |
| `server/BlueprintPlan.cs` | what a drawing compiles to, and the errors |
| `server/BlueprintBuilder.cs` | stands the plan in a room and wires the boxes |
| `server/IBlueprintRoom.cs`, `server/GrainBlueprintRoom.cs` | the room as the build sees it, over `IRoomGrain` |
| `server/BlueprintMessages.cs`, `server/BlueprintHandlers.cs` | the editor's messages (`docs/plugin-messages.md`) |
| `server/IBlueprintStore.cs`, `server/MemoryBlueprintStore.cs` | where drawings are kept (in memory for now) |
| `tests/BlueprintCompilerTests.cs` | what each shape of drawing compiles to |

`Turbo.Tests/Plugins/WiredBlueprintsExampleTests.cs` builds drawings in a live room and runs them.

## The drawing

A node is one of:

- **Box**: a wired box, named by its furni (`wf_trg_says_something`). Its settings (text, numbers,
  variables) live in its virtual item and are edited with the box's own wired form, opened on the
  node's `itemId`; the drawing holds none of them.
- **Pick**: furni of the room, by id, for a box's furni pin.
- **Channel**: a virtual antenna or Wired Link that boxes pick for what it is.

A wire runs from an output pin to an input pin:

| From | Pin | To | Pin | Means |
| --- | --- | --- | --- | --- |
| trigger, effect | `then` | condition, effect | `exec` | runs next |
| condition | `true` / `false` | condition, effect | `exec` | runs when it holds / fails |
| selector | `out` | selector | `in` | the next selector of the chain |
| selector | `out` | box | `furni:n` / `users:n` | slot *n* takes the stack's selection |
| pick, channel | `out` | box | `furni:n` | slot *n* takes these furni |
| add-on | `attach` | trigger, condition, effect | `addons` | changes that node's stack |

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
- A selector and an add-on stand in the stack of what they are wired to.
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

- The editor (client module).
- Drawings are kept in memory: a restart keeps what was built (the room saves its virtual wired)
  and loses the drawings. A plugin table replaces `MemoryBlueprintStore`.
- Editing stacks placed in the room, and importing them into a drawing.
