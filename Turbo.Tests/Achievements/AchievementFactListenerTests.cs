using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Orleans;
using Turbo.Achievements;
using Turbo.Database.Achievements;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Quests.RewardTracks;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Achievements;

/// <summary>
/// Core's own fact listeners reach the recorder the way a plugin's do, by the scan of their
/// assembly the hotel makes as it starts, so quests and reward tracks count each action once.
/// </summary>
public sealed class AchievementFactListenerTests
{
    private const int PLAYER = 1;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Quests_and_reward_tracks_each_count_a_recorded_action_once()
    {
        using var db = new SqliteDb();
        var fakes = new Fakes();
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        new AchievementModule().ConfigureServices(builder.Services, builder);
        builder.Services.AddLogging();
        builder.Services.AddSingleton(fakes.Create<IGrainFactory>());
        builder.Services.AddSingleton<IAchievementCatalog>(new ListeningAchievementCatalog());
        builder.Services.AddSingleton<IRewardTrackStore>(
            new ListRewardTrackStore(() => [Counting(RewardTrackActionTypes.PET_EAT)])
        );
        await using var hotel = builder.Services.BuildServiceProvider();

        // As the hotel starts: every module's assembly is scanned (PluginBootstrapper).
        using var scanned = await new AssemblyProcessor(
            hotel.GetServices<IAssemblyFeatureProcessor>()
        ).ProcessAsync(typeof(AchievementModule).Assembly, hotel, Ct);

        await using var unitOfWork = await db.CreateDbContextAsync(Ct);
        hotel
            .GetRequiredService<IAchievementFactRecorder>()
            .Record(
                unitOfWork,
                PLAYER,
                new AchievementFact
                {
                    OperationId = "fed",
                    Source = AchievementSources.NUTRITION,
                    OccurredAtUtc = DateTime.UtcNow,
                }
            );

        fakes.Log.Of("RecordAsync").Select(x => x.Args[0]).Should().Equal(QuestTypes.PET_EAT);
        fakes
            .Log.Of("RecordActionAsync")
            .Select(x => x.Args[0])
            .Should()
            .Equal(RewardTrackActionTypes.PET_EAT);
    }

    private static RewardTrackDefinition Counting(string actionType) =>
        new()
        {
            Id = "t",
            Tasks =
            [
                new()
                {
                    Id = "task",
                    ActionType = actionType,
                    Levels = [new() { RequiredCount = 1, Points = 10 }],
                },
            ],
        };
}
