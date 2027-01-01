using System.Runtime.CompilerServices;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Achievements.Grains;
using Turbo.Database.Entities.Players;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Bots.Snapshots;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Quest;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Quests.Enums;
using Turbo.Primitives.Quests.Grains;
using Turbo.Primitives.Quests.RewardTracks;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Quests;

/// <summary>
/// A player's reward track as the AS3 RewardTrack classes read it: a task's count crossing a
/// level's count adds that level's points (RewardTrackProgress, 844), a prize is claimable when
/// not premium-locked and within the points (RewardTrackClaimResult, 3381, codes 0-8), and
/// premium is bought with its costs and gives its instant points (917, codes 0-9). The levels
/// 1 / 5 / 20 for 10 / 20 / 30 points are those of Habbo's "Visit rooms" (official capture).
/// </summary>
public sealed class RewardTrackTests : IDisposable
{
    private const string TRACK = "introduction";

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();

    private RewardTrackConfig _config = new()
    {
        Tracks =
        [
            new()
            {
                Id = TRACK,
                Premium = new()
                {
                    TaskPointsBoost = 1.5,
                    InstantPoints = 100,
                    CostCredits = 10,
                },
                Tasks =
                [
                    new()
                    {
                        Id = "visit_rooms",
                        ActionType = RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM,
                        Levels =
                        [
                            new() { RequiredCount = 1, Points = 10 },
                            new() { RequiredCount = 5, Points = 20 },
                            new() { RequiredCount = 20, Points = 30 },
                        ],
                    },
                    new()
                    {
                        Id = "change_outfit",
                        ActionType = RewardTrackActionTypes.CHANGE_FIGURE,
                        Levels =
                        [
                            new() { RequiredCount = 1, Points = 10 },
                            new()
                            {
                                RequiredCount = 2,
                                Points = 40,
                                Premium = true,
                            },
                        ],
                    },
                    new()
                    {
                        Id = "premium_wave",
                        ActionType = RewardTrackActionTypes.WAVE,
                        Premium = true,
                        Levels = [new() { RequiredCount = 1, Points = 50 }],
                    },
                ],
                Prizes =
                [
                    new()
                    {
                        Id = "duckets",
                        RequiredPoints = 10,
                        RewardTypeId = "0",
                        Amount = 5,
                    },
                    new()
                    {
                        Id = "badge",
                        RequiredPoints = 10,
                        ProductType = ProductDisplayType.Badge,
                        RewardTypeId = "RT_INTRO",
                        Premium = true,
                    },
                    new()
                    {
                        Id = "far",
                        RequiredPoints = 1000,
                        RewardTypeId = "0",
                    },
                ],
            },
        ],
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RewardTrackTests()
    {
        _fakes.Handlers["ChargeAsync"] = _ => Task.FromResult(WalletDebitResult.Success());
        _db.Insert(
            new PlayerEntity
            {
                Id = 1,
                Name = "reward-track",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task The_tracks_are_sent_with_the_players_progress()
    {
        var grain = await GrainAsync();
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);

        await (await GrainAsync()).SendTracksAsync(Ct);

        var sent = Single<RewardTracksMessageComposer>();
        sent.Disabled.Should().BeFalse();
        var track = sent.Tracks.Should().ContainSingle().Subject;
        track.Points.Should().Be(10);
        track.PremiumConfig!.CostCredits.Should().Be(10);
        track.Premium.Should().BeFalse();
        track.Tasks.Select(x => (x.Id, x.ProgressCount)).Should().Contain(("visit_rooms", 1));
        track
            .Prizes.Select(x => (x.Id, x.Available, x.Claimed))
            .Should()
            .Equal(("duckets", true, false), ("badge", false, false), ("far", false, false));
    }

    [Fact]
    public async Task Each_room_counts_once_and_each_level_reached_adds_its_points()
    {
        var grain = await GrainAsync();

        foreach (var room in new[] { "1", "1", "2", "3", "4", "5" })
            await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, room, Ct);

        _fakes
            .Sent<RewardTrackProgressMessageComposer>()
            .Select(x => (x.TaskId, x.ProgressCount, x.Points))
            .Should()
            .Equal(
                ("visit_rooms", 1, 10),
                ("visit_rooms", 2, 10),
                ("visit_rooms", 3, 10),
                ("visit_rooms", 4, 10),
                ("visit_rooms", 5, 30)
            );
    }

    [Fact]
    public async Task A_task_stops_counting_at_its_last_level()
    {
        var grain = await GrainAsync();

        foreach (var room in Enumerable.Range(1, 22))
            await grain.RecordActionAsync(
                RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM,
                room.ToString(),
                Ct
            );

        var last = _fakes.Sent<RewardTrackProgressMessageComposer>().ToList();
        last.Should().HaveCount(20);
        last[^1].Points.Should().Be(60);
    }

    [Fact]
    public async Task Premium_costs_its_price_once_and_leaves_no_charge_open()
    {
        var wallet = await TestWallet.CreateAsync(_fakes, _db, 1, credits: 30, diamonds: 0, Ct);
        var grain = await GrainAsync();

        await grain.PurchasePremiumAsync(TRACK, Ct);
        await grain.PurchasePremiumAsync(TRACK, Ct);

        wallet.Credits.Should().Be(20);
        wallet.OpenCharges().Should().BeEmpty();
    }

    [Fact]
    public async Task Premium_tasks_and_levels_count_only_for_a_premium_owner()
    {
        var grain = await GrainAsync();

        await grain.RecordActionAsync(RewardTrackActionTypes.WAVE, "", Ct);
        await grain.RecordActionAsync(RewardTrackActionTypes.CHANGE_FIGURE, "", Ct);
        await grain.RecordActionAsync(RewardTrackActionTypes.CHANGE_FIGURE, "", Ct);

        _fakes
            .Sent<RewardTrackProgressMessageComposer>()
            .Select(x => (x.TaskId, x.ProgressCount, x.Points))
            .Should()
            .Equal(("change_outfit", 1, 10), ("change_outfit", 2, 10));
    }

    [Fact]
    public async Task Buying_premium_debits_its_cost_and_gives_its_points_and_passed_premium_levels()
    {
        var grain = await GrainAsync();
        await grain.RecordActionAsync(RewardTrackActionTypes.CHANGE_FIGURE, "", Ct);
        await grain.RecordActionAsync(RewardTrackActionTypes.CHANGE_FIGURE, "", Ct);

        await grain.PurchasePremiumAsync(TRACK, Ct);
        await grain.PurchasePremiumAsync(TRACK, Ct);

        var debit = _fakes.Log.Of("ChargeAsync").Should().ContainSingle().Subject;
        ((List<WalletDebitRequest>)debit.Args[0]!)
            .Should()
            .Equal(new WalletDebitRequest { CurrencyKind = CurrencyKind.Credits, Amount = 10 });
        // The premium is a spend of its own, apart from the prizes the track pays.
        ((MovementCause)debit.Args[2]!)
            .Should()
            .Match<MovementCause>(x =>
                x.Cause == MovementCauses.REWARD_TRACK_PREMIUM && x.CauseRef == TRACK
            );
        // 10 earned, 100 instant, the passed premium level's 40 boosted by 1.5.
        _fakes
            .Sent<RewardTrackPremiumPurchaseResultMessageComposer>()
            .Select(x => (x.Result, x.Points))
            .Should()
            .Equal(
                (RewardTrackPremiumResult.Success, 170),
                (RewardTrackPremiumResult.AlreadyOwned, 170)
            );
    }

    [Fact]
    public async Task A_premium_owner_gets_task_points_boosted_and_premium_tasks()
    {
        var grain = await GrainAsync();
        await grain.PurchasePremiumAsync(TRACK, Ct);

        await grain.RecordActionAsync(RewardTrackActionTypes.WAVE, "", Ct);

        Single<RewardTrackProgressMessageComposer>().Points.Should().Be(100 + 75);
    }

    [Fact]
    public async Task Too_few_credits_for_premium_is_code_7_and_changes_nothing()
    {
        _fakes.Handlers["ChargeAsync"] = _ =>
            Task.FromResult(
                WalletDebitResult.InsufficientBalance(
                    new WalletDebitFailure { CurrencyKind = CurrencyKind.Credits, Amount = 10 }
                )
            );
        var grain = await GrainAsync();

        await grain.PurchasePremiumAsync(TRACK, Ct);
        await grain.SendTracksAsync(Ct);

        Single<RewardTrackPremiumPurchaseResultMessageComposer>()
            .Result.Should()
            .Be(RewardTrackPremiumResult.NotEnoughCredits);
        Single<RewardTracksMessageComposer>().Tracks[0].Premium.Should().BeFalse();
    }

    [Fact]
    public async Task Too_few_diamonds_for_premium_is_code_8()
    {
        _fakes.Handlers["ChargeAsync"] = _ =>
            Task.FromResult(
                WalletDebitResult.InsufficientBalance(
                    new WalletDebitFailure
                    {
                        CurrencyKind = CurrencyKind.ActivityPoints((int)ActivityPointType.Diamonds),
                        Amount = 10,
                    }
                )
            );
        var grain = await GrainAsync();

        await grain.PurchasePremiumAsync(TRACK, Ct);

        Single<RewardTrackPremiumPurchaseResultMessageComposer>()
            .Result.Should()
            .Be(RewardTrackPremiumResult.NotEnoughDiamonds);
    }

    [Fact]
    public async Task A_track_without_premium_answers_code_4_and_an_unknown_one_code_2()
    {
        _config.Tracks[0].Premium = null;
        var grain = await GrainAsync();

        await grain.PurchasePremiumAsync(TRACK, Ct);
        await grain.PurchasePremiumAsync("nope", Ct);

        _fakes
            .Sent<RewardTrackPremiumPurchaseResultMessageComposer>()
            .Select(x => x.Result)
            .Should()
            .Equal(RewardTrackPremiumResult.NotConfigured, RewardTrackPremiumResult.TrackNotFound);
    }

    [Fact]
    public async Task Claims_are_checked_in_the_clients_order_and_pay_out_once()
    {
        var grain = await GrainAsync();

        await grain.ClaimPrizeAsync(TRACK, "duckets", Ct);
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);
        await grain.ClaimPrizeAsync(TRACK, "duckets", Ct);
        await grain.ClaimPrizeAsync(TRACK, "duckets", Ct);
        await grain.ClaimPrizeAsync(TRACK, "badge", Ct);
        await grain.ClaimPrizeAsync(TRACK, "nope", Ct);
        await grain.ClaimPrizeAsync("nope", "duckets", Ct);

        _fakes
            .Sent<RewardTrackClaimResultMessageComposer>()
            .Select(x => x.Result)
            .Should()
            .Equal(
                RewardTrackClaimResult.NotEnoughPoints,
                RewardTrackClaimResult.Success,
                RewardTrackClaimResult.AlreadyClaimed,
                RewardTrackClaimResult.PremiumRequired,
                RewardTrackClaimResult.PrizeNotFound,
                RewardTrackClaimResult.TrackNotFound
            );
        var credit = _fakes.Log.Of("CreditAsync").Should().ContainSingle().Subject;
        credit.Args[0].Should().Be(CurrencyKind.ActivityPoints(0));
        credit.Args[1].Should().Be(5);
        credit.Args[2].Should().Be("rewardtrack:introduction:duckets");
    }

    [Fact]
    public async Task A_furniture_prize_named_by_sprite_gives_the_hotels_furni_with_that_sprite()
    {
        // Habbo's prizes name a furni by its sprite (free_010: sprite 1534, ten of them).
        _config
            .Tracks[0]
            .Prizes.Add(
                new()
                {
                    Id = "free_010",
                    RequiredPoints = 10,
                    ProductType = ProductDisplayType.FloorItem,
                    RewardTypeId = "1534",
                    Amount = 2,
                }
            );

        var definitions = _fakes.Create<IFurnitureDefinitionProvider>();
        _fakes.Handlers["TryGetDefinitionBySprite"] = call =>
            (ProductType)call.Args[0]! == ProductType.Floor && (int)call.Args[1]! == 1534
                ? Definition(77)
                : null;
        _fakes.Handlers["GrantFurnitureAsync"] = _ =>
            Task.FromResult<FurnitureItemSnapshot?>(
                (FurnitureItemSnapshot)
                    RuntimeHelpers.GetUninitializedObject(typeof(FurnitureItemSnapshot))
            );

        var grain = await GrainAsync();
        GrainHarness.Replace<IFurnitureDefinitionProvider>(grain, definitions);
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);
        await grain.ClaimPrizeAsync(TRACK, "free_010", Ct);

        _fakes.Log.Of("GrantFurnitureAsync").Select(x => x.Args[0]).Should().Equal(77, 77);
        _fakes
            .Sent<RewardTrackClaimResultMessageComposer>()
            .Single()
            .Result.Should()
            .Be(RewardTrackClaimResult.Success);
    }

    private static FurnitureDefinitionSnapshot Definition(int id)
    {
        var definition = (FurnitureDefinitionSnapshot)
            RuntimeHelpers.GetUninitializedObject(typeof(FurnitureDefinitionSnapshot)) with
        {
            Id = id,
        };

        return definition;
    }

    [Fact]
    public async Task A_furniture_prize_that_fails_part_way_gives_only_the_rest_when_claimed_again()
    {
        _config
            .Tracks[0]
            .Prizes.Add(
                new()
                {
                    Id = "chairs",
                    RequiredPoints = 10,
                    ProductType = ProductDisplayType.FloorItem,
                    FurnitureDefinitionId = 42,
                    Amount = 3,
                }
            );

        var given = 0;
        var failed = false;

        _fakes.Handlers["GrantFurnitureAsync"] = _ =>
        {
            // The second item fails once, as a database timeout would.
            if (given == 1 && !failed)
            {
                failed = true;

                throw new TimeoutException("inventory did not answer");
            }

            given++;

            return Task.FromResult<FurnitureItemSnapshot?>(
                (FurnitureItemSnapshot)
                    RuntimeHelpers.GetUninitializedObject(typeof(FurnitureItemSnapshot))
            );
        };

        var grain = await GrainAsync();
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);

        var first = () => grain.ClaimPrizeAsync(TRACK, "chairs", Ct);
        await first.Should().ThrowAsync<TimeoutException>();

        await grain.ClaimPrizeAsync(TRACK, "chairs", Ct);
        await grain.ClaimPrizeAsync(TRACK, "chairs", Ct);

        given.Should().Be(3, "the prize is three chairs, however many tries it took");
        _fakes
            .Sent<RewardTrackClaimResultMessageComposer>()
            .Select(x => x.Result)
            .Should()
            .Equal(RewardTrackClaimResult.Success, RewardTrackClaimResult.AlreadyClaimed);
    }

    [Fact]
    public async Task A_premium_prize_is_given_once_premium_is_owned()
    {
        var grain = await GrainAsync();
        await grain.PurchasePremiumAsync(TRACK, Ct);

        await grain.ClaimPrizeAsync(TRACK, "badge", Ct);

        Single<RewardTrackClaimResultMessageComposer>()
            .Result.Should()
            .Be(RewardTrackClaimResult.Success);
        _fakes.Log.Of("GiveBadgeAsync").Single().Args[0].Should().Be("RT_INTRO");
    }

    [Fact]
    public async Task A_habbicon_prize_gives_the_habbicon()
    {
        // Habbo's free_001: Habbicon 28.
        AddPrize(
            new()
            {
                Id = "free_001",
                ProductType = ProductDisplayType.Habbicon,
                RewardTypeId = "28",
            }
        );
        _fakes.Handlers["GiveAsync"] = _ => Task.FromResult(true);

        var grain = await GrainAsync();
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);
        await grain.ClaimPrizeAsync(TRACK, "free_001", Ct);

        _fakes.Log.Of("GiveAsync").Single().Args[0].Should().Be(28);
        Single<RewardTrackClaimResultMessageComposer>()
            .Result.Should()
            .Be(RewardTrackClaimResult.Success);
    }

    [Fact]
    public async Task A_pet_prize_creates_the_pet_of_its_figure_with_the_hotels_breed()
    {
        // Habbo's free_008: pet type 1, figure "1 0 ABABAB".
        AddPrize(
            new()
            {
                Id = "free_008",
                ProductType = ProductDisplayType.Pet,
                RewardTypeId = "1",
                ExtraParams = "1 0 ABABAB",
            }
        );
        _fakes.Handlers["TryGetPalette"] = call =>
            (int)call.Args[0]! == 1 && (int)call.Args[1]! == 0
                ? new PetBreedSnapshot
                {
                    TypeId = 1,
                    BreedId = 3,
                    PaletteId = 0,
                    RarityLevel = 2,
                    Sellable = true,
                    Rare = false,
                    ColorTag = -1,
                }
                : null;
        _fakes.Handlers["CreatePetAsync"] = _ =>
            Task.FromResult<PetSnapshot?>(
                (PetSnapshot)RuntimeHelpers.GetUninitializedObject(typeof(PetSnapshot))
            );

        var grain = await GrainAsync();
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);
        await grain.ClaimPrizeAsync(TRACK, "free_008", Ct);

        _fakes
            .Log.Of("CreatePetAsync")
            .Single()
            .Args.Take(6)
            .Should()
            .Equal(_config.PetPrizeName, 1, 0, 3, "ABABAB", 2);
        Single<RewardTrackClaimResultMessageComposer>()
            .Result.Should()
            .Be(RewardTrackClaimResult.Success);
    }

    [Fact]
    public async Task A_pet_prize_of_a_palette_the_hotel_lacks_is_refused_with_code_7()
    {
        AddPrize(
            new()
            {
                Id = "pet",
                ProductType = ProductDisplayType.Pet,
                ExtraParams = "1 0 ABABAB",
            }
        );

        var grain = await GrainAsync();
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);
        await grain.ClaimPrizeAsync(TRACK, "pet", Ct);

        _fakes.Log.Of("CreatePetAsync").Should().BeEmpty();
        Single<RewardTrackClaimResultMessageComposer>()
            .Result.Should()
            .Be(RewardTrackClaimResult.Failed);
    }

    [Fact]
    public async Task A_bot_prize_creates_a_bot_with_its_look()
    {
        // Habbo's premium_011: a GENERIC bot, its look in the extra parameters.
        const string look = "hr-3020-34.hd-3091-2.ch-225-92";
        AddPrize(
            new()
            {
                Id = "premium_011",
                ProductType = ProductDisplayType.Bot,
                RewardTypeId = "GENERIC",
                ExtraParams = look,
            }
        );
        _fakes.Handlers["CreateBotAsync"] = _ =>
            Task.FromResult<BotSnapshot?>(
                (BotSnapshot)RuntimeHelpers.GetUninitializedObject(typeof(BotSnapshot))
            );

        var grain = await GrainAsync();
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);
        await grain.ClaimPrizeAsync(TRACK, "premium_011", Ct);

        var created = _fakes.Log.Of("CreateBotAsync").Single();
        created.Args[0].Should().Be(_config.BotPrizeName);
        created.Args[2].Should().Be(look);
        Single<RewardTrackClaimResultMessageComposer>()
            .Result.Should()
            .Be(RewardTrackClaimResult.Success);
    }

    [Fact]
    public async Task Wired_progress_adds_or_sets_a_tasks_count_forward_to_its_last_level()
    {
        var grain = await GrainAsync();

        (await grain.ProgressTaskAsync(TRACK, "visit_rooms", 5, add: false, Ct)).Should().BeTrue();
        (await grain.ProgressTaskAsync(TRACK, "visit_rooms", 2, add: false, Ct))
            .Should()
            .BeFalse("a set below the count leaves it");
        (await grain.ProgressTaskAsync(TRACK, "visit_rooms", 100, add: true, Ct)).Should().BeTrue();
        (await grain.ProgressTaskAsync(TRACK, "premium_wave", 1, add: true, Ct))
            .Should()
            .BeFalse("a premium task counts only for a premium owner");
        (await grain.ProgressTaskAsync(TRACK, "nope", 1, add: true, Ct)).Should().BeFalse();

        _fakes
            .Sent<RewardTrackProgressMessageComposer>()
            .Select(x => (x.ProgressCount, x.Points))
            .Should()
            .Equal((5, 30), (20, 60));
    }

    [Fact]
    public async Task Wired_reset_takes_the_track_back_to_the_start_and_reloads_it()
    {
        var grain = await GrainAsync();
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);
        await grain.ClaimPrizeAsync(TRACK, "duckets", Ct);

        (await grain.ResetTrackAsync(TRACK, Ct)).Should().BeTrue();

        var sent = _fakes.Sent<RewardTracksMessageComposer>().Should().ContainSingle().Subject;
        sent.Reload.Should().BeTrue();
        sent.Tracks[0].Points.Should().Be(0);
        sent.Tracks[0].Tasks[0].ProgressCount.Should().Be(0);
        sent.Tracks[0].Prizes[0].Claimed.Should().BeFalse();
        (await grain.ResetTrackAsync("unknown", Ct)).Should().BeFalse();
    }

    private void AddPrize(RewardTrackPrizeDefinition prize)
    {
        prize.RequiredPoints = 10;
        _config.Tracks[0].Prizes.Add(prize);
    }

    [Fact]
    public async Task A_track_out_of_its_dates_is_not_sent_counts_nothing_and_gives_nothing()
    {
        _config.Tracks[0].EndsAt = DateTime.UtcNow.AddMinutes(-1);
        var grain = await GrainAsync();

        await grain.SendTracksAsync(Ct);
        await grain.RecordActionAsync(RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, "7", Ct);
        await grain.ClaimPrizeAsync(TRACK, "duckets", Ct);

        Single<RewardTracksMessageComposer>().Tracks.Should().BeEmpty();
        _fakes.Sent<RewardTrackProgressMessageComposer>().Should().BeEmpty();
        Single<RewardTrackClaimResultMessageComposer>()
            .Result.Should()
            .Be(RewardTrackClaimResult.TrackNotFound);
    }

    [Fact]
    public async Task Staff_changing_the_tracks_sends_them_again_marked_reload()
    {
        var grain = await GrainAsync();

        await grain.ReloadTracksAsync(Ct);

        var sent = Single<RewardTracksMessageComposer>();
        sent.Reload.Should().BeTrue();
        sent.Tracks.Should().ContainSingle().Which.Id.Should().Be(TRACK);
    }

    [Fact]
    public async Task Disabled_tracks_are_sent_as_disabled_and_refuse_claims_with_code_1()
    {
        _config.Enabled = false;
        var grain = await GrainAsync();

        await grain.SendTracksAsync(Ct);
        await grain.ClaimPrizeAsync(TRACK, "duckets", Ct);

        Single<RewardTracksMessageComposer>()
            .Should()
            .Match<RewardTracksMessageComposer>(x => x.Disabled && x.Tracks.IsEmpty);
        Single<RewardTrackClaimResultMessageComposer>()
            .Result.Should()
            .Be(RewardTrackClaimResult.Disabled);
    }

    [Fact]
    public void The_hotels_facts_count_the_tasks_configured_for_them()
    {
        var listener = new RewardTrackFactListener(
            Options.Create(_config),
            Store(),
            _fakes.Create<Orleans.IGrainFactory>(),
            NullLogger<RewardTrackFactListener>.Instance
        );

        listener.OnFactRecorded(1, Fact(AchievementSources.VISIT, "7"));
        listener.OnFactRecorded(1, Fact(AchievementSources.FIGURE, ""));
        listener.OnFactRecorded(1, Fact(AchievementSources.RESPECT_GIVEN, ""));

        _fakes
            .Log.Of("RecordActionAsync")
            .Select(x => (x.Args[0], x.Args[1]))
            .Should()
            .Equal(
                ((object?)RewardTrackActionTypes.ENTER_OTHER_USERS_ROOM, (object?)"7"),
                ((object?)RewardTrackActionTypes.CHANGE_FIGURE, (object?)"")
            );
    }

    [Fact]
    public async Task A_players_wave_in_a_room_counts_and_wired_or_other_expressions_do_not()
    {
        var listener = new RewardTrackRoomListener(
            Options.Create(_config),
            Store(),
            _fakes.Create<Orleans.IGrainFactory>(),
            NullLogger<RewardTrackRoomListener>.Instance
        );

        Turbo.Primitives.Rooms.Events.Avatar.AvatarPerformsActionEvent Act(
            Turbo.Primitives.Action.ActionContext by,
            AvatarActionType type,
            int value
        ) =>
            new()
            {
                RoomId = 7,
                CausedBy = by,
                ObjectId = 1,
                ActionType = type,
                Value = value,
            };

        var player = Turbo.Primitives.Action.ActionContext.CreateForPlayer(1, 7);

        await listener.OnRoomEventAsync(
            Act(player, AvatarActionType.Expression, (int)AvatarExpressionType.Wave),
            Ct
        );
        await listener.OnRoomEventAsync(
            Act(player, AvatarActionType.Expression, (int)AvatarExpressionType.Laugh),
            Ct
        );
        await listener.OnRoomEventAsync(
            Act(
                Turbo.Primitives.Action.ActionContext.CreateForWired(7),
                AvatarActionType.Expression,
                (int)AvatarExpressionType.Wave
            ),
            Ct
        );
        // A dance counts as "dance", which no task of this track counts.
        await listener.OnRoomEventAsync(Act(player, AvatarActionType.Dance, 1), Ct);

        _fakes
            .Log.Of("RecordActionAsync")
            .Select(x => x.Args[0])
            .Should()
            .Equal(RewardTrackActionTypes.WAVE);
        RewardTrackRoomListener
            .ActionTypeOf(Act(player, AvatarActionType.Dance, 1))
            .Should()
            .Be(RewardTrackActionTypes.DANCE);
        RewardTrackRoomListener
            .ActionTypeOf(Act(player, AvatarActionType.Dance, 0))
            .Should()
            .BeNull("stopping a dance is not dancing");
        RewardTrackRoomListener
            .ActionTypeOf(
                new Turbo.Primitives.Rooms.Events.RoomItem.RoomItemPlacedEvent
                {
                    RoomId = 7,
                    ObjectId = 2,
                }
            )
            .Should()
            .Be(RewardTrackActionTypes.PLACE_ITEM);
    }

    [Fact]
    public void A_recorded_fact_reaches_the_listeners_even_when_no_achievement_counts_it()
    {
        var heard = new List<string>();
        _fakes.Handlers["get_Current"] = _ =>
            System.Collections.Immutable.ImmutableArray<AchievementDefinition>.Empty;
        var listeners = new AchievementFactListenerRegistry(
            NullLogger<AchievementFactListenerRegistry>.Instance
        );
        listeners.Register([new HeardListener(heard)]);
        var recorder = new AchievementFactRecorder(_fakes.Create<IAchievementCatalog>(), listeners);

        using var db = _db.CreateDbContext();
        recorder.Record(db, 1, Fact(AchievementSources.FIGURE, ""));

        heard.Should().Equal(AchievementSources.FIGURE);
    }

    private async Task<IPlayerRewardTrackGrain> GrainAsync()
    {
        var grain = GrainHarness.Create<PlayerRewardTrackGrain>(_fakes, _db);
        GrainHarness.Replace<RewardTrackConfig>(grain, _config);
        GrainHarness.Replace<IRewardTrackStore>(grain, Store());
        GrainHarness.Replace<IPetBreedProvider>(grain, _fakes.Create<IPetBreedProvider>());
        await ((Orleans.Grain)grain).OnActivateAsync(Ct);

        return (IPlayerRewardTrackGrain)grain;
    }

    private ListRewardTrackStore Store() => new(() => _config.Tracks);

    private static AchievementFact Fact(string source, string value) =>
        new()
        {
            OperationId = Guid.NewGuid().ToString("N"),
            Source = source,
            Value = value,
            OccurredAtUtc = DateTime.UtcNow,
        };

    private T Single<T>()
        where T : IComposer => _fakes.Sent<T>().Should().ContainSingle().Subject;

    private sealed class HeardListener(List<string> heard) : IAchievementFactListener
    {
        public void OnFactRecorded(
            Turbo.Primitives.Players.PlayerId playerId,
            AchievementFact fact
        ) => heard.Add(fact.Source);
    }
}
