using System.Collections.Immutable;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Entities.Players;
using Turbo.Database.Extensions;
using Turbo.Players.Configuration;
using Turbo.Players.Grains;
using Turbo.Players.NameChange;
using Turbo.Players.Onboarding;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.NameChange;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// Client build 116's paid name change, from the service the packets reach down to the rows: the
/// offer a player is shown, the change for its price (given back when it fails), the old name
/// kept reserved for its holder alone, taking one back or releasing it, and the name checks every
/// other way of getting a name makes.
/// </summary>
public sealed class PaidNameChangeTests : IDisposable
{
    private const int PLAYER = 7;
    private const int OTHER = 8;
    private const int ROOM = 40;
    private const int CHAIR = 2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FurnitureWorld _world = new();

    public PaidNameChangeTests()
    {
        _world.AddPlayer(PLAYER, "Hutch");
        _world.AddPlayer(OTHER, "Bill");

        // A player in Habbo Club who may change their name, as the client checks it.
        Permitted(true);
        Club(true);
        _world.Fakes.Handlers[nameof(IPlayerWalletGrain.TryDebitAsync)] = _ =>
            Task.FromResult(WalletDebitResult.Success());
        _world.Fakes.Handlers[nameof(IRoomDirectoryGrain.GetActiveAmongAsync)] = call =>
            Task.FromResult(((IReadOnlyCollection<RoomId>)call.Args[0]!).ToImmutableArray());
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_change_renames_the_player_and_keeps_the_old_name_for_them_alone()
    {
        var service = await ServiceAsync();

        (await service.ChangeNameAsync(PLAYER, "  Hutchy  ", Ct))
            .Should()
            .Be(PaidNameChangeResultType.Success);

        var row = await RowAsync(PLAYER);

        (row.Name, row.NameKey).Should().Be(("Hutchy", "hutchy"));
        row.NameChangedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        (await service.GetReservedNamesAsync(PLAYER, Ct))
            .Select(x => x.Name)
            .Should()
            .Equal("Hutch");
        (await HolderAsync("HUTCH")).Should().Be(PLAYER, "nobody else can take it");
        _world
            .Fakes.Log.Of(nameof(IPlayerDirectoryGrain.SetPlayerNameAsync))
            .Last()
            .Args[1]
            .Should()
            .Be("Hutchy");
    }

    [Fact]
    public async Task The_offer_then_says_how_long_until_the_next_change()
    {
        var service = await ServiceAsync(new NameChangeConfig { CooldownDays = 30 });

        (await service.GetOfferAsync(PLAYER, Ct))!.CooldownDays.Should().Be(0);
        (await service.ChangeNameAsync(PLAYER, "Hutchy", Ct))
            .Should()
            .Be(PaidNameChangeResultType.Success);

        var offer = (await service.GetOfferAsync(PLAYER, Ct))!;

        offer.CooldownDays.Should().Be(30, "a part of a day left counts as a day");
        (await service.MayChangeNowAsync(PLAYER, Ct)).Should().BeFalse();
        (await service.ChangeNameAsync(PLAYER, "Hutch2", Ct))
            .Should()
            .Be(PaidNameChangeResultType.NotAllowed);
    }

    [Fact]
    public async Task The_offer_is_the_hotels_price_and_rules_and_none_when_changes_are_off()
    {
        var service = await ServiceAsync(
            new NameChangeConfig
            {
                CreditsPrice = 25,
                ActivityPointsPrice = 10,
                ActivityPointType = 5,
                ReservedNamesLimit = 2,
            }
        );

        (await service.GetOfferAsync(PLAYER, Ct))
            .Should()
            .BeEquivalentTo(
                new
                {
                    CooldownDays = 0,
                    ReservedNamesLimit = 2,
                    CreditsPrice = 25,
                    ActivityPointsPrice = 10,
                    ActivityPointType = 5,
                    Banned = false,
                }
            );

        Permitted(false);
        (await service.GetOfferAsync(PLAYER, Ct))!.Banned.Should().BeTrue();

        var off = await ServiceAsync(new NameChangeConfig { Enabled = false });
        (await off.GetOfferAsync(PLAYER, Ct)).Should().BeNull();
        (await off.ChangeNameAsync(PLAYER, "Hutchy", Ct))
            .Should()
            .Be(PaidNameChangeResultType.NotAllowed);
    }

    [Fact]
    public async Task The_price_is_charged_and_given_back_when_the_change_is_refused()
    {
        var service = await ServiceAsync(
            new NameChangeConfig
            {
                CreditsPrice = 25,
                ActivityPointsPrice = 10,
                ActivityPointType = 5,
                ReservedNamesLimit = 1,
            }
        );

        (await service.ChangeNameAsync(PLAYER, "Hutchy", Ct))
            .Should()
            .Be(PaidNameChangeResultType.Success);

        var debit = _world.Fakes.Log.Of(nameof(IPlayerWalletGrain.TryDebitAsync)).Single();
        var cost = ((IEnumerable<WalletDebitRequest>)debit.Args[0]!).ToList();

        cost.Should()
            .BeEquivalentTo([
                new WalletDebitRequest { CurrencyKind = CurrencyKind.Credits, Amount = 25 },
                new WalletDebitRequest
                {
                    CurrencyKind = CurrencyKind.ActivityPoints(5),
                    Amount = 10,
                },
            ]);
        ((MovementCause)debit.Args[1]!).Cause.Should().Be(MovementCauses.PLAYER_NAME_CHANGE);
        _world.Fakes.Log.Of(nameof(IPlayerWalletGrain.CreditAsync)).Should().BeEmpty();

        // The one reserved name is the limit: the grain refuses a change that would keep two.
        await ResetCooldownAsync();
        (await service.ChangeNameAsync(PLAYER, "Hutchier", Ct))
            .Should()
            .Be(PaidNameChangeResultType.NotAllowed);

        _world
            .Fakes.Log.Of(nameof(IPlayerWalletGrain.CreditAsync))
            .Select(x => ((CurrencyKind)x.Args[0]!, (int)x.Args[1]!))
            .Should()
            .Equal((CurrencyKind.Credits, 25), (CurrencyKind.ActivityPoints(5), 10));
        (await RowAsync(PLAYER)).Name.Should().Be("Hutchy");
    }

    [Fact]
    public async Task A_player_who_cannot_pay_keeps_their_name()
    {
        _world.Fakes.Handlers[nameof(IPlayerWalletGrain.TryDebitAsync)] = _ =>
            Task.FromResult(WalletDebitResult.Failed());
        var service = await ServiceAsync(new NameChangeConfig { CreditsPrice = 25 });

        (await service.ChangeNameAsync(PLAYER, "Hutchy", Ct))
            .Should()
            .Be(PaidNameChangeResultType.NotAllowed);

        (await RowAsync(PLAYER)).Name.Should().Be("Hutch");
        _world.Fakes.Log.Of(nameof(IPlayerWalletGrain.CreditAsync)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Bi")]
    [InlineData("SixteenLetters16")]
    [InlineData("Two words")]
    [InlineData("@Hutch")]
    [InlineData("Admin")]
    public async Task A_name_no_new_player_could_take_is_invalid(string name)
    {
        var service = await ServiceAsync(new NameChangeConfig { CreditsPrice = 25 });

        (await service.ChangeNameAsync(PLAYER, name, Ct))
            .Should()
            .Be(PaidNameChangeResultType.InvalidName);

        _world.Fakes.Log.Of(nameof(IPlayerWalletGrain.TryDebitAsync)).Should().BeEmpty();
    }

    [Fact]
    public async Task Another_players_name_is_in_use_and_their_reserved_name_is_reserved()
    {
        var service = await ServiceAsync();

        _world.Db.Insert(new PlayerReservedNameEntity { PlayerEntityId = OTHER, Name = "OldBill" });

        (await service.ChangeNameAsync(PLAYER, "bill", Ct))
            .Should()
            .Be(PaidNameChangeResultType.NameInUse);
        (await service.ChangeNameAsync(PLAYER, "OLDBILL", Ct))
            .Should()
            .Be(PaidNameChangeResultType.NameReserved);
        (await RowAsync(PLAYER)).Name.Should().Be("Hutch");
    }

    [Fact]
    public async Task Standing_comes_before_the_price_banned_first_then_no_club()
    {
        var service = await ServiceAsync(new NameChangeConfig { CreditsPrice = 25 });

        Club(false);
        (await service.ChangeNameAsync(PLAYER, "Hutchy", Ct))
            .Should()
            .Be(PaidNameChangeResultType.NoClub);

        Permitted(false);
        (await service.ChangeNameAsync(PLAYER, "Hutchy", Ct))
            .Should()
            .Be(PaidNameChangeResultType.Banned);

        _world.Fakes.Log.Of(nameof(IPlayerWalletGrain.TryDebitAsync)).Should().BeEmpty();
    }

    [Fact]
    public async Task Taking_back_a_reserved_name_leaves_the_list_with_the_name_just_left()
    {
        var service = await ServiceAsync(new NameChangeConfig { ReservedNamesLimit = 1 });

        await service.ChangeNameAsync(PLAYER, "Hutchy", Ct);
        await ResetCooldownAsync();

        (await service.ChangeNameAsync(PLAYER, "hutch", Ct))
            .Should()
            .Be(PaidNameChangeResultType.Success, "at the limit, a name taken back frees a place");

        (await RowAsync(PLAYER)).Name.Should().Be("hutch");
        (await service.GetReservedNamesAsync(PLAYER, Ct))
            .Select(x => x.Name)
            .Should()
            .Equal("Hutchy");
    }

    [Fact]
    public async Task A_change_of_case_reserves_nothing()
    {
        var service = await ServiceAsync();

        (await service.ChangeNameAsync(PLAYER, "HUTCH", Ct))
            .Should()
            .Be(PaidNameChangeResultType.Success);

        (await RowAsync(PLAYER)).Name.Should().Be("HUTCH");
        (await service.GetReservedNamesAsync(PLAYER, Ct)).Should().BeEmpty();
        (await service.ChangeNameAsync(PLAYER, "HUTCH", Ct))
            .Should()
            .Be(PaidNameChangeResultType.NotAllowed, "it is the name they have");
    }

    [Fact]
    public async Task A_released_name_is_anyones_again_and_only_its_holder_releases_it()
    {
        var service = await ServiceAsync();

        await service.ChangeNameAsync(PLAYER, "Hutchy", Ct);
        var reserved = (await service.GetReservedNamesAsync(PLAYER, Ct)).Single();

        (await service.ReleaseReservedNameAsync(OTHER, reserved.Id, Ct)).Should().BeEmpty();
        (await HolderAsync("hutch")).Should().Be(PLAYER, "it is not the other player's");

        (await service.ReleaseReservedNameAsync(PLAYER, reserved.Id, Ct)).Should().BeEmpty();
        (await HolderAsync("hutch")).Should().BeNull();
    }

    [Fact]
    public async Task The_name_check_answers_a_free_name_available_to_a_player_who_may_change_now()
    {
        var service = await ServiceAsync(new NameChangeConfig { ReservedNamesLimit = 1 });
        var onboarding = new PlayerOnboardingService(
            _world.Db,
            _world.Fakes.Create<IGrainFactory>(),
            new PassThroughWordFilter(),
            Options.Create(new OnboardingConfig { Enabled = true }),
            new Turbo.Players.Accounts.PlayerNamePolicy(Options.Create(new PlayerConfig())),
            service
        );

        (await onboarding.CheckNameAsync(PLAYER, "Hutchy", Ct))
            .Result.Should()
            .Be(NameCheckResult.Available);

        await service.ChangeNameAsync(PLAYER, "Hutchy", Ct);

        (await onboarding.CheckNameAsync(PLAYER, "Hutchier", Ct))
            .Result.Should()
            .Be(NameCheckResult.ChangeNotAllowed, "the wait and the limit stand in the way now");
        (await onboarding.CheckNameAsync(OTHER, "hutch", Ct))
            .Result.Should()
            .Be(NameCheckResult.Taken, "a reserved name is taken for everyone else");
    }

    [Fact]
    public async Task A_rename_tells_the_inventory_the_rooms_that_know_the_name_and_the_navigator()
    {
        _world.AddRoom(ROOM, PLAYER);
        _world.AddRoom(ROOM + 1, OTHER);
        _world.AddRoom(ROOM + 2, OTHER);
        _world.AddDefinition(CHAIR, "chair", "default_floor");
        _world.AddFurni(900, PLAYER, CHAIR, ROOM + 1);
        _world.AddFurni(901, PLAYER, CHAIR, ROOM + 2);
        _world.Fakes.Handlers[nameof(IRoomDirectoryGrain.GetActiveAmongAsync)] = call =>
            Task.FromResult(
                ((IReadOnlyCollection<RoomId>)call.Args[0]!)
                    .Where(x => x.Value != ROOM + 2)
                    .ToImmutableArray()
            );
        var service = await ServiceAsync();

        await service.ChangeNameAsync(PLAYER, "Hutchy", Ct);

        _world
            .Fakes.Log.Of(nameof(IInventoryGrain.OnOwnerRenamedAsync))
            .Should()
            .ContainSingle()
            .Which.Key.Should()
            .Be((long)PLAYER);
        _world
            .Fakes.Log.Of(nameof(IRoomGrain.OnPlayerRenamedAsync))
            .Select(x => ((long)x.Key!, (string)x.Args[1]!))
            .Should()
            .BeEquivalentTo([((long)ROOM, "Hutchy"), ((long)(ROOM + 1), "Hutchy")]);
        (
            (IReadOnlyCollection<string>)
                _world
                    .Fakes.Log.Of(nameof(IRoomDirectoryGrain.PublishListingChangesAsync))
                    .Single()
                    .Args[0]!
        )
            .Should()
            .Contain([
                NavigatorListingKeys.Owner(PLAYER),
                NavigatorListingKeys.Room(new RoomId(ROOM)),
                NavigatorListingKeys.SEARCH,
            ])
            .And.NotContain(NavigatorListingKeys.Room(new RoomId(ROOM + 1)));
    }

    private async Task<IPlayerNameChangeService> ServiceAsync(NameChangeConfig? rules = null)
    {
        var config = new PlayerConfig
        {
            BlockedNames = ["Admin"],
            NameChange = rules ?? new NameChangeConfig { CooldownDays = 0 },
        };
        var grain = GrainHarness.Create<PlayerGrain>(_world.Fakes, _world.Db, PLAYER);

        GrainHarness.Replace(grain, config);
        await ((Grain)grain).OnActivateAsync(Ct);
        _world.Fakes.Instances[(typeof(IPlayerGrain), (long)PLAYER)] = grain;

        return new PlayerNameChangeService(
            _world.Db,
            Options.Create(config),
            _world.Fakes.Create<IGrainFactory>(),
            new PassThroughWordFilter(),
            new Turbo.Players.Accounts.PlayerNamePolicy(Options.Create(config)),
            NullLogger<PlayerNameChangeService>.Instance
        );
    }

    private void Permitted(bool permitted) =>
        _world.Fakes.Handlers["HasAsync"] = call =>
            Task.FromResult(!Equals(call.Args[0], PermissionNodes.NAME_CHANGE) || permitted);

    private void Club(bool member) =>
        _world.Fakes.Handlers["HasActiveAsync"] = _ => Task.FromResult(member);

    private async Task<PlayerEntity> RowAsync(int playerId)
    {
        await using var db = await _world.Db.CreateDbContextAsync(Ct);

        return await db.Players.AsNoTracking().SingleAsync(x => x.Id == playerId, Ct);
    }

    private async Task<int?> HolderAsync(string name)
    {
        await using var db = await _world.Db.CreateDbContextAsync(Ct);

        return await db.FindNameHolderAsync(PlayerNames.Key(name), Ct);
    }

    /// <summary>The last change long enough ago for any wait.</summary>
    private async Task ResetCooldownAsync()
    {
        await using var db = await _world.Db.CreateDbContextAsync(Ct);

        await db
            .Players.Where(x => x.Id == PLAYER)
            .ExecuteUpdateAsync(
                up => up.SetProperty(x => x.NameChangedAt, DateTime.UtcNow.AddYears(-1)),
                Ct
            );
    }
}
