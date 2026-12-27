using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Entities.Players;
using Turbo.Furniture.Custody;
using Turbo.Players;
using Turbo.Players.Configuration;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Wallet;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// Paying and getting what was paid for, as one operation (docs/purchases.md): over a real wallet
/// and real rows, whatever fails and wherever the server stops, the player ends with the goods or
/// with the money, never with neither and never with both.
/// </summary>
public sealed class OpenChargeTests : IDisposable
{
    private const int PLAYER = 1;
    private const int CHAIR = 10;
    private const int PRICE = 30;

    private readonly FurnitureWorld _world = new();
    private readonly ManualTimeProvider _time = new(DateTimeOffset.UtcNow);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public OpenChargeTests()
    {
        _world.AddPlayer(PLAYER, "buyer");
        _world.AddDefinition(CHAIR, "chair", "default");
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_purchase_takes_the_price_makes_the_goods_and_leaves_nothing_open()
    {
        var wallet = await OpenWalletAsync();

        var purchase = await BuyAsync(MakeChairAsync);

        purchase.IsBought.Should().BeTrue();
        purchase.Goods.Should().NotBeNull();
        (wallet.Credits, Chairs()).Should().Be((100 - PRICE, 1));
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task Goods_that_cannot_be_made_give_the_price_back_and_the_failure_reaches_the_caller()
    {
        var wallet = await OpenWalletAsync();

        var buy = () => BuyAsync(_ => throw new InvalidOperationException("no room for it"));

        await buy.Should().ThrowAsync<InvalidOperationException>().WithMessage("no room for it");
        (wallet.Credits, Chairs()).Should().Be((100, 0));
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task Goods_that_are_refused_give_the_price_back()
    {
        var wallet = await OpenWalletAsync();

        var purchase = await BuyAsync(_ => Task.FromResult<CustodyFurni?>(null));

        purchase.Outcome.Should().Be(PurchaseOutcome.Refused);
        wallet.Credits.Should().Be(100);
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_price_the_player_cannot_pay_makes_nothing()
    {
        var wallet = await OpenWalletAsync(credits: PRICE - 1);

        var purchase = await BuyAsync(MakeChairAsync);

        purchase.Outcome.Should().Be(PurchaseOutcome.NotCharged);
        purchase.Debit.Failure!.CurrencyKind.Should().Be(CurrencyKind.Credits);
        (wallet.Credits, Chairs()).Should().Be((PRICE - 1, 0));
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_purchase_whose_answer_is_lost_keeps_the_goods_and_is_not_refunded()
    {
        var wallet = await OpenWalletAsync();

        var purchase = await BuyAsync(async cause =>
        {
            await MakeChairAsync(cause);

            throw new TimeoutException("the chair was made, its answer was lost");
        });

        purchase.Outcome.Should().Be(PurchaseOutcome.Bought);
        purchase.Goods.Should().BeNull("nobody could say which it is");
        (wallet.Credits, Chairs()).Should().Be((100 - PRICE, 1));
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_server_that_stops_after_the_charge_gives_the_price_back_once_it_runs_again()
    {
        var wallet = await OpenWalletAsync();
        await ChargeAsync();
        wallet.Credits.Should().Be(100 - PRICE);

        // A purchase that may still be under way is left alone.
        await RecoverAsync();
        wallet.Credits.Should().Be(100 - PRICE);

        _time.Advance(TimeSpan.FromMinutes(3));
        await RecoverAsync();
        wallet.Credits.Should().Be(100);
        wallet.OpenCharges().Should().BeEmpty();

        _time.Advance(TimeSpan.FromMinutes(3));
        await RecoverAsync();
        wallet.Credits.Should().Be(100, "a price goes back once");
    }

    [Fact]
    public async Task Goods_that_come_after_the_refund_are_not_made()
    {
        var wallet = await OpenWalletAsync();
        var paid = await ChargeAsync();

        _time.Advance(TimeSpan.FromMinutes(3));
        await RecoverAsync();

        var late = () => MakeChairAsync(paid);

        await late.Should().ThrowAsync<DbUpdateConcurrencyException>();
        (wallet.Credits, Chairs()).Should().Be((100, 0));
    }

    [Fact]
    public async Task A_refund_that_comes_after_the_goods_gives_nothing_back()
    {
        var wallet = await OpenWalletAsync();
        var paid = await ChargeAsync();

        await MakeChairAsync(paid);

        (await Wallet().RefundChargeAsync(paid, Ct))
            .Should()
            .Be(ChargeRefundResult.NothingToRefund);
        (wallet.Credits, Chairs()).Should().Be((100 - PRICE, 1));
    }

    [Fact]
    public async Task What_no_transaction_makes_closes_its_charge_when_it_is_handed_over()
    {
        var wallet = await OpenWalletAsync();

        var purchase = await Factory()
            .BuyUnrecordedAsync(
                PLAYER,
                Price(),
                TestCustody.Cause(),
                _ => Task.FromResult<string?>("published"),
                NullLogger.Instance,
                Ct
            );

        purchase.Goods.Should().Be("published");
        wallet.Credits.Should().Be(100 - PRICE);
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Theory]
    [InlineData(100, 1)]
    [InlineData(1, 2)]
    public async Task A_charge_that_cannot_be_settled_stays_and_does_not_keep_the_others_waiting(
        int batch,
        int passes
    )
    {
        const int OTHER = 2;
        var wallet = await OpenWalletAsync();

        _world.AddPlayer(OTHER, "stuck");
        _world.Db.Insert(
            new OpenChargeEntity
            {
                OperationId = "stuck",
                PlayerEntityId = OTHER,
                Cause = "test",
                Price = "not json",
                AttemptedAt = DateTime.UtcNow.AddDays(-1),
            }
        );
        await ChargeAsync();
        _time.Advance(TimeSpan.FromMinutes(3));

        for (var i = 0; i < passes; i++)
            await RecoverAsync(batch);

        wallet.Credits.Should().Be(100);
        wallet.OpenCharges().Should().ContainSingle(x => x.OperationId == "stuck");
    }

    private Task<TestWallet> OpenWalletAsync(int credits = 100) =>
        TestWallet.CreateAsync(_world.Fakes, _world.Db, PLAYER, credits, diamonds: 0, Ct);

    private IGrainFactory Factory() => _world.Fakes.Create<IGrainFactory>();

    private IPlayerWalletGrain Wallet() => Factory().GetPlayerWalletGrain(PLAYER);

    private static List<WalletDebitRequest> Price() =>
        [new() { CurrencyKind = CurrencyKind.Credits, Amount = PRICE }];

    private Task<PurchaseResult<CustodyFurni>> BuyAsync(
        Func<MovementCause, Task<CustodyFurni?>> handOver
    ) =>
        Factory().BuyAsync(PLAYER, Price(), TestCustody.Cause(), handOver, NullLogger.Instance, Ct);

    /// <summary>Takes the price and stops there; answers the cause the goods would be made under.</summary>
    private async Task<MovementCause> ChargeAsync()
    {
        var cause = TestCustody.Cause();
        var debit = await Wallet().ChargeAsync(Price(), [], cause, Ct);

        debit.ChargeOpened.Should().BeTrue();

        return cause.StartingAt(1).HandingOver(ChargePart.Whole);
    }

    private async Task<CustodyFurni?> MakeChairAsync(MovementCause cause) =>
        (
            await TestCustody
                .Over(_world.Db)
                .CreateInInventoryAsync(PLAYER, [new FurniToMake(CHAIR, null)], cause, Ct)
        )[0];

    private int Chairs()
    {
        using var db = _world.Db.CreateDbContext();

        return db.Furnitures.Count(x => x.PlayerEntityId == PLAYER);
    }

    private Task RecoverAsync(int batch = 100) =>
        new OpenChargeRecovery(
            _world.Db,
            Factory(),
            Options.Create(new PlayerConfig { OpenChargeRecoveryBatchSize = batch }),
            _time,
            NullLogger<OpenChargeRecovery>.Instance
        ).RecoverAsync(Ct);
}
