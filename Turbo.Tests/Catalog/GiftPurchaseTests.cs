using System.Reflection;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Orleans.Runtime;
using Turbo.Catalog;
using Turbo.Catalog.Exceptions;
using Turbo.Database.Entities.Catalog;
using Turbo.Players.Policies;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Grains;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Policies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Tests.Catalog.CatalogFixture;

namespace Turbo.Tests.Catalog;

/// <summary>
/// Buying an offer as a gift from the catalog's gift dialog: the receiver's inventory is asked
/// to wrap it as the buyer chose, a paid wrapping costs its price on top, and everything that
/// cannot be given is refused before the buyer is charged.
/// </summary>
public sealed class GiftPurchaseTests : IDisposable
{
    private const int BUYER = 7;
    private const int RECEIVER = 8;

    private const int WRAP = 30;
    private const int FREE_BOX = 31;
    private const int TELEPORT = 32;
    private const int TELEPORT_OFFER = 300;
    private const int UNGIFTABLE_OFFER = 301;
    private const int MEMBERSHIP_OFFER = 302;
    private const int UPGRADE_OFFER = 303;

    private const int WRAPPING_PRICE = 2;

    private readonly CatalogFixture _catalog = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public GiftPurchaseTests()
    {
        _catalog.AddDefinition(WRAP, "present_wrap*1", set: x => x.Logic = PresentData.LOGIC_NAME);
        _catalog.AddDefinition(FREE_BOX, "present_gen", set: x => x.Logic = PresentData.LOGIC_NAME);
        _catalog.AddDefinition(TELEPORT, "teleport", set: x =>
            x.Logic = TeleportFurniture.LOGIC_NAME
        );
        AddOffer(TELEPORT_OFFER, TELEPORT, canGift: true);
        AddOffer(UNGIFTABLE_OFFER, CHAIR, canGift: false);
        AddMembershipOffer(MEMBERSHIP_OFFER, "habbo_club_1_month", SubscriptionType.HabboClub, 31);
        AddMembershipOffer(
            UPGRADE_OFFER,
            "builders_club_addon_250furnis",
            SubscriptionType.BuildersClub,
            furniLimitIncrease: 250
        );

        var fakes = _catalog.Fakes;

        fakes.Handlers["TryGetDefinitionBySprite"] = call =>
            _catalog.Definitions.TryGetDefinition((int)call.Args[1]!);
        fakes.Handlers["GetWrapping"] = _ => new GiftWrappingSnapshot
        {
            Enabled = true,
            Price = WRAPPING_PRICE,
            StuffTypes = [WRAP],
            BoxTypes = [0, 3],
            RibbonTypes = [0, 5],
            DefaultStuffTypes = [FREE_BOX],
        };
        fakes.Handlers["GetPlayerIdAsync"] = call =>
            Task.FromResult<PlayerId?>(
                (string)call.Args[0]! == "friend" ? (PlayerId)RECEIVER : null
            );
        fakes.Handlers["GetSummaryAsync"] = call => Task.FromResult(Summary((long)call.Key!));
        fakes.Handlers["ChargeAsync"] = _ => Task.FromResult(WalletDebitResult.Success());
    }

    public void Dispose() => _catalog.Dispose();

    [Fact]
    public async Task AGift_IsWrappedInTheReceiversInventory_AsTheBuyerChose()
    {
        await GiveAsync(Request(sprite: WRAP, box: 3, ribbon: 5, message: " Happy birthday "));

        var call = Grants().Should().ContainSingle().Subject;
        var grant = (PresentGrantRequest)call.Args[0]!;

        call.Key.Should().Be((long)RECEIVER);
        grant.Product.FurniDefinitionId.Should().Be(CHAIR);
        grant.PresentDefinitionId.Should().Be(WRAP);
        grant.BoxType.Should().Be(3);
        grant.RibbonType.Should().Be(5);
        grant.Message.Should().Be("Happy birthday");
        grant.PurchaserName.Should().Be("buyer");
        grant.PurchaserFigure.Should().Be("hd-180-1");
    }

    [Fact]
    public async Task APaidWrapping_CostsItsPriceInCreditsOnTop()
    {
        await GiveAsync(Request(sprite: WRAP, box: 3, ribbon: 5));

        Debited().Should().ContainSingle().Which.Amount.Should().Be(5 + WRAPPING_PRICE);
    }

    [Fact]
    public async Task TheFreeBox_CostsOnlyTheOffer_AndCarriesNoStyle()
    {
        await GiveAsync(Request(sprite: FREE_BOX, box: 0, ribbon: 0));

        Debited().Should().ContainSingle().Which.Amount.Should().Be(5);
        var grant = (PresentGrantRequest)Grants().Single().Args[0]!;
        grant.PresentDefinitionId.Should().Be(FREE_BOX);
        grant.BoxType.Should().Be(0);
        grant.RibbonType.Should().Be(0);
    }

    [Fact]
    public async Task AnAnonymousGift_HasABlankTag_ButStillNamesTheBuyerForEngraving()
    {
        _catalog.Fakes.Handlers["HasAsync"] = call =>
            Task.FromResult((string)call.Args[0]! == PermissionNodes.Catalog.GIFT_HIDE_SENDER);

        await GiveAsync(Request(sprite: FREE_BOX, showName: false));

        var grant = (PresentGrantRequest)Grants().Single().Args[0]!;
        grant.PurchaserName.Should().BeNull();
        grant.PurchaserFigure.Should().BeNull();
        grant.BuyerName.Should().Be("buyer");
    }

    [Fact]
    public async Task ABuyerWhoMayNotHideTheirName_IsNamedOnTheTagAllTheSame()
    {
        // The client only lets a moderator untick "show my name"; anyone else asking is a client
        // that sent the purchase anyway.
        await GiveAsync(Request(sprite: FREE_BOX, showName: false));

        var grant = (PresentGrantRequest)Grants().Single().Args[0]!;
        grant.PurchaserName.Should().Be("buyer");
        grant.PurchaserFigure.Should().Be("hd-180-1");
    }

    [Theory]
    [InlineData("nobody")]
    [InlineData("")]
    public async Task AReceiverNobodyIs_IsNotFound(string receiver) =>
        await RefusedAsync(
            Request(sprite: FREE_BOX, receiver: receiver),
            CatalogPurchaseErrorType.ReceiverNotFound
        );

    [Fact]
    public async Task AReceiverWhoBlockedTheBuyer_RefusesIt()
    {
        _catalog.Fakes.Handlers["IsBlockingAsync"] = call =>
            Task.FromResult((long)call.Key! == RECEIVER && (PlayerId)call.Args[0]! == BUYER);

        await RefusedAsync(Request(sprite: FREE_BOX), CatalogPurchaseErrorType.BlockedByReceiver);
    }

    [Fact]
    public async Task ANoteTooLongForTheTag_IsRefused() =>
        await RefusedAsync(
            Request(sprite: FREE_BOX, message: new string('x', 141)),
            CatalogPurchaseErrorType.InvalidGiftMessage
        );

    [Theory]
    [InlineData(WRAP, 7, 5)] // a box style not offered
    [InlineData(WRAP, 3, 9)] // a ribbon not offered
    [InlineData(FREE_BOX, 3, 5)] // the free box with a paid style
    [InlineData(CHAIR, 0, 0)] // not a present at all
    public async Task AWrappingTheDialogNeverOffered_IsRefused(int sprite, int box, int ribbon) =>
        await RefusedAsync(
            Request(sprite: sprite, box: box, ribbon: ribbon),
            CatalogPurchaseErrorType.PurchaseFailed
        );

    [Fact]
    public async Task AnOfferThatCannotBeGifted_IsRefused() =>
        await RefusedAsync(
            Request(sprite: FREE_BOX, offerId: UNGIFTABLE_OFFER),
            CatalogPurchaseErrorType.PurchaseFailed
        );

    [Fact]
    public async Task ATeleporter_WhichIsAPair_IsRefused() =>
        await RefusedAsync(
            Request(sprite: FREE_BOX, offerId: TELEPORT_OFFER),
            CatalogPurchaseErrorType.PurchaseFailed
        );

    [Theory]
    [InlineData(MEMBERSHIP_OFFER, "habbo_club_1_month", SubscriptionType.HabboClub, 31, 0)]
    [InlineData(
        UPGRADE_OFFER,
        "builders_club_addon_250furnis",
        SubscriptionType.BuildersClub,
        0,
        250
    )]
    public async Task AMembership_IsWrappedForTheReceiver_AndGivesTheBuyerNothing(
        int offerId,
        string productCode,
        SubscriptionType subscription,
        int days,
        int furniLimitIncrease
    )
    {
        await GiveAsync(Request(sprite: FREE_BOX, offerId: offerId));

        var call = Grants().Should().ContainSingle().Subject;
        var grant = (PresentGrantRequest)call.Args[0]!;

        call.Key.Should().Be((long)RECEIVER);
        grant.ProductCode.Should().Be(productCode);
        grant.Product.SubscriptionType.Should().Be(subscription);
        grant.Product.SubscriptionDays.Should().Be(days);
        grant.Product.FurniLimitIncrease.Should().Be(furniLimitIncrease);
        Debited().Should().ContainSingle().Which.Amount.Should().Be(5);
        _catalog.Fakes.Log.Of("ExtendPurchasedAsync").Should().BeEmpty();
        _catalog.Fakes.Log.Of("RaisePurchasedFurniLimitAsync").Should().BeEmpty();
    }

    [Fact]
    public async Task AMembershipThatIsNotGiftable_IsRefused()
    {
        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
            await db
                .CatalogOffers.Where(x => x.Id == MEMBERSHIP_OFFER)
                .ExecuteUpdateAsync(x => x.SetProperty(o => o.CanGift, false), Ct);

        await RefusedAsync(
            Request(sprite: FREE_BOX, offerId: MEMBERSHIP_OFFER),
            CatalogPurchaseErrorType.PurchaseFailed
        );
    }

    [Fact]
    public async Task AFailedWrapping_RefundsTheBuyer()
    {
        _catalog.Fakes.Handlers["ChargeAsync"] = _ =>
            Task.FromResult(WalletDebitResult.Success() with { ChargeOpened = true });
        _catalog.Fakes.Handlers["ReceivePresentAsync"] = _ =>
            Task.FromException(new InvalidOperationException("inventory down"));

        var give = () => GiveAsync(Request(sprite: WRAP, box: 3, ribbon: 5));

        await give.Should().ThrowAsync<InvalidOperationException>();
        Debited().Should().ContainSingle().Which.Amount.Should().Be(5 + WRAPPING_PRICE);
        _catalog.Fakes.Log.Of("RefundChargeAsync").Should().ContainSingle();
    }

    /// <summary>PurchaseCatalogWidget.enableGiftButton (PurchaseCatalogWidget.as:223, WIN63-202610201032) on the server.</summary>
    [Fact]
    public async Task ASafetyLockedBuyer_CannotGive_AndIsToldItIsTheLock()
    {
        _catalog.Fakes.Handlers["IsLockedAsync"] = _ => Task.FromResult(true);

        await RefusedAsync(
            Request(sprite: WRAP, box: 3, ribbon: 5),
            CatalogPurchaseErrorType.SafetyLocked
        );
    }

    [Fact]
    public async Task AGiftAPurchasePolicyRefuses_ChargesNothing_AndWrapsNothing()
    {
        var policies = GamePolicies.None;
        var refusing = new RefusingPolicy();

        policies.Register("alpha", refusing);

        await RefusedAsync(
            Request(sprite: WRAP, box: 3, ribbon: 5),
            CatalogPurchaseErrorType.PurchaseFailed,
            policies
        );
        refusing.Asked.Should().ContainSingle();
        refusing.Asked[0].Kind.Should().Be(PurchaseKind.Gift);
        refusing.Asked[0].GiftReceiverId!.Value.Value.Should().Be(RECEIVER);
    }

    private async Task RefusedAsync(
        CatalogGiftRequest request,
        CatalogPurchaseErrorType error,
        IGamePolicies? policies = null
    )
    {
        var give = () => GiveAsync(request, policies);

        (await give.Should().ThrowAsync<CatalogPurchaseException>())
            .Which.ErrorType.Should()
            .Be(error);
        _catalog.Fakes.Log.Of("ChargeAsync").Should().BeEmpty("nothing is charged");
        Grants().Should().BeEmpty();
    }

    private void AddOffer(int id, int definitionId, bool canGift)
    {
        _catalog.Db.Insert(
            new CatalogOfferEntity
            {
                Id = id,
                CatalogPageEntityId = FURNITURE,
                LocalizationId = "offer",
                CostCredits = 5,
                CostCurrency = 0,
                CanGift = canGift,
                CanBundle = true,
                ClubLevel = 0,
                Visible = true,
                Page = null!,
            }
        );
        _catalog.Db.Insert(
            new CatalogProductEntity
            {
                Id = id,
                CatalogOfferEntityId = id,
                ProductType = ProductType.Floor,
                FurnitureDefinitionEntityId = definitionId,
                Quantity = 1,
                Offer = null!,
            }
        );
    }

    private void AddMembershipOffer(
        int id,
        string name,
        SubscriptionType subscription,
        int days = 0,
        int furniLimitIncrease = 0
    )
    {
        _catalog.Db.Insert(
            new CatalogOfferEntity
            {
                Id = id,
                CatalogPageEntityId = FURNITURE,
                LocalizationId = name,
                CostCredits = 5,
                CostCurrency = 0,
                CanGift = true,
                CanBundle = false,
                ClubLevel = 0,
                Visible = true,
                Page = null!,
            }
        );
        _catalog.Db.Insert(
            new CatalogProductEntity
            {
                Id = id,
                CatalogOfferEntityId = id,
                ProductType = ProductType.HabboClub,
                SubscriptionType = subscription,
                SubscriptionDays = days,
                FurniLimitIncrease = furniLimitIncrease,
                Quantity = 1,
                Offer = null!,
            }
        );
    }

    private IEnumerable<FakeCall> Grants() => _catalog.Fakes.Log.Of("ReceivePresentAsync");

    private IEnumerable<WalletDebitRequest> Debited() =>
        _catalog
            .Fakes.Log.Of("ChargeAsync")
            .SelectMany(x => (IEnumerable<WalletDebitRequest>)x.Args[0]!);

    private static CatalogGiftRequest Request(
        int sprite,
        int box = 0,
        int ribbon = 0,
        string receiver = "friend",
        string message = "",
        bool showName = true,
        int offerId = SOLD
    ) =>
        new()
        {
            OfferId = offerId,
            ExtraParam = string.Empty,
            ReceiverName = receiver,
            Message = message,
            SpriteId = sprite,
            BoxType = box,
            RibbonType = ribbon,
            ShowPurchaserName = showName,
        };

    private static PlayerSummarySnapshot Summary(long playerId) =>
        new()
        {
            PlayerId = (int)playerId,
            Name = "buyer",
            Motto = string.Empty,
            Figure = "hd-180-1",
            Gender = AvatarGenderType.Male,
            AchievementScore = 0,
            BadgesRank = 0,
            IsOnline = true,
            CreatedAt = DateTime.UnixEpoch,
            LastUpdated = DateTime.UnixEpoch,
            RespectPoints = 0,
            RespectsLeft = 0,
            PetRespectsLeft = 0,
            RespectReplenishesLeft = 0,
        };

    /// <summary>The buyer's purchase grain giving an offer from the catalog as published.</summary>
    private async Task GiveAsync(CatalogGiftRequest request, IGamePolicies? policies = null)
    {
        var provider = _catalog.NormalProvider();

        await provider.ReloadAsync(Ct);

        var fakes = _catalog.Fakes;

        fakes.Handlers["GetCatalogSnapshot"] = _ => provider.Current;

        var grain = GrainHarness.Create(
            typeof(CatalogModule).Assembly,
            "Turbo.Catalog.Grains.CatalogPurchaseGrain",
            fakes,
            _catalog.Db,
            playerId: BUYER
        );

        Set(grain, "_catalogService", fakes.Create<ICatalogService>());
        Set(grain, "_definitionProvider", _catalog.Definitions);
        Set(
            grain,
            "_giftWrappingProvider",
            fakes.Create<Turbo.Primitives.Catalog.Providers.IGiftWrappingProvider>()
        );

        if (policies is not null)
            GrainHarness.Replace(grain, policies);
        typeof(Grain)
            .GetProperty(
                "GrainContext",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
            )!
            .GetSetMethod(true)!
            .Invoke(
                grain,
                [
                    GrainContextStub.Create(
                        GrainId.Create(
                            GrainType.Create("catalogpurchase"),
                            GrainIdKeyExtensions.CreateIntegerKey(BUYER)
                        )
                    ),
                ]
            );

        await ((ICatalogPurchaseGrain)grain).PurchaseOfferAsGiftAsync(request, Ct);
    }

    private static void Set(object grain, string field, object value) =>
        grain
            .GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(grain, value);

    private sealed class RefusingPolicy : IPurchasePolicy
    {
        public List<PurchaseRequest> Asked { get; } = [];

        public ValueTask<PurchaseDecision> DecideAsync(
            PurchaseRequest request,
            PurchaseDecision proposed,
            CancellationToken ct
        )
        {
            Asked.Add(request);

            return ValueTask.FromResult(PurchaseDecision.Refuse());
        }
    }
}
