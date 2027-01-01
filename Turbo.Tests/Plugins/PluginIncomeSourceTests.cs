using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Catalog.Configuration;
using Turbo.Catalog.Vault;
using Turbo.Database.Entities.Players;
using Turbo.Plugins;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Vault;
using Turbo.Primitives.Vault.Enums;
using Turbo.Testing;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// Earnings a plugin keeps for players wait in the earnings vault beside the hotel's own: its
/// public <see cref="IIncomeRewardSource"/> is found as it loads into a running hotel, is listed
/// and claimed from then on, and is gone once it is unloaded. The vault here is made before the
/// plugin loads, as the hotel's is.
/// </summary>
public sealed class PluginIncomeSourceTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly CapturingLogger<IncomeRewardService> _log = new(keepExceptions: false);
    private readonly PluginTestHost _host;
    private readonly PluginManager _manager;
    private readonly IncomeRewardService _vault;
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-plugin-income-" + Guid.NewGuid().ToString("N")
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PluginIncomeSourceTests()
    {
        _host = new PluginTestHost(_db, _fakes);
        _manager = _host.Manager(_folder);
        _vault = new IncomeRewardService(
            _host.IncomeSources,
            _db,
            _fakes.Create<IGrainFactory>(),
            TimeProvider.System,
            Options.Create(new CatalogConfig()),
            _log
        );
    }

    public void Dispose()
    {
        _db.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task A_plugins_earnings_are_in_the_vault_from_its_load_to_its_unload()
    {
        var alice = _host.Hotel.Players.Add("Alice");
        var bob = _host.Hotel.Players.Add("Bob");

        (await WaitingAsync(alice)).Should().BeEmpty();

        PluginBuilder.Write(_folder, "arcade", PAYS);
        await _manager.LoadAllAsync(ct: Ct);

        var inspected = _manager.ContributionsOf("arcade")!;
        inspected.State.Should().Be(PluginStateType.Loaded, inspected.Error);
        inspected
            .Items.Should()
            .Contain(
                new PluginContribution(
                    PluginContributionKinds.INCOME_REWARD_SOURCE,
                    "ArcadeEarnings",
                    "Games"
                )
            );

        (await WaitingAsync(alice)).Should().Equal((VaultRewardCategoryType.Games, 25));
        (await _vault.ClaimAsync(alice.Id, VaultRewardCategoryType.Games, Ct)).Should().BeTrue();
        _host.Hotel.Wallet.Balance(alice.Id, "credits").Should().Be(25);
        (await WaitingAsync(alice)).Should().BeEmpty();
        (await WaitingAsync(bob)).Should().Equal((VaultRewardCategoryType.Games, 25));

        await _manager.UnloadAllAsync(Ct);

        // Nothing pays the category any more, which the client is told as a claim that failed.
        (await WaitingAsync(bob)).Should().BeEmpty();
        (await _vault.ClaimAsync(bob.Id, VaultRewardCategoryType.Games, Ct)).Should().BeFalse();
        _host.Hotel.Wallet.Balance(bob.Id, "credits").Should().Be(0);
    }

    [Fact]
    public async Task A_source_that_throws_hides_and_holds_back_nobody_elses_earnings()
    {
        var alice = _host.Hotel.Players.Add("Alice");

        _db.Insert(
            new PlayerEntity
            {
                Id = alice.Id.Value,
                Name = "Alice",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _fakes.Handlers[nameof(IPlayerWalletGrain.CreditAsync)] = _ =>
            Task.FromResult(WalletCreditResult.Applied);

        PluginBuilder.Write(_folder, "broken", THROWS);
        PluginBuilder.Write(_folder, "arcade", PAYS, dependsOn: "broken");
        await _manager.LoadAllAsync(ct: Ct);
        await _vault.DepositQuietlyAsync(
            alice.Id,
            VaultRewardCategoryType.Achievements,
            VaultRewardType.Duckets,
            10,
            "ach:1",
            Ct
        );

        (await WaitingAsync(alice))
            .Should()
            .Equal((VaultRewardCategoryType.Achievements, 10), (VaultRewardCategoryType.Games, 25));

        // The claim is answered as failed, so the client gives its button back for another try.
        (await _vault.ClaimAsync(alice.Id, VaultRewardCategoryType.All, Ct)).Should().BeFalse();

        _host.Hotel.Wallet.Balance(alice.Id, "credits").Should().Be(25);
        _fakes.Log.Of(nameof(IPlayerWalletGrain.CreditAsync)).Should().ContainSingle();
        (await WaitingAsync(alice)).Should().BeEmpty();
        _log.AtLeast(LogLevel.Error)
            .Should()
            .HaveCount(3)
            .And.OnlyContain(x => x.Message.Contains("BrokenEarnings"));

        await _manager.UnloadAllAsync(Ct);
    }

    private async Task<List<(VaultRewardCategoryType, int)>> WaitingAsync(FakePlayer player) =>
        [
            .. (await _vault.GetRewardsAsync(player.Id, Ct)).Select(x =>
                (x.RewardCategory, x.Amount)
            ),
        ];

    private const string USINGS = """
        using System;
        using System.Collections.Concurrent;
        using System.Collections.Immutable;
        using System.Threading;
        using System.Threading.Tasks;
        using Turbo.Contracts.Hotel;
        using Turbo.Primitives.Players;
        using Turbo.Primitives.Players.Snapshots;
        using Turbo.Primitives.Vault;
        using Turbo.Primitives.Vault.Enums;

        """;

    /// <summary>25 credits wait for every player who has not claimed theirs.</summary>
    private const string PAYS =
        USINGS
        + """
            public sealed class ArcadeEarnings(IHotel hotel) : IIncomeRewardSource
            {
                private readonly ConcurrentDictionary<int, bool> _claimed = new();

                public VaultRewardCategoryType Category => VaultRewardCategoryType.Games;

                public Task<ImmutableArray<IncomeRewardSnapshot>> GetRewardsAsync(PlayerId player, CancellationToken ct) =>
                    Task.FromResult<ImmutableArray<IncomeRewardSnapshot>>(
                        _claimed.ContainsKey(player.Value)
                            ? []
                            :
                            [
                                new IncomeRewardSnapshot
                                {
                                    RewardCategory = Category,
                                    RewardType = VaultRewardType.Credits,
                                    Amount = 25,
                                    ProductCode = "",
                                },
                            ]
                    );

                public async Task<bool> ClaimAsync(PlayerId player, CancellationToken ct)
                {
                    var paid = await hotel.Wallet.CreditAsync(player, "credits", 25, $"arcade:{player.Value}", "arcade.win", ct);

                    if (paid == WalletOutcome.Refused)
                        return false;

                    _claimed[player.Value] = true;

                    return true;
                }
            }
            """;

    private const string THROWS =
        USINGS
        + """
            public sealed class BrokenEarnings : IIncomeRewardSource
            {
                public VaultRewardCategoryType Category => VaultRewardCategoryType.Games;

                public Task<ImmutableArray<IncomeRewardSnapshot>> GetRewardsAsync(PlayerId player, CancellationToken ct) =>
                    throw new InvalidOperationException("no earnings today");

                public Task<bool> ClaimAsync(PlayerId player, CancellationToken ct) =>
                    throw new InvalidOperationException("no earnings today");
            }
            """;
}
