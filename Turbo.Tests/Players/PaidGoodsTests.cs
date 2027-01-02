using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Navigator;
using Turbo.Guilds.Grains;
using Turbo.Inventory.Grains.Badges;
using Turbo.Inventory.Grains.Effects;
using Turbo.Players.Grains.Subscriptions;
using Turbo.Primitives.Catalog.Snapshots;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Guilds.Grains;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Grains.Guilds;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Primitives.WiredTrading.Grains;
using Turbo.Primitives.WiredTrading.Snapshots;
using Turbo.Rooms.Grains.WiredTrading;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// Every save that makes something a player paid for closes the charge in that same save
/// (docs/purchases.md): one that forgot would be refunded as well once the recovery ran, and one
/// that ignored a refund would give the goods away.
/// </summary>
public sealed class PaidGoodsTests : IDisposable
{
    private const int PLAYER = 1;
    private const int ROOM = 1;
    private const int CHEST = 77;
    private const int CHAIR = 10;
    private const int PRESENT = 11;
    private const int PRICE = 30;

    private readonly FurnitureWorld _world = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PaidGoodsTests()
    {
        _world.AddPlayer(PLAYER, "buyer");
        _world.AddDefinition(CHAIR, "chair", "default");
        _world.AddDefinition(PRESENT, "present_wrap*1", PresentData.LOGIC_NAME);
        _world.AddRoom(ROOM, PLAYER);
    }

    public void Dispose() => _world.Dispose();

    public static TheoryData<string> Goods =>
        ["furni", "present", "recycled", "effect", "badge", "membership", "furni limit", "event"];

    [Theory]
    [MemberData(nameof(Goods))]
    public async Task What_is_paid_for_is_made_and_closes_its_charge(string goods)
    {
        var wallet = await WalletAsync();
        var paid = await ChargeAsync();

        await MakeAsync(goods, paid);

        Made(goods).Should().Be(1);
        wallet.OpenCharges().Should().BeEmpty();
        (await Factory().GetPlayerWalletGrain(PLAYER).RefundChargeAsync(paid, Ct))
            .Should()
            .Be(ChargeRefundResult.NothingToRefund);
        wallet.Credits.Should().Be(100 - PRICE);
    }

    [Theory]
    [MemberData(nameof(Goods))]
    public async Task What_was_refunded_is_not_made(string goods)
    {
        var wallet = await WalletAsync();
        var paid = await ChargeAsync();

        (await Factory().GetPlayerWalletGrain(PLAYER).RefundChargeAsync(paid, Ct))
            .Should()
            .Be(ChargeRefundResult.Refunded);

        try
        {
            await MakeAsync(goods, paid);
        }
        catch (DbUpdateException)
        {
            // Most say so; the event answers none.
        }

        Made(goods).Should().Be(0);
        wallet.Credits.Should().Be(100);
    }

    [Fact]
    public async Task A_group_is_made_for_its_price()
    {
        var wallet = await WalletAsync();
        _world.Fakes.Handlers["HasActiveAsync"] = _ => Task.FromResult(true);
        _world.Fakes.Handlers["GetActiveRoomAsync"] = _ =>
            Task.FromResult(
                new RoomPointerSnapshot { RoomId = ROOM, ActiveSinceUtc = DateTime.UtcNow }
            );
        _world.Fakes.Handlers["GetEditorDataAsync"] = _ =>
            Task.FromResult(
                new GuildEditorDataSnapshot
                {
                    BaseParts = [],
                    SymbolParts = [],
                    BadgeColors = [],
                    PrimaryColors = [],
                    SecondaryColors = [],
                }
            );
        var grain = GrainHarness.Create<PlayerGuildGrain>(_world.Fakes, _world.Db, PLAYER);
        await grain.OnActivateAsync(Ct);

        var result = await ((IPlayerGuildGrain)grain).CreateGuildAsync(
            new()
            {
                Name = "duo group",
                Description = string.Empty,
                RoomId = RoomId.Parse(ROOM),
                PrimaryColorId = 0,
                SecondaryColorId = 0,
                BadgeParts = [],
            },
            Ct
        );

        result.Failure.Should().BeNull();
        Count(db => db.Guilds).Should().Be(1);
        wallet.Credits.Should().BeLessThan(100);
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task A_chest_is_upgraded_for_its_price()
    {
        var wallet = await WalletAsync();
        _world.AddFurni(CHEST, PLAYER, CHAIR, ROOM);
        var grain = GrainHarness.Create<WiredChestGrain>(_world.Fakes, _world.Db);
        GrainHarness.Replace(grain, new WiredChestLiveState { ChestId = CHEST });
        await grain.OnActivateAsync(Ct);

        var (result, _) = await ((IWiredChestGrain)grain).UpgradeAsync(
            new WiredChestSettingsSnapshot
            {
                Kind = WiredChestKind.Furni,
                OwnerId = PLAYER,
                RoomId = ROOM,
                IsStarter = false,
                PreviewMode = WiredChestPreviewMode.None,
                PreviewAmount = 1,
            },
            PLAYER,
            1,
            Ct
        );

        result.Should().Be(UpgradeChestResultType.Success);
        await using var db = await _world.Db.CreateDbContextAsync(Ct);
        (await db.WiredChests.SingleAsync(Ct)).CapacityLevel.Should().Be(1);
        (wallet.Credits + wallet.DiamondCount).Should().BeLessThan(200);
        wallet.OpenCharges().Should().BeEmpty();
    }

    private async Task MakeAsync(string goods, MovementCause paid)
    {
        var inventory = await _world.NewInventoryAsync(PLAYER, Ct);

        switch (goods)
        {
            case "furni":
                await inventory.GrantFurnitureAsync(CHAIR, null, paid, Ct);
                break;
            case "present":
                await inventory.ReceivePresentAsync(Gift(), paid, Ct);
                break;
            case "recycled":
                _world.AddFurni(900, PLAYER, PRESENT, null);
                await (await _world.NewInventoryAsync(PLAYER, Ct)).RecycleFurnitureAsync(
                    [900],
                    CHAIR,
                    null,
                    DateTime.UtcNow,
                    paid,
                    Ct
                );
                break;
            case "effect":
                var effects = GrainHarness.Create<PlayerEffectGrain>(
                    _world.Fakes,
                    _world.Db,
                    PLAYER
                );
                _world.Fakes.Handlers[nameof(IGivableEffects.CanGive)] = _ => true;
                GrainHarness.Replace<IGivableEffects>(
                    effects,
                    _world.Fakes.Create<IGivableEffects>()
                );
                GrainHarness.Replace<IAvatarEffectProvider>(
                    effects,
                    _world.Fakes.Create<IAvatarEffectProvider>()
                );
                await effects.OnActivateAsync(Ct);
                await effects.GivePurchasedEffectAsync(8, 1, paid, Ct);
                break;
            case "badge":
                var badges = GrainHarness.Create<PlayerBadgeGrain>(_world.Fakes, _world.Db, PLAYER);
                await badges.OnActivateAsync(Ct);
                await badges.GivePurchasedBadgeAsync("ADM", paid, Ct);
                break;
            case "membership":
                await Subscriptions()
                    .ExtendPurchasedAsync(SubscriptionType.HabboClub, 31, paid, Ct);
                break;
            case "furni limit":
                await Subscriptions().RaisePurchasedFurniLimitAsync(250, paid, Ct);
                break;
            case "event":
                _world.Db.Insert(
                    new NavigatorEventCategoryEntity
                    {
                        Id = 1,
                        Name = "party",
                        Visible = true,
                    }
                );
                var room = new LiveRoomHarness();
                room.Room.UseDatabase(_world.Db);
                room.State.RoomSnapshot.OwnerId.Value.Should().Be(PLAYER);
                await room.Room.CreateEventAsync(
                    PLAYER,
                    1,
                    "a party",
                    "in my room",
                    TimeSpan.FromHours(2),
                    paid,
                    Ct
                );
                break;
        }
    }

    /// <summary>How many of the goods the player has, one of each when it was made once.</summary>
    private int Made(string goods) =>
        goods switch
        {
            "furni" or "present" or "recycled" => Count(db =>
                db.Furnitures.Where(x => x.FurnitureDefinitionEntityId == CHAIR)
            ),
            "effect" => Count(db => db.PlayerEffects),
            "badge" => Count(db => db.PlayerBadges),
            "event" => Count(db => db.RoomEvents),
            _ => Count(db => db.PlayerSubscriptions),
        };

    private int Count<T>(Func<TurboDbContext, IQueryable<T>> rows)
    {
        using var db = _world.Db.CreateDbContext();

        return rows(db).Count();
    }

    private PlayerSubscriptionGrain Subscriptions() =>
        GrainHarness.Create<PlayerSubscriptionGrain>(_world.Fakes, _world.Db, PLAYER);

    private IGrainFactory Factory() => _world.Fakes.Create<IGrainFactory>();

    private Task<TestWallet> WalletAsync() =>
        TestWallet.CreateAsync(_world.Fakes, _world.Db, PLAYER, credits: 100, diamonds: 100, Ct);

    private async Task<MovementCause> ChargeAsync()
    {
        var cause = TestCustody.Cause();
        var debit = await Factory()
            .GetPlayerWalletGrain(PLAYER)
            .ChargeAsync(
                [new() { CurrencyKind = CurrencyKind.Credits, Amount = PRICE }],
                [],
                cause,
                Ct
            );

        debit.ChargeOpened.Should().BeTrue();

        return cause.StartingAt(1).HandingOver(ChargePart.Whole);
    }

    private static PresentGrantRequest Gift() =>
        new()
        {
            Product = new CatalogProductSnapshot
            {
                Id = 1,
                OfferId = 1,
                ProductType = ProductType.Floor,
                FurniDefinitionId = CHAIR,
                SpriteId = CHAIR,
                ExtraParam = null,
                Quantity = 1,
                UniqueSize = 0,
                UniqueRemaining = 0,
                ClassName = null,
            },
            ExtraParam = string.Empty,
            PresentDefinitionId = PRESENT,
            BoxType = 3,
            RibbonType = 5,
            Message = "Happy birthday",
            PurchaserName = "buyer",
            PurchaserFigure = "hd-180-1",
            BuyerName = "buyer",
            ProductCode = "chair",
        };
}
