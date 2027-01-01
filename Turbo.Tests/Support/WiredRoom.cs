using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orleans;
using Turbo.Database.Context;
using Turbo.Primitives.Action;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Grains.Subscriptions;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Mapping;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Furniture.Floor;

namespace Turbo.Tests.Support;

/// <summary>
/// A live room (every module and the wired system real) with the things a wired test needs to
/// stand in it: users, floor furni, and wired boxes saved the way the client's editor saves them.
/// </summary>
public sealed class WiredRoom
{
    public WiredRoom(
        int width = 8,
        int height = 8,
        RoomConfig? roomConfig = null,
        ManualTimeProvider? clock = null,
        RoomModelSnapshot? model = null,
        IDbContextFactory<TurboDbContext>? db = null
    )
    {
        Harness = new LiveRoomHarness(
            width,
            height,
            roomConfig,
            clock: clock,
            model: model,
            db: db
        );
        Harness.State.IsRightsLoaded = true;
        // The test stands the furni itself: there are none to read (RoomLoads reads them).
        Harness.State.IsFurniLoaded = true;

        // No figure data: a figure is stored as given.
        Harness.Fakes.Handlers["GetAsync"] = call =>
            call.Interface == typeof(IFigureDataProvider)
                ? Task.FromResult(FigureData.Empty)
                : Fakes.NotHandled;
        // The room's own wired variables (user count, furni count...) are not what these tests are about.
        Harness.Fakes.Handlers["BuildVariablesForRoom"] = _ => Array.Empty<IWiredVariable>();
        // No furni definitions by name: the hotel sells no effect box.
        Harness.Fakes.Handlers["FindNames"] = _ => Array.Empty<string>();
    }

    public LiveRoomHarness Harness { get; }

    /// <summary>The room's clock; room time moves only when the test advances it.</summary>
    public ManualTimeProvider Clock => Harness.Clock;

    public Dictionary<int, RoomPlayerAvatar> Avatars { get; } = [];

    public RoomMapModule Map => Harness.Module<RoomMapModule>();

    public IGrainFactory Grains => Harness.Services.GetRequiredService<IGrainFactory>();

    public IStuffDataFactory StuffData => Harness.Services.GetRequiredService<IStuffDataFactory>();

    /// <summary>A floor furni already in the room, by object id.</summary>
    public IRoomFloorItem FloorItem(int id) =>
        (IRoomFloorItem)Harness.State.ItemsById.GetValueOrDefault((RoomObjectId)id)!;

    public RoomTileFlags[] TileFlags() => Harness.State.TileFlags;

    /// <summary>Where each user stands, as <c>id@x,y</c>, in id order.</summary>
    public string[] Positions() =>
        [.. Avatars.OrderBy(a => a.Key).Select(a => $"{a.Key}@{a.Value.X},{a.Value.Y}")];

    /// <summary>
    /// A user standing on a tile, as player <c>100 + objectId</c> unless
    /// <paramref name="playerId"/> says otherwise; named and turned when asked (the room names
    /// avatars from their snapshots, so the name is set as <see cref="RoomSetup.UseName"/> does).
    /// </summary>
    public RoomPlayerAvatar Enter(
        int objectId,
        int x,
        int y,
        string? name = null,
        Rotation? rotation = null,
        int? playerId = null
    )
    {
        var player = playerId ?? 100 + objectId;
        var avatar = new RoomPlayerAvatar { ObjectId = objectId, PlayerId = player };

        avatar.SetPosition(x, y);
        Avatars[objectId] = avatar;
        Harness.State.AvatarsByObjectId[objectId] = avatar;
        Harness.State.AvatarsByPlayerId[player] = objectId;
        Map.AddAvatar(avatar, false);

        if (name is not null)
            avatar.UseName(name);
        if (rotation is { } turned)
            avatar.SetRotation(turned);

        return avatar;
    }

    /// <summary>What a request from this user's client carries: its player, in this room.</summary>
    public ActionContext ContextFor(IRoomPlayer avatar) =>
        ActionContext.CreateForPlayer(avatar.PlayerId, Harness.Room.RoomId);

    /// <summary><see cref="ContextFor(IRoomPlayer)"/> for the user who entered as <paramref name="objectId"/>.</summary>
    public ActionContext ContextFor(int objectId) => ContextFor(Avatars[objectId]);

    /// <summary>
    /// A floor furni on a tile. Two with the same <paramref name="definitionId"/> are the same
    /// kind of furni; without one each is its own kind. Without <paramref name="directions"/> it
    /// faces any way; <paramref name="defaultDirection"/> is its furnidata <c>defaultdir</c>.
    /// </summary>
    public IRoomFloorItem AddFloorItem(
        int id,
        int x,
        int y,
        string logicName = "default_floor",
        int? definitionId = null,
        bool canWalk = true,
        Func<IStuffDataFactory, IRoomFloorItemContext, IRoomObjectLogic>? createLogic = null,
        FurnitureUsageType usagePolicy = FurnitureUsageType.Everybody,
        bool canSit = false,
        bool canLay = false,
        string? customParams = null,
        int totalStates = 2,
        string? className = null,
        string? publicName = null,
        int width = 1,
        int length = 1,
        string? definitionExtraData = null,
        bool canStack = true,
        string? extraData = null,
        Rotation[]? directions = null,
        Rotation defaultDirection = Rotation.North
    )
    {
        var item = NewFloorItem(
            id,
            x,
            y,
            logicName,
            definitionId,
            canWalk,
            usagePolicy,
            canSit,
            canLay,
            customParams,
            totalStates,
            className,
            extraData,
            publicName: publicName,
            width: width,
            length: length,
            definitionExtraData: definitionExtraData,
            canStack: canStack,
            directions: directions,
            defaultDirection: defaultDirection
        );

        var context = new RoomFloorItemContext(Harness.Room, item);

        item.SetLogic(
            createLogic?.Invoke(StuffData, context)
                ?? new Turbo.Rooms.Object.Logic.Furniture.Floor.FurnitureFloorLogic(
                    StuffData,
                    context
                )
        );

        Harness.State.ItemsById.Add(item);
        Map.AddItem(item);

        return item;
    }

    /// <summary>
    /// The room has not read its furni, and these are its rows when it does
    /// (<c>RoomFurniModule.EnsureFurniLoadedAsync</c>): read anew each time, as a database is.
    /// </summary>
    public void ReadsFurni(
        Func<IReadOnlyList<IRoomFloorItem>> floorItems,
        Func<IReadOnlyList<IRoomWallItem>>? wallItems = null
    )
    {
        Harness.State.IsFurniLoaded = false;
        Harness.Fakes.Handlers["LoadByRoomIdAsync"] = _ =>
            Task.FromResult<(
                IReadOnlyList<IRoomFloorItem>,
                IReadOnlyList<IRoomWallItem>,
                IReadOnlyDictionary<PlayerId, string>
            )>((floorItems(), wallItems?.Invoke() ?? [], new Dictionary<PlayerId, string>()));
    }

    /// <summary>
    /// A floor furni as a row of the room holds it, with no logic yet: what <see cref="AddFloorItem"/>
    /// stands in the room, and what a room loading its furni reads (<see cref="RoomLoads"/>).
    /// </summary>
    public static RoomFloorItem NewFloorItem(
        int id,
        int x,
        int y,
        string logicName = "default_floor",
        int? definitionId = null,
        bool canWalk = true,
        FurnitureUsageType usagePolicy = FurnitureUsageType.Everybody,
        bool canSit = false,
        bool canLay = false,
        string? customParams = null,
        int totalStates = 2,
        string? className = null,
        string? extraData = null,
        string? publicName = null,
        int width = 1,
        int length = 1,
        string? definitionExtraData = null,
        bool canStack = true,
        Rotation[]? directions = null,
        Rotation defaultDirection = Rotation.North
    )
    {
        var item = new RoomFloorItem
        {
            ObjectId = id,
            OwnerId = 1,
            OwnerName = "test",
            Definition = new FurnitureDefinitionSnapshot
            {
                Id = definitionId ?? 1000 + id,
                SpriteId = definitionId ?? 1000 + id,
                Name = className ?? logicName,
                ProductType = ProductType.Floor,
                FurniCategory = FurnitureCategory.Default,
                LogicName = logicName,
                TotalStates = totalStates,
                Width = width,
                Length = length,
                StackHeight = Altitude.FromInt(100),
                CanStack = canStack,
                CanWalk = canWalk,
                CanSit = canSit,
                CanLay = canLay,
                CanRecycle = true,
                CanTrade = true,
                CanGroup = true,
                CanSell = true,
                UsagePolicy = usagePolicy,
                ExtraData = definitionExtraData,
                CustomParams = customParams,
                PublicName = publicName,
                Directions = [.. directions ?? []],
                DefaultDirection = defaultDirection,
            },
        };

        item.SetExtraData(extraData);
        item.SetPosition(x, y);
        item.SetPositionZ(Altitude.Zero);
        item.SetRotation(Rotation.North);

        return item;
    }

    /// <summary>
    /// A plain wall item (a poster, a wall lamp) on the room's wall. Two with the same
    /// <paramref name="definitionId"/> are the same type of furni.
    /// </summary>
    public Turbo.Rooms.Object.Furniture.Wall.RoomWallItem AddWallItem(
        int id,
        int? definitionId = null
    )
    {
        var item = new Turbo.Rooms.Object.Furniture.Wall.RoomWallItem
        {
            ObjectId = id,
            OwnerId = 1,
            OwnerName = "test",
            Definition = new FurnitureDefinitionSnapshot
            {
                Id = definitionId ?? 2000 + id,
                SpriteId = definitionId ?? 2000 + id,
                Name = "wall_lamp",
                ProductType = ProductType.Wall,
                FurniCategory = FurnitureCategory.Default,
                LogicName = "default_wall",
                TotalStates = 2,
                Width = 1,
                Length = 1,
                StackHeight = Altitude.Zero,
                CanStack = false,
                CanWalk = false,
                CanSit = false,
                CanLay = false,
                CanRecycle = true,
                CanTrade = true,
                CanGroup = true,
                CanSell = true,
                UsagePolicy = FurnitureUsageType.Everybody,
                ExtraData = null,
            },
        };

        item.SetExtraData(null);
        item.SetLogic(
            new Turbo.Rooms.Object.Logic.Furniture.Wall.FurnitureWallLogic(
                StuffData,
                new Turbo.Rooms.Object.Furniture.Wall.RoomWallItemContext(Harness.Room, item)
            )
        );
        Harness.State.ItemsById.Add(item);

        return item;
    }

    /// <summary>A wired box of logic type <typeparamref name="T"/> standing on a tile.</summary>
    public T AddBox<T>(int id, int x, int y, string logicName)
        where T : class, IRoomObjectLogic
    {
        T? box = null;

        AddFloorItem(id, x, y, logicName, createLogic: (factory, ctx) =>
            box = ActivatorUtilities.CreateInstance<T>(Harness.Services, factory, ctx)
        );

        return box!;
    }

    /// <summary>
    /// What the client's editor sends when "ready" is pressed, run through the room as the
    /// packet handler does. <c>false</c> when the room refuses the save.
    /// </summary>
    public async Task<bool> SaveAsync<TMessage>(
        int boxId,
        int[]? intParams = null,
        int[]? stuffIds = null,
        int[]? stuffIds2 = null,
        WiredFurniSourceType[][]? furniSources = null,
        WiredPlayerSourceType[][]? playerSources = null,
        object[]? definitionSpecifics = null,
        string stringParam = "",
        string[]? variableIds = null
    )
        where TMessage : UpdateWiredMessage =>
        (
            await SaveWithResultAsync<TMessage>(
                boxId,
                intParams,
                stuffIds,
                stuffIds2,
                furniSources,
                playerSources,
                definitionSpecifics,
                stringParam,
                variableIds
            )
        ).IsSaved;

    /// <summary>
    /// <see cref="SaveAsync"/> with what the editor is told, a refusal's text included; saved by
    /// <paramref name="actor"/> (the system when null).
    /// </summary>
    public Task<WiredSaveResult> SaveWithResultAsync<TMessage>(
        int boxId,
        int[]? intParams = null,
        int[]? stuffIds = null,
        int[]? stuffIds2 = null,
        WiredFurniSourceType[][]? furniSources = null,
        WiredPlayerSourceType[][]? playerSources = null,
        object[]? definitionSpecifics = null,
        string stringParam = "",
        string[]? variableIds = null,
        ActionContext? actor = null
    )
        where TMessage : UpdateWiredMessage
    {
        var message = (TMessage)Activator.CreateInstance(typeof(TMessage))! with
        {
            Id = boxId,
            IntParams = [.. intParams ?? []],
            StringParam = stringParam,
            StuffIds = [.. stuffIds ?? []],
            StuffIds2 = [.. stuffIds2 ?? []],
            DefinitionSpecifics = [.. definitionSpecifics ?? []],
            FurniSources = [.. furniSources ?? []],
            PlayerSources = [.. playerSources ?? []],
            VariableIds = [.. variableIds ?? []],
            TypeSpecifics = [],
        };

        return Harness.Room.ApplyWiredUpdateAsync(
            actor ?? ActionContext.CreateForSystem(1),
            boxId,
            message,
            CancellationToken.None
        );
    }

    /// <summary>
    /// Lets a Builders Club borrow of <paramref name="offerId"/> go through: the offer holds
    /// <paramref name="definition"/>, the borrower is a member with room under their limit, and
    /// the borrowed furni is a plain floor item of it owned by <paramref name="ownerId"/>.
    /// </summary>
    public void StubBuildersClubBorrow(
        FurnitureDefinitionSnapshot definition,
        int offerId,
        int ownerId
    )
    {
        var fakes = Harness.Fakes;
        var product = (CatalogProductSnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(CatalogProductSnapshot)) with
        {
            ProductType = ProductType.Floor,
            FurniDefinitionId = definition.Id,
        };
        var offer = (CatalogOfferSnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(CatalogOfferSnapshot)) with
        {
            Visible = true,
            Products = ImmutableArray.Create(product),
        };
        var catalog = (CatalogSnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(CatalogSnapshot)) with
        {
            OffersById = ImmutableDictionary<int, CatalogOfferSnapshot>.Empty.Add(offerId, offer),
        };
        var subscription = (PlayerSubscriptionSnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(PlayerSubscriptionSnapshot)) with
        {
            SecondsLeft = 3600,
            FurniLimit = 100,
        };

        fakes.Handlers["GetCatalogSnapshot"] = _ => catalog;
        fakes.Handlers["TryGetDefinition"] = _ => definition;
        fakes.Handlers["GetAsync"] = call =>
            call.Interface == typeof(IPlayerSubscriptionGrain)
                ? Task.FromResult(subscription)
                : Fakes.NotHandled;
        fakes.Handlers["CreateFromDefinition"] = call =>
        {
            var item = new RoomFloorItem
            {
                ObjectId = (RoomObjectId)call.Args[0]!,
                OwnerId = ownerId,
                OwnerName = string.Empty,
                Definition = definition,
            };
            item.SetExtraData(null);

            return item;
        };
        fakes.Handlers["InsertBuildersClubItemAsync"] = _ => Task.FromResult(true);
    }
}
