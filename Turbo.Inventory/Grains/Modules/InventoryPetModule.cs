using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Pets;
using Turbo.Database.Extensions;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Messages.Outgoing.Inventory.Pets;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Movements.Enums;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Pets;
using Turbo.Primitives.Pets.Enums;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms;

namespace Turbo.Inventory.Grains.Modules;

/// <summary>
/// The pets a player keeps in the inventory. The hand-over flow is
/// <see cref="InventoryUnitModule{TEntity, TSnapshot}"/>; a pet brings its stats and figure
/// back from a room, and is sold as a product the buyer names.
/// </summary>
internal sealed class InventoryPetModule(
    InventoryGrain inventoryGrain,
    InventoryLiveState liveState,
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IPetBreedProvider petBreedProvider,
    ILogger logger
)
    : InventoryUnitModule<PetEntity, PetSnapshot>(
        inventoryGrain,
        liveState.Pets,
        dbCtxFactory,
        logger
    )
{
    private readonly IPetBreedProvider _petBreedProvider = petBreedProvider;

    protected override string Kind => "pet";

    protected override AssetKind AssetKind => AssetKind.Pet;

    protected override int DefinitionOf(PetEntity entity) => entity.TypeId;

    protected override int DefinitionOf(PetSnapshot snapshot) => snapshot.TypeId;

    protected override RoomId? RoomOf(PetSnapshot snapshot) => snapshot.RoomId;

    protected override UnseenItemCategory UnseenCategory => UnseenItemCategory.Pet;

    protected override int MaxOwned => Config.MaxPets;

    protected override DbSet<PetEntity> Table(TurboDbContext dbCtx) => dbCtx.Pets;

    protected override PetSnapshot ToSnapshot(PetEntity entity, string ownerName) =>
        entity.ToSnapshot(ownerName);

    protected override PetSnapshot WithRoom(PetSnapshot snapshot, RoomId? roomId) =>
        snapshot with
        {
            RoomId = roomId,
        };

    protected override Task<int> WriteReturnedAsync(
        IQueryable<PetEntity> row,
        PetSnapshot snapshot,
        CancellationToken ct
    ) =>
        row.ExecuteUpdateAsync(
            up =>
                up.SetProperty(p => p.RoomEntityId, (int?)null)
                    .SetProperty(p => p.Name, snapshot.Name)
                    .SetProperty(p => p.Level, snapshot.Level)
                    .SetProperty(p => p.Experience, snapshot.Experience)
                    .SetProperty(p => p.Energy, snapshot.Energy)
                    .SetProperty(p => p.Nutrition, snapshot.Nutrition)
                    .SetProperty(p => p.Respect, snapshot.Respect)
                    .SetProperty(p => p.HasSaddle, snapshot.HasSaddle)
                    .SetProperty(p => p.SaddleDefinitionId, snapshot.SaddleDefinitionId)
                    .SetProperty(p => p.AnyoneCanRide, snapshot.AnyoneCanRide)
                    .SetProperty(p => p.HasBreedingPermission, snapshot.HasBreedingPermission)
                    .SetProperty(p => p.HasBred, snapshot.HasBred)
                    .SetProperty(p => p.PaletteId, snapshot.Figure.PaletteId)
                    .SetProperty(p => p.Color, snapshot.Figure.Color)
                    .SetProperty(
                        p => p.CustomParts,
                        PetFigure.SerializeCustomParts(snapshot.Figure.CustomParts)
                    )
                    .SetProperty(p => p.WateredAt, snapshot.WateredAtUtc)
                    .SetProperty(p => p.HarvestedAt, snapshot.HarvestedAtUtc)
                    // A pet does not decay in the inventory; its clock starts again when placed.
                    .SetProperty(p => p.EnergyDecayDueAt, (DateTime?)null)
                    .SetProperty(p => p.NutritionDecayDueAt, (DateTime?)null),
            ct
        );

    protected override Task OnAddedAsync(
        PetSnapshot snapshot,
        bool openInventory,
        CancellationToken ct
    ) =>
        GrainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new PetAddedToInventoryEventMessageComposer
            {
                Pet = snapshot,
                OpenInventory = openInventory,
            },
            ct
        );

    protected override Task OnRemovedAsync(int id, CancellationToken ct) =>
        GrainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new PetRemovedFromInventoryEventMessageComposer { PetId = id },
            ct
        );

    public Task<PetSnapshot?> CreateAsync(
        string name,
        int typeId,
        int paletteId,
        int breedId,
        string color,
        int rarityLevel,
        ImmutableArray<int> customParts,
        MovementCause cause,
        CancellationToken ct
    ) =>
        CreateAsync(
            NewRow(name, typeId, paletteId, breedId, color, rarityLevel, customParts),
            cause,
            ct
        );

    private PetEntity NewRow(
        string name,
        int typeId,
        int paletteId,
        int breedId,
        string color,
        int rarityLevel,
        ImmutableArray<int> customParts
    ) =>
        new()
        {
            PlayerEntityId = PlayerId.Value,
            Name = name,
            TypeId = typeId,
            PaletteId = paletteId,
            BreedId = breedId,
            Color = color,
            RarityLevel = rarityLevel,
            CustomParts = customParts.IsDefaultOrEmpty
                ? null
                : PetFigure.SerializeCustomParts(customParts),
            Energy = Config.PetStartEnergy,
            Nutrition = Config.PetStartNutrition,
            WateredAt = DateTime.UtcNow,
        };

    /// <summary>
    /// Checks a pet product before anything is created. The product names its type through its
    /// class name (<c>pet&lt;typeId&gt;</c>) or a numeric extra param; the purchase's extra param
    /// carries the name, palette and colour the buyer chose.
    /// </summary>
    public PetProductGrant ValidateProduct(
        CatalogOfferSnapshot offer,
        CatalogProductSnapshot product,
        string extraParam
    )
    {
        if (
            !PetProductCodes.TryGetTypeId(product.ClassName, out var typeId)
            && !int.TryParse(
                product.ExtraParam,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out typeId
            )
        )
        {
            _logger.LogError(
                "Pet product {ProductId} of offer {OfferId} names no pet type; cannot grant it to player {PlayerId}",
                product.Id,
                offer.Id,
                PlayerId
            );

            throw new TurboException(TurboErrorCodeEnum.CatalogProductNotFound);
        }

        if (!PetPurchaseData.TryParse(extraParam, out var purchase))
        {
            _logger.LogWarning(
                "Player {PlayerId} bought pet offer {OfferId} with an unreadable extra param; refusing",
                PlayerId,
                offer.Id
            );

            throw new TurboException(TurboErrorCodeEnum.CatalogProductNotFound);
        }

        var palette = _petBreedProvider.TryGetPalette(typeId, purchase.PaletteId);

        if (palette is null || !palette.Sellable)
        {
            _logger.LogWarning(
                "Player {PlayerId} bought pet type {TypeId} palette {PaletteId}, which is not sellable; refusing",
                PlayerId,
                typeId,
                purchase.PaletteId
            );

            throw new TurboException(TurboErrorCodeEnum.CatalogProductNotFound);
        }

        var (nameStatus, _) = ApproveName(purchase.Name);

        if (nameStatus != PetNameValidationType.Ok)
        {
            _logger.LogWarning(
                "Player {PlayerId} bought pet offer {OfferId} with a rejected name ({Status}); refusing",
                PlayerId,
                offer.Id,
                nameStatus
            );

            throw new TurboException(TurboErrorCodeEnum.CatalogProductNotFound);
        }

        return new PetProductGrant(
            purchase.Name,
            typeId,
            purchase.PaletteId,
            palette.BreedId,
            purchase.Color,
            palette.RarityLevel
        );
    }

    /// <summary>
    /// The rows of an offer's pets, in the caller's unit of work; null when they do not all fit.
    /// Once committed, <see cref="ListBoughtAsync"/> lists each.
    /// </summary>
    public Task<IReadOnlyList<PetEntity>?> InsertBoughtAsync(
        TurboDbContext dbCtx,
        IReadOnlyList<PetProductGrant> pets,
        MovementCause cause,
        CancellationToken ct
    ) => InsertAllAsync(dbCtx, [.. pets.Select(NewRow)], cause, ct);

    private PetEntity NewRow(PetProductGrant grant) =>
        NewRow(
            grant.Name,
            grant.TypeId,
            grant.PaletteId,
            grant.BreedId,
            grant.Color,
            grant.RarityLevel,
            []
        );

    /// <summary>
    /// Lists a bought pet and sends the "you bought a pet" notification. A pet is never wrapped as
    /// a gift, so the buyer is always the one it was bought for.
    /// </summary>
    public async Task ListBoughtAsync(PetEntity row, CancellationToken ct)
    {
        var pet = await ListCreatedAsync(row, ct);

        try
        {
            await GrainFactory.SendComposerToPlayerAsync(
                PlayerId,
                new PetReceivedMessageComposer { BoughtAsGift = false, Pet = pet },
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to tell player {PlayerId} they bought pet {PetId}",
                PlayerId,
                pet.Id
            );
        }
    }

    /// <summary>
    /// The player's pets standing in rooms, as their rows say: a room writes a pet's row on its
    /// next hand-over, so a level gained moments ago may not be in it yet.
    /// </summary>
    public async Task<ImmutableArray<PetSnapshot>> GetPlacedAsync(CancellationToken ct)
    {
        var ownerName = await GetOwnerNameAsync(ct);

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entities = await dbCtx
            .Pets.AsNoTracking()
            .Where(x => x.PlayerEntityId == PlayerId.Value && x.RoomEntityId != null)
            .OrderBy(x => x.Id)
            .ToListAsync(ct);

        return [.. entities.Select(x => x.ToSnapshot(ownerName))];
    }

    /// <summary>
    /// Renames a pet in the inventory under the rules a bought pet's name is held to. The row is
    /// written before the list; the client asks for its pets again once it is told.
    /// </summary>
    public async Task<bool> RenameAsync(int petId, string name, CancellationToken ct)
    {
        var (status, _) = ApproveName(name);

        if (status != PetNameValidationType.Ok)
            return false;

        await EnsureReadyAsync(ct);

        if (!_section.ById.TryGetValue(petId, out var pet))
            return false;

        var approved = name.Trim();

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var updated = await dbCtx
            .Pets.Where(x =>
                x.Id == petId && x.PlayerEntityId == PlayerId.Value && x.RoomEntityId == null
            )
            .ExecuteUpdateAsync(up => up.SetProperty(x => x.Name, approved), ct);

        if (updated == 0)
        {
            _logger.LogWarning(
                "Pet {PetId} of player {PlayerId} is listed in the inventory but its row is elsewhere; reloading",
                petId,
                PlayerId
            );

            _section.IsReady = false;

            return false;
        }

        _section.ById[petId] = pet with { Name = approved };

        return true;
    }

    /// <summary>
    /// Sends a pet in the inventory to retirement and tells the player the outcome: the price
    /// is charged first, the pet then deleted for good, and the price given back when the delete
    /// fails. A pet standing in a room is not retired; the client offers it for none.
    /// </summary>
    public async Task<bool> RetireAsync(int petId, CancellationToken ct)
    {
        var retired = await TryRetireAsync(petId, ct);

        await GrainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new PetRetirementResultMessageComposer { PetId = petId, Success = retired },
            ct
        );

        return retired;
    }

    private async Task<bool> TryRetireAsync(int petId, CancellationToken ct)
    {
        await EnsureReadyAsync(ct);

        if (!_section.ById.TryGetValue(petId, out var pet))
            return false;

        var price = Config.PetRetirementCreditsPrice;
        List<WalletDebitRequest> cost =
            price > 0
                ? [new WalletDebitRequest { CurrencyKind = CurrencyKind.Credits, Amount = price }]
                : [];
        var cause = MovementCause.New(MovementCauses.PET_RETIRE, PlayerId.Value, petId);

        var purchase = await GrainFactory.BuyAsync(
            PlayerId,
            cost,
            cause,
            async retirement =>
            {
                try
                {
                    return await DeleteAsync(petId, retirement, ct) ? pet : null;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Failed to delete pet {PetId} of player {PlayerId} for retirement",
                        petId,
                        PlayerId
                    );

                    return null;
                }
            },
            _logger,
            ct
        );

        return purchase.IsBought;
    }

    /// <summary>
    /// Judges a name a pet would be bought under, by the rules <see cref="ValidateProduct"/>
    /// holds the purchase to. The info is the limit a too long or too short name broke, which the
    /// client puts in its message; empty otherwise.
    /// </summary>
    public (PetNameValidationType Result, string Info) ApproveName(string name)
    {
        var config = Config;
        var result = PetNames.Validate(
            name,
            config.PetNameMinLength,
            config.PetNameMaxLength,
            WordFilter
        );

        var info = result switch
        {
            PetNameValidationType.TooLong => config.PetNameMaxLength.ToString(
                CultureInfo.InvariantCulture
            ),
            PetNameValidationType.TooShort => config.PetNameMinLength.ToString(
                CultureInfo.InvariantCulture
            ),
            _ => string.Empty,
        };

        return (result, info);
    }
}
