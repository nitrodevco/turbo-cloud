using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Room;
using Turbo.Database.Extensions;
using Turbo.Database.Movements;
using Turbo.Furniture.Custody;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Providers;

namespace Turbo.Rooms.Copies;

/// <summary>
/// <see cref="IRoomCopyService"/>. A room is made through the navigator like any other, so the
/// owner's room limit and the name checks hold, then given its plan, look, furni, bots and pets in
/// one transaction before anyone enters it.
/// </summary>
internal sealed class RoomCopyService(
    INavigatorService navigator,
    IRoomService rooms,
    IFurnitureDefinitionProvider definitions,
    IRoomModelProvider models,
    IPetBreedProvider breeds,
    IFurnitureCustody custody,
    IAssetMovementRecorder movements,
    IWordFilter wordFilter,
    IImageLibraryCopies library,
    IContentNumbers numbers,
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IGrainFactory grainFactory,
    IOptions<RoomConfig> roomConfig,
    IOptions<WiredConfig> wiredConfig,
    IOptions<WiredChestConfig> chestConfig,
    IOptions<BotConfig> botConfig,
    IOptions<PetConfig> petConfig,
    TimeProvider time,
    ILogger<RoomCopyService> logger
) : IRoomCopyService
{
    private readonly RoomConfig _roomConfig = roomConfig.Value;
    private readonly RoomCopyPictures _pictures = new(library);

    public async Task<RoomCopy?> ExportAsync(RoomId roomId, CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = dbCtx.ConfigureAwait(false);

        if (
            await RoomCopyExporter.FindAsync(dbCtx, roomId.Value, ct).ConfigureAwait(false)
            is not { } room
        )
            return null;

        // A loaded room hands its changes over every RoomConfig.DirtyItemsTickMs and they are written
        // as often; what was handed over is written now, so only the last of those is missed.
        await grainFactory.GetRoomPersistenceGrain(roomId).FlushNowAsync(ct).ConfigureAwait(false);

        var copy = await new RoomCopyExporter(definitions, logger)
            .WriteAsync(dbCtx, room, ct)
            .ConfigureAwait(false);

        // Another hotel has other numbers for what is this one's own.
        var toPack = (await numbers.ReadAsync(ct).ConfigureAwait(false)).ToPack();

        // The places are as this hotel keeps them, in the scale it sends its rooms at.
        return RoomCopyNumbers.Write(copy, toPack, definitions) with
        {
            Model = copy.Model! with { WallScale = _roomConfig.DefaultRoomScale },
        };
    }

    public Task<RoomCopyOutcome<RoomCopyPlan>> PlanAsync(RoomCopy copy, CancellationToken ct) =>
        PlanForAsync(copy, null, ct);

    public Task<RoomCopyOutcome<RoomCopyPlan>> PlanAsync(
        RoomCopy copy,
        RoomCopyTarget target,
        CancellationToken ct
    ) => PlanForAsync(copy, target, ct);

    private async Task<RoomCopyOutcome<RoomCopyPlan>> PlanForAsync(
        RoomCopy copy,
        RoomCopyTarget? target,
        CancellationToken ct
    )
    {
        var drafted = await DraftAsync(copy, ct).ConfigureAwait(false);

        if (!drafted.Succeeded)
            return RoomCopyOutcome<RoomCopyPlan>.Refused(drafted.Problem);

        var model = await PublicModelAsync(drafted.Value, ct).ConfigureAwait(false);

        if (
            target is not null
            && (await StartAsync(drafted.Value, target, model, ct).ConfigureAwait(false)).Problem
                is { } problem
        )
            return RoomCopyOutcome<RoomCopyPlan>.Refused(problem);

        await _pictures.PlanAsync(drafted.Value, ct).ConfigureAwait(false);

        return RoomCopyOutcome<RoomCopyPlan>.Of(
            PlanOf(drafted.Value, WiringOf(drafted.Value), model)
        );
    }

    public async Task<RoomCopyOutcome<BuiltRoomCopy>> BuildAsync(
        RoomCopy copy,
        RoomCopyTarget target,
        CancellationToken ct
    )
    {
        var drafted = await DraftAsync(copy, ct).ConfigureAwait(false);

        if (!drafted.Succeeded)
            return RoomCopyOutcome<BuiltRoomCopy>.Refused(drafted.Problem);

        var draft = drafted.Value;
        var publicModel = await PublicModelAsync(draft, ct).ConfigureAwait(false);
        var (refusal, name, startModel) = await StartAsync(draft, target, publicModel, ct)
            .ConfigureAwait(false);

        if (refusal is not null)
            return RoomCopyOutcome<BuiltRoomCopy>.Refused(refusal);

        // Before there is a room: other hosts are asked, and stopping then leaves none half made.
        await _pictures.CopyAsync(draft, target.BuilderId, ct).ConfigureAwait(false);

        var tradeMode = (RoomTradeModeType)draft.Room.TradeMode;
        var roomId = await navigator
            .CreateRoomAsync(
                target.OwnerId,
                name,
                draft.Description,
                startModel,
                target.CategoryId,
                Math.Clamp(draft.Room.MaxUsers, 1, _roomConfig.MaxPlayersLimit),
                Enum.IsDefined(tradeMode) ? tradeMode : RoomTradeModeType.Disabled,
                ct
            )
            .ConfigureAwait(false);

        if (roomId is not { } created)
            return RoomCopyOutcome<BuiltRoomCopy>.Refused("The hotel would not make the room.");

        var wiring = WiringOf(draft);
        var plan = PlanOf(draft, wiring, publicModel);
        int? ownModelId;

        try
        {
            ownModelId = await FurnishAsync(
                    draft,
                    wiring,
                    target,
                    created,
                    ownPlan: publicModel is null,
                    ct
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Room {RoomId}, made for player {OwnerId} from a room copy, could not be furnished and is taken away",
                created,
                target.OwnerId
            );

            // The furnishing rolled back whole, so there is only the bare room to undo. The
            // caller's token may be what ended it.
            await rooms
                .DeleteRoomAsync(
                    ActionContext.CreateForPlayer(target.OwnerId, created),
                    CancellationToken.None
                )
                .ConfigureAwait(false);

            throw;
        }

        // The room reads its plan from the models already loaded, and this one is new.
        if (ownModelId is { } modelId)
            await models.ReloadModelAsync(modelId, ct).ConfigureAwait(false);

        // The navigator listed the room as it was made, before it had its tags and door.
        await grainFactory
            .GetRoomDirectoryGrain()
            .PublishListingChangesAsync(
                [
                    NavigatorListingKeys.Room(created),
                    NavigatorListingKeys.TAGS,
                    NavigatorListingKeys.SEARCH,
                ],
                ct
            )
            .ConfigureAwait(false);

        logger.LogInformation(
            "Player {BuilderId} built room {RoomId} for player {OwnerId} from a room copy: {FloorItems} floor and {WallItems} wall furni, {Bots} bots, {Pets} pets, {Missing} furni the hotel lacks",
            target.BuilderId,
            created,
            target.OwnerId,
            plan.FloorItems,
            plan.WallItems,
            plan.Bots,
            plan.Pets,
            plan.Missing.Sum(x => x.Count)
        );

        return RoomCopyOutcome<BuiltRoomCopy>.Of(new(created, name, plan));
    }

    /// <summary>
    /// What the room is made as before it is furnished: its name, and the model it stands on
    /// until it has its own plan. Or why it is not made at all.
    /// </summary>
    private async Task<(string? Problem, string Name, string StartModel)> StartAsync(
        RoomCopyDraft draft,
        RoomCopyTarget target,
        string? publicModel,
        CancellationToken ct
    )
    {
        var name = target.Name.Trim() is { Length: > 0 } asked ? asked : draft.Name.Trim();

        if (
            name.Length < _roomConfig.RoomNameMinLength
            || name.Length > _roomConfig.RoomNameMaxLength
        )
            return (
                $"A room's name is {_roomConfig.RoomNameMinLength} to {_roomConfig.RoomNameMaxLength} characters.",
                name,
                string.Empty
            );

        var (canCreate, limit) = await navigator
            .CanCreateRoomAsync(target.OwnerId, ct)
            .ConfigureAwait(false);

        if (!canCreate)
            return (
                $"The owner already has as many rooms as they may ({limit}).",
                name,
                string.Empty
            );

        return (publicModel ?? await AnyPublicModelAsync(ct).ConfigureAwait(false)) is { } model
            ? (null, name, model)
            : ("This hotel has no room model to make a room on.", name, string.Empty);
    }

    private async Task<RoomCopyOutcome<RoomCopyDraft>> DraftAsync(
        RoomCopy copy,
        CancellationToken ct
    ) =>
        new RoomCopyDrafter(definitions, models, _roomConfig, wiredConfig.Value).Draft(
            copy,
            (await numbers.ReadAsync(ct).ConfigureAwait(false)).ToHotel()
        );

    private RoomCopyWiring WiringOf(RoomCopyDraft draft) =>
        new(draft, new RoomCopyContracts(definitions, chestConfig.Value), time.GetUtcNow());

    /// <summary>What the draft comes to. The wiring is tried on made-up ids, to hear what it would drop.</summary>
    private static RoomCopyPlan PlanOf(RoomCopyDraft draft, RoomCopyWiring wiring, string? model)
    {
        wiring.ExtraDataOf([.. Enumerable.Range(1, draft.Furni.Count)], draft.Notes);

        var floor = draft.Furni.Count(x => x.Floor is not null);

        return new()
        {
            Name = draft.Name,
            Description = draft.Description,
            CopiedFrom = draft.Room.OwnerName ?? string.Empty,
            Model = model,
            Width = draft.FloorPlan.Width,
            Length = draft.FloorPlan.Length,
            FloorItems = floor,
            WallItems = draft.Furni.Count - floor,
            WiredBoxes = draft.Furni.Count(x => x.Floor?.Wired is not null),
            Bots = draft.Bots.Count,
            Pets = draft.Pets.Count,
            Missing = draft.Missing,
            MissingContent = draft.MissingContent,
            Notes = draft.Notes.ToImmutable(),
        };
    }

    /// <summary>Everything of the room but its bare row, in one transaction; answers its own model's id, when it gets one.</summary>
    private Task<int?> FurnishAsync(
        RoomCopyDraft draft,
        RoomCopyWiring wiring,
        RoomCopyTarget target,
        RoomId roomId,
        bool ownPlan,
        CancellationToken ct
    ) =>
        dbCtxFactory.InTransactionAsync(
            async dbCtx =>
            {
                var room = await dbCtx
                    .Rooms.SingleAsync(x => x.Id == roomId.Value, ct)
                    .ConfigureAwait(false);
                RoomModelEntity? model = null;

                RoomCopySettingsWriter.Write(room, draft, _roomConfig, wordFilter);

                if (ownPlan)
                {
                    var floorPlan = draft.FloorPlan;

                    model = new RoomModelEntity
                    {
                        Name = RoomModelNames.OwnedBy(roomId.Value),
                        Model = floorPlan.Model,
                        DoorX = floorPlan.DoorX,
                        DoorY = floorPlan.DoorY,
                        DoorRotation = floorPlan.DoorRotation,
                        Enabled = true,
                        Custom = true,
                    };

                    dbCtx.RoomModels.Add(model);
                    await dbCtx.SaveChangesAsync(ct).ConfigureAwait(false);

                    room.RoomModelEntityId = model.Id;
                }

                var cause = MovementCause.New(
                    MovementCauses.ROOM_COPY,
                    target.BuilderId.Value,
                    roomId.Value
                );

                // What was lost is in the plan already; these notes would count it again.
                await custody
                    .CreateInRoomAsync(
                        dbCtx,
                        roomId,
                        target.OwnerId,
                        [
                            .. draft.Furni.Select(x => new FurniToPlace(
                                new FurniToMake(x.Definition.Id, null),
                                x.Position
                            )),
                        ],
                        ids => wiring.ExtraDataOf(ids, new RoomCopyNotes()),
                        cause,
                        ct
                    )
                    .ConfigureAwait(false);

                await new RoomCopyUnits(breeds, movements, botConfig.Value, petConfig.Value)
                    .CreateAsync(
                        dbCtx,
                        draft,
                        target.OwnerId,
                        roomId,
                        cause.StartingAt(draft.Furni.Count),
                        time.GetUtcNow().UtcDateTime,
                        ct
                    )
                    .ConfigureAwait(false);

                return UnitOfWork.Commit(model?.Id);
            },
            ct
        );

    /// <summary>The hotel's model the copy's plan is, or null when it is a plan of its own.</summary>
    private async Task<string?> PublicModelAsync(RoomCopyDraft draft, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(draft.Model.Name))
            return null;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = dbCtx.ConfigureAwait(false);

        var model = await dbCtx
            .RoomModels.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Name == draft.Model.Name && x.Enabled && !x.Custom, ct)
            .ConfigureAwait(false);
        var floorPlan = draft.FloorPlan;

        return
            model is not null
            && model.DoorX == floorPlan.DoorX
            && model.DoorY == floorPlan.DoorY
            && model.DoorRotation == floorPlan.DoorRotation
            && RoomModelProvider.CleanModelString(model.Model)
                == RoomModelProvider.CleanModelString(floorPlan.Model)
            ? model.Name
            : null;
    }

    /// <summary>A model to make the room on until it has its own plan: the navigator makes rooms on the hotel's only.</summary>
    private async Task<string?> AnyPublicModelAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = dbCtx.ConfigureAwait(false);

        return await dbCtx
            .RoomModels.AsNoTracking()
            .Where(x => x.Enabled && !x.Custom)
            .OrderBy(x => x.Id)
            .Select(x => x.Name)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }
}
