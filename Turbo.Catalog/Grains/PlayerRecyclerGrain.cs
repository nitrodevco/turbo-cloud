using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Catalog.Configuration;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Grains;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Catalog.Grains;

/// <summary>
/// A player's recycler. A recycle is three steps in three grains - the cost from the wallet, the
/// furni used up in the inventory, the prize made there, wrapped in the box the player opens in a
/// room (<see cref="RecyclerConfig.PrizeBox"/>) - so each failure undoes the steps before it: the
/// cost is refunded, the furni are given back. The cool down is kept in memory only; a
/// player whose grain was collected waits no longer than the idle time that collected it.
/// </summary>
internal sealed class PlayerRecyclerGrain : Grain, IPlayerRecyclerGrain
{
    /// <summary>Activity point type 0: duckets (the client's <c>hasEnoughDuckets</c>).</summary>
    private static readonly CurrencyKind Duckets = CurrencyKind.ActivityPoints(0);

    private readonly RecyclerConfig _config;
    private readonly IGrainFactory _grainFactory;
    private readonly IFurnitureDefinitionProvider _definitions;
    private readonly TimeProvider _time;
    private readonly ILogger<IPlayerRecyclerGrain> _logger;

    private readonly PlayerRecyclerLiveState _state;

    /// <summary>A number from 0 up to, not including, its argument.</summary>
    private readonly Func<int, int> _roll = Random.Shared.Next;

    public PlayerRecyclerGrain(
        IOptions<CatalogConfig> config,
        IGrainFactory grainFactory,
        IFurnitureDefinitionProvider definitions,
        TimeProvider time,
        ILogger<IPlayerRecyclerGrain> logger
    )
    {
        _config = config.Value.Recycler;
        _grainFactory = grainFactory;
        _definitions = definitions;
        _time = time;
        _logger = logger;

        _state = new() { PlayerId = this.GetPlayerId() };
    }

    public Task<RecyclerStatusSnapshot> GetStatusAsync(CancellationToken ct) =>
        Task.FromResult(Status());

    public Task<ImmutableArray<RecyclerPrizeLevelSnapshot>> GetPrizesAsync(CancellationToken ct) =>
        Task.FromResult(PrizeLevels());

    public async Task<RecyclerResultSnapshot> RecycleAsync(
        ImmutableArray<RoomObjectId> itemIds,
        CancellationToken ct
    )
    {
        var levels = PrizeLevels();

        if (Status().Status != RecyclerStatusType.Open)
            return RecyclerResultSnapshot.Failed;

        var ids = itemIds.Distinct().ToImmutableArray();

        if (ids.Length != itemIds.Length || ids.Length != _config.NumberOfSlots)
            return RecyclerResultSnapshot.Failed;

        var inventory = _grainFactory.GetInventoryGrain(_state.PlayerId);
        var held = await inventory.GetItemSnapshotsAsync(ids, ct);

        // The client offers only what the inventory marks recyclable, and never a rented furni.
        if (held.Length != ids.Length || held.Any(x => !x.Definition.IsRecyclable || x.IsRented))
            return RecyclerResultSnapshot.Failed;

        var prize = Pick(levels);
        var cause = MovementCause.New(MovementCauses.RECYCLER, _state.PlayerId.Value);
        List<WalletDebitRequest> cost =
            _config.DucketCost > 0
                ? [new() { CurrencyKind = Duckets, Amount = _config.DucketCost }]
                : [];

        if (cost.Count > 0)
        {
            var debit = await _grainFactory
                .GetPlayerWalletGrain(_state.PlayerId)
                .TryDebitAsync(cost, cause, ct);

            if (!debit.Succeeded)
                return RecyclerResultSnapshot.Failed;
        }

        // All or none: furni gone since they were read leave the rest in the inventory.
        var used = await inventory.ConsumeAllFurnitureAsync(ids, cause.StartingAt(cost.Count), ct);

        if (used.IsEmpty)
        {
            await RefundAsync(cost, cause, "a recycle whose furni went missing");

            return RecyclerResultSnapshot.Failed;
        }

        FurnitureItemSnapshot? given = null;
        var prizeCause = cause.StartingAt(cost.Count + used.Length);

        try
        {
            given = PrizeBox() is { } box
                ? await inventory.ReceiveEcotronBoxAsync(
                    box.Id,
                    prize.DefinitionId,
                    _time.GetUtcNow().UtcDateTime,
                    prizeCause,
                    ct
                )
                : await inventory.GrantFurnitureAsync(prize.DefinitionId, null, prizeCause, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Recycler: prize {Prize} could not be given to player {PlayerId}; giving the furni back",
                prize.ProductCode,
                _state.PlayerId
            );
        }

        if (given is null)
        {
            await GiveBackAsync(used, cause);
            await RefundAsync(cost, cause, "a recycle whose prize could not be given");

            return RecyclerResultSnapshot.Failed;
        }

        _state.NextAllowedAt = _time.GetUtcNow() + TimeSpan.FromSeconds(_config.CooldownSeconds);

        _logger.LogInformation(
            "Player {PlayerId} recycled {Count} furni for {Prize}",
            _state.PlayerId,
            used.Length,
            prize.ProductCode
        );

        return new() { Status = RecyclerFinishedType.Recycled, PrizeId = given.ItemId.Value };
    }

    private RecyclerStatusSnapshot Status()
    {
        if (!_config.Enabled || _config.NumberOfSlots <= 0 || PrizeLevels().IsEmpty)
            return new() { Status = RecyclerStatusType.Closed, TimeoutSeconds = 0 };

        var wait = _state.NextAllowedAt - _time.GetUtcNow();

        return wait > TimeSpan.Zero
            ? new()
            {
                Status = RecyclerStatusType.Timeout,
                TimeoutSeconds = (int)Math.Ceiling(wait.TotalSeconds),
            }
            : new() { Status = RecyclerStatusType.Open, TimeoutSeconds = 0 };
    }

    /// <summary>The configured levels, lowest first, each with the prizes this hotel has furni for.</summary>
    private ImmutableArray<RecyclerPrizeLevelSnapshot> PrizeLevels() =>
        [
            .. _config
                .EffectivePrizeLevels()
                .OrderBy(x => x.Level)
                .Select(level => new RecyclerPrizeLevelSnapshot
                {
                    Level = level.Level,
                    Odds = Math.Max(1, level.Odds),
                    Prizes =
                    [
                        .. level
                            .Furni.Select(_definitions.TryGetDefinitionByName)
                            .OfType<FurnitureDefinitionSnapshot>()
                            .Select(x => new RecyclerPrizeSnapshot
                            {
                                ProductCode = x.Name,
                                ProductType = x.ProductType,
                                SpriteId = x.SpriteId,
                                DefinitionId = x.Id,
                            }),
                    ],
                })
                .Where(x => !x.Prizes.IsEmpty),
        ];

    /// <summary>The furni a prize is wrapped in, when the hotel names one it has.</summary>
    private FurnitureDefinitionSnapshot? PrizeBox() =>
        string.IsNullOrWhiteSpace(_config.PrizeBox)
            ? null
            : _definitions.TryGetDefinitionByName(_config.PrizeBox);

    /// <summary>
    /// The highest level whose one-in-odds roll comes up, else the lowest level; then one of its
    /// prizes, each as likely as the next.
    /// </summary>
    private RecyclerPrizeSnapshot Pick(ImmutableArray<RecyclerPrizeLevelSnapshot> levels)
    {
        var level = levels[0];

        for (var i = levels.Length - 1; i > 0; i--)
        {
            if (_roll(levels[i].Odds) != 0)
                continue;

            level = levels[i];

            break;
        }

        return level.Prizes[_roll(level.Prizes.Length)];
    }

    private async Task GiveBackAsync(
        ImmutableArray<FurnitureItemSnapshot> used,
        MovementCause cause
    )
    {
        var inventory = _grainFactory.GetInventoryGrain(_state.PlayerId);
        var giveBack = cause.ForRefund();

        for (var i = 0; i < used.Length; i++)
        {
            try
            {
                // Not the caller's token: giving back what was taken must not be abandoned.
                await inventory.GrantFurnitureAsync(
                    used[i].Definition.Id,
                    used[i].ExtraData,
                    giveBack.StartingAt(i),
                    CancellationToken.None
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Recycler: furni {ItemId} ({Furni}) could not be given back to player {PlayerId}",
                    used[i].ItemId,
                    used[i].Definition.Name,
                    _state.PlayerId
                );
            }
        }
    }

    private Task RefundAsync(List<WalletDebitRequest> cost, MovementCause cause, string what) =>
        cost.Count == 0
            ? Task.CompletedTask
            : _grainFactory.RefundAsync(_state.PlayerId, cost, cause, _logger, what);
}
