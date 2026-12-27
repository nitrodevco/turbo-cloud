using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Database.Context;
using Turbo.Database.Entities.Bots;
using Turbo.Database.Entities.Pets;
using Turbo.Database.Extensions;
using Turbo.Inventory.Configuration;
using Turbo.Inventory.Grains.Modules;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Texts;

namespace Turbo.Inventory.Grains;

internal sealed partial class InventoryGrain
{
    /// <summary>
    /// Hands a bought offer's furni, pets and bots to the sections they belong to: all of them or
    /// none, in one transaction, which also closes the charge that paid for them. Everything that
    /// can refuse the purchase (a missing definition, a bad pet name) is checked before it. What
    /// is not inventory (effects, badges, memberships) is the catalog's to give. Returns the furni
    /// created.
    /// </summary>
    public async Task<ImmutableArray<FurnitureItemSnapshot>> GrantCatalogOfferAsync(
        CatalogOfferSnapshot offer,
        string extraParam,
        int quantity,
        MovementCause cause,
        CancellationToken ct
    )
    {
        quantity = Math.Max(1, quantity);

        var furniture = new List<(FurnitureDefinitionSnapshot, string?)>();
        var teleportPairs = new List<FurnitureDefinitionSnapshot>();
        var pets = new List<PetProductGrant>();
        var bots = new List<BotProductGrant>();

        foreach (var product in offer.Products)
        {
            switch (product.ProductType)
            {
                case ProductType.Floor:
                case ProductType.Wall:
                {
                    var definition = FurniModule.GetDefinitionOrThrow(product.FurniDefinitionId);

                    // As in Habbo, one teleporter bought is a pair, linked to each other.
                    if (TeleportFurniture.IsLinkedPair(definition.LogicName, definition.Name))
                    {
                        for (var i = 0; i < quantity; i++)
                            teleportPairs.Add(definition);

                        break;
                    }

                    var extraDataJson = await BuildCatalogExtraDataAsync(
                        definition,
                        product,
                        extraParam,
                        engraverName: null,
                        ct
                    );

                    for (var i = 0; i < quantity; i++)
                        furniture.Add((definition, extraDataJson));

                    break;
                }
                case ProductType.Pet:
                    pets.Add(PetModule.ValidateProduct(offer, product, extraParam));
                    break;
                case ProductType.Robot:
                    bots.Add(BotModule.ValidateProduct(offer, product));
                    break;
            }
        }

        var made = await _dbContextFactory.InTransactionAsync(
            async dbCtx =>
            {
                // One operation: the pets, then the bots, then the furni, each numbered after the last.
                var petRows = await PetModule.InsertBoughtAsync(dbCtx, pets, cause, ct);

                if (petRows is null)
                    return UnitOfWork.Rollback<BoughtGoods?>(null);

                var botRows = await BotModule.InsertBoughtAsync(
                    dbCtx,
                    bots,
                    cause.StartingAt(cause.FirstSeq + pets.Count),
                    ct
                );

                if (botRows is null)
                    return UnitOfWork.Rollback<BoughtGoods?>(null);

                var furni = await FurniModule.InsertBoughtAsync(
                    dbCtx,
                    furniture,
                    teleportPairs,
                    cause.StartingAt(cause.FirstSeq + pets.Count + bots.Count),
                    ct
                );

                dbCtx.HandOverPaid(cause);

                return UnitOfWork.Commit<BoughtGoods?>(new(petRows, botRows, furni));
            },
            ct
        );

        // The inventory module that was full has said so.
        if (made is null)
            throw new TurboException(TurboErrorCodeEnum.CatalogProductNotFound);

        foreach (var pet in made.Pets)
            await PetModule.ListBoughtAsync(pet, ct);

        foreach (var bot in made.Bots)
            await BotModule.ListCreatedAsync(bot, ct);

        return made.Furni.Rows.Count == 0
            ? []
            : await FurniModule.ListGrantedAsync(made.Furni.Rows, made.Furni.Definitions, ct);
    }

    /// <summary>The committed rows of a bought offer, still to be listed.</summary>
    private sealed record BoughtGoods(
        IReadOnlyList<PetEntity> Pets,
        IReadOnlyList<BotEntity> Bots,
        BoughtFurni Furni
    );

    /// <summary>
    /// The extra data a bought piece of furni starts with, or null for none.
    /// Guild furni is bought for a group: the item carries the group id and looks the badge and
    /// the colours up from it when it attaches, so nothing stale is written here. The purchase
    /// grain has already checked the buyer is in it.
    /// A trophy is engraved as it is bought: who bought it (<paramref name="engraverName"/>, or
    /// its owner when that is null), today and the text typed on the trophy page, which the
    /// purchase grain has already checked and filtered.
    /// A badge display shows the badge the buyer chose, which the purchase grain has checked
    /// they own. A paper, poster or song disc is what its product names, never what the client
    /// sent. A post-it pad holds its sheets: the product's quantity when the offer sells a pad of
    /// more than one, else the hotel's pad size (<see cref="InventoryConfig.PostItPadSheets"/>).
    /// </summary>
    private async Task<string?> BuildCatalogExtraDataAsync(
        FurnitureDefinitionSnapshot definition,
        CatalogProductSnapshot product,
        string extraParam,
        string? engraverName,
        CancellationToken ct
    ) =>
        GuildFurnitureLogicNames.IsGuildFurniture(definition.LogicName)
            ? BuildGuildFurnitureExtraData(extraParam)
        : TrophyData.IsTrophy(definition.LogicName)
            ? BuildTrophyExtraData(engraverName ?? await GetOwnerNameAsync(ct), extraParam)
        : BadgeDisplayData.IsBadgeDisplay(definition.LogicName)
            ? BadgeDisplayData.ExtraData(
                extraParam.Trim(),
                await GetOwnerNameAsync(ct),
                ClientDates.Format(DateTime.UtcNow)
            )
        : ProductStuffData.IsNamedByProduct(definition.FurniCategory)
            ? ProductStuffData.ExtraData(product.ExtraParam ?? string.Empty)
        : PostItPads.IsPad(definition)
            ? PostItPads.ExtraData(
                product.Quantity > 1
                    ? product.Quantity
                    : Math.Max(1, _inventoryConfig.PostItPadSheets)
            )
        : null;

    /// <summary>The extra data a newly bought trophy carries: its engraving, as a legacy state.</summary>
    private static string BuildTrophyExtraData(string engraver, string inscription)
    {
        var date = DateTime.UtcNow.ToString(TrophyData.DATE_FORMAT, CultureInfo.InvariantCulture);

        return JsonSerializer.Serialize(
            new Dictionary<string, object>
            {
                [ExtraDataSectionType.STUFF] = new
                {
                    Data = TrophyData.Compose(engraver, date, inscription),
                },
            }
        );
    }

    /// <summary>
    /// The extra data a newly bought piece of guild furni carries: the state it starts in and
    /// the group it belongs to. The badge and the two colours are left empty on purpose — the
    /// item looks them up from the group when it attaches, so nothing written here can go stale
    /// when the group is edited.
    /// </summary>
    private static string BuildGuildFurnitureExtraData(string extraParam)
    {
        var guildId =
            int.TryParse(
                extraParam,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var parsed
            )
            && parsed > 0
                ? parsed
                : 0;

        return JsonSerializer.Serialize(
            new Dictionary<string, object>
            {
                [ExtraDataSectionType.STUFF] = new
                {
                    Data = GuildFurnitureData.Compose("0", guildId),
                },
            }
        );
    }
}
