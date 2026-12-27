using Microsoft.EntityFrameworkCore;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Players;
using Turbo.Database.Movements;
using Turbo.Players.Grains;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Notifications;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Tests.Support;

/// <summary>
/// A player's real wallet grain over a test database, which the fake grain factory hands out: a
/// purchase made through it opens, closes and refunds real charges. The hotel's currencies are
/// credits and diamonds: the database's own rows, or new ones where it has none.
/// </summary>
public sealed class TestWallet
{
    private const int DIAMONDS = 5;

    public static readonly CurrencyKind Diamonds = CurrencyKind.ActivityPoints(DIAMONDS);

    private readonly IDbContextFactory<TurboDbContext> _db;
    private readonly int _playerId;
    private readonly int _creditsRow;
    private readonly int _diamondsRow;

    private TestWallet(
        IDbContextFactory<TurboDbContext> db,
        int playerId,
        int creditsRow,
        int diamondsRow
    ) => (_db, _playerId, _creditsRow, _diamondsRow) = (db, playerId, creditsRow, diamondsRow);

    /// <summary>The player's row must exist, without balances.</summary>
    public static async Task<TestWallet> CreateAsync(
        Fakes fakes,
        IDbContextFactory<TurboDbContext> db,
        int playerId,
        int credits,
        int diamonds,
        CancellationToken ct,
        IAssetMovementRecorder? recorder = null
    )
    {
        var creditsRow = Seed(db, playerId, "credits", CurrencyType.Credits, null, credits);
        var diamondsRow = Seed(
            db,
            playerId,
            "diamonds",
            CurrencyType.ActivityPoints,
            DIAMONDS,
            diamonds
        );

        fakes.Handlers[nameof(ICurrencyTypeProvider.TryGetCurrencyTypeId)] = call =>
        {
            var kind = (CurrencyKind)call.Args[0]!;
            call.Args[1] = kind == CurrencyKind.Credits ? creditsRow : diamondsRow;

            return kind == CurrencyKind.Credits || kind == Diamonds;
        };
        fakes.Handlers[nameof(ICurrencyTypeProvider.GetEnabledCurrencyNames)] = _ =>
            (IReadOnlyCollection<string>)["credits", "diamonds"];
        fakes.Handlers[nameof(ICurrencyTypeProvider.TryGetCurrencyKindByName)] = call =>
        {
            call.Args[1] = (string)call.Args[0]! == "credits" ? CurrencyKind.Credits : Diamonds;

            return true;
        };
        fakes.Handlers[nameof(ICurrencyTypeProvider.GetCurrencyType)] = call =>
            (int)call.Args[0]! == creditsRow
                ? new CurrencyTypeSnapshot
                {
                    Id = creditsRow,
                    Name = "credits",
                    CurrencyType = CurrencyType.Credits,
                    Enabled = true,
                }
                : new CurrencyTypeSnapshot
                {
                    Id = diamondsRow,
                    Name = "diamonds",
                    CurrencyType = CurrencyType.ActivityPoints,
                    ActivityPointType = DIAMONDS,
                    Enabled = true,
                };

        var grain = GrainHarness.Create<PlayerWalletGrain>(fakes, db, playerId);
        GrainHarness.Replace(grain, fakes.Create<ICurrencyTypeProvider>());
        GrainHarness.Replace(grain, fakes.Create<IPlayerNoticeService>());

        if (recorder is not null)
            GrainHarness.Replace(grain, recorder);

        await ((Grain)grain).OnActivateAsync(ct);
        fakes.Instances[(typeof(IPlayerWalletGrain), (long)playerId)] = grain;

        return new(db, playerId, creditsRow, diamondsRow);
    }

    public int Credits => Amount(_creditsRow);

    public int DiamondCount => Amount(_diamondsRow);

    /// <summary>The purchases that are paid for and not finished.</summary>
    public List<OpenChargeEntity> OpenCharges()
    {
        using var db = _db.CreateDbContext();

        return [.. db.OpenCharges.AsNoTracking().OrderBy(x => x.OperationId)];
    }

    private int Amount(int currency)
    {
        using var db = _db.CreateDbContext();

        return db
            .PlayerCurrencies.Where(x =>
                x.PlayerEntityId == _playerId && x.CurrencyTypeEntityId == currency
            )
            .Select(x => x.Amount)
            .Single();
    }

    private static int Seed(
        IDbContextFactory<TurboDbContext> db,
        int playerId,
        string name,
        CurrencyType type,
        int? activityPointType,
        int amount
    )
    {
        using var ctx = db.CreateDbContext();
        var row = ctx
            .CurrencyTypes.Where(x =>
                x.CurrencyType == type && x.ActivityPointType == activityPointType
            )
            .Select(x => x.Id)
            .SingleOrDefault();

        if (row == 0)
        {
            row = 901 + (activityPointType ?? 0);
            ctx.CurrencyTypes.Add(
                new CurrencyTypeEntity
                {
                    Id = row,
                    Name = name,
                    CurrencyType = type,
                    ActivityPointType = activityPointType,
                    Enabled = true,
                }
            );
        }

        ctx.PlayerCurrencies.Add(
            new PlayerCurrencyEntity
            {
                Id = playerId * 1000 + row,
                PlayerEntityId = playerId,
                CurrencyTypeEntityId = row,
                Amount = amount,
            }
        );
        ctx.SaveChanges();

        return row;
    }
}
