using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Orleans.Concurrency;
using Orleans.Runtime;
using Orleans.Streams;
using Turbo.Catalog.Configuration;
using Turbo.Database.Achievements;
using Turbo.Database.Context;
using Turbo.Database.Extensions;
using Turbo.Database.Movements;
using Turbo.Events;
using Turbo.Furniture.Custody;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Action;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Extensions;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Notifications;
using Turbo.Primitives.Players.Onboarding;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Policies;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Texts;
using Turbo.Primitives.Trading;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Wired.Leaderboard;
using Turbo.Rooms.Wired.VariableFx;

namespace Turbo.Rooms.Grains;

/// <summary>
/// Owns a live room: its map, its avatars, its furni and the systems that tick over them.
/// Its own state reaches the database through <see cref="IRoomPersistenceGrain"/> and not from
/// here — the room hands over what changed and carries on, so a write never holds up the tick,
/// and there is nothing to flush on deactivation beyond telling the persistence grain. The
/// settings and the navigator row are the exception: they are written through as they change,
/// because a room is never re-read while it is loaded.
///
/// Unlike every other grain implementation this type is public rather than
/// internal: room object logic and wired variables name it in their constructors, and those are
/// discovered by <c>AssemblyExplorer</c>, which skips non-public types. Internalising this class
/// compiles once those are internal too, but they then go undiscovered and silently register
/// nothing at startup.
/// </summary>
public sealed partial class RoomGrain : Grain, IRoomGrain, IIncomingGrainCallFilter
{
    internal readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    internal readonly RoomConfig _roomConfig;
    internal readonly PetConfig _petConfig;
    internal readonly BotConfig _botConfig;
    internal readonly WiredConfig _wiredConfig;
    internal readonly WiredChestConfig _wiredChestConfig;
    internal readonly CatalogConfig _catalogConfig;
    internal readonly IGrainFactory _grainFactory;
    internal readonly IRoomModelProvider _roomModelProvider;
    internal readonly IRoomItemsProvider _itemsLoader;
    internal readonly IRoomNpcProvider _npcProvider;
    internal readonly IRoomObjectLogicProvider _logicProvider;
    private readonly IExtensionPacketRegistry _extensions;
    internal readonly IRoomAvatarProvider _avatarProvider;
    internal readonly IRoomWiredVariablesProvider _wiredVariablesProvider;
    internal readonly IPetBreedProvider _petBreedProvider;
    internal readonly IAvatarEffectProvider _avatarEffects;
    internal readonly IPetSpeechProvider _petSpeechProvider;
    internal readonly IFurnitureDefinitionProvider _definitionProvider;
    internal readonly IHotelTextProvider _hotelTextProvider;
    internal readonly IChatStyleProvider _chatStyleProvider;
    internal readonly IWordFilter _wordFilter;
    internal readonly ICatalogService _catalogService;
    internal readonly IPermissionRegistryProvider _permissionRegistryProvider;
    internal readonly ICommandRegistryProvider _commandRegistryProvider;
    internal readonly IOperatorCommandRunner _operatorCommandRunner;
    internal readonly IPlayerNoticeService _playerNoticeService;
    internal readonly IPlayerTradePolicy _tradePolicy;
    internal readonly IGamePolicies _policies;
    internal readonly IRoomEventListenerRegistry _eventListeners;
    internal readonly EventSystem _eventSystem;
    internal readonly ILogger<IRoomGrain> _logger;
    internal readonly IAchievementFactRecorder _achievementFacts;
    internal readonly IFurnitureCustody _custody;
    internal readonly IAssetMovementRecorder _movements;

    // Null in a host without the group module: the wired that invites and removes does nothing.
    internal readonly IGroupInvitationWiredGateway? _groupInvitations;

    // The room's clock: NowMs (monotonic) and UtcNow both read it, so a test can move room time.
    internal readonly TimeProvider _time;

    internal readonly RoomLiveState _state;

    public readonly RoomEventModule EventModule;
    public readonly RoomSecurityModule SecurityModule;
    public readonly RoomModerationModule ModerationModule;
    public readonly RoomEntryModule EntryModule;
    public readonly RoomQueueModule QueueModule;
    public readonly RoomMapModule MapModule;
    public readonly RoomObjectModule ObjectModule;
    public readonly RoomAvatarModule AvatarModule;
    public readonly RoomFurniModule FurniModule;
    public readonly RoomActionModule ActionModule;
    public readonly RoomPetModule PetModule;
    public readonly RoomBotModule BotModule;
    public readonly RoomTradeModule TradeModule;

    public readonly RoomPathingSystem PathingSystem;
    public readonly RoomAvatarTickSystem AvatarTickSystem;
    public readonly RoomPetTickSystem PetTickSystem;
    public readonly RoomBotTickSystem BotTickSystem;
    public readonly RoomRollerSystem RollerSystem;
    public readonly RoomWiredSystem WiredSystem;
    public readonly RoomGameSystem GameSystem;
    public readonly RoomTagSystem TagSystem;
    public readonly RoomFreezeSystem FreezeSystem;
    public readonly RoomVariableFxSystem VariableFxSystem;
    public readonly RoomVariableLeaderboardSystem VariableLeaderboardSystem;
    public readonly RoomChatSystem ChatSystem;
    public readonly RoomCommandSystem CommandSystem;
    public readonly RoomTimerSystem TimerSystem;
    public readonly RoomWordQuizSystem WordQuizSystem;
    public readonly RoomWaterAreaSystem WaterAreaSystem;
    public readonly RoomWiredSharedVariableSystem WiredSharedVariableSystem;
    public readonly RoomWiredVariableAccessSystem WiredVariableAccessSystem;
    public readonly RoomWiredMonitorSystem WiredMonitorSystem;
    public readonly RoomWiredVisualizationSystem WiredVisualizationSystem;
    public readonly RoomWiredChestSystem WiredChestSystem;
    public readonly RoomWiredTransactionSystem WiredTransactionSystem;
    public readonly RoomWiredUiSystem WiredUiSystem;
    public readonly RoomWiredCinematicSystem CinematicSystem;

    internal IAsyncStream<RoomOutboundSnapshot> _roomOutbound = default!;

    // The last publish's RoomOutboundSnapshot.Sequence: counted as each goes out, so a watch view
    // knows which publishes it already shows (it sends what is waiting first: FlushRoomPublishes).
    private long _outboundSequence;

    // Sends to the room made while a call into it or its tick runs, waiting for that to end
    // (PublishToRoomAsync): the stream items closed so far, then the sends to everyone after them.
    private readonly List<PendingRoomPublish> _pendingRoomPublishes = [];
    private readonly ImmutableArray<IComposer>.Builder _pendingRoomComposers =
        ImmutableArray.CreateBuilder<IComposer>();

    // The calls and ticks running whose sends to the room wait for their end.
    private int _roomPublishScopes;

    private IGrainTimer? _tickTimer;

    // Calls into the room still running, and whether its tick is: an interleaving call that ends
    // inside either must not run wired in the middle of them.
    private int _callsRunning;
    private bool _tickRunning;

    // Whether the one call running now is a call whose end runs the wired it fired.
    private bool _callRunsRaisedWired;

    // How long a room nobody is in stays loaded before it unloads itself (its wired timers,
    // temporary furni and available-while-active variables start over on the next load). Habbo's
    // unloads 34-40 s after the last user left: still loaded 5/5 after 12-34 s away, unloaded 4/5
    // after 36-40 s (36.1 yes, 38.1 two of three) and 3/3 after 42-49 s (official client capture
    // 2026-10-24, wired matrix trigger.3.R4).
    private const int EMPTY_ROOM_UNLOAD_MS = 35_000;

    // When the last player left the room, or -1 while someone is in.
    private long _emptySinceMs = -1;

    public RoomId RoomId => _state.RoomId;

    public RoomGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<RoomConfig> roomConfig,
        IOptions<PetConfig> petConfig,
        IOptions<BotConfig> botConfig,
        IOptions<WiredConfig> wiredConfig,
        IOptions<WiredChestConfig> wiredChestConfig,
        IOptions<CatalogConfig> catalogConfig,
        IGrainFactory grainFactory,
        IRoomModelProvider roomModelProvider,
        IRoomItemsProvider itemsLoader,
        IRoomNpcProvider npcProvider,
        IRoomObjectLogicProvider logicProvider,
        IRoomAvatarProvider avatarProvider,
        IRoomWiredVariablesProvider wiredVariablesProvider,
        IPetBreedProvider petBreedProvider,
        IAvatarEffectProvider avatarEffects,
        IPetSpeechProvider petSpeechProvider,
        IFurnitureDefinitionProvider definitionProvider,
        IHotelTextProvider hotelTextProvider,
        IChatStyleProvider chatStyleProvider,
        IWordFilter wordFilter,
        ICatalogService catalogService,
        IPermissionRegistryProvider permissionRegistryProvider,
        ICommandRegistryProvider commandRegistryProvider,
        IOperatorCommandRunner operatorCommandRunner,
        IPlayerNoticeService playerNoticeService,
        IPlayerTradePolicy tradePolicy,
        IGamePolicies policies,
        IRoomEventListenerRegistry eventListeners,
        EventSystem eventSystem,
        IAchievementFactRecorder achievementFacts,
        IPlayerOnboardingService onboarding,
        IFurnitureCustody custody,
        IAssetMovementRecorder movements,
        IExtensionPacketRegistry extensions,
        TimeProvider time,
        ILogger<IRoomGrain> logger,
        IGroupInvitationWiredGateway? groupInvitations = null
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _roomConfig = roomConfig.Value;
        _petConfig = petConfig.Value;
        _botConfig = botConfig.Value;
        _wiredConfig = wiredConfig.Value;
        _wiredChestConfig = wiredChestConfig.Value;
        _catalogConfig = catalogConfig.Value;
        _grainFactory = grainFactory;
        _roomModelProvider = roomModelProvider;
        _itemsLoader = itemsLoader;
        _npcProvider = npcProvider;
        _logicProvider = logicProvider;
        _avatarProvider = avatarProvider;
        _wiredVariablesProvider = wiredVariablesProvider;
        _petBreedProvider = petBreedProvider;
        _avatarEffects = avatarEffects;
        _petSpeechProvider = petSpeechProvider;
        _definitionProvider = definitionProvider;
        _hotelTextProvider = hotelTextProvider;
        _chatStyleProvider = chatStyleProvider;
        _wordFilter = wordFilter;
        _catalogService = catalogService;
        _permissionRegistryProvider = permissionRegistryProvider;
        _commandRegistryProvider = commandRegistryProvider;
        _operatorCommandRunner = operatorCommandRunner;
        _playerNoticeService = playerNoticeService;
        _tradePolicy = tradePolicy;
        _policies = policies;
        _eventListeners = eventListeners;
        _eventSystem = eventSystem;
        _logger = logger;
        _achievementFacts = achievementFacts;
        _custody = custody;
        _movements = movements;
        _extensions = extensions;
        _time = time;
        _groupInvitations = groupInvitations;

        _state = new() { RoomId = this.GetRoomId() };
        PathingSystem = new(this);
        EventModule = new(this);
        SecurityModule = new(this, _dbCtxFactory);
        ModerationModule = new(this, _dbCtxFactory);
        EntryModule = new(this, _dbCtxFactory, onboarding);
        QueueModule = new(this);
        MapModule = new(this);
        ObjectModule = new(this);
        AvatarModule = new(this);
        FurniModule = new(this);
        ActionModule = new(this);
        PetModule = new(this);
        BotModule = new(this);
        TradeModule = new(this);

        AvatarTickSystem = new(this);
        PetTickSystem = new(this);
        BotTickSystem = new(this);
        RollerSystem = new(this);
        WiredSystem = new(this);
        GameSystem = new(this);
        TagSystem = new(this);
        FreezeSystem = new(this);
        VariableFxSystem = new(this);
        VariableLeaderboardSystem = new(this);
        ChatSystem = new(this);
        CommandSystem = new(this);
        TimerSystem = new(this);
        WordQuizSystem = new(this);
        WaterAreaSystem = new(this);
        WiredSharedVariableSystem = new(this);
        WiredVariableAccessSystem = new(this);
        WiredMonitorSystem = new(this);
        WiredVisualizationSystem = new(this);
        WiredChestSystem = new(this);
        WiredTransactionSystem = new(this);
        WiredUiSystem = new(this);
        CinematicSystem = new(this);

        EventModule.Register(WaterAreaSystem);
        EventModule.Register(RollerSystem);
        EventModule.Register(WiredSystem);
        EventModule.Register(GameSystem);
        EventModule.Register(TagSystem);
        EventModule.Register(FreezeSystem);
        EventModule.Register(VariableFxSystem);
        EventModule.Register(VariableLeaderboardSystem);
        FurniModule.RegisterPlacementLimit(WiredSystem);
        FurniModule.RegisterPlacementLimit(VariableFxSystem);
        FurniModule.RegisterPlacementLimit(RollerSystem);
        FurniModule.RegisterPickupLimit(WiredSystem);
        EventModule.Register(ChatSystem);
        EventModule.Register(WiredChestSystem);
        EventModule.Register(WiredUiSystem);
        EventModule.Register(CinematicSystem);
    }

    public override async Task OnActivateAsync(CancellationToken ct)
    {
        if (_state.EpochMs == 0)
        {
            var now = NowMs();

            _state.EpochMs = now;
            _state.NextAvatarBoundaryMs = AlignToNextBoundary(now, _roomConfig.AvatarTickMs);
            _state.NextRollerBoundaryMs = AlignToNextBoundary(now, _roomConfig.RollerStepMs);
            _state.NextWiredBoundaryMs = AlignToNextBoundary(now, _wiredConfig.TickMs);
            _state.NextPersistenceBoundaryMs = AlignToNextBoundary(
                now,
                _roomConfig.DirtyItemsTickMs
            );
        }

        await RoomTelemetry.MeasureAsync(RoomTelemetry.HYDRATE, _state.RoomId, () =>
            HydrateRoomStateAsync(ct)
        );

        _state.OwnerAccountLevel = await GetOwnerAccountLevelAsync(ct);

        await _grainFactory.GetRoomDirectoryGrain().UpsertActiveRoomAsync(_state.RoomSnapshot, ct);

        var provider = this.GetStreamProvider(OrleansStreamProviders.ROOM_STREAM_PROVIDER);

        var streamId = StreamId.Create(OrleansStreamNames.ROOM_STREAM, _state.RoomId.Value);

        _roomOutbound = provider.GetStream<RoomOutboundSnapshot>(streamId);

        // One-shot timer re-armed to the next epoch-aligned boundary after each tick.
        // A periodic grain timer measures its period from the end of the previous callback,
        // so tick phase would drift by the callback's execution time and the avatar/wired/roller
        // boundaries (all multiples of RoomTickMs from EpochMs) would be crossed late by a
        // varying amount each cycle.
        _tickTimer = this.RegisterGrainTimer<object?>(
            static async (self, ct) => await ((RoomGrain)self!).ProcessRoomTickAsync(ct),
            this,
            TimeSpan.FromMilliseconds(_roomConfig.RoomTickMs),
            Timeout.InfiniteTimeSpan
        );
    }

    /// <summary>
    /// One tick of the room, each stage timed (<see cref="RoomTickTiming"/>); what it sends to
    /// the room goes out when it ends (<see cref="PublishToRoomAsync"/>). Internal so a test can
    /// run a whole tick; the room runs it from its tick timer only.
    /// </summary>
    internal async Task ProcessRoomTickAsync(CancellationToken ct)
    {
        _tickRunning = true;
        BeginRoomPublishes();

        var timing = RoomTickTiming.Start(_outboundSequence);
        var dormant = false;

        try
        {
            var now = NowMs();
            dormant = IsDormant();

            // A plugin reloaded since: its furni get the new load's logic, not the disposed one.
            await ObjectModule.RebindStaleLogicsAsync(ct);
            timing.Lap(RoomTelemetry.TICK_LOGICS, dormant);

            if (!dormant)
            {
                // Pets and bots decide on the avatar boundary only, just before avatars step, so
                // a walk they pick starts this tick. A walk advances only on that boundary, and
                // deciding on every tick in between re-planned the same walk ten times over.
                if (now >= _state.NextAvatarBoundaryMs)
                {
                    await PetTickSystem.ProcessPetsAsync(now, ct);
                    timing.Lap(RoomTelemetry.TICK_PETS, dormant);
                    await BotTickSystem.ProcessBotsAsync(now, ct);
                    timing.Lap(RoomTelemetry.TICK_BOTS, dormant);
                }

                await AvatarTickSystem.ProcessAvatarsAsync(now, ct);
                timing.Lap(RoomTelemetry.TICK_AVATARS, dormant);
            }

            await WiredSystem.ProcessWiredAsync(now, dormant, ct);
            timing.Lap(RoomTelemetry.TICK_WIRED, dormant);

            if (!dormant)
            {
                await VariableFxSystem.ProcessAsync(now, ct);
                timing.Lap(RoomTelemetry.TICK_VARIABLE_FX, dormant);
                await VariableLeaderboardSystem.ProcessAsync(now, ct);
                timing.Lap(RoomTelemetry.TICK_LEADERBOARDS, dormant);
                await RollerSystem.ProcessRollersAsync(now, ct);
                timing.Lap(RoomTelemetry.TICK_ROLLERS, dormant);
            }

            await TimerSystem.ProcessTimersAsync(now, ct);
            timing.Lap(RoomTelemetry.TICK_TIMERS, dormant);

            // Dormant or not: a place held for the line that ran out goes to the next in it.
            await ExpireHeldPlacesAsync(now, ct);
            timing.Lap(RoomTelemetry.TICK_HELD_PLACES, dormant);

            // A floor switch flipping on its timer, or furni a roller moved, fire their stacks
            // in this tick too.
            await WiredSystem.RunRaisedEventsAsync(ct);
            timing.Lap(RoomTelemetry.TICK_RAISED_WIRED, dormant);
            await FlushDirtyTilesAsync(ct);
            timing.Lap(RoomTelemetry.TICK_TILES, dormant);
            await HandOverToPersistenceIfDueAsync(now, ct);
            timing.Lap(RoomTelemetry.TICK_PERSISTENCE, dormant);
            UnloadIfLeftEmpty(now);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Room {RoomId} failed to process a tick", _state.RoomId);
        }
        finally
        {
            _tickRunning = false;

            // Always re-arm: a failed tick must not stop the room.
            RearmTickTimer();

            // What the tick sent goes out, a failed tick's too, before it is counted.
            EndRoomPublishes();
            timing.Finish(dormant, _outboundSequence);
        }
    }

    /// <summary>
    /// The line's part of the tick, kept to itself: a failure (an access check that throws past
    /// its own guard) is logged, and the rest of the tick (wired, tiles, persistence, unloading)
    /// still runs. It asks the door of at most the whole line, once each.
    /// </summary>
    private async Task ExpireHeldPlacesAsync(long now, CancellationToken ct)
    {
        try
        {
            await QueueModule.ExpireHeldPlacesAsync(now, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Room {RoomId} failed to give the line's run out places on",
                _state.RoomId
            );
        }
    }

    /// <summary>
    /// Every call into the room sends what it sent to the room when it ends, the wired it fired
    /// included, as one stream item where it can (<see cref="PublishToRoomAsync"/>), before its
    /// answer leaves; a call that fails sends it too.
    /// </summary>
    public async Task Invoke(IIncomingGrainCallContext context)
    {
        BeginRoomPublishes();

        try
        {
            await InvokeAndRunRaisedWiredAsync(context);
        }
        finally
        {
            EndRoomPublishes();
        }
    }

    /// <summary>
    /// Every call into the room (a player's use, chat, walk, ...) runs the wired stacks it fired
    /// before it ends, in the same turn, rather than on the next wired tick
    /// (<see cref="RoomWiredSystem.RunRaisedEventsAsync"/>). Only a call from outside any grain
    /// (a packet handler) does: a grain that calls the room (a player's presence, a trade, a
    /// purchase) waits on it, so an effect calling that grain back from inside its call would wait
    /// on it in turn until the call timed out; the tick runs outside any caller's call. A call
    /// that interleaves with others, or whose reply the caller still sends on (an entry's tail:
    /// the entering avatar and RoomEntryInfo), leaves them to the tick too, so they never run
    /// inside another call or reach a player before the room it is entering.
    /// </summary>
    private async Task InvokeAndRunRaisedWiredAsync(IIncomingGrainCallContext context)
    {
        if (++_callsRunning == 1)
            _callRunsRaisedWired = !_tickRunning && RunsRaisedWired(context);

        try
        {
            await context.Invoke();
        }
        finally
        {
            _callsRunning--;
        }

        if (_callsRunning > 0 || _tickRunning || !RunsRaisedWired(context))
            return;

        try
        {
            await WiredSystem.RunRaisedEventsAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Room {RoomId} failed to run the wired a call fired", RoomId);
        }
    }

    /// <summary>
    /// Runs the wired stacks a call has fired so far before the call goes on, where the call's
    /// end would run them (<see cref="Invoke"/>); anywhere else they wait for that or the tick.
    /// </summary>
    internal async Task RunRaisedWiredInCallAsync(CancellationToken ct)
    {
        if (_callsRunning != 1 || !_callRunsRaisedWired || _tickRunning)
            return;

        try
        {
            await WiredSystem.RunRaisedEventsAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Room {RoomId} failed to run the wired a call fired", RoomId);
        }
    }

    private static readonly ConcurrentDictionary<MethodInfo, bool> _runsRaisedWiredByMethod = new();

    private static bool RunsRaisedWired(IIncomingGrainCallContext context) =>
        (context.SourceId is not { } source || source.IsClient())
        && (
            context.InterfaceMethod is not { } method
            || _runsRaisedWiredByMethod.GetOrAdd(method, static m =>
                !m.IsDefined(typeof(AlwaysInterleaveAttribute), true)
                && m.ReturnType != typeof(Task<ImmutableArray<IComposer>>)
            )
        );

    /// <summary>
    /// A room nobody is in, where no pet or bot is still on its way anywhere and no wired timer
    /// counts (<see cref="RoomWiredSystem.RunsTimers"/>), has nothing to show: it stays loaded
    /// until it unloads itself, and for that while it skips the pets, bots, avatars, rollers and
    /// variable fx and ticks at the avatar pace. Wired events, scheduled wired actions, item
    /// timers and persistence still run, because they change what is saved. A player walking in wakes it
    /// (<see cref="WakeTick"/>), and a held room (a plugin drawing it elsewhere, a player
    /// watching it) is never dormant.
    /// </summary>
    private bool IsDormant() =>
        _state.AvatarsByPlayerId.Count == 0
        && !PetModule.AnyWalking()
        && !BotModule.AnyWalking()
        && !WiredSystem.RunsTimers
        && !IsHeld(NowMs());

    private void RearmTickTimer()
    {
        var now = NowMs();
        var period = IsDormant() ? _roomConfig.AvatarTickMs : _roomConfig.RoomTickMs;
        var next = AlignToNextBoundary(now, period);

        // AlignToNextBoundary returns `now` when it lands exactly on a boundary; firing again
        // with a zero due time would double-tick the same boundary.
        if (next <= now)
            next = now + period;

        _tickTimer?.Change(TimeSpan.FromMilliseconds(next - now), Timeout.InfiniteTimeSpan);
    }

    /// <summary>Brings a dormant room back to the full tick rate at once, not on its slow beat.</summary>
    internal void WakeTick() => RearmTickTimer();

    public override async Task OnDeactivateAsync(DeactivationReason reason, CancellationToken ct)
    {
        _tickTimer?.Dispose();
        _tickTimer = null;

        // Whoever still waits in the line goes with the room, as its visitors do.
        try
        {
            QueueModule.SendEveryoneAway();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to send the line of room {RoomId} away on deactivation",
                _state.RoomId
            );
        }

        // Each step is isolated: a failed hand-over must not leave the room listed as active.
        try
        {
            await HandOverToPersistenceAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to hand the changes of room {RoomId} to persistence on deactivation",
                _state.RoomId
            );
        }

        try
        {
            await _grainFactory
                .GetRoomDirectoryGrain()
                .RemoveActiveRoomAsync(_state.RoomId, _state.IsListingChanged, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to remove room {RoomId} from the directory on deactivation",
                _state.RoomId
            );
        }

        try
        {
            await WiredChestSystem.FinishNoticesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to finish the wired chest notices of room {RoomId} on deactivation",
                _state.RoomId
            );
        }
    }

    /// <summary>
    /// The directory unloading a room no one is in; a held room stays, and so does one whose
    /// line still waits or holds a place.
    /// </summary>
    public void DeactivateRoom()
    {
        if (IsHeld(NowMs()) || QueueModule.IsWaiting)
            return;

        DeactivateOnIdle();
    }

    /// <summary>
    /// Unloads the room once nobody has been in it for <see cref="EMPTY_ROOM_UNLOAD_MS"/>,
    /// as Habbo's does, rather than at the directory's next check. A hold counts as someone in
    /// it, and so does its line: the count starts when the last hold ends and the line is empty.
    /// </summary>
    private void UnloadIfLeftEmpty(long now)
    {
        DropExpiredHolds(now);

        if (_state.AvatarsByPlayerId.Count > 0 || _state.Holds.Count > 0 || QueueModule.IsWaiting)
        {
            _emptySinceMs = -1;

            return;
        }

        if (_emptySinceMs < 0)
        {
            _emptySinceMs = now;

            return;
        }

        if (now - _emptySinceMs < EMPTY_ROOM_UNLOAD_MS)
            return;

        // Asked once: the room is on its way out.
        _emptySinceMs = long.MaxValue;
        DeactivateOnIdle();
    }

    public void DelayRoomDeactivation() =>
        DelayDeactivation(TimeSpan.FromMilliseconds(_roomConfig.RoomDeactivationDelayMs));

    public async Task EnsureRoomActiveAsync(CancellationToken ct)
    {
        DelayRoomDeactivation();

        // Someone is on the way in: the empty room's count starts over.
        _emptySinceMs = -1;

        await RoomTelemetry.MeasureAsync(RoomTelemetry.LOAD_MAP, _state.RoomId, () =>
            MapModule.EnsureMapBuiltAsync(ct)
        );
        await RoomTelemetry.MeasureAsync(RoomTelemetry.LOAD_FURNITURE, _state.RoomId, () =>
            FurniModule.EnsureFurniLoadedAsync(ct)
        );
        await RoomTelemetry.MeasureAsync(RoomTelemetry.LOAD_PETS, _state.RoomId, () =>
            PetModule.EnsurePetsLoadedAsync(ct)
        );
        await RoomTelemetry.MeasureAsync(RoomTelemetry.LOAD_BOTS, _state.RoomId, () =>
            BotModule.EnsureBotsLoadedAsync(ct)
        );
        await RoomTelemetry.MeasureAsync(RoomTelemetry.LOAD_PERMISSIONS, _state.RoomId, async () =>
        {
            await SecurityModule.EnsureRightsLoadedAsync(ct);
            await ModerationModule.EnsureMutesLoadedAsync(ct);
            await EntryModule.EnsureBansLoadedAsync(ct);
            await ModerationModule.EnsureFilterLoadedAsync(ct);
        });
    }

    public Task<RoomSnapshot> GetSnapshotAsync(CancellationToken ct) =>
        Task.FromResult(_state.RoomSnapshot);

    public Task<RoomSummarySnapshot> GetSummaryAsync(CancellationToken ct) =>
        Task.FromResult(
            new RoomSummarySnapshot
            {
                RoomId = _state.RoomSnapshot.RoomId,
                Name = _state.RoomSnapshot.Name,
                Description = _state.RoomSnapshot.Description,
                OwnerId = _state.RoomSnapshot.OwnerId,
                OwnerName = _state.RoomSnapshot.OwnerName,
                Population = _state.AvatarsByPlayerId.Count,
                LastUpdatedUtc = UtcNow.UtcDateTime,
            }
        );

    /// <summary>
    /// Counted here, where the players are. It used to ask the room directory, a hotel-wide
    /// singleton, for the room's own head count, which it only knows because this room told it.
    /// </summary>
    public Task<int> GetRoomPopulationAsync(CancellationToken ct) =>
        Task.FromResult(_state.AvatarsByPlayerId.Count);

    /// <summary>When a player's request wakes them, if they sleep.</summary>
    private enum Wakes
    {
        /// <summary>Before the request runs: most do.</summary>
        Before,

        /// <summary>
        /// After the request's own answer, as Habbo answers a dance (Dance, then Sleep false).
        /// </summary>
        After,

        /// <summary>
        /// Not at all: a request to sleep leaves one asleep as they are (official client capture
        /// 2026-12-14: a second sleep request sent nothing and fired no User Performs Action).
        /// </summary>
        Never,
    }

    /// <summary>
    /// The shell a player's request runs in once it reaches this grain: the player counts as
    /// active, and a failure is logged with who, what and on what, then answered with false.
    /// The per-kind copies (bots, pets, avatar actions) were word for word this.
    /// <para>
    /// The service that called the grain logs its own failures only (an inventory it could not
    /// read, a grain call that did not arrive); what failed in here is logged here, once.
    /// </para>
    /// </summary>
    private async Task<bool> RunLoggedAsync(
        ActionContext ctx,
        string action,
        object subject,
        Func<Task<bool>> body,
        Wakes wakes = Wakes.Before
    )
    {
        try
        {
            if (wakes == Wakes.Before)
                AvatarModule.TouchAvatar(ctx.PlayerId, NowMs());

            var result = await body();

            if (wakes == Wakes.After)
                AvatarModule.TouchAvatar(ctx.PlayerId, NowMs());

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Player {PlayerId} failed to {Action} {Subject} in room {RoomId}",
                ctx.PlayerId,
                action,
                subject,
                _state.RoomId
            );

            return false;
        }
    }

    public Task PublishRoomEventAsync(RoomEvent evt, CancellationToken ct) =>
        EventModule.PublishAsync(evt, ct);

    public Task SendComposerToRoomAsync(IComposer composer, CancellationToken ct) =>
        SendComposerToRoomAsync(composer, OutboundHold.None, ct);

    /// <summary>
    /// <see cref="SendComposerToRoomAsync(IComposer, CancellationToken)"/> that also ends a
    /// player's hold once it reaches them: what they were sent while it waited follows it.
    /// </summary>
    internal Task SendComposerToRoomAsync(
        IComposer composer,
        OutboundHold releases,
        CancellationToken ct
    ) => PublishToRoomAsync([WrittenExtensionPacket.For(composer, _extensions)], null, releases);

    /// <summary>
    /// <see cref="SendComposerToRoomAsync(IComposer, CancellationToken)"/> for everyone in the room but these players, who are
    /// sent their own version of it (a chat line their word filter masks).
    /// </summary>
    public Task SendComposerToRoomExceptAsync(
        IComposer composer,
        List<PlayerId> excludedPlayerIds,
        CancellationToken ct
    ) =>
        PublishToRoomAsync(
            [WrittenExtensionPacket.For(composer, _extensions)],
            excludedPlayerIds,
            OutboundHold.None
        );

    /// <summary>
    /// <see cref="SendComposerToRoomAsync(IComposer, CancellationToken)"/> for several composers that go out together, such as
    /// everything one tick of rollers or wired produced. They are one stream item, so every
    /// player's presence receives them in one call and flushes them to the session in one send,
    /// in this order. An empty batch publishes nothing.
    /// </summary>
    public Task SendComposersToRoomAsync(
        ImmutableArray<IComposer> composers,
        CancellationToken ct
    ) =>
        composers.IsDefaultOrEmpty
            ? Task.CompletedTask
            : PublishToRoomAsync(
                WrittenExtensionPacket.For(composers, _extensions),
                null,
                OutboundHold.None
            );

    /// <summary>
    /// <see cref="SendComposersToRoomAsync"/> for everyone in the room but these players, who
    /// are sent the same composers on their own, ahead of what they are told next.
    /// </summary>
    public Task SendComposersToRoomExceptAsync(
        ImmutableArray<IComposer> composers,
        List<PlayerId> excludedPlayerIds,
        CancellationToken ct
    ) =>
        composers.IsDefaultOrEmpty
            ? Task.CompletedTask
            : PublishToRoomAsync(
                WrittenExtensionPacket.For(composers, _extensions),
                excludedPlayerIds,
                OutboundHold.None
            );

    /// <summary>
    /// What every send to the room comes to. Outside a call into the room and outside its tick
    /// (<see cref="BeginRoomPublishes"/>) it is published at once. Inside one it waits for the
    /// call or tick to end (<see cref="FlushRoomPublishes"/>), joined to the sends to everyone
    /// before it, so a turn's room-wide sends reach each player's presence as one stream item and
    /// not one apiece. A send to all but some players is an item of its own, since what was sent
    /// before it is for them too; a hold is released once its item is queued, so a send that
    /// releases one ends its item, and what follows it follows the release, as before.
    /// </summary>
    private Task PublishToRoomAsync(
        ImmutableArray<IComposer> composers,
        List<PlayerId>? excludedPlayerIds,
        OutboundHold releases
    )
    {
        if (_roomPublishScopes == 0)
            return PublishNowAsync(new(composers, excludedPlayerIds, releases));

        if (excludedPlayerIds is null)
        {
            _pendingRoomComposers.AddRange(composers);

            if (!releases.IsNone)
                ClosePendingRoomComposers(releases);

            return Task.CompletedTask;
        }

        ClosePendingRoomComposers(OutboundHold.None);
        _pendingRoomPublishes.Add(new(composers, excludedPlayerIds, releases));

        return Task.CompletedTask;
    }

    /// <summary>Holds the room's sends back until the call or tick now starting ends.</summary>
    private void BeginRoomPublishes() => _roomPublishScopes++;

    /// <summary>
    /// The call or tick ended: what it sent goes out, with what anything that ran beside it sent.
    /// </summary>
    private void EndRoomPublishes()
    {
        _roomPublishScopes--;

        FlushRoomPublishes();
    }

    /// <summary>
    /// Publishes the sends waiting for a call or the tick to end, in the order they were made.
    /// Also for whatever names the room's last publish (<see cref="_outboundSequence"/>) mid-call,
    /// which would otherwise show what these sends are about without counting them.
    /// </summary>
    private void FlushRoomPublishes()
    {
        ClosePendingRoomComposers(OutboundHold.None);

        foreach (var publish in _pendingRoomPublishes)
            PublishNowAsync(publish)
                .LogAndForget(_logger, "publish to room {RoomId}", _state.RoomId);

        _pendingRoomPublishes.Clear();
    }

    /// <summary>Makes the sends to everyone gathered so far one item, ending with this hold's release.</summary>
    private void ClosePendingRoomComposers(OutboundHold releases)
    {
        if (_pendingRoomComposers.Count == 0)
            return;

        _pendingRoomPublishes.Add(new(_pendingRoomComposers.DrainToImmutable(), null, releases));
    }

    private Task PublishNowAsync(PendingRoomPublish publish) =>
        _roomOutbound.OnNextAsync(
            new RoomOutboundSnapshot
            {
                RoomId = _state.RoomId,
                Composers = publish.Composers,
                ExcludedPlayerIds = publish.ExcludedPlayerIds,
                PublishedAtUtcTicks = RoomTelemetry.GetPublicationTimestamp(),
                Sequence = ++_outboundSequence,
                ReleasesHold = publish.ReleasesHold,
            }
        );

    /// <summary>One stream item waiting to be published (<see cref="PublishToRoomAsync"/>).</summary>
    private readonly record struct PendingRoomPublish(
        ImmutableArray<IComposer> Composers,
        List<PlayerId>? ExcludedPlayerIds,
        OutboundHold ReleasesHold
    );

    /// <summary>
    /// <see cref="SendComposerToRoomAsync(IComposer, CancellationToken)"/> for code that must not wait on it: the tick, and a
    /// broadcast made once the answer is already known. The send goes out and a failure is
    /// logged. The same way to reach the room, not a second one; it exists so the fifteen
    /// callers stop spelling the log line out.
    /// </summary>
    public void SendComposerToRoomAndForget(IComposer composer) =>
        SendComposerToRoomAsync(composer, CancellationToken.None)
            .LogAndForget(_logger, "send a composer to room {RoomId}", _state.RoomId);

    /// <summary>
    /// <see cref="SendComposersToRoomAsync"/> for code that must not wait on it, as
    /// <see cref="SendComposerToRoomAndForget"/> is for one composer.
    /// </summary>
    public void SendComposersToRoomAndForget(ImmutableArray<IComposer> composers) =>
        SendComposersToRoomAsync(composers, CancellationToken.None)
            .LogAndForget(_logger, "send composers to room {RoomId}", _state.RoomId);

    private async Task HydrateRoomStateAsync(CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        try
        {
            var entity = await dbCtx
                .Rooms.AsNoTracking()
                .SingleOrDefaultAsync(e => e.Id == (int)_state.RoomId.Value, ct)
                ?? throw new TurboException(TurboErrorCodeEnum.RoomNotFound);

            _state.Model = _roomModelProvider.GetModelById(entity.RoomModelEntityId);

            var ownerName = await dbCtx
                .Players.AsNoTracking()
                .Where(x => x.Id == entity.PlayerEntityId)
                .Select(x => x.Name)
                .FirstOrDefaultAsync(ct)
                ?? string.Empty;

            var raterIds = await dbCtx
                .RoomRatings.AsNoTracking()
                .Where(x => x.RoomEntityId == entity.Id)
                .Select(x => x.PlayerEntityId)
                .ToListAsync(ct);

            _state.PlayerIdsWhoRated.Clear();
            _state.PlayerIdsWhoRated.UnionWith(raterIds.Select(PlayerId.Parse));

            var now = UtcNow.UtcDateTime;
            var eventEntity = await dbCtx
                .RoomEvents.AsNoTracking()
                .Where(x => x.RoomEntityId == entity.Id && x.ExpiresAt > now)
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrEmpty(entity.PaintWall))
            {
                _state.RoomProperties[RoomPropertyType.Wall] = entity.PaintWall;
            }

            if (!string.IsNullOrEmpty(entity.PaintFloor))
            {
                _state.RoomProperties[RoomPropertyType.Floor] = entity.PaintFloor;
            }

            if (!string.IsNullOrEmpty(entity.PaintLandscape))
            {
                _state.RoomProperties[RoomPropertyType.Landscape] = entity.PaintLandscape;
            }

            _state.RoomSnapshot = entity.ToSnapshot(
                ownerName,
                _state.Model.Name,
                eventEntity,
                UtcNow.UtcDateTime
            );

            // Before anything can ask for the snapshot: the group is not on the room row, and
            // resolving it lazily meant the first caller to want the room's listing got one
            // with no group in it.
            await GetGuildAsync(ct);

            await SecurityModule.EnsureRightsLoadedAsync(ct);
            await EntryModule.EnsureBansLoadedAsync(ct);
            await LoadWiredLogsAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to hydrate room {RoomId}", _state.RoomId);

            throw;
        }
    }

    /// <summary>
    /// The wired log outlives the room's unload (official client capture 2026-10-25, wired
    /// matrix action.49.R6). A log that cannot be read does not keep the room from loading.
    /// </summary>
    private async Task LoadWiredLogsAsync(CancellationToken ct)
    {
        try
        {
            WiredMonitorSystem.LoadRoomLogs(
                await _grainFactory
                    .GetRoomPersistenceGrain(_state.RoomId)
                    .LoadWiredLogsAsync(_wiredConfig.MaxRoomLogEntries, ct)
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load the wired log of room {RoomId}", _state.RoomId);
        }
    }

    /// <summary>
    /// The room's monotonic clock in milliseconds: ticks, walks, timers and every "until" the
    /// room keeps. It starts again with each activation (see <c>EpochMs</c>), so it never holds
    /// time that must pass while the room is unloaded; that is kept in UTC (<see cref="UtcNow"/>).
    /// </summary>
    internal long NowMs() => (long)(_time.GetTimestamp() * 1000.0 / _time.TimestampFrequency);

    /// <summary>The time of day by the room's clock, for what is stored or shown as a date.</summary>
    internal DateTimeOffset UtcNow => _time.GetUtcNow();

    internal long AlignToNextBoundary(long now, int offset)
    {
        var delta = now - _state.EpochMs;
        var mod = delta % offset;

        return mod == 0 ? now : now + (offset - mod);
    }
}
