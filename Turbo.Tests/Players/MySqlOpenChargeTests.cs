using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Orleans;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Players;
using Turbo.Furniture.Custody;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// The goods and the refund of one purchase meeting on a real server, where two transactions run
/// at once and a row lock decides (docs/purchases.md): one of them wins, whichever it is. Skipped
/// unless TURBO_TEST_MYSQL is set.
/// </summary>
public sealed class MySqlOpenChargeTests
{
    private const int PLAYER = 1;
    private const int CHAIR = 7;
    private const int PRICE = 30;

    private readonly Fakes _fakes = new();
    private readonly BeforeSaveOfACharge _meanwhile = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IPlayerWalletGrain Wallet =>
        _fakes.Create<IGrainFactory>().GetPlayerWalletGrain(PLAYER);

    [Fact]
    public async Task Goods_made_while_the_refund_is_under_way_win_and_nothing_goes_back()
    {
        await using var db = await SeededAsync();
        var wallet = await TestWallet.CreateAsync(_fakes, db, PLAYER, 100, 0, Ct);
        var paid = await ChargeAsync();
        _meanwhile.Next = () => MakeChairAsync(db, paid);

        var refund = await Wallet.RefundChargeAsync(paid, Ct);

        refund.Should().Be(ChargeRefundResult.NothingToRefund);
        (wallet.Credits, Chairs(db)).Should().Be((100 - PRICE, 1));
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_refund_made_while_the_goods_are_under_way_wins_and_nothing_is_made()
    {
        await using var db = await SeededAsync();
        var wallet = await TestWallet.CreateAsync(_fakes, db, PLAYER, 100, 0, Ct);
        var paid = await ChargeAsync();
        ChargeRefundResult? refund = null;
        _meanwhile.Next = async () => refund = await Wallet.RefundChargeAsync(paid, Ct);

        var make = () => MakeChairAsync(db, paid);

        await make.Should().ThrowAsync<DbUpdateException>();
        refund.Should().Be(ChargeRefundResult.Refunded);
        (wallet.Credits, Chairs(db)).Should().Be((100, 0));
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task Started_together_exactly_one_of_them_happens_every_time()
    {
        const int PURCHASES = 40;
        await using var db = await SeededAsync();
        var wallet = await TestWallet.CreateAsync(_fakes, db, PLAYER, 100, 0, Ct);
        var made = 0;

        for (var i = 0; i < PURCHASES; i++)
        {
            var before = wallet.Credits;
            var paid = await ChargeAsync();
            var refund = Task.Run(() => Wallet.RefundChargeAsync(paid, Ct), Ct);
            var goods = Task.Run(() => TryMakeChairAsync(db, paid), Ct);

            await Task.WhenAll(refund, goods);
            var refunded = await refund == ChargeRefundResult.Refunded;

            refunded.Should().NotBe(await goods, "purchase {0} ends with one or the other", i);
            wallet.Credits.Should().Be(refunded ? before : before - PRICE);
            wallet.OpenCharges().Should().BeEmpty();

            if (await goods)
                made++;

            // Enough for the next one, whoever won.
            if (!refunded)
                await Wallet.CreditAsync(CurrencyKind.Credits, PRICE, TestCustody.Cause(), Ct);
        }

        Chairs(db).Should().Be(made);
    }

    private async Task<MySqlDb> SeededAsync()
    {
        var db = await MySqlDb.CreateAsync(Ct, _meanwhile);
        await using var ctx = await db.CreateDbContextAsync(Ct);

        ctx.Players.Add(
            new PlayerEntity
            {
                Id = PLAYER,
                Name = "buyer",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        ctx.FurnitureDefinitions.Add(
            new FurnitureDefinitionEntity
            {
                Id = CHAIR,
                SpriteId = CHAIR,
                Name = "chair",
                ProductType = ProductType.Floor,
                FurniCategory = FurnitureCategory.Default,
                Logic = "default_floor",
                Width = 1,
                Length = 1,
                StackHeight = 1,
                CanStack = true,
                CanWalk = false,
                CanSit = true,
                CanLay = false,
                CanRecycle = true,
                CanTrade = true,
                CanGroup = true,
                CanSell = true,
            }
        );
        await ctx.SaveChangesAsync(Ct);

        return db;
    }

    /// <summary>Takes the price; answers the cause the goods are made under.</summary>
    private async Task<MovementCause> ChargeAsync()
    {
        var cause = TestCustody.Cause();
        var debit = await Wallet.ChargeAsync(
            [new() { CurrencyKind = CurrencyKind.Credits, Amount = PRICE }],
            [],
            cause,
            Ct
        );

        debit.ChargeOpened.Should().BeTrue();

        return cause.StartingAt(1).HandingOver(ChargePart.Whole);
    }

    private static Task MakeChairAsync(MySqlDb db, MovementCause paid) =>
        TestCustody
            .Over(db)
            .CreateInInventoryAsync(PLAYER, [new FurniToMake(CHAIR, null)], paid, Ct);

    private static async Task<bool> TryMakeChairAsync(MySqlDb db, MovementCause paid)
    {
        try
        {
            await MakeChairAsync(db, paid);

            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    private static int Chairs(MySqlDb db)
    {
        using var ctx = db.CreateDbContext();

        return ctx.Furnitures.Count(x => x.PlayerEntityId == PLAYER);
    }

    /// <summary>
    /// Runs once, inside a transaction that is about to close a charge: after what it read and
    /// before what it writes.
    /// </summary>
    private sealed class BeforeSaveOfACharge : SaveChangesInterceptor
    {
        public Func<Task>? Next { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken ct = default
        )
        {
            var closes = eventData
                .Context!.ChangeTracker.Entries<OpenChargeEntity>()
                .Any(x => x.State == EntityState.Deleted);

            if (closes && Next is { } next)
            {
                // Cleared first: what it runs closes the charge too.
                Next = null;
                await next();
            }

            return result;
        }
    }
}
