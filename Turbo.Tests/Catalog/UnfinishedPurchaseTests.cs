using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Orleans.Runtime;
using Turbo.Catalog.Exceptions;
using Turbo.Catalog.Grains;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Players;
using Turbo.Inventory.Grains.Badges;
using Turbo.Players;
using Turbo.Players.Configuration;
using Turbo.Players.Grains.Subscriptions;
using Turbo.Primitives.Badges.Grains;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Grains;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Grains.Subscriptions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Tests.Catalog.CatalogFixture;

namespace Turbo.Tests.Catalog;

/// <summary>
/// A catalog offer of a chair, a badge and a month of Habbo Club, bought through the real purchase,
/// wallet, inventory, badge and membership grains over one database, with one of them down: before
/// anything is handed over the price goes back, after it the rest is handed over later and nothing
/// is refunded (docs/purchases.md).
/// </summary>
public sealed class UnfinishedPurchaseTests : IDisposable
{
    private const int BUYER = 7;
    private const int BUNDLE = 300;
    private const int MEMBERSHIP = 301;
    private const int PRICE = 25;

    private readonly CatalogFixture _catalog = new();
    private readonly ManualTimeProvider _time = new(DateTimeOffset.UtcNow);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public UnfinishedPurchaseTests()
    {
        _catalog.Db.Insert(
            new PlayerEntity
            {
                Id = BUYER,
                Name = "buyer",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _catalog.Fakes.Handlers["GetPlayerNameAsync"] = _ => Task.FromResult<string?>("buyer");

        _catalog.AddOffer(BUNDLE, FURNITURE, credits: PRICE);
        AddProduct(BUNDLE, 400, ProductType.Badge, extraParam: "ADM");
        AddProduct(BUNDLE, 401, ProductType.HabboClub, days: 31);

        _catalog.AddOffer(MEMBERSHIP, FURNITURE, credits: PRICE);
        using var db = _catalog.Db.CreateDbContext();
        db.CatalogProducts.Where(x => x.Id == MEMBERSHIP).ExecuteDelete();
        AddProduct(MEMBERSHIP, 402, ProductType.HabboClub, days: 31);
    }

    public void Dispose() => _catalog.Dispose();

    [Fact]
    public async Task A_bundle_gives_every_part_for_its_price_and_leaves_nothing_open()
    {
        var wallet = await OpenAsync();

        await BuyAsync(BUNDLE);

        Owns().Should().Be((1, 1, 31));
        wallet.Credits.Should().Be(100 - PRICE);
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_bundle_whose_badge_fails_keeps_the_chair_and_gets_the_rest_later_unrefunded()
    {
        var wallet = await OpenAsync();
        var badges = Fail<IPlayerBadgeGrain>(nameof(IPlayerBadgeGrain.GivePurchasedBadgeAsync));

        await BuyAsync(BUNDLE);

        Owns().Should().Be((1, 0, 0), "the chair is made, what comes after it is owed");
        wallet.Credits.Should().Be(100 - PRICE, "part of it was handed over");
        wallet.OpenCharges().Should().ContainSingle().Which.HandedOver.Should().Be(1);

        // Still down: nothing is lost, and nothing is given twice.
        _time.Advance(TimeSpan.FromMinutes(3));
        await RecoverAsync();
        Owns().Should().Be((1, 0, 0));
        wallet.OpenCharges().Should().ContainSingle();

        badges.Failing = false;
        _time.Advance(TimeSpan.FromMinutes(3));
        await RecoverAsync();
        Owns().Should().Be((1, 1, 31));
        wallet.Credits.Should().Be(100 - PRICE);
        wallet.OpenCharges().Should().BeEmpty();

        _time.Advance(TimeSpan.FromMinutes(3));
        await RecoverAsync();
        Owns().Should().Be((1, 1, 31), "the rest is given once");
    }

    [Fact]
    public async Task A_bundle_whose_chair_fails_gives_the_price_back_and_nothing_else()
    {
        var wallet = await OpenAsync();
        Fail<IInventoryGrain>(nameof(IInventoryGrain.GrantCatalogOfferAsync));

        var buy = () => BuyAsync(BUNDLE);

        await buy.Should().ThrowAsync<Exception>();
        Owns().Should().Be((0, 0, 0));
        wallet.Credits.Should().Be(100);
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_bundle_whose_chair_is_made_but_not_answered_is_not_refunded_and_gets_the_rest()
    {
        var wallet = await OpenAsync();
        var inventory = Fail<IInventoryGrain>(nameof(IInventoryGrain.GrantCatalogOfferAsync));
        inventory.AfterItRan = true;

        await BuyAsync(BUNDLE);

        Owns().Should().Be((1, 0, 0));
        wallet.Credits.Should().Be(100 - PRICE);

        _time.Advance(TimeSpan.FromMinutes(3));
        await RecoverAsync();

        Owns().Should().Be((1, 1, 31));
        wallet.Credits.Should().Be(100 - PRICE);
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_membership_that_fails_gives_the_price_back()
    {
        var wallet = await OpenAsync();
        Fail<IPlayerSubscriptionGrain>(nameof(IPlayerSubscriptionGrain.ExtendPurchasedAsync));

        var buy = () => BuyAsync(MEMBERSHIP);

        await buy.Should().ThrowAsync<Exception>();
        Owns().Should().Be((0, 0, 0));
        wallet.Credits.Should().Be(100);
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_membership_is_given_for_its_price()
    {
        var wallet = await OpenAsync();

        await BuyAsync(MEMBERSHIP);

        Owns().Should().Be((0, 0, 31));
        wallet.Credits.Should().Be(100 - PRICE);
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_buyer_who_is_short_gets_nothing_and_keeps_what_they_have()
    {
        var wallet = await OpenAsync(credits: PRICE - 1);

        var buy = () => BuyAsync(BUNDLE);

        (await buy.Should().ThrowAsync<CatalogPurchaseException>())
            .Which.ErrorType.Should()
            .Be(CatalogPurchaseErrorType.NotEnoughCredits);
        Owns().Should().Be((0, 0, 0));
        wallet.Credits.Should().Be(PRICE - 1);
        wallet.OpenCharges().Should().BeEmpty();
    }

    /// <summary>Every grain a purchase goes through, real, over the catalog's database.</summary>
    private async Task<TestWallet> OpenAsync(int credits = 100)
    {
        var fakes = _catalog.Fakes;
        var provider = _catalog.NormalProvider();

        await provider.ReloadAsync(Ct);
        fakes.Handlers["GetCatalogSnapshot"] = _ => provider.Current;

        var wallet = await TestWallet.CreateAsync(fakes, _catalog.Db, BUYER, credits, 0, Ct);

        Use<IInventoryGrain>(TestInventory.Create(fakes, _catalog.Db, BUYER));

        var badges = GrainHarness.Create<PlayerBadgeGrain>(fakes, _catalog.Db, BUYER);
        await badges.OnActivateAsync(Ct);
        Use<IPlayerBadgeGrain>(badges);
        Use<IPlayerSubscriptionGrain>(
            GrainHarness.Create<PlayerSubscriptionGrain>(fakes, _catalog.Db, BUYER)
        );

        var purchases = GrainHarness.Create<CatalogPurchaseGrain>(fakes, _catalog.Db, BUYER);
        GrainHarness.Replace(purchases, fakes.Create<ICatalogService>());
        GrainHarness.Replace(purchases, _catalog.Definitions);
        typeof(Grain)
            .GetProperty(nameof(IGrainBase.GrainContext))!
            .GetSetMethod(true)!
            .Invoke(
                purchases,
                [
                    GrainContextStub.Create(
                        GrainId.Create(
                            GrainType.Create("catalogpurchase"),
                            GrainIdKeyExtensions.CreateIntegerKey(BUYER)
                        )
                    ),
                ]
            );
        Use<ICatalogPurchaseGrain>(purchases);

        return wallet;
    }

    private void Use<T>(object grain)
        where T : class => _catalog.Fakes.Instances[(typeof(T), (long)BUYER)] = grain;

    /// <summary>Makes one method of one of the buyer's grains fail.</summary>
    private FailingCall Fail<T>(string method)
        where T : class
    {
        var (grain, call) = FailingCall.Over(
            (T)_catalog.Fakes.Instances[(typeof(T), (long)BUYER)],
            method
        );

        Use<T>(grain);

        return call;
    }

    private Task BuyAsync(int offerId) =>
        (
            (ICatalogPurchaseGrain)
                _catalog.Fakes.Instances[(typeof(ICatalogPurchaseGrain), (long)BUYER)]
        ).PurchaseOfferFromCatalogAsync(CatalogType.Normal, offerId, string.Empty, 1, Ct);

    private Task RecoverAsync() =>
        new OpenChargeRecovery(
            _catalog.Db,
            _catalog.Fakes.Create<IGrainFactory>(),
            Options.Create(new PlayerConfig()),
            _time,
            NullLogger<OpenChargeRecovery>.Instance
        ).RecoverAsync(Ct);

    private (int Chairs, int Badges, int ClubDays) Owns()
    {
        using var db = _catalog.Db.CreateDbContext();

        return (
            db.Furnitures.Count(x => x.PlayerEntityId == BUYER),
            db.PlayerBadges.Count(x => x.PlayerEntityId == BUYER && x.BadgeCode == "ADM"),
            db.PlayerSubscriptions.Where(x => x.PlayerEntityId == BUYER)
                .Sum(x => x.TotalDaysSubscribed)
        );
    }

    private void AddProduct(
        int offerId,
        int id,
        ProductType type,
        string? extraParam = null,
        int days = 0
    ) =>
        _catalog.Db.Insert(
            new CatalogProductEntity
            {
                Id = id,
                CatalogOfferEntityId = offerId,
                ProductType = type,
                ExtraParam = extraParam,
                SubscriptionType = days > 0 ? SubscriptionType.HabboClub : null,
                SubscriptionDays = days,
                Quantity = 1,
                Offer = null!,
            }
        );
}
