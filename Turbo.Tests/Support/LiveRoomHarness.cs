using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Orleans;
using Orleans.Runtime;
using Orleans.Streams;
using Turbo.Database.Context;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Snapshots.Mapping;
using Turbo.Primitives.Trading.Enums;
using Turbo.Rooms;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Providers;

namespace Turbo.Tests.Support;

/// <summary>
/// A RoomGrain built by its real constructor, so every module and system is wired, and every
/// event listener registered, exactly as the code under test does it. The constructor runs under
/// a fake Orleans execution context (grain id "room/1"); logic types are registered the way the
/// host does at startup (the [RoomObjectLogic] assembly scan) into a real
/// RoomObjectLogicProvider over a real service collection. Grain calls, the database and the
/// room stream are fakes. The room runs on <see cref="Clock"/>, which stands still until the test
/// advances it. Its floor is an open <c>width</c> by <c>height</c> unless a model is given (a room
/// as a recording entered it, <see cref="RecordedRoom"/>).
/// </summary>
public sealed class LiveRoomHarness
{
    private static readonly BindingFlags All =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public Fakes Fakes { get; } = new();
    public RoomGrain Room { get; }
    internal RoomLiveState State { get; }
    public IServiceProvider Services { get; }
    public IRoomObjectLogicProvider LogicProvider { get; }

    /// <summary>
    /// The room's clock (<c>NowMs</c> and <c>UtcNow</c>), from <see cref="ManualTimeProvider.FixedStart"/>
    /// unless the test gave one: room time moves only when the test advances it.
    /// </summary>
    public ManualTimeProvider Clock { get; }

    /// <summary>The registry a room publishes to besides its own systems, where a plugin's listeners go.</summary>
    public IRoomEventListenerRegistry EventListeners { get; } = new RoomEventListenerRegistry();

    /// <summary>The room's game policies: none until a test registers some (avatar effects).</summary>
    public Turbo.Players.Policies.GamePolicies Policies { get; } =
        Turbo.Players.Policies.GamePolicies.None;

    private readonly RoomConfig _roomConfig;
    private readonly IDbContextFactory<TurboDbContext>? _db;

    /// <param name="db">
    /// The room's database; an in-memory one by default, which cannot run a bulk update
    /// (<c>ExecuteUpdateAsync</c>), so a test of a write that uses one passes a <see cref="SqliteDb"/>.
    /// </param>
    public LiveRoomHarness(
        int width = 10,
        int height = 10,
        RoomConfig? roomConfig = null,
        Altitude[]? heights = null,
        ManualTimeProvider? clock = null,
        RoomModelSnapshot? model = null,
        IDbContextFactory<TurboDbContext>? db = null
    )
    {
        _roomConfig = roomConfig ?? new RoomConfig();
        _db = db;
        Clock = clock ?? new ManualTimeProvider(ManualTimeProvider.FixedStart);
        Fakes.Handlers["GetService"] = call =>
            call.Args[0] is Type t && t.IsInterface && !t.IsGenericType ? Fakes.Create(t) : null;
        Fakes.Handlers["get_GrainId"] = _ =>
            GrainId.Create(GrainType.Create("room"), GrainIdKeyExtensions.CreateIntegerKey(1));
        Fakes.Handlers["GetPlayerNameAsync"] = _ => Task.FromResult<string?>("test");
        // Players may trade (IPlayerTradePolicy) unless a test says otherwise.
        Fakes.Handlers["GetTradeStandingAsync"] = _ => Task.FromResult(TradeStandingType.Full);
        // What a player puts down is still theirs; false is the refusal of an item traded away.
        Fakes.Handlers["WritePlacementAsync"] = _ => Task.FromResult(true);
        // A denied node is looked up in the registry, as in the hotel: the room asks it of
        // every player, its owner included (room.control.any decides their level).
        var permissions = new Turbo.Primitives.Players.Permissions.PermissionRegistry([
            new Turbo.Primitives.Players.Permissions.CorePermissionNodeSource(),
        ]);
        Fakes.Handlers["get_Current"] = call =>
            call.Interface == typeof(Turbo.Primitives.Players.Providers.IPermissionRegistryProvider)
                ? permissions
                : Fakes.NotHandled;

        Services = BuildServices();
        LogicProvider = ActivatorUtilities.CreateInstance<RoomObjectLogicProvider>(Services);
        RegisterLogics();

        Room = (RoomGrain)RuntimeHelpers.GetUninitializedObject(typeof(RoomGrain));
        var context = Fakes.Create<IGrainContext>("room-context");
        var rc = typeof(IGrainContext).Assembly.GetType("Orleans.Runtime.RuntimeContext")!;
        var set = rc.GetMethod(
            "SetExecutionContext",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public
        )!;
        var reset = rc.GetMethod(
            "ResetExecutionContext",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public
        )!;
        var setArgs = new object?[] { context, null };
        set.Invoke(null, setArgs);
        try
        {
            var ctor = typeof(RoomGrain)
                .GetConstructors()
                .OrderByDescending(c => c.GetParameters().Length)
                .First();
            var args = ctor.GetParameters().Select(p => ResolveCtorArg(p.ParameterType)).ToArray();
            ctor.Invoke(Room, args);
        }
        finally
        {
            reset.Invoke(null, [setArgs[1]]);
        }
        typeof(Grain)
            .GetField("<Runtime>k__BackingField", All)
            ?.SetValue(Room, Fakes.Create<IGrainRuntime>("room-runtime"));
        State = Room._state;

        // The room stream everyone in the room listens to.
        Room._roomOutbound = Fakes.Create<IAsyncStream<RoomOutboundSnapshot>>("room-stream");

        var size = width * height;
        State.Model = model
            ?? new RoomModelSnapshot
            {
                Id = 1,
                Name = "test",
                Model = "",
                DoorX = 0,
                DoorY = 0,
                DoorRotation = Rotation.North,
                Width = width,
                Height = height,
                Size = size,
                BaseHeights = heights ?? new Altitude[size],
                BaseFlags = Enumerable.Repeat(RoomTileFlags.Open, size).ToArray(),
            };
        // Only what these tests read is set; the snapshot's other members keep their defaults.
        State.RoomSnapshot = (RoomSnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(RoomSnapshot)) with
        {
            RoomId = 1,
            OwnerId = 1,
            Name = "test",
        };
        Room.MapModule.EnsureMapBuiltAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <summary>Every logic key the startup scan registered in this workspace.</summary>
    public IReadOnlyCollection<string> RegisteredLogicKeys =>
        LogicProvider
            .GetType()
            .GetFields(All)
            .Select(f => f.GetValue(LogicProvider))
            .OfType<System.Collections.IDictionary>()
            .SelectMany(d => d.Keys.OfType<string>())
            .ToHashSet();

    public T Module<T>()
        where T : class =>
        (T)typeof(RoomGrain).GetFields(All).First(f => f.FieldType == typeof(T)).GetValue(Room)!;

    /// <summary>The room's <c>NowMs</c>: where its monotonic clock stands.</summary>
    public long NowMs() => Room.NowMs();

    private IServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddSingleton<IGrainFactory>(Fakes.Create<IGrainFactory>());
        var furniture = typeof(Turbo.Furniture.Providers.StuffDataFactory).Assembly;
        services.AddSingleton(
            typeof(Turbo.Primitives.Furniture.Providers.IStuffDataFactory),
            typeof(Turbo.Furniture.Providers.StuffDataFactory)
        );
        // Anything else a logic asks for resolves to a recording fake.
        return new FallbackProvider(services.BuildServiceProvider(), Fakes);
    }

    private void RegisterLogics()
    {
        new RoomObjectLogicFeatureProcessor(LogicProvider)
            .ProcessAsync(typeof(RoomGrain).Assembly, Services, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
    }

    private object? ResolveCtorArg(Type t)
    {
        if (t == typeof(IRoomObjectLogicProvider))
            return LogicProvider;
        if (t == typeof(IRoomEventListenerRegistry))
            return EventListeners;
        if (t == typeof(Turbo.Primitives.Policies.IGamePolicies))
            return Policies;
        if (t == typeof(Turbo.Primitives.Gamedata.IAvatarEffectProvider))
            return new HotelEffects();
        if (
            t.IsGenericType
            && t.GetGenericTypeDefinition().FullName == "Microsoft.Extensions.Options.IOptions`1"
        )
        {
            var innerType = t.GetGenericArguments()[0];
            var inner =
                innerType == typeof(RoomConfig)
                    ? _roomConfig
                    : Activator.CreateInstance(innerType)!;
            return typeof(Microsoft.Extensions.Options.Options)
                .GetMethod("Create")!
                .MakeGenericMethod(t.GetGenericArguments()[0])
                .Invoke(null, [inner]);
        }
        if (t == typeof(RoomConfig))
            return _roomConfig;
        if (t == typeof(TimeProvider))
            return Clock;
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ILogger<>))
            return Activator.CreateInstance(
                typeof(NullLogger<>).MakeGenericType(t.GetGenericArguments()[0])
            );
        if (t.IsGenericType && t.Name.StartsWith("IDbContextFactory"))
            return _db ?? new InMemoryDb();
        if (t.IsInterface)
            return Fakes.Create(t);
        return RuntimeHelpers.GetUninitializedObject(t);
    }

    private sealed class FallbackProvider(IServiceProvider inner, Fakes fakes)
        : IServiceProvider,
            ISupportRequiredService
    {
        public object? GetService(Type serviceType) =>
            inner.GetService(serviceType)
            ?? (
                serviceType.IsInterface && !serviceType.IsGenericType
                    ? fakes.Create(serviceType)
                    : null
            );

        public object GetRequiredService(Type serviceType) =>
            GetService(serviceType)
            ?? throw new InvalidOperationException($"No service {serviceType}");
    }
}
