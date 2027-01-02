using System.Collections.Immutable;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Entities.Navigator;
using Turbo.Database.Entities.Room;
using Turbo.Gamedata;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Copies;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Providers;

namespace Turbo.Tests.Support;

/// <summary>
/// The room copy service over a <see cref="FurnitureWorld"/>: the real custody, recorder, room
/// models and furni logics, with the navigator's part (making the bare room) done by a row.
/// <see cref="LoadAsync"/> then loads a room it built as the hotel does, from those rows.
/// </summary>
internal sealed class RoomCopyWorld : IDisposable
{
    public const int OWNER = 1;
    public const int BUILDER = 2;
    public const int CATEGORY = 12;

    private readonly LiveRoomHarness _logics = new();
    private int _definitions;

    public RoomCopyWorld()
    {
        World.AddPlayer(OWNER, "owner");
        World.AddPlayer(BUILDER, "builder");
        World.AddRoom(1, BUILDER);
        World.Db.Insert(
            new NavigatorFlatCategoryEntity
            {
                Id = CATEGORY,
                Name = "Wired",
                Visible = true,
                Automatic = false,
                AutomaticCategory = string.Empty,
                GlobalCategory = string.Empty,
                StaffOnly = false,
                MinRank = 1,
                OrderNum = 1,
            }
        );

        Models = new RoomModelProvider(World.Db, NullLogger<IRoomModelProvider>.Instance);

        World.Fakes.Handlers["TryGetDefinitionByName"] = call => ByName((string)call.Args[0]!);
        // A FurnitureWorld definition's sprite id is its id.
        World.Fakes.Handlers["TryGetDefinitionBySprite"] = call =>
            World.Fakes.Create<IFurnitureDefinitionProvider>().TryGetDefinition((int)call.Args[1]!)
                is { } definition
            && definition.ProductType == (ProductType)call.Args[0]!
                ? definition
                : null;
        World.Fakes.Handlers["CanCreateRoomAsync"] = _ => Task.FromResult((CanCreate, 25));
        World.Fakes.Handlers["CreateRoomAsync"] = call =>
            Task.FromResult<RoomId?>(InsertRoom(call.Args));
    }

    public FurnitureWorld World { get; } = new();

    public IRoomModelProvider Models { get; }

    /// <summary>The image library the pictures of a copy go to; a fake without one.</summary>
    public IImageLibraryCopies? Library { get; set; }

    /// <summary>Whether the owner may have another room.</summary>
    public bool CanCreate { get; set; } = true;

    private readonly Dictionary<string, int> _byName = new(StringComparer.OrdinalIgnoreCase);

    public void Dispose() => World.Dispose();

    /// <summary>A furni this hotel has; a wired box's logic is named as the furni is.</summary>
    public int Define(string name, string? logic = null, ProductType type = ProductType.Floor)
    {
        var id = ++_definitions;

        World.AddDefinition(
            id,
            name,
            logic
                ?? (
                    _logics.RegisteredLogicKeys.Contains(name) ? name
                    : type == ProductType.Wall ? "default_wall"
                    : "default_floor"
                ),
            type
        );
        _byName[name] = id;

        return id;
    }

    /// <summary>Every furni of the copy this hotel does not have yet.</summary>
    public void DefineAll(RoomCopy copy)
    {
        foreach (var name in copy.FloorItems.Select(x => x.Name!).Distinct())
        {
            if (!_byName.ContainsKey(name))
                Define(name);
        }

        foreach (var name in copy.WallItems.Select(x => x.Name!).Distinct())
        {
            if (!_byName.ContainsKey(name))
                Define(name, type: ProductType.Wall);
        }
    }

    public async Task<IRoomCopyService> ServiceAsync(CancellationToken ct)
    {
        var recorder = await World.NewRecorderAsync(ct);

        return new RoomCopyService(
            World.Fakes.Create<INavigatorService>(),
            World.Fakes.Create<IRoomService>(),
            World.Fakes.Create<IFurnitureDefinitionProvider>(),
            Models,
            World.Fakes.Create<IPetBreedProvider>(),
            TestCustody.Over(World.Db, recorder),
            recorder,
            new PassThroughWordFilter(),
            Library ?? World.Fakes.Create<IImageLibraryCopies>(),
            new ContentNumberReader(World.Db),
            World.Db,
            World.Fakes.Create<IGrainFactory>(),
            Options.Create(new RoomConfig()),
            Options.Create(new WiredConfig()),
            Options.Create(new WiredChestConfig()),
            Options.Create(new BotConfig()),
            Options.Create(new PetConfig()),
            new ManualTimeProvider(ManualTimeProvider.FixedStart),
            NullLogger<RoomCopyService>.Instance
        );
    }

    /// <summary>The copy built for <see cref="OWNER"/> by <see cref="BUILDER"/>.</summary>
    public async Task<RoomCopyOutcome<BuiltRoomCopy>> TryBuildAsync(
        RoomCopy copy,
        CancellationToken ct
    ) =>
        await (await ServiceAsync(ct)).BuildAsync(
            copy,
            new RoomCopyTarget
            {
                OwnerId = OWNER,
                Name = "Copied",
                CategoryId = CATEGORY,
                BuilderId = BUILDER,
            },
            ct
        );

    public async Task<BuiltRoomCopy> BuildAsync(RoomCopy copy, CancellationToken ct) =>
        (await TryBuildAsync(copy, ct)) is { Succeeded: true, Value: { } built }
            ? built
            : throw new InvalidOperationException("The copy was not built.");

    public RoomEntity Room(RoomId id)
    {
        using var db = World.Db.CreateDbContext();

        return db
            .Rooms.AsNoTracking()
            .Include(x => x.RoomModelEntity)
            .Single(x => x.Id == id.Value);
    }

    /// <summary>A room of the hotel, loaded from its rows as the first visitor's entry loads it.</summary>
    public async Task<WiredRoom> LoadAsync(RoomId id, CancellationToken ct)
    {
        await Models.ReloadAsync(ct);

        var room = new WiredRoom(model: Models.GetModelById(Room(id).RoomModelEntityId));
        var items = new RoomItemsProvider(
            World.Db,
            NullLogger<IRoomItemsProvider>.Instance,
            World.Fakes.Create<IGrainFactory>(),
            World.Fakes.Create<IFurnitureDefinitionProvider>()
        );

        World.Fakes.Handlers["GetPlayerNamesAsync"] = _ =>
            Task.FromResult(ImmutableDictionary<PlayerId, string>.Empty.Add(OWNER, "owner"));
        room.Harness.State.IsFurniLoaded = false;
        room.Harness.Fakes.Handlers["LoadByRoomIdAsync"] = _ => items.LoadByRoomIdAsync(id, ct);

        await room.Harness.Module<RoomFurniModule>().EnsureFurniLoadedAsync(ct);

        return room;
    }

    private Turbo.Primitives.Furniture.Snapshots.FurnitureDefinitionSnapshot? ByName(string name) =>
        _byName.TryGetValue(name, out var id)
            ? World.Fakes.Create<IFurnitureDefinitionProvider>().TryGetDefinition(id)
            : null;

    /// <summary>
    /// The bare row <c>NavigatorProvider.CreateRoomAsync</c> writes: in the category asked for
    /// when the hotel has it, and in none otherwise, as the navigator leaves out one the owner
    /// may not use.
    /// </summary>
    private RoomId InsertRoom(object?[] args)
    {
        using var db = World.Db.CreateDbContext();

        var modelName = (string)args[3]!;
        var category = (int)args[4]!;
        var room = new RoomEntity
        {
            Id = db.Rooms.Max(x => x.Id) + 1,
            Name = (string)args[1]!,
            Description = (string)args[2]!,
            PlayerEntityId = ((PlayerId)args[0]!).Value,
            DoorMode = RoomDoorModeType.Open,
            RoomModelEntityId = db.RoomModels.Single(x => x.Name == modelName).Id,
            NavigatorCategoryEntityId = db.NavigatorFlatCategories.Any(x => x.Id == category)
                ? category
                : null,
            UsersNow = 0,
            PlayersMax = (int)args[5]!,
            WallHeight = -1,
            HideWalls = false,
            ThicknessWall = RoomThicknessType.Normal,
            ThicknessFloor = RoomThicknessType.Normal,
            AllowBlocking = false,
            AllowPets = false,
            AllowPetsEat = false,
            TradeType = (RoomTradeModeType)args[6]!,
            MuteType = ModSettingType.Owner,
            KickType = ModSettingType.Owner,
            BanType = ModSettingType.Owner,
            ChatFloodType = ChatFloodSensitivityType.Minimal,
            PlayerEntity = null!,
            RoomModelEntity = null!,
        };

        World.Db.Insert(room);

        return RoomId.Parse(room.Id);
    }
}
