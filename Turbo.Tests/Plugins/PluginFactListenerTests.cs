using FluentAssertions;
using Microsoft.Extensions.Logging;
using Turbo.Achievements;
using Turbo.Plugins;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Plugins;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// A plugin counts what players do from the achievement facts, as core's quests and reward tracks
/// do: its public <see cref="IAchievementFactListener"/> is found as it loads into a running hotel,
/// hears every fact recorded from then on, and hears none once it is unloaded. The recorder here is
/// made before the plugin loads, as the hotel's is.
/// </summary>
public sealed class PluginFactListenerTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly PluginTestHost _host;
    private readonly PluginManager _manager;
    private readonly AchievementFactRecorder _recorder;
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-plugin-facts-" + Guid.NewGuid().ToString("N")
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PluginFactListenerTests()
    {
        _host = new PluginTestHost(_db, _fakes);
        _manager = _host.Manager(_folder);
        _recorder = new AchievementFactRecorder(
            new ListeningAchievementCatalog(),
            _host.FactListeners
        );
    }

    public void Dispose()
    {
        _db.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task A_plugins_listener_hears_facts_from_its_load_to_its_unload()
    {
        var alice = _host.Hotel.Players.Add("Alice");

        Record(alice.Id.Value, AchievementSources.MOTTO);

        PluginBuilder.Write(_folder, "quests", PAYS_FOR_MOTTOS);
        await _manager.LoadAllAsync(ct: Ct);

        var inspected = _manager.ContributionsOf("quests")!;
        inspected.State.Should().Be(PluginStateType.Loaded, inspected.Error);
        inspected
            .Items.Select(x => (x.Kind, x.Name))
            .Should()
            .Contain((PluginContributionKinds.LISTENER, "PaysForMottos"));

        Record(alice.Id.Value, AchievementSources.MOTTO);
        Record(alice.Id.Value, AchievementSources.FIGURE);

        _host.Hotel.Wallet.Balance(alice.Id, "credits").Should().Be(5);

        await _manager.UnloadAllAsync(Ct);
        Record(alice.Id.Value, AchievementSources.MOTTO);

        _host.Hotel.Wallet.Balance(alice.Id, "credits").Should().Be(5);
    }

    [Fact]
    public async Task A_listener_that_throws_costs_neither_the_fact_nor_the_other_listeners()
    {
        var alice = _host.Hotel.Players.Add("Alice");

        PluginBuilder.Write(_folder, "broken", THROWS);
        PluginBuilder.Write(_folder, "quests", PAYS_FOR_MOTTOS, dependsOn: "broken");
        await _manager.LoadAllAsync(ct: Ct);

        var stored = Record(alice.Id.Value, AchievementSources.MOTTO);

        stored.Should().Be(1);
        _host.Hotel.Wallet.Balance(alice.Id, "credits").Should().Be(5);
        _host
            .FactListenersLog.AtLeast(LogLevel.Error)
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Contain("Throws")
            .And.Contain(AchievementSources.MOTTO);

        await _manager.UnloadAllAsync(Ct);
    }

    /// <summary>Records a fact as core does, in a unit of work of its own; how many it stored.</summary>
    private int Record(int playerId, string source)
    {
        using var db = _db.CreateDbContext();

        _recorder.Record(
            db,
            playerId,
            new AchievementFact
            {
                OperationId = Guid.NewGuid().ToString("N"),
                Source = source,
                OccurredAtUtc = DateTime.UtcNow,
            }
        );

        return db.ChangeTracker.Entries().Count();
    }

    private const string PAYS_FOR_MOTTOS = """
        using System.Threading;
        using Turbo.Contracts.Hotel;
        using Turbo.Primitives.Achievements;
        using Turbo.Primitives.Players;

        public sealed class PaysForMottos(IHotel hotel) : IAchievementFactListener
        {
            public void OnFactRecorded(PlayerId playerId, AchievementFact fact)
            {
                if (fact.Source == AchievementSources.MOTTO)
                    hotel.Wallet.CreditAsync(playerId, "credits", 5, fact.OperationId, "quest", CancellationToken.None);
            }
        }
        """;

    private const string THROWS = """
        using System;
        using Turbo.Primitives.Achievements;
        using Turbo.Primitives.Players;

        public sealed class Throws : IAchievementFactListener
        {
            public void OnFactRecorded(PlayerId playerId, AchievementFact fact) =>
                throw new InvalidOperationException("no quests today");
        }
        """;
}
