using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Avatar;
using Turbo.Primitives.Rooms.Events.Bot;
using Turbo.Primitives.Rooms.Events.Game;
using Turbo.Primitives.Rooms.Events.Pet;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Link;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// Runs the wired of a room. Boxes on one tile form a stack; an event that a stack trigger
/// accepts runs the selectors, addons and conditions of that stack and schedules its actions.
/// Signals, stack calls, periodic triggers and timers are driven from here as well.
/// </summary>
public sealed partial class RoomWiredSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IRoomEventListener
{
    private readonly HashSet<int> _dirtyStackIds = [];
    private readonly Dictionary<int, IWiredStack> _stacksById = [];
    private readonly Dictionary<Type, List<int>> _stackIdsByEventType = [];
    private readonly Dictionary<int, int> _nextUnseenIndexByStackId = [];
    private readonly Dictionary<int, Queue<List<IWiredAction>>> _recentRandomPicksByStackId = [];
    private readonly Queue<RoomEvent> _eventQueue = new();

    // Floor furni whose state wired changed since the last state update. Habbo sends them as one
    // ObjectsDataUpdate per wired tick: the tiles the effects changed and the boxes that flashed
    // (WiredConfig.StateUpdateMs).
    private readonly HashSet<RoomObjectId> _pendingFloorStates = [];

    // The movements of the effects run since the last state update. They follow that update's
    // ObjectsDataUpdate in the same ms: the boxes flash, then the furni move (official client
    // capture, 2026-10-22T22-02-10 and 22-09-06: 16 of 16 firings).
    private readonly List<IComposer> _pendingMoves = [];
    private bool _collectingTickStates;
    private long _nextStateUpdateMs;
    private readonly Dictionary<
        WiredExecutionKey,
        WiredPendingStackExecution
    > _pendingStackExecutions = [];
    private readonly PriorityQueue<(WiredExecutionKey key, long version), long> _stackSchedule =
        new();

    // The periodic and "at given time" triggers of every stack, listed when the stacks are
    // rebuilt, so the tick does not walk every trigger of every stack to find them.
    private readonly List<(IWiredStack Stack, IWiredTrigger Trigger)> _timedTriggers = [];

    // Events turned away because the queue was full, reported once per tick.
    private int _droppedEvents;

    // Queued events the tick and the runs between it and the next may still start.
    private int _eventsLeftThisTick;

    // The switched-on Wired Disablers in the room: while there is one, no trigger fires.
    private readonly HashSet<RoomObjectId> _disabledBy = [];

    private int _tickMs => WiredConfig.TickMs;
    private bool _firstRun = true;
    private bool _initialized;
    private long _nextStackExecutionId = 0;

    // The execution running now; its signals and stack calls run inside it.
    private WiredExecution? _execution;

    // Signal and call runs per stack in the current visit window.
    private readonly Dictionary<int, int> _visitsByStackId = [];
    private long _visitWindowStartMs = long.MinValue;

    // The wall clock the execution time limits and the heavy budget read: the room's clock.
    private Func<long> _wallClockMs = roomGrain.NowMs;

    /// <param name="dormant">
    /// Nobody is in the room and no timed trigger counts (<see cref="RunsTimers"/>): periodic and
    /// "at given time" triggers wait for the first user. Events and scheduled actions still run.
    /// </param>
    public async Task ProcessWiredAsync(long now, bool dormant, CancellationToken ct)
    {
        if (now < State.NextWiredBoundaryMs)
            return;

        while (now >= State.NextWiredBoundaryMs)
            State.NextWiredBoundaryMs += _tickMs;

        if (_droppedEvents > 0)
        {
            Logger.LogWarning(
                "Wired event queue of room {RoomId} was full ({Max}); {Count} events were dropped",
                _roomGrain.RoomId,
                WiredConfig.MaxQueuedEvents,
                _droppedEvents
            );

            _droppedEvents = 0;
        }

        await WiredUiSystem.SettleDroppedAsync(ct);

        _collectingTickStates = true;

        try
        {
            await ProcessWiredTickAsync(now, dormant, ct);
        }
        finally
        {
            _collectingTickStates = false;

            RollHeavyWindow(now);

            if (now >= _nextStateUpdateMs)
            {
                var stateUpdateMs = Math.Max(1, WiredConfig.StateUpdateMs);
                _nextStateUpdateMs = now - now % stateUpdateMs + stateUpdateMs;

                FlushPendingFloorStates();
            }
            // Nothing waits to flash: the moves need not wait for the next state update.
            else if (_pendingFloorStates.Count == 0)
                FlushPendingFloorStates();
        }
    }

    private async Task ProcessWiredTickAsync(long now, bool dormant, CancellationToken ct)
    {
        if (_firstRun)
        {
            await ProcessInternalVariablesAsync(now, ct);

            _firstRun = false;
        }

        await ProcessVariableBoxesAsync(now, ct);
        await ProcessWiredStacksAsync(now, ct);
        await RunDueDeferredAsync(now, ct);

        // A KILLED room runs no wired until the halt ends; what happens meanwhile is not kept.
        if (IsKilled(now))
        {
            DropQueuedEvents();

            return;
        }

        // The room's first tick is its initialization: Room Initialized fires before anything
        // queued meanwhile, such as the entry of whoever loaded the room. Only a room with a Room
        // Initialized trigger runs that execution; one without it spends no wired time on it.
        if (!_initialized)
        {
            _initialized = true;

            if (_stackIdsByEventType.ContainsKey(typeof(WiredRoomInitializedEvent)))
                await RunExecutionAsync(
                    () =>
                        ProcessRoomEventAsync(
                            new WiredRoomInitializedEvent
                            {
                                RoomId = _roomGrain.RoomId,
                                CausedBy = ActionContext.CreateForSystem(_roomGrain.RoomId),
                            },
                            now,
                            ct
                        ),
                    now,
                    ct
                );
        }

        await RunDueScheduledStackExecutionsAsync(now, ct);

        if (_stacksById.Count == 0)
        {
            DropQueuedEvents();

            return;
        }

        if (!dormant)
            await ProcessTimedTriggersAsync(now, ct);

        _eventsLeftThisTick = WiredConfig.MaxEventsPerTick;

        await RunQueuedEventsAsync(now, ct);
    }

    /// <summary>
    /// Runs the events raised since the wired tick at once, in the turn that raised them, rather
    /// than on the next tick: Habbo runs a stack in the server tick of what fired it. The lamp a
    /// Furni Is Used stack toggles changed 0-1 ms after the floor switch flipped, 3 of 3
    /// (official client capture 2026-10-18, WIN63-202610151745); a Says stack's states came in
    /// the same ms as the speaker's chat, 3 of 3 (2026-10-14, WIN63-202610131318). The room calls
    /// it when a call into it ends and after its tick's last system. The events share the tick's
    /// <c>WiredConfig.MaxEventsPerTick</c>; what is past it, or raised while stacks wait
    /// to be rebuilt, before the room's initialization or while it is KILLED, waits for the tick.
    /// </summary>
    public async Task RunRaisedEventsAsync(CancellationToken ct)
    {
        if (_eventQueue.Count == 0 || _eventsLeftThisTick <= 0)
            return;

        if (_execution is not null || _collectingTickStates)
            return;

        if (
            !_initialized
            || _stacksById.Count == 0
            || _dirtyStackIds.Count > 0
            || _dirtyVariableBoxIds.Count > 0
        )
            return;

        var now = NowMs();

        if (IsKilled(now))
            return;

        _collectingTickStates = true;

        try
        {
            await RunQueuedEventsAsync(now, ct);
        }
        finally
        {
            _collectingTickStates = false;

            FlushPendingFloorStates();
        }
    }

    private async Task RunQueuedEventsAsync(long now, CancellationToken ct)
    {
        while (_eventsLeftThisTick > 0 && _eventQueue.Count > 0)
        {
            _eventsLeftThisTick--;

            var evt = _eventQueue.Dequeue();

            if (evt is WiredSignalEvent signal)
                FlashAntennas(signal);

            if (LeaverOf(evt) is { } leaverId)
                await RunLeaveAsync(evt, leaverId, now, ct);
            else
                await RunExecutionAsync(() => ProcessRoomEventAsync(evt, now, ct), now, ct);

            // The window is still open while the stacks its input fires run.
            if (evt is PlayerWiredUiInputEvent press)
                await WiredUiSystem.SettleAsync(press, ct);
        }
    }

    /// <summary>Whether the event waits for its stacks to run.</summary>
    internal bool IsWaiting(RoomEvent evt) => _eventQueue.Any(x => ReferenceEquals(x, evt));

    /// <summary>Whether an execution is running: what it sends may wait for its end.</summary>
    internal bool IsExecuting => _execution is not null;

    /// <summary>Whether the execution running was cancelled: nothing more it starts is run.</summary>
    internal bool IsExecutionStopped => _execution is { IsStopped: true };

    /// <summary>
    /// Runs one execution: <paramref name="start"/> fires the stacks it starts with, then every
    /// action chain they and the signals and stack calls they make choose runs, in the order
    /// chosen, until none is left or the execution is cancelled.
    /// </summary>
    private async Task RunExecutionAsync(Func<Task> start, long now, CancellationToken ct)
    {
        if (_execution is not null)
        {
            await start();

            return;
        }

        var execution = new WiredExecution(now, _wallClockMs());

        _execution = execution;

        try
        {
            await start();

            while (!execution.IsStopped)
            {
                // What the last chain's effects changed reaches the stacks watching it before
                // the next chain runs, as a signal's receivers do.
                if (execution.TryTakeRaised(out var raised))
                {
                    await ProcessRoomEventAsync(raised, now, ct);

                    continue;
                }

                if (!execution.Ready.TryDequeue(out var next))
                    break;

                if (await ExecuteStackChainAsync(next.Key, next.Pending, now, ct))
                    _pendingStackExecutions.Remove(next.Key);
            }
        }
        finally
        {
            _execution = null;

            WriteUnsavedStorage();
            CinematicSystem.SendHeldOperations();

            // Only executions count as the room's wired time: loading boxes and building stacks,
            // which a room does once when it wakes, is not.
            var tookMs = _wallClockMs() - execution.StartedAtWallMs;

            _busyMsInWindow += tookMs;

            KillIfOverrun(execution, tookMs);
        }
    }

    /// <summary>
    /// A signal or stack call made inside an execution reaches its stacks at once: their
    /// selectors and conditions read the room as it is when it is sent, and the actions they
    /// choose join the execution (official client capture: receivers see the state from when the
    /// signal was sent, and two receivers on one antenna do not see each other's changes).
    /// </summary>
    private Task DeliverInExecutionAsync(
        RoomEvent evt,
        WiredExecution execution,
        CancellationToken ct
    )
    {
        if (execution.IsStopped)
            return Task.CompletedTask;

        var timeoutMs = WiredConfig.RecursionTimeoutMs;

        if (timeoutMs > 0 && _wallClockMs() - execution.StartedAtWallMs > timeoutMs)
        {
            if (execution.Stop())
                WiredMonitorSystem.RecordError(WiredErrorKind.RecursionTimeout, execution.Now);

            return Task.CompletedTask;
        }

        if (evt is WiredSignalEvent signal)
            FlashAntennas(signal);

        return ProcessRoomEventAsync(evt, execution.Now, ct);
    }

    /// <summary>
    /// Publishes a stack call and runs the stacks it starts before returning, instead of leaving
    /// them for when the calling chain is done: what Execute Stacks does in a stack with Execute
    /// In Order. What those stacks start in turn (a signal's receivers, a call of their own
    /// without the add-on) waits behind the chains that were already waiting.
    /// </summary>
    public async Task RunCalledStacksInPlaceAsync(WiredStackCalledEvent call, CancellationToken ct)
    {
        if (_execution is not { IsStopped: false } execution)
        {
            await _roomGrain.PublishRoomEventAsync(call, ct);

            return;
        }

        var waiting = execution.Ready.ToList();

        execution.Ready.Clear();

        try
        {
            await _roomGrain.PublishRoomEventAsync(call, ct);

            var called = execution.Ready.ToList();

            execution.Ready.Clear();

            foreach (var (key, pending) in called)
            {
                if (execution.IsStopped)
                    break;

                if (await ExecuteStackChainAsync(key, pending, execution.Now, ct))
                    _pendingStackExecutions.Remove(key);
            }
        }
        finally
        {
            var started = execution.Ready.ToList();

            execution.Ready.Clear();

            foreach (var chain in waiting.Concat(started))
                execution.Ready.Enqueue(chain);
        }
    }

    /// <summary>
    /// A Wired Disabler (<c>FurnitureWiredDisableLogic</c>) was switched on or off, placed or
    /// picked up: while any in the room is on, no trigger fires. Saving and opening boxes go on.
    /// </summary>
    public void SetDisabledBy(RoomObjectId disablerId, bool on)
    {
        if (on)
            _disabledBy.Add(disablerId);
        else
            _disabledBy.Remove(disablerId);
    }

    public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
    {
        if (evt is null)
            return Task.CompletedTask;

        if (_execution is { } execution && evt is WiredSignalEvent or WiredStackCalledEvent)
            return DeliverInExecutionAsync(evt, execution, ct);

        switch (evt)
        {
            case RoomWiredStackChangedEvent stackEvt:
                {
                    foreach (var stackId in stackEvt.StackIds)
                    {
                        _dirtyStackIds.Add(stackId);

                        // A variable describes itself with the add-ons on its tile (a text
                        // connector's labels): one placed, saved, moved or picked up there has
                        // it described again, or the capturer and the client's variable list
                        // keep the old labels until the room is reloaded.
                        foreach (var item in FurniModule.GetFloorItemsOnTile(stackId))
                        {
                            if (item.Logic is FurnitureWiredVariableLogic)
                                _dirtyVariableBoxIds.Add(item.ObjectId.Value);
                        }
                    }
                }
                break;
            case WiredVariableBoxChangedEvent boxEvt:
                {
                    foreach (var boxId in boxEvt.BoxIds)
                        _dirtyVariableBoxIds.Add(boxId);
                }
                break;
            case PlayerControllerLevelChangedEvent levelEvt:
                return SendPermissionsAsync(levelEvt.PlayerId, levelEvt.ControllerLevel, ct);
            case PlayerLeftEvent playerLeftEvt:
                _menuPresses.Remove(playerLeftEvt.PlayerId);
                _messagesAtByPlayerId.Remove(playerLeftEvt.PlayerId);
                OnAvatarLeft(evt, playerLeftEvt.ObjectId);
                break;
            case RoomItemPickupEvent pickupEvt:
                ForgetFurniValues(pickupEvt.ObjectId);
                QueueEvent(evt);
                break;
            // A bot picked up leaves as a user does, and lets go of what it held the same way.
            case BotRemovedEvent botRemovedEvt:
                OnAvatarLeft(evt, botRemovedEvt.ObjectId);
                break;
            // A pet fires no trigger by leaving, so nothing waits to read it.
            case PetRemovedEvent petRemovedEvt:
                _playerActiveStore.RemoveAvatarStore(petRemovedEvt.ObjectId);
                WiredVisualizationSystem.ForgetUserVisualization(petRemovedEvt.ObjectId);
                break;
            case RoomItemDetachedEvent detatchedEvt:
                _furnitureActiveStore.RemoveFurnitureStore(detatchedEvt.ObjectId);
                ForgetProjectileFlight(detatchedEvt.ObjectId);
                ForgetTimedTrigger(detatchedEvt.ObjectId);
                WiredVisualizationSystem.ForgetFurniVisualization(detatchedEvt.ObjectId);
                break;
            // A furni state or variable value an effect changed is delivered inside the
            // execution that changed it, where the stacks it fires count their visits.
            case var _
                when _execution is { IsStopped: false } running
                    && _stackIdsByEventType.ContainsKey(evt.GetType()):
                running.Raise(evt);
                break;
            default:
                QueueEvent(evt);
                break;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Keeps an event for the next wired tick when a stack could want it: a stack call, an event
    /// type some trigger listens to, or anything while stacks are waiting to be rebuilt (a box
    /// placed a moment ago may listen to it). Every walk, chat and item change used to be
    /// queued in any room with a wired box in it, only to be looked up and dropped. The queue
    /// is bounded by <c>WiredConfig.MaxQueuedEvents</c>. Whether it was kept.
    /// </summary>
    private bool QueueEvent(RoomEvent evt)
    {
        if (
            evt is not WiredStackCalledEvent
            && _dirtyStackIds.Count == 0
            && !_stackIdsByEventType.ContainsKey(evt.GetType())
        )
            return false;

        if (_eventQueue.Count >= WiredConfig.MaxQueuedEvents)
        {
            _droppedEvents++;
            WiredMonitorSystem.RecordError(WiredErrorKind.ExecutorOverload, NowMs());

            return false;
        }

        _eventQueue.Enqueue(evt);

        return true;
    }

    private async Task ProcessRoomEventAsync(RoomEvent evt, long now, CancellationToken ct)
    {
        if (evt is null)
            return;

        if (evt is WiredStackCalledEvent callEvt)
        {
            await ProcessStackCallAsync(callEvt, now, ct);

            return;
        }

        if (!_stackIdsByEventType.TryGetValue(evt.GetType(), out var stackIds))
            return;

        foreach (var stackId in stackIds)
        {
            if (!_stacksById.TryGetValue(stackId, out var stack) || stack is null)
                continue;

            // A stack runs once per event, fired by its lowest trigger that hears it: two Click
            // Furni triggers with the same pick ran their stack once per click and only the
            // bottom one flashed (official client capture 2026-10-25T09-00-44, wired matrix
            // trigger.18.L4, 4/4). The same for other triggers is inferred, and so is that one
            // turning the event down (only the owner may say its keyword) leaves it to the next.
            await FireTriggersWithEventAsync(stack.Triggers, evt, stack, now, ct);
        }
    }

    /// <summary>
    /// Runs the stack for the first of <paramref name="triggers"/> that hears
    /// <paramref name="evt"/> and takes it. However many turn it down, the event is one visit of
    /// the stack, paid for once.
    /// </summary>
    private async Task FireTriggersWithEventAsync(
        IReadOnlyList<IWiredTrigger> triggers,
        RoomEvent evt,
        IWiredStack stack,
        long now,
        CancellationToken ct
    )
    {
        var isAdmitted = false;

        foreach (var trigger in triggers)
        {
            if (_disabledBy.Count > 0 || !await trigger.MatchesEventAsync(evt, ct))
                continue;

            if (!isAdmitted && !TryAdmitStack(stack.StackId, evt, now))
                return;

            var ctx = await CreateFiringContextAsync(trigger, evt, stack, dryRun: false, ct);

            // The selectors flashed for the trigger that turned the event down.
            ctx.HasFlashedSelectors = isAdmitted;
            isAdmitted = true;

            await RunStackAsync(ctx, now, calledByStack: false, ct);

            if (!ctx.IsTurnedDownByTrigger)
                return;
        }
    }

    /// <summary>
    /// The context <paramref name="trigger"/> runs its stack in for <paramref name="evt"/>: what
    /// the event carries and selects. A dry run's context is only asked whether the stack would
    /// pass (<see cref="WouldPassAsync"/>).
    /// </summary>
    private async Task<WiredProcessingContext> CreateFiringContextAsync(
        IWiredTrigger trigger,
        RoomEvent evt,
        IWiredStack stack,
        bool dryRun,
        CancellationToken ct
    )
    {
        var (signal, depth) = evt switch
        {
            WiredSignalEvent signalEvt => (
                new WiredSelectionSet().UnionWith(
                    new WiredSelectionSet(signalEvt.FurniIds, signalEvt.AvatarIds)
                ),
                signalEvt.Depth
            ),
            _ => (new WiredSelectionSet(), 0),
        };

        var ctx = new WiredProcessingContext(_roomGrain)
        {
            Event = evt,
            Stack = stack,
            Trigger = trigger,
            Signal = signal,
            Depth = depth,
            CancellationToken = ct,
            IsDryRun = dryRun,
            // A signalled stack starts from a copy of what the sender's context held.
            ContextValues = ContextValuesFor(evt),
            CarriedPlaceholders = PlaceholdersFor(evt),
        };

        // "User Says Keyword" gives its stack $(trigger_text): what was said. It is carried, so
        // it reaches delayed effects and the stacks a signal from here calls.
        if (trigger is WiredTriggerHabboSaysKeyword && SaidIn(evt) is { } said)
            ctx.CarriedPlaceholders[WiredPlaceholderText.TriggerTextToken] = said;

        // A received link message is the stack's $(trigger_text) the same way
        // (wiredfurni.params.link.receive_message_info); a dataframe fills the placeholders and
        // context variables its receiver maps its keys to, and leaves $(trigger_text) alone
        // (official client capture 2026-10-21, 3 of 3).
        if (evt is WiredLinkReceivedEvent link)
            await CaptureLinkPayloadAsync(trigger, link.Payload, ctx);

        SeedSelectionFromEvent(ctx, evt);

        var selection = ctx.GetSelection(trigger);

        // A furni event names its furni, and that one is "the triggering item": the box's other
        // picks only say which furni it listens to (Wired Faculty, "Making counters with number
        // blocks": the block that just became 0 is the triggering item). A signal's antenna is
        // what its receiver listens to as well, and not a triggering furni (stack lab ctx2 t1, t2).
        if (trigger is IWiredFurniEventTrigger or WiredTriggerReceiveSignal)
            ctx.Selected.SelectedAvatarIds.UnionWith(selection.SelectedAvatarIds);
        else
            ctx.Selected.UnionWith(selection);

        return ctx;
    }

    private static string? SaidIn(RoomEvent evt) =>
        evt switch
        {
            PlayerChatEvent chat => chat.Text,
            BotChatEvent botChat => botChat.Text,
            _ => null,
        };

    private static async Task CaptureLinkPayloadAsync(
        IWiredTrigger trigger,
        WiredLinkPayload payload,
        WiredProcessingContext ctx
    )
    {
        if (trigger is WiredTriggerReceiveMessage && payload.Message is { } message)
            ctx.CarriedPlaceholders[WiredPlaceholderText.TriggerTextToken] = message;

        if (trigger is WiredTriggerReceiveDataframe receiver)
            await receiver.CaptureAsync(payload, ctx.CarriedPlaceholders, ctx.ContextValues);
    }

    /// <summary>
    /// The room's Link Speakers listening through <paramref name="linkIds"/> say
    /// <paramref name="payload"/>; a speaker needs no trigger or effect beside it.
    /// </summary>
    public async Task SpeakLinkPayloadAsync(
        ImmutableArray<int> linkIds,
        WiredLinkPayload payload,
        CancellationToken ct
    )
    {
        foreach (
            var speaker in _stacksById
                .OrderBy(x => x.Key)
                .SelectMany(x => x.Value.Addons.OfType<WiredAddonLinkSpeaker>())
                .ToList()
        )
            await speaker.SpeakAsync(linkIds, payload, ct);
    }

    /// <summary>
    /// Runs the selectors, addons and conditions of a stack for one firing and schedules the
    /// actions the outcome selects. A stack call (<paramref name="calledByStack"/>) runs the
    /// positive actions without asking the conditions.
    /// </summary>
    private async Task RunStackAsync(
        WiredProcessingContext ctx,
        long now,
        bool calledByStack,
        CancellationToken ct
    )
    {
        var outer = _contextValues;
        var outerRunning = _running;

        _contextValues = ctx.ContextValues;
        _running = new WiredRunningExecution(ctx.SelectorPool, ctx.Signal, ctx.Event, ctx.Trigger);

        try
        {
            await RunStackCoreAsync(ctx, now, calledByStack, ct);
        }
        finally
        {
            _contextValues = outer;
            _running = outerRunning;
        }
    }

    /// <summary>
    /// Whether <paramref name="evt"/> may run the stack: counts the visit and charges for the run.
    /// </summary>
    private bool TryAdmitStack(int stackId, RoomEvent evt, long now)
    {
        // A call back into a stack that already ran in this execution is dropped without an
        // error, as Habbo does (official client capture 2026-10-24, WIN63-202610201032: two
        // stacks calling each other ran once each per click, 2/2; a stack calling its own trigger
        // ran once); signals are not (a signal ring runs each receiver up to its visit limit).
        if (
            evt is WiredStackCalledEvent
            && _execution is { } caller
            && caller.RanStackIds.Contains(stackId)
        )
            return false;

        // Every run counts as a visit of its stack; a signal, a call or a change an effect of
        // this execution made is dropped past the limit. The run that started it counts too: a
        // stack toggling the furni its own trigger watches ran 100 times in all, the hand's use
        // that started it included (official client capture 2026-10-24, WIN63-202610201032).
        var reentry =
            evt is WiredSignalEvent or WiredStackCalledEvent
            || _execution?.WasRaisedInIt(evt) == true;

        if (!TryVisitStack(stackId, now, reentry))
            return false;

        if (_execution is { } execution)
        {
            if (!ChargeExecution(execution, WiredConfig.ExecutionCostPerStack))
                return false;

            execution.RanStackIds.Add(stackId);
        }

        return true;
    }

    private async Task RunStackCoreAsync(
        WiredProcessingContext ctx,
        long now,
        bool calledByStack,
        CancellationToken ct
    )
    {
        if (await DecideAsync(ctx, calledByStack, ct) is not { } passed)
            return;

        // Habbo flashes a trigger each time it fires, whatever its conditions then decide, and the
        // conditions only when they pass (recorded on hhus, WIN63-202610121709: "receive signal"
        // triggers flash every tick while their stack's single condition and effect flash only on
        // the ticks the condition holds).
        if (ctx.Trigger is not null)
            Flash(ctx.Trigger);

        if (passed && !calledByStack)
        {
            foreach (var condition in ctx.Stack.Conditions)
                Flash(condition);

            foreach (var addon in ctx.Stack.Addons)
            {
                if (addon.FlashesWithStack)
                    Flash(addon);
            }
        }

        // A stack call runs the positive actions; a trigger runs the side its conditions chose.
        var pick = ChooseActions(
            ActionsOfSide(ctx.Stack, negative: !passed),
            ctx.Policy,
            ctx.Stack.StackId
        );

        if (pick.Actions.Count == 0)
            return;

        CommitPick(pick, ctx.Stack.StackId);

        foreach (var addon in ctx.Stack.Addons)
            await addon.BeforeEffectsAsync(ctx, ct);

        // Habbo flashes an effect with a delay when its stack fires, not when it runs: a 3 s
        // delayed Adjust Clock flashed with the repeater that fired it, and the runs still pending
        // when it was moved off the stack changed the counter without a flash (official client
        // capture 2026-10-24, WIN63-202610201032, 6/6; wired matrix action.38.R7).
        foreach (var action in pick.Actions)
        {
            if (action.GetDelayMs() > 0)
                Flash(action);
        }

        if (ScheduleStackExecution(ctx, pick.Actions, now) is { } pending)
            await MakeDelayedCallsAsync(pending, now, ct);

        foreach (var addon in ctx.Stack.Addons)
            await addon.AfterEffectsAsync(ctx, ct);
    }

    /// <summary>
    /// Selects, applies the add-ons and asks the conditions: true when the stack takes its
    /// positive side, false its negative one, null when it stops before either (an add-on
    /// refused, or the trigger cannot fire for this event). A dry run flashes nothing.
    /// </summary>
    private async Task<bool?> DecideAsync(
        WiredProcessingContext ctx,
        bool calledByStack,
        CancellationToken ct
    )
    {
        // The selectors' picks add up first; "filter existing selection" ones then narrow them,
        // wherever they stand in the stack (official client capture: a filter placed below its
        // seed still removed a seeded user of the wrong type).
        if (ctx.Stack.Selectors.Count > 0)
            await WiredSelectorChain.RunAsync(
                ctx.Stack.Selectors,
                ctx,
                ctx.SelectorPool,
                FurniModule.Items,
                AvatarModule.Avatars,
                ctx.IsDryRun || ctx.HasFlashedSelectors ? null : Flash,
                ct
            );

        foreach (var addon in AddonsInRunOrder(ctx.Stack.Addons))
        {
            if (!await addon.MutatePolicyAsync(ctx, ct))
                return null;
        }

        // The trigger is asked before anything is spent or weighed: an event it turns down used
        // to use up one execution of the stack's Execution Limit and have every condition
        // evaluated and every move planned first. It is asked after the selectors and add-ons
        // because some triggers listen on what a selector picked (the pool is filled by then).
        if (ctx.Trigger is not null && !await ctx.Trigger.CanTriggerAsync(ctx, ct))
        {
            ctx.IsTurnedDownByTrigger = true;

            return null;
        }

        if (!SpendExecutionBudget(ctx))
            return null;

        // "Can Perform Movements" asks about moves that have not been made: it takes every effect
        // of the stack, whatever the random add-on would pick, in a random order whether or not
        // "Execute In Order" is on, and works their moves out on a ghost of the room. The effects
        // that then run are picked and put in order again, so a pass does not promise those moves
        // (official client capture, WIN63-202610201032, two move and two rotate effects on one
        // sofa: the condition passed 24 of 44 firings and 13 of those 24 ran an order that
        // blocked; with Execute In Order the effects ran in stack order 15 of 15 while the
        // condition still failed 25 of 40. 2026-10-22T22-04-45, the random add-on picking 2 of
        // them, every pick of 2 able to move: passed 7 of 20; 22-06-39, a blocker that let half the
        // picks move but no order of all 4: passed 0 of 20).
        if (!calledByStack && ctx.Stack.Conditions.Any(x => x is WiredConditionValidMoves))
        {
            var checkedActions = ActionsOfSide(ctx.Stack, negative: false);

            if (checkedActions.Count > 1)
                Random.Shared.Shuffle(CollectionsMarshal.AsSpan(checkedActions));

            ctx.MovePlans = PlanMoves(ctx, checkedActions);
        }

        // A stack call, positive or negative, runs the called stack "regardless of existing
        // conditions or triggers" (official furnidata 2026-10-13, wf_act_call_stacks): its
        // conditions are not asked and do not flash (official client capture, WIN63-202610171745:
        // the callee's effect ran with its condition false 5/5 and true 2/2 from a negative call,
        // and its passing condition never flashed). The negative box is the caller's else branch.
        return calledByStack || EvaluateConditions(ctx.Stack.Conditions, ctx);
    }

    /// <summary>
    /// The add-ons in the order they narrow the selection: the stack's, except that two or more
    /// "filter by variable" boxes take their places in a random order on every firing. Habbo runs
    /// them one after the other, not as an intersection, in an order that changes between runs
    /// (official client capture 2026-10-24, W4 lab addon.12.R2: highest-1 then lowest-2 gave "30"
    /// 5 of 10, the other order "20" 5 of 10; addon.13.R2, two accounts: highest-1 and lowest-1
    /// kept one user or the other, 5 and 3 of 8).
    /// </summary>
    internal static IReadOnlyList<IWiredAddon> AddonsInRunOrder(List<IWiredAddon> addons)
    {
        if (addons.Count(x => x is WiredAddonVariableFilter) < 2)
            return addons;

        var filters = addons.OfType<WiredAddonVariableFilter>().ToArray();

        Random.Shared.Shuffle(filters);

        var next = 0;

        return
        [
            .. addons.Select(addon => addon is WiredAddonVariableFilter ? filters[next++] : addon),
        ];
    }

    /// <summary>
    /// Whether the stack's execution limits let this firing go ahead, spending one execution when
    /// they do (a dry run spends nothing). Limits add up, as Habbo's do (official client capture
    /// 2026-10-24, W4 lab addon.5.R2: [1,20] and [3,20] let 4 firings in 10 s run): the first with
    /// room left is spent (which one is an inference, the lab only measured two limits of one window).
    /// </summary>
    private bool SpendExecutionBudget(WiredProcessingContext ctx)
    {
        var budgets = ctx.Policy.ExecutionBudgets;

        if (budgets.Count == 0)
            return true;

        var open = budgets.Find(x => x.HasRoom());

        if (open is null)
            return false;

        if (!ctx.IsDryRun)
            open.Spend();

        return true;
    }

    private static List<IWiredAction> ActionsOfSide(IWiredStack stack, bool negative)
    {
        var pool = new List<IWiredAction>(stack.Actions.Count);

        foreach (var action in stack.Actions)
        {
            if (action.IsNegative == negative)
                pool.Add(action);
        }

        return pool;
    }

    /// <summary>
    /// Works out the furni moves of these effects, in this order, on one ghost of the room, so
    /// each effect's moves start where the ones before it left the furni. An effect that fails to
    /// plan counts as a blocked move: it would fail the same way running.
    /// </summary>
    private Dictionary<IWiredAction, WiredMovePlan> PlanMoves(
        WiredProcessingContext ctx,
        List<IWiredAction> actions
    )
    {
        var layout = new WiredGhostLayout(MapModule, FurniModule);
        var plans = new Dictionary<IWiredAction, WiredMovePlan>();

        foreach (var action in actions)
        {
            if (action is not FurnitureWiredMoveActionLogic mover)
                continue;

            try
            {
                plans[action] = mover.Plan(ctx, layout);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(
                    ex,
                    "Wired action {WiredCode} failed to plan its moves in room {RoomId}",
                    action.WiredCode,
                    _roomGrain.RoomId
                );

                var blocked = new WiredMovePlan(layout, ctx.Policy, MapModule);

                blocked.Block();
                plans[action] = blocked;
            }
        }

        return plans;
    }

    /// <summary>The furni and users an event is about become the triggering selection.</summary>
    private void SeedSelectionFromEvent(WiredProcessingContext ctx, RoomEvent evt)
    {
        if (evt.CausedBy.Origin == ActionOrigin.Player && evt.CausedBy.PlayerId > 0)
            AddPlayerById(ctx, evt.CausedBy.PlayerId);

        switch (evt)
        {
            // The one who clicked triggers; the one clicked is "The clicked user" (Wired Faculty,
            // "See who is clicking on who", 19/03/2025: "$(user) clicks on $(target)").
            case PlayerClickedAvatarEvent clickEvt:
                AddPlayerById(ctx, clickEvt.PlayerId);

                if (AvatarModule.TryGetAvatar(clickEvt.TargetObjectId, out _))
                    ctx.EventTargets.SelectedAvatarIds.Add(clickEvt.TargetObjectId);

                break;
            // The click tile clicked is the triggering item, like a clicked furni.
            case PlayerClickedTileEvent tileEvt:
                AddPlayerById(ctx, tileEvt.PlayerId);
                ctx.Selected.SelectedFurniIds.Add(tileEvt.FurniId);
                break;
            case PlayerWiredUiInputEvent uiInputEvt:
                AddPlayerById(ctx, uiInputEvt.PlayerId);
                ctx.Selected.SelectedFurniIds.Add(uiInputEvt.FurniId);
                break;
            case PlayerWiredUiClosedEvent uiClosedEvt:
                AddPlayerById(ctx, uiClosedEvt.PlayerId);
                ctx.Selected.SelectedFurniIds.Add(uiClosedEvt.FurniId);
                break;
            // Who pressed the button triggers; whose menu it was is the clicked user or the
            // triggering furni.
            case PlayerWiredContextMenuEvent menuEvt:
                AddPlayerById(ctx, menuEvt.PlayerId);

                if (!menuEvt.IsUser)
                    ctx.Selected.SelectedFurniIds.Add(menuEvt.TargetId);
                else if (AvatarModule.TryGetAvatar(menuEvt.TargetId, out _))
                    ctx.EventTargets.SelectedAvatarIds.Add(menuEvt.TargetId);

                break;
            case PlayerEvent playerEvt:
                AddPlayerById(ctx, playerEvt.PlayerId);
                break;
            case AvatarWalkOnFurniEvent walkOnEvt:
                AddAvatarByObjectId(ctx, walkOnEvt.ObjectId);
                ctx.Selected.SelectedFurniIds.Add(walkOnEvt.FurniId);
                break;
            case AvatarStepOnFurniEvent stepEvt:
                AddAvatarByObjectId(ctx, stepEvt.ObjectId);
                ctx.Selected.SelectedFurniIds.Add(stepEvt.FurniId);
                break;
            case AvatarWalkOffFurniEvent walkOffEvt:
                AddAvatarByObjectId(ctx, walkOffEvt.ObjectId);
                ctx.Selected.SelectedFurniIds.Add(walkOffEvt.FurniId);
                break;
            // Anything else an avatar did names it by room index and nothing more, so the avatar
            // is the whole selection. This follows the two above, which add their furni as well.
            case AvatarEvent avatarEvt:
                AddAvatarByObjectId(ctx, avatarEvt.ObjectId);
                break;
            // The furni that ran into the user is the triggering item, the user (a bot too) the
            // triggerer.
            case RoomItemCollisionEvent collisionEvt:
                AddAvatarByObjectId(ctx, collisionEvt.AvatarObjectId);
                ctx.Selected.SelectedFurniIds.Add(collisionEvt.ObjectId);
                break;
            case RoomItemEvent itemEvt:
                ctx.Selected.SelectedFurniIds.Add(itemEvt.ObjectId);
                break;
            // The bot is the triggering user, as on Bot Reaches Furni: a Username placeholder on
            // the triggering user printed the bot's name and a Give Variable gave it the variable
            // (seen on Habbo 2026-12-21, qlab-ctx27 r1-r2). The user it reached is "The reached
            // user".
            case BotReachedAvatarEvent botAvatarEvt:
                AddAvatarByObjectId(ctx, botAvatarEvt.BotObjectId);

                if (AvatarModule.TryGetAvatar(botAvatarEvt.TargetObjectId, out _))
                    ctx.EventTargets.SelectedAvatarIds.Add(botAvatarEvt.TargetObjectId);

                break;
            // The bot is the triggering user: a Give Variable on the triggering user gave it to
            // the bot each time it came onto a chair (seen on Habbo 2026-12-14, qlab-ctx12 b1-b3).
            case BotReachedItemEvent botItemEvt:
                ctx.Selected.SelectedFurniIds.Add(botItemEvt.FurniId);
                AddAvatarByObjectId(ctx, botItemEvt.BotObjectId);
                break;
            // The scorer is the triggerer, not the team: Give Score by results! with Hutch. in red
            // too rotated and whispered results! alone (Hutch. 0/2), a bot scoring is the triggerer
            // (trigger.10.R2), and Give Score To Team fired it with no triggerer (nobody whispered
            // or rotated, 1/1; official client capture 2026-10-25T01-06, wired matrix
            // trigger.10.R1).
            case GameScoreChangedEvent scoreEvt:
                if (scoreEvt.ScoredBy != default)
                    AddAvatarByObjectId(ctx, scoreEvt.ScoredBy);

                break;
            case WiredVariableChangedEvent { TargetType: WiredVariableTargetType.Furni } changeEvt:
                ctx.Selected.SelectedFurniIds.Add(changeEvt.TargetId);
                break;
            case WiredVariableChangedEvent { TargetType: WiredVariableTargetType.User } changeEvt:
                AddAvatarByObjectId(ctx, RoomObjectId.Parse(changeEvt.TargetId));
                break;
            case WiredClockTickEvent clockEvt:
                ctx.Selected.SelectedFurniIds.Add(clockEvt.ObjectId);
                break;
            case PluginWiredEvent { TriggererId: { } triggerer }:
                AddAvatarByObjectId(ctx, triggerer);
                break;
            case WiredSignalEvent signalEvt:
                ctx.Selected.SelectedFurniIds.UnionWith(signalEvt.TriggerFurniIds);

                foreach (var triggerer in signalEvt.TriggererIds)
                    AddAvatarByObjectId(ctx, triggerer);
                break;
        }
    }

    private void AddAvatarByObjectId(WiredProcessingContext ctx, RoomObjectId objectId)
    {
        if (TryGetAvatarOrLeaver(objectId, out _))
            ctx.Selected.SelectedAvatarIds.Add(objectId);
    }

    /// <summary>
    /// An event names the player; a selection names the avatar they are here, or were when it
    /// is their leaving that is running (<see cref="TryGetAvatarOrLeaver"/>).
    /// </summary>
    private void AddPlayerById(WiredProcessingContext ctx, PlayerId playerId)
    {
        if (AvatarModule.TryGetPlayer(playerId, out var player))
            ctx.Selected.SelectedAvatarIds.Add(player.ObjectId);
        else if (_leaver is IRoomPlayer leaver && leaver.PlayerId == playerId)
            ctx.Selected.SelectedAvatarIds.Add(leaver.ObjectId);
    }

    private async Task ProcessStackCallAsync(
        WiredStackCalledEvent evt,
        long now,
        CancellationToken ct
    )
    {
        foreach (var stackId in evt.StackIds)
        {
            if (!_stacksById.TryGetValue(stackId, out var stack) || stack is null)
                continue;

            if (!TryAdmitStack(stackId, evt, now))
                continue;

            var ctx = new WiredProcessingContext(_roomGrain)
            {
                Event = evt,
                Stack = stack,
                Trigger = null,
                Depth = evt.Depth,
                CancellationToken = ct,
                ContextValues = ContextValuesFor(evt),
                CarriedPlaceholders = PlaceholdersFor(evt),
                CallDelayMs = evt.DelayMs,
            };

            ctx.Selected.SelectedFurniIds.UnionWith(evt.FurniIds);
            ctx.Selected.SelectedAvatarIds.UnionWith(evt.AvatarIds);

            await RunStackAsync(ctx, now, calledByStack: true, ct);
        }
    }

    /// <summary>
    /// A delayed Call Another Stack is made when its stack fires, not when its delay is over: the
    /// called stack selects then and its delayed effects flash then, and its effects wait out the
    /// rest of the call's delay before their own. Call 1 s into an effect of 2 s: the effect ran
    /// at +3 s and flashed with the caller at +0.09 s (official client capture 2026-10-24,
    /// WIN63-202610201032, wired matrix action.18.X3, 2/2); the called stack's Users In Area
    /// picked the user standing there at the click, who had left before the call's 2 s were over
    /// (2026-10-25, action.18.X3b, 2/2). A delayed signal still waits and is received when it
    /// arrives (action.30.X3b, 2/2). The call's place in the chain only waits.
    /// </summary>
    private async Task MakeDelayedCallsAsync(
        WiredPendingStackExecution pending,
        long now,
        CancellationToken ct
    )
    {
        // When each effect would run, as the chain waits for them: in order, each one's delay
        // after the one before it, and otherwise its own delay from the firing.
        var dueAtMs = pending.DueAtMs;

        foreach (var action in pending.Actions)
        {
            var delayMs = Math.Max(0, action.GetDelayMs());

            dueAtMs = delayMs + (pending.Policy.ExecuteInOrder ? dueAtMs : pending.DueAtMs);

            if (delayMs == 0 || action is not WiredActionCallStacks call)
                continue;

            var ctx = ExecutionContextFor(pending, ct);

            if (_execution is { } execution && !ChargeExecution(execution, ActionCost(action, ctx)))
                return;

            // Not before it is paid for: a run that waits is still to make a call refused here.
            (pending.MadeCalls ??= []).Add(action);

            try
            {
                await call.CallAsync(ctx, dueAtMs - now, ct);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(
                    ex,
                    "Wired action {WiredType} {WiredCode} failed in room {RoomId}",
                    action.WiredType,
                    action.WiredCode,
                    _roomGrain.RoomId
                );
            }
        }
    }

    /// <summary>
    /// Counts a run of a stack; false for a <paramref name="reentry"/> (a signal, a stack call or
    /// a change made inside the execution) once the stack had
    /// <c>WiredConfig.MaxStackVisitsPerWindow</c> runs in the current window. Windows are fixed
    /// <c>StackVisitWindowMs</c> slices of room time, so a chain that used up a stack's visits runs
    /// again in the next one and a delay of half a second always finds fresh visits.
    /// </summary>
    private bool TryVisitStack(int stackId, long now, bool reentry)
    {
        var limit = WiredConfig.MaxStackVisitsPerWindow;

        if (limit <= 0)
            return true;

        var windowMs = Math.Max(1, WiredConfig.StackVisitWindowMs);
        var windowStart = now - now % windowMs;

        if (windowStart != _visitWindowStartMs)
        {
            _visitsByStackId.Clear();
            _visitWindowStartMs = windowStart;
        }

        _visitsByStackId.TryGetValue(stackId, out var visits);

        if (reentry && visits >= limit)
            return false;

        _visitsByStackId[stackId] = visits + 1;

        return true;
    }

    /// <summary>Whether the tile holds a stack with at least one wired box in it.</summary>
    public bool HasStack(int stackId) => _stacksById.ContainsKey(stackId);

    /// <summary>Schedules the chosen actions; the run, or null when there is none or it was dropped.</summary>
    private WiredPendingStackExecution? ScheduleStackExecution(
        WiredProcessingContext ctx,
        List<IWiredAction> actions,
        long dueAtMs
    )
    {
        if (actions.Count == 0)
            return null;

        var key = new WiredExecutionKey(
            ctx.Stack.StackId,
            Interlocked.Increment(ref _nextStackExecutionId)
        );

        var firedAtMs = dueAtMs + (long)ctx.Policy.Delay.TotalMilliseconds + ctx.CallDelayMs;
        var pending = new WiredPendingStackExecution
        {
            Stack = ctx.Stack,
            Actions = actions,
            Trigger = ctx.Trigger,
            Event = ctx.Event,
            Policy = ctx.Policy,
            Selected = ctx.Selected,
            SelectorPool = ctx.SelectorPool,
            Signal = ctx.Signal,
            EventTargets = ctx.EventTargets,
            CarriedPlaceholders = ctx.CarriedPlaceholders,
            Depth = ctx.Depth,
            Version = 1,
            DueAtMs = firedAtMs,
            FiredAtMs = firedAtMs,
            NextActionIndex = 0,
            VariableChanges = ctx.Policy.ExecuteInOrder ? null : new WiredVariableChangeBatch(),
            ContextValues = ctx.ContextValues,
        };

        // Without a delay the actions run in the execution that chose them; with one, they are
        // a new execution when the delay is over.
        if (pending.DueAtMs <= dueAtMs && _execution is { IsStopped: false } execution)
        {
            execution.Ready.Enqueue((key, pending));

            return pending;
        }

        return TryHoldPending(key, pending, dueAtMs) ? pending : null;
    }

    /// <summary>
    /// Keeps an execution to run when it is due. A room holds at most
    /// <c>WiredConfig.MaxDelayedEvents</c>; one more is dropped and counted as DELAYED_EVENTS_CAP.
    /// </summary>
    private bool TryHoldPending(WiredExecutionKey key, WiredPendingStackExecution pending, long now)
    {
        var cap = WiredConfig.MaxDelayedEvents;

        if (
            cap > 0
            && !_pendingStackExecutions.ContainsKey(key)
            && _pendingStackExecutions.Count >= cap
        )
        {
            WiredMonitorSystem.RecordError(WiredErrorKind.DelayedEventsCap, now);

            return false;
        }

        _pendingStackExecutions[key] = pending;
        _stackSchedule.Enqueue((key, pending.Version), pending.DueAtMs);

        return true;
    }

    private async Task RunDueScheduledStackExecutionsAsync(long now, CancellationToken ct)
    {
        var budget = WiredConfig.MaxScheduledPerTick;

        while (budget-- > 0 && _stackSchedule.Count > 0)
        {
            var (entry, dueAtMs) = PeekSchedule();

            if (dueAtMs > now)
                break;

            _stackSchedule.Dequeue();

            var (key, version) = entry;

            if (
                !_pendingStackExecutions.TryGetValue(key, out var pending)
                || pending.Version != version
            )
                continue;

            if (pending.DueAtMs > now)
                continue;

            // What runs after a delay is a new execution, with fresh budgets.
            await RunExecutionAsync(
                async () =>
                {
                    if (await ExecuteStackChainAsync(key, pending, now, ct))
                        _pendingStackExecutions.Remove(key);
                },
                now,
                ct
            );
        }

        ((WiredExecutionKey key, long version) entry, long dueAtMs) PeekSchedule()
        {
            if (_stackSchedule.TryPeek(out var k, out var p))
                return (k, p);

            return (default, long.MaxValue);
        }
    }

    /// <summary>
    /// A box about to be saved: every run still waiting to reach it keeps it as it is now. Habbo
    /// accepts the save at once and runs it from the next firing on, while a pending delayed run
    /// keeps what it had when its trigger fired: the effect's text and delay, the trigger's picks,
    /// the condition and the selection (official client capture 2026-10-24, wired matrix E8: Show
    /// Message saved with a new text and delay 0 mid-delay still showed the old text at the old
    /// time 4/4). The trigger, conditions and selectors are asked when the stack fires, so only
    /// the actions have anything to keep.
    /// </summary>
    private void HoldConfigForPendingRuns(IWiredAction action, FurnitureWiredLogic box)
    {
        WiredHeldConfig? held = null;

        foreach (var pending in _pendingStackExecutions.Values)
        {
            var index = pending.Actions.IndexOf(action);

            if (index < pending.NextActionIndex || pending.HeldConfigs?.ContainsKey(action) == true)
                continue;

            held ??= box.CaptureConfig();
            (pending.HeldConfigs ??= [])[action] = held;
        }
    }

    private async Task<bool> ExecuteStackChainAsync(
        WiredExecutionKey key,
        WiredPendingStackExecution pending,
        long now,
        CancellationToken ct
    )
    {
        if (pending.HeldConfigs is not { Count: > 0 })
            return await ExecuteStackChainCoreAsync(key, pending, now, ct);

        // The actions saved while the run waited run as they were when it was scheduled.
        Func<Task<bool>> run = () => ExecuteStackChainCoreAsync(key, pending, now, ct);

        foreach (var (action, held) in pending.HeldConfigs)
        {
            if (action is FurnitureWiredLogic box)
            {
                var inner = run;

                run = () => box.RunWithConfigAsync(held, inner, ct);
            }
        }

        return await run();
    }

    private async Task<bool> ExecuteStackChainCoreAsync(
        WiredExecutionKey key,
        WiredPendingStackExecution pending,
        long now,
        CancellationToken ct
    )
    {
        var heldMoves = new WiredHeldMoves(
            pending.Policy.ExecuteInOrder,
            pending.Policy.AnimationMode == WiredAnimationModeType.Instant
        );

        for (var i = pending.NextActionIndex; i < pending.Actions.Count; i++)
        {
            var action = pending.Actions[i];

            if (pending.WaitingActionIndex == i)
            {
                if (now < pending.DueAtMs)
                {
                    return false;
                }
                else
                {
                    pending.WaitingActionIndex = null;
                }
            }
            else
            {
                var delayMs = Math.Max(0, action.GetDelayMs());

                // Without "Execute In Order" the delays count from the firing, the effects sorted
                // by them (ChooseActions); in order, each waits after the one before it.
                if (!pending.Policy.ExecuteInOrder)
                    delayMs = Math.Max(0, pending.FiredAtMs + delayMs - now);

                if (delayMs > 0)
                {
                    // What ran before the wait is one change; what runs after it is another.
                    SendHeldMoves(heldMoves);
                    await FlushVariableChangesAsync(pending, ct);

                    pending.WaitingActionIndex = i;

                    // Dropped at the delayed-events cap: the rest of the chain does not run.
                    return !RescheduleStack(key, pending, now + delayMs);
                }
            }

            // The held changes are made before the next effect of another type, which sees them
            // (official client capture 2026-10-25T04-08-08, LAB-W5 wlab9 action.40.X3b: Show
            // Message after Change Variable showed the changed value 8/8).
            if (action is not WiredActionChangeVariable)
                await FlushVariableChangesAsync(pending, ct);

            var succeeded = false;

            try
            {
                // A delayed call was made when the stack fired.
                if (pending.MadeCalls?.Contains(action) == true)
                {
                    pending.NextActionIndex = i + 1;

                    continue;
                }

                var ctx = ExecutionContextFor(pending, ct);

                // An action the room's usage cannot pay for cancels the execution, and with it the
                // rest of this chain.
                if (
                    _execution is { } execution
                    && !ChargeExecution(execution, ActionCost(action, ctx))
                )
                    break;

                // A delayed effect flashed when its stack fired.
                if (action.GetDelayMs() <= 0)
                    action
                        .FlashActivationStateAsync(ct)
                        .LogAndForget(
                            Logger,
                            "flash a wired box in room {RoomId}",
                            _roomGrain.RoomId
                        );

                var outer = _contextValues;
                var outerRunning = _running;

                _contextValues = pending.ContextValues;
                _running = new WiredRunningExecution(
                    ctx.SelectorPool,
                    ctx.Signal,
                    pending.Event,
                    pending.Trigger
                );

                try
                {
                    succeeded = await action.ExecuteAsync(ctx, ct);
                }
                finally
                {
                    _contextValues = outer;
                    _running = outerRunning;
                }

                FlushWiredContext(ctx, heldMoves);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(
                    ex,
                    "Wired action {WiredType} {WiredCode} failed in room {RoomId}",
                    action.WiredType,
                    action.WiredCode,
                    _roomGrain.RoomId
                );
            }

            pending.NextActionIndex = i + 1;

            if (succeeded && pending.Policy.ShortCircuitOnFirstEffectSuccess)
                break;
        }

        SendHeldMoves(heldMoves);
        await FlushVariableChangesAsync(pending, ct);

        return true;
    }

    // The three sets are shared by every action of the chain, not copied for each: an action
    // reads its targets through them and never changes them.
    private WiredExecutionContext ExecutionContextFor(
        WiredPendingStackExecution pending,
        CancellationToken ct
    ) =>
        new(_roomGrain)
        {
            Policy = pending.Policy,
            Selected = pending.Selected,
            SelectorPool = pending.SelectorPool,
            Signal = pending.Signal,
            EventTargets = pending.EventTargets,
            CarriedPlaceholders = pending.CarriedPlaceholders,
            Depth = pending.Depth,
            CancellationToken = ct,
            VariableChanges = pending.VariableChanges,
            ContextValues = pending.ContextValues,
        };

    /// <summary>Makes the held variable changes one change per holder (<see cref="WiredVariableChangeBatch"/>).</summary>
    private async Task FlushVariableChangesAsync(
        WiredPendingStackExecution pending,
        CancellationToken ct
    )
    {
        if (pending.VariableChanges is not { IsEmpty: false } batch)
            return;

        var ctx = new WiredExecutionContext(_roomGrain)
        {
            Policy = pending.Policy,
            Selected = pending.Selected,
            SelectorPool = pending.SelectorPool,
            Signal = pending.Signal,
            EventTargets = pending.EventTargets,
            CarriedPlaceholders = pending.CarriedPlaceholders,
            Depth = pending.Depth,
            CancellationToken = ct,
            ContextValues = pending.ContextValues,
        };

        var outer = _contextValues;
        var outerRunning = _running;

        _contextValues = pending.ContextValues;
        _running = new WiredRunningExecution(
            ctx.SelectorPool,
            ctx.Signal,
            pending.Event,
            pending.Trigger
        );

        try
        {
            await batch.FlushAsync(ctx);
            FlushWiredContext(ctx);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(
                ex,
                "Combined wired variable change failed in room {RoomId}",
                _roomGrain.RoomId
            );
        }
        finally
        {
            _contextValues = outer;
            _running = outerRunning;
        }
    }

    private bool RescheduleStack(
        WiredExecutionKey key,
        WiredPendingStackExecution pending,
        long dueAtMs
    )
    {
        if (pending.DueAtMs != dueAtMs)
            pending.Version++;

        pending.DueAtMs = dueAtMs;

        return TryHoldPending(key, pending, _execution?.Now ?? dueAtMs);
    }

    /// <summary>
    /// What an action adds to the room's usage: its own cost and one for each furni or user it
    /// works on. The selection counted is the one the action then reads
    /// (<see cref="WiredContext.GetSelectionAndKeep"/>): it was resolved twice, once to count.
    /// </summary>
    private double ActionCost(IWiredAction action, WiredExecutionContext ctx)
    {
        var config = WiredConfig;
        var cost = config.ExecutionCostPerAction;

        // A signal's antennas and a call's stacks are where it goes, not what it works on.
        if (
            config.ExecutionCostPerTarget > 0
            && action is not (WiredActionSendSignal or WiredActionCallStacks)
        )
        {
            var targets = ctx.GetSelectionAndKeep(action);

            cost +=
                config.ExecutionCostPerTarget
                * (targets.SelectedFurniIds.Count + targets.SelectedAvatarIds.Count);
        }

        return cost;
    }

    /// <summary>
    /// What one action moved and changed, as one room message in the order it always went out:
    /// the moves, then the floor states, then the wall states. It is one message per action, not
    /// per tick, because an action also reaches the room by other routes (a chat bubble, a furni
    /// put down or taken away) and a later action's moves must not overtake those. The moves of
    /// a stack's effects are the exception: they go into <paramref name="heldMoves"/> and out
    /// together once the effects have run (<see cref="WiredHeldMoves"/>).
    /// </summary>
    internal void FlushWiredContext(WiredExecutionContext ctx, WiredHeldMoves? heldMoves = null)
    {
        var composers = ImmutableArray.CreateBuilder<IComposer>(3);
        var shownOrHidden =
            ctx.HiddenBeforeMove.Count > 0
                ? FurniModule.TakeHiddenWiredMoves(
                    ctx.FloorItemMoves,
                    ctx.WallItemMoves,
                    ctx.HiddenBeforeMove
                )
                : [];

        heldMoves?.Hold(ctx.FloorItemMoves, ctx.WallItemMoves, ctx.UserMoves, ctx.UserDirections);

        if (
            ctx.UserMoves.Count > 0
            || ctx.UserDirections.Count > 0
            || ctx.FloorItemMoves.Count > 0
            || ctx.WallItemMoves.Count > 0
        )
            composers.Add(
                new WiredMovementsMessageComposer
                {
                    Users = ctx.UserMoves,
                    FloorItems = ctx.FloorItemMoves,
                    WallItems = ctx.WallItemMoves,
                    UserDirections = ctx.UserDirections,
                }
            );

        composers.AddRange(shownOrHidden);

        if (ctx.FloorItemStateUpdates.Count > 0)
        {
            if (_collectingTickStates)
            {
                foreach (var (objectId, _) in ctx.FloorItemStateUpdates)
                    _pendingFloorStates.Add(objectId);
            }
            else
                composers.Add(
                    new ObjectsDataUpdateMessageComposer { StuffDatas = ctx.FloorItemStateUpdates }
                );
        }

        if (ctx.WallItemStateUpdates.Count > 0)
            composers.Add(
                new ItemsStateUpdateMessageComposer { ObjectStates = ctx.WallItemStateUpdates }
            );

        _roomGrain.SendComposersToRoomAndForget(composers.ToImmutable());
    }

    /// <summary>
    /// Tells the room the movements a stack's effects made (<see cref="WiredHeldMoves"/>): a
    /// furni only turned, or moved with "no animation", at once, before the boxes' flash; the moves after it, with the next state
    /// update, in one WiredMovements (official client capture, 2026-10-22T22-02-10: the turn's
    /// ObjectUpdate came before the flash's ObjectsDataUpdate 6/6, a WiredMovements after it
    /// 16/16, same ms; 2026-10-03: a carried user in the furni's packet, 1/1).
    /// </summary>
    private void SendHeldMoves(WiredHeldMoves heldMoves)
    {
        if (heldMoves.IsEmpty)
            return;

        var turned = ImmutableArray.CreateBuilder<IComposer>();

        foreach (var objectId in heldMoves.PlainUpdates)
        {
            if (FurniModule.TryGetItem(objectId, out var item))
                turned.Add(item.GetUpdateComposer());
        }

        var movements = new WiredMovementsMessageComposer
        {
            Users = [.. heldMoves.UserMoves],
            FloorItems = [.. heldMoves.FloorMoves],
            WallItems = [.. heldMoves.WallMoves],
            UserDirections = [.. heldMoves.UserDirections],
        };

        heldMoves.Clear();

        if (turned.Count > 0)
            _roomGrain.SendComposersToRoomAndForget(turned.ToImmutable());

        if (
            movements.Users.Count == 0
            && movements.FloorItems.Count == 0
            && movements.WallItems.Count == 0
            && movements.UserDirections.Count == 0
        )
            return;

        if (_collectingTickStates)
            _pendingMoves.Add(movements);
        else
            _roomGrain.SendComposersToRoomAndForget([movements]);
    }

    private async Task ProcessWiredStacksAsync(long now, CancellationToken ct)
    {
        if (_dirtyStackIds.Count == 0)
            return;

        var dirtyStackIds = _dirtyStackIds.ToList();

        _dirtyStackIds.Clear();

        foreach (var stackId in dirtyStackIds)
            await ProcessWiredStackAsync(stackId, ct);

        _stackIdsByEventType.Clear();
        _timedTriggers.Clear();

        foreach (var stack in _stacksById.Values)
        {
            foreach (var trigger in stack.Triggers)
            {
                if (trigger is WiredTriggerPeriodically or WiredTriggerAtTime)
                    _timedTriggers.Add((stack, trigger));

                foreach (var eventType in trigger.SupportedEventTypes)
                {
                    if (!_stackIdsByEventType.TryGetValue(eventType, out var list))
                    {
                        list = [];

                        _stackIdsByEventType[eventType] = list;
                    }

                    if (!list.Contains(stack.StackId))
                        list.Add(stack.StackId);
                }
            }
        }

        ListGlobalPlaceholders();
        ListChatTriggers();
        ListMenuItems();

        await RefreshClickUserEnvironmentAsync(ct);
    }

    private async Task ProcessWiredStackAsync(int stackId, CancellationToken ct)
    {
        _stacksById.Remove(stackId);
        _nextUnseenIndexByStackId.Remove(stackId);
        _recentRandomPicksByStackId.Remove(stackId);

        var wiredItems = FurniModule
            .GetFloorItemsOnTile(stackId)
            .Where(x =>
                x.Logic is FurnitureWiredLogic && x.Logic is not FurnitureWiredVariableLogic
            )
            .OrderBy(x => x.Z.Value)
            .ToList();

        if (wiredItems.Count == 0)
            return;

        var stack = new WiredStack { StackId = stackId };

        foreach (var item in wiredItems)
        {
            try
            {
                var wiredLogic = (FurnitureWiredLogic)item.Logic!;

                await wiredLogic.LoadWiredAsync(ct);

                switch (wiredLogic)
                {
                    case FurnitureWiredTriggerLogic trigger:
                        stack.Triggers.Add(trigger);
                        break;
                    case FurnitureWiredSelectorLogic selector:
                        stack.Selectors.Add(selector);
                        break;
                    case FurnitureWiredConditionLogic condition:
                        stack.Conditions.Add(condition);
                        break;
                    case FurnitureWiredAddonLogic addon:
                        stack.Addons.Add(addon);
                        break;
                    case FurnitureWiredActionLogic effect:
                        stack.Actions.Add(effect);
                        break;
                }
            }
            catch (Exception ex)
            {
                var box = (IWiredBox)item.Logic!;

                Logger.LogWarning(
                    ex,
                    "Failed to load wired item {ObjectId} ({WiredType} {WiredCode}) in room {RoomId}",
                    item.ObjectId,
                    box.WiredType,
                    box.WiredCode,
                    _roomGrain.RoomId
                );
            }
        }

        _stacksById[stackId] = stack;
    }

    /// <summary>
    /// The effects a run of the stack makes and their order. Unless "Execute In Order" keeps them in
    /// stacking order (<see cref="IWiredPolicy.ExecuteInOrder"/>), effects of different types run
    /// in a fixed order by their <see cref="IWiredAction.RunOrder"/> and same-type effects in a
    /// random order (official client capture 2026-10-25, LAB-W5 wlab9 S67 and LAB-W4
    /// action.49.L4; lab recording qlab-ctx21, 2026-12-20: Toggle State, Move And Rotate and Give
    /// Variable ran before Change Variable, and Change Variable before Show Message, 20 of 20 each
    /// with either box below, and in stacking order with the add-on, 6 of 6). Set Furni Altitude
    /// comes after the other effects: a furni moved and given an altitude in one firing always
    /// ended at that altitude, the altitude box below or above the mover (official client capture
    /// 2026-10-24, W1 lab action.29.X1, 16/16; the move alone drops the furni to the target tile's
    /// top). Match Snapshot comes after the others too: a lamp toggled and matched to its snapshot
    /// in one firing always ended in the snapshot's state, the snapshot box below or above the
    /// toggle (official client capture 2026-10-24, W2 lab action.0.X1, 12/12 and W1 lab 6/6;
    /// qlab-ctx21, 20/20). Whether a snapshot goes before or after an altitude box
    /// was not measured; it goes before, so the altitude still comes last. Nothing is remembered
    /// until <see cref="CommitPick"/>.
    /// </summary>
    private WiredActionPick ChooseActions(
        List<IWiredAction> actions,
        IWiredPolicy policy,
        int stackId
    )
    {
        var pick = PickActions(actions, policy, stackId);

        if (!policy.ExecuteInOrder && pick.Actions.Count > 1)
        {
            Random.Shared.Shuffle(CollectionsMarshal.AsSpan(pick.Actions));

            // OrderBy is stable: same-type effects keep their shuffled order. Each effect waits its
            // own delay from the firing, so the ones that wait less go first: a Show Message
            // without a delay whispered 90 ms after the click, 5 of 5, though the one delayed 10 s
            // stood below it in the same stack (official client capture 2026-10-25T02-50-51,
            // golden replay wlab9/0 t=1477851..1650558).
            var ordered = pick
                .Actions.OrderBy(x => Math.Max(0, x.GetDelayMs()))
                .ThenBy(x => x.RunOrder)
                .ToList();

            pick.Actions.Clear();
            pick.Actions.AddRange(ordered);
        }

        return pick;
    }

    private WiredActionPick PickActions(
        List<IWiredAction> actions,
        IWiredPolicy policy,
        int stackId
    )
    {
        if (actions.Count == 0)
            return new() { Actions = [] };

        switch (policy.EffectMode)
        {
            case WiredEffectModeType.FirstOnly:
                return new() { Actions = [actions[0]] };
            case WiredEffectModeType.Random:
                return ChooseRandomActions(actions, policy, stackId);
            // One effect per firing, in a fixed cycle by box id, not by stacking order: A, B, C and
            // then F, which stood lowest of the four, ran A,B,C,F,A,B; two unseen add-ons share
            // the one cycle (official client capture 2026-10-24, W4 lab addon.2.R1 9/9 + 6/6,
            // addon.2.R2 6/6).
            case WiredEffectModeType.Unseen:
            {
                _nextUnseenIndexByStackId.TryGetValue(stackId, out var index);
                var byId = actions.OrderBy(BoxId).ToList();

                return new()
                {
                    Actions = [byId[index % byId.Count]],
                    NextUnseenIndex = (index + 1) % actions.Count,
                };
            }
            default:
                return new() { Actions = [.. actions] };
        }
    }

    /// <summary>Remembers a pick whose effects run, for the random and unseen add-ons.</summary>
    private void CommitPick(WiredActionPick pick, int stackId)
    {
        if (pick.NextUnseenIndex is { } next)
            _nextUnseenIndexByStackId[stackId] = next;

        if (pick.RandomRun is not { } run)
            return;

        if (pick.RandomAvoidCount <= 0)
        {
            _recentRandomPicksByStackId.Remove(stackId);

            return;
        }

        if (!_recentRandomPicksByStackId.TryGetValue(stackId, out var recent))
            recent = _recentRandomPicksByStackId[stackId] = new Queue<List<IWiredAction>>();

        recent.Enqueue(run);

        while (recent.Count > pick.RandomAvoidCount)
            recent.Dequeue();
    }

    /// <summary>
    /// The random add-on: picks its number of actions at random, avoiding the ones it picked in
    /// its last executions (AS3 1745 wired_setup/addons/_-D1I.as:30: params [skips, picks];
    /// <c>wiredfurni.params.skipactions</c> "Avoid effects from last %skips% executions"). When
    /// too few others are left the oldest of those executions stop counting: Pick 1, Avoid last 2
    /// over two effects alternates strictly and never runs empty or repeats (official client
    /// capture 2026-10-16, 6 of 6 clicks), as if it avoided only the last one. Should even the
    /// last execution leave too few, it tops up from the avoided ones (inferred: the text says
    /// "Pick %picks% effects").
    /// </summary>
    private WiredActionPick ChooseRandomActions(
        List<IWiredAction> actions,
        IWiredPolicy policy,
        int stackId
    )
    {
        var avoidCount = Math.Max(0, policy.RandomSkipCount);
        var picks = Math.Clamp(policy.RandomPickCount, 1, actions.Count);
        _recentRandomPicksByStackId.TryGetValue(stackId, out var recent);

        // The executions to avoid, newest first, as many as still leave enough to pick from.
        var avoidedSet = new HashSet<IWiredAction>();

        if (recent is not null && avoidCount > 0)
        {
            foreach (var run in recent.Reverse())
            {
                var widened = new HashSet<IWiredAction>(avoidedSet);
                widened.UnionWith(run.Where(actions.Contains));

                if (avoidedSet.Count > 0 && actions.Count - widened.Count < picks)
                    break;

                avoidedSet = widened;
            }
        }

        var candidates = new List<IWiredAction>(actions.Count);
        var avoided = new List<IWiredAction>();

        foreach (var action in actions)
        {
            if (avoidedSet.Contains(action))
                avoided.Add(action);
            else
                candidates.Add(action);
        }

        var chosen = PickAtRandom(candidates, picks);

        if (chosen.Count < picks)
            chosen.AddRange(PickAtRandom(avoided, picks - chosen.Count));

        return new()
        {
            Actions = chosen,
            RandomRun = [.. chosen],
            RandomAvoidCount = avoidCount,
        };
    }

    /// <summary>
    /// A partial Fisher-Yates: only as many swaps as picks, each pick uniform over what is left,
    /// which is what shuffling the whole list and taking its head gives.
    /// </summary>
    private static List<IWiredAction> PickAtRandom(List<IWiredAction> from, int picks)
    {
        picks = Math.Min(picks, from.Count);

        for (var i = 0; i < picks; i++)
        {
            var j = Random.Shared.Next(i, from.Count);

            (from[i], from[j]) = (from[j], from[i]);
        }

        from.RemoveRange(picks, from.Count - picks);

        return from;
    }

    /// <summary>
    /// Sets a box or antenna's flash state. During a wired tick it waits for the next state update;
    /// otherwise it is sent at once.
    /// </summary>
    public Task SetFlashStateAsync(IRoomFloorItem item, int state)
    {
        if (!_collectingTickStates)
            return item.Logic.SetStateAsync(state);

        _pendingFloorStates.Add(item.ObjectId);

        return item.Logic.SetStateAsync(state, false);
    }

    /// <summary>
    /// Sends a furni's new state with the wired tick's other states, when wired is running: a
    /// Control Clock Reset shows the counter's "0" in the one ObjectsDataUpdate that flashes the
    /// boxes (official client capture 2026-10-16, 4 of 4 resets). False outside a wired tick: the
    /// caller sends it itself.
    /// </summary>
    public bool QueueFloorState(RoomObjectId objectId)
    {
        if (!_collectingTickStates)
            return false;

        _pendingFloorStates.Add(objectId);

        return true;
    }

    // Sends each pending furni's state as it is now, so a change made outside wired since (a
    // player's double-click, already sent) is never overwritten by an older one.
    // The movements held for the update follow it (_pendingMoves).
    private void FlushPendingFloorStates()
    {
        if (_pendingFloorStates.Count == 0 && _pendingMoves.Count == 0)
            return;

        var composers = ImmutableArray.CreateBuilder<IComposer>(1 + _pendingMoves.Count);
        List<(RoomObjectId, StuffDataSnapshot)> stuffDatas = [];

        foreach (var objectId in _pendingFloorStates)
        {
            if (FurniModule.TryGetFloorItem(objectId, out var item))
                stuffDatas.Add((objectId, item.Logic.StuffData.GetSnapshot()));
        }

        _pendingFloorStates.Clear();

        if (stuffDatas.Count > 0)
            composers.Add(new ObjectsDataUpdateMessageComposer { StuffDatas = stuffDatas });

        composers.AddRange(_pendingMoves);
        _pendingMoves.Clear();

        if (composers.Count > 0)
            _roomGrain.SendComposersToRoomAndForget(composers.ToImmutable());
    }

    private void Flash(IWiredBox box) =>
        box.FlashActivationStateAsync(CancellationToken.None)
            .LogAndForget(Logger, "flash a wired box in room {RoomId}", _roomGrain.RoomId);

    /// <summary>
    /// A signal flashes each antenna it is delivered to once (recorded on hhus,
    /// WIN63-202610121709: an antenna two "receive signal" triggers listen to flips once per signal).
    /// </summary>
    private void FlashAntennas(WiredSignalEvent signal)
    {
        foreach (var antennaId in signal.AntennaIds)
        {
            if (!FurniModule.TryGetFloorItem(antennaId, out var antenna))
                continue;

            SetFlashStateAsync(antenna, antenna.Logic.GetState() == 1 ? 0 : 1)
                .LogAndForget(Logger, "flash an antenna in room {RoomId}", _roomGrain.RoomId);
        }
    }

    /// <summary>
    /// Whether the stack takes its positive side. Without a condition evaluation add-on each
    /// condition must match; with them every add-on's rule must hold over the conditions it
    /// applies to, and a condition no rule applies to must match.
    /// </summary>
    private static bool EvaluateConditions(
        List<IWiredCondition> conditions,
        WiredProcessingContext ctx
    )
    {
        var rules = ctx.Policy.ConditionEvaluations;

        if (rules.Count == 0)
            return conditions.TrueForAll(c => c.Evaluate(ctx));

        // A Condition Evaluation add-on with picked conditions combines only those; the others
        // keep the plain rule that each must match (wiredfurni.params.cond_eval.note: "You can
        // select the WIRED Conditions this add-on applies to"; inference for the others).
        if (!rules.Exists(r => r.ConditionIds is null))
        {
            foreach (var condition in conditions)
            {
                if (
                    !rules.Exists(r => AppliesTo(condition, r.ConditionIds!))
                    && !condition.Evaluate(ctx)
                )
                    return false;
            }
        }

        foreach (var rule in rules)
        {
            if (!Holds(rule, conditions, ctx))
                return false;
        }

        return true;
    }

    /// <summary>
    /// One add-on's rule over the conditions it applies to. With none of them the mode is taken
    /// as written: "all" and "none" hold, "at least one" and "not all" do not (official client
    /// capture 2026-10-24, W4 lab addon.0.R3, 4/4; the counted modes compare 0 with the number,
    /// an inference, as is applying this to picks that hold no condition of the stack).
    /// </summary>
    private static bool Holds(
        WiredConditionEvaluation rule,
        List<IWiredCondition> conditions,
        WiredProcessingContext ctx
    )
    {
        if (rule.Mode == WiredConditionModeType.None)
            return true;

        var count = 0;
        var matched = 0;

        foreach (var condition in conditions)
        {
            if (rule.ConditionIds is { } ids && !AppliesTo(condition, ids))
                continue;

            count++;

            if (condition.Evaluate(ctx))
                matched++;
        }

        // The number is used as saved, below zero or past the editor's 1000 alike (official client
        // capture WIN63-202610201032: "more than -1" passed 5 of 5, 2026-10-23T00-05-33, and "at
        // most 1001" 3 of 3, 00-07-24-UpdateAddon).
        var threshold = rule.Threshold;

        return rule.Mode switch
        {
            WiredConditionModeType.Any => matched > 0,
            WiredConditionModeType.All => matched == count,
            WiredConditionModeType.NoneMatch => matched == 0,
            WiredConditionModeType.NotAll => matched < count,
            WiredConditionModeType.LessThan => matched < threshold,
            WiredConditionModeType.Exactly => matched == threshold,
            WiredConditionModeType.MoreThan => matched > threshold,
            WiredConditionModeType.AtMost => matched <= threshold,
            WiredConditionModeType.NotExactly => matched != threshold,
            WiredConditionModeType.AtLeast => matched >= threshold,
            WiredConditionModeType.Never => false,
            _ => matched == count,
        };
    }

    private static bool AppliesTo(IWiredCondition condition, IReadOnlySet<int> ids) =>
        condition is FurnitureWiredLogic box && ids.Contains(box.ObjectId.Value);

    private static int BoxId(IWiredAction action) =>
        action is FurnitureWiredLogic box ? box.ObjectId.Value : int.MaxValue;
}
