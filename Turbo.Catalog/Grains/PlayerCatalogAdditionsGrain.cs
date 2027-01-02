using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Catalog;
using Turbo.Primitives.Catalog.Grains;
using Turbo.Primitives.Orleans;

namespace Turbo.Catalog.Grains;

/// <summary>
/// What a player has seen of the catalogue's new additions page, write-through: a row per player,
/// read on activation and saved as they open the page.
/// </summary>
internal sealed class PlayerCatalogAdditionsGrain : Grain, IPlayerCatalogAdditionsGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly ILogger<IPlayerCatalogAdditionsGrain> _logger;

    private readonly PlayerCatalogAdditionsLiveState _state;

    public PlayerCatalogAdditionsGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        ILogger<IPlayerCatalogAdditionsGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _logger = logger;

        _state = new() { PlayerId = this.GetPlayerId() };
    }

    public override async Task OnActivateAsync(CancellationToken ct)
    {
        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            var seen = await dbCtx
                .PlayerCatalogAdditions.AsNoTracking()
                .Where(x => x.PlayerEntityId == _state.PlayerId.Value)
                .Select(x => x.OfferIds)
                .FirstOrDefaultAsync(ct);

            _state.SeenOfferIds = Parse(seen);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to hydrate the catalogue additions seen by player {PlayerId}",
                _state.PlayerId
            );

            throw;
        }
    }

    public Task<bool> HasUnseenAsync(ImmutableArray<int> offerIds, CancellationToken ct) =>
        Task.FromResult(offerIds.Any(x => !_state.SeenOfferIds.Contains(x)));

    public async Task MarkSeenAsync(ImmutableArray<int> offerIds, CancellationToken ct)
    {
        if (_state.SeenOfferIds.SetEquals(offerIds))
            return;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var row = await dbCtx.PlayerCatalogAdditions.FirstOrDefaultAsync(
            x => x.PlayerEntityId == _state.PlayerId.Value,
            ct
        );

        if (row is null)
            dbCtx.PlayerCatalogAdditions.Add(
                new()
                {
                    PlayerEntityId = _state.PlayerId.Value,
                    OfferIds = Format(offerIds),
                    PlayerEntity = null!,
                }
            );
        else
            row.OfferIds = Format(offerIds);

        await dbCtx.SaveChangesAsync(ct);

        _state.SeenOfferIds = [.. offerIds];
    }

    private static string Format(ImmutableArray<int> offerIds) => string.Join(',', offerIds);

    private static HashSet<int> Parse(string? offerIds) =>
        [
            .. (offerIds ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => int.Parse(x, CultureInfo.InvariantCulture)),
        ];
}
