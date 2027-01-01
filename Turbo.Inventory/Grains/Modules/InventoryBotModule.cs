using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Bots;
using Turbo.Database.Extensions;
using Turbo.Logging;
using Turbo.Primitives;
using Turbo.Primitives.Bots.Snapshots;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Messages.Outgoing.Inventory.Bots;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Movements.Enums;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Inventory.Grains.Modules;

/// <summary>
/// The bots a player keeps in the inventory. The hand-over flow is
/// <see cref="InventoryUnitModule{TEntity, TSnapshot}"/>; a bot brings back the settings its
/// owner gave it in a room.
/// </summary>
internal sealed class InventoryBotModule(
    InventoryGrain inventoryGrain,
    InventoryLiveState liveState,
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    ILogger logger
)
    : InventoryUnitModule<BotEntity, BotSnapshot>(
        inventoryGrain,
        liveState.Bots,
        dbCtxFactory,
        logger
    )
{
    protected override string Kind => "bot";

    protected override AssetKind AssetKind => AssetKind.Bot;

    protected override RoomId? RoomOf(BotSnapshot snapshot) => snapshot.RoomId;

    protected override UnseenItemCategory UnseenCategory => UnseenItemCategory.Bot;

    protected override int MaxOwned => Config.MaxBots;

    protected override DbSet<BotEntity> Table(TurboDbContext dbCtx) => dbCtx.Bots;

    protected override BotSnapshot ToSnapshot(BotEntity entity, string ownerName) =>
        entity.ToSnapshot(ownerName);

    protected override BotSnapshot WithRoom(BotSnapshot snapshot, RoomId? roomId) =>
        snapshot with
        {
            RoomId = roomId,
        };

    protected override Task<int> WriteReturnedAsync(
        IQueryable<BotEntity> row,
        BotSnapshot snapshot,
        CancellationToken ct
    ) =>
        row.ExecuteUpdateAsync(
            up =>
                up.SetProperty(p => p.RoomEntityId, (int?)null)
                    .SetProperty(p => p.Name, snapshot.Name)
                    .SetProperty(p => p.Motto, snapshot.Motto)
                    .SetProperty(p => p.Figure, snapshot.Figure)
                    .SetProperty(p => p.Gender, snapshot.Gender)
                    .SetProperty(p => p.FreeRoam, snapshot.FreeRoam)
                    .SetProperty(p => p.ChatText, snapshot.ChatText)
                    .SetProperty(p => p.AutoChat, snapshot.AutoChat)
                    .SetProperty(p => p.ChatDelaySeconds, snapshot.ChatDelaySeconds)
                    .SetProperty(p => p.MixSentences, snapshot.MixSentences)
                    .SetProperty(p => p.DanceType, snapshot.DanceType),
            ct
        );

    protected override Task OnAddedAsync(
        BotSnapshot snapshot,
        bool openInventory,
        CancellationToken ct
    ) =>
        GrainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new BotAddedToInventoryEventMessageComposer
            {
                Bot = snapshot,
                OpenInventory = openInventory,
            },
            ct
        );

    protected override Task OnRemovedAsync(int id, CancellationToken ct) =>
        GrainFactory.SendComposerToPlayerAsync(
            PlayerId,
            new BotRemovedFromInventoryEventMessageComposer { BotId = id },
            ct
        );

    public Task<BotSnapshot?> CreateAsync(
        string name,
        string motto,
        string figure,
        AvatarGenderType gender,
        MovementCause cause,
        CancellationToken ct
    ) => CreateAsync(NewRow(name, motto, figure, gender), cause, ct);

    /// <summary>
    /// Checks a bot product before anything is created. Its extra param is the figure the
    /// catalog renders the bot's head from; its class name, when set, is the bot's name.
    /// </summary>
    public BotProductGrant ValidateProduct(
        CatalogOfferSnapshot offer,
        CatalogProductSnapshot product
    )
    {
        if (string.IsNullOrWhiteSpace(product.ExtraParam))
        {
            _logger.LogError(
                "Bot product {ProductId} of offer {OfferId} has no figure; cannot grant it to player {PlayerId}",
                product.Id,
                offer.Id,
                PlayerId
            );

            throw new TurboException(TurboErrorCodeEnum.CatalogProductNotFound);
        }

        var name = string.IsNullOrWhiteSpace(product.ClassName)
            ? Config.BotDefaultName
            : product.ClassName;

        return new BotProductGrant(name, product.ExtraParam);
    }

    /// <summary>
    /// The rows of an offer's bots, in the caller's unit of work; null when they do not all fit.
    /// Once committed, <see cref="InventoryUnitModule{TEntity, TSnapshot}.ListCreatedAsync"/>
    /// lists each.
    /// </summary>
    public Task<IReadOnlyList<BotEntity>?> InsertBoughtAsync(
        TurboDbContext dbCtx,
        IReadOnlyList<BotProductGrant> bots,
        MovementCause cause,
        CancellationToken ct
    ) =>
        InsertAllAsync(
            dbCtx,
            [
                .. bots.Select(x =>
                    NewRow(x.Name, Config.BotDefaultMotto, x.Figure, AvatarGenderType.Male)
                ),
            ],
            cause,
            ct
        );

    private BotEntity NewRow(string name, string motto, string figure, AvatarGenderType gender) =>
        new()
        {
            PlayerEntityId = PlayerId.Value,
            Name = name,
            Motto = motto,
            Figure = figure,
            Gender = gender,
            ChatDelaySeconds = Config.BotDefaultChatDelaySeconds,
        };
}
