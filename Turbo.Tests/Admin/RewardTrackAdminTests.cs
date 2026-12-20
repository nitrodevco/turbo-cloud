using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Content;
using Turbo.Database.Entities.Gamedata;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Quests.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The panel's reward tracks: Habbo's taken in from a capture of what its client was sent at
/// login (a plan that changes nothing, then the import), every change logged and sent to the
/// players online as a reload, and all of it behind <c>admin.rewardtracks.manage</c>.
/// </summary>
public sealed class RewardTrackAdminTests : IDisposable
{
    private static readonly PlayerId STAFF = 3;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly RewardTrackStore _store;
    private readonly AdminRewardTracks _tracks;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RewardTrackAdminTests()
    {
        _store = new(
            _db,
            Options.Create(new RewardTrackConfig()),
            NullLogger<RewardTrackStore>.Instance
        );
        _fakes.Handlers[nameof(ISessionGateway.GetOnlinePlayerIds)] = _ =>
            (IReadOnlyCollection<PlayerId>)[(PlayerId)10, (PlayerId)11];
        _tracks = new(
            _store,
            _fakes.Create<IFurnitureDefinitionProvider>(),
            _fakes.Create<ISessionGateway>(),
            _fakes.Create<Orleans.IGrainFactory>(),
            _db,
            TimeProvider.System,
            NullLogger<AdminRewardTracks>.Instance
        );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_capture_is_planned_without_a_change_then_imported_once()
    {
        var plan = await _tracks.PlanAsync(Request(), Ct);

        plan.Saved.Should().BeFalse();
        plan.Tracks.Should()
            .ContainSingle()
            .Which.Action.Should()
            .Be(RewardTrackImportChange.ADDED);
        _store.Tracks.Should().BeEmpty();

        var imported = await _tracks.ImportAsync(STAFF, Request(), Ct);

        imported.Saved.Should().BeTrue();
        var track = _store.Tracks.Should().ContainSingle().Subject;
        track.Id.Should().Be("habboween2026");
        track.Premium!.CostDiamonds.Should().Be(75);
        track
            .Tasks.Select(x => x.ActionType)
            .Should()
            .Equal("CUSTOM_WIRED_ACTION", "PET_OTHER_USERS_ROOM");
        track
            .Prizes.Select(x => (x.Id, x.ProductType))
            .Should()
            .Equal(("free1", ProductDisplayType.Habbicon), ("free30", ProductDisplayType.Badge));

        var again = await _tracks.ImportAsync(STAFF, Request(), Ct);

        again.Saved.Should().BeFalse();
        again.Changes.Should().BeFalse();
        again.Tracks[0].Action.Should().Be(RewardTrackImportChange.UNCHANGED);
    }

    [Fact]
    public async Task A_changed_capture_says_what_changed_and_keeps_the_hotels_own_choices()
    {
        await _tracks.ImportAsync(STAFF, Request(), Ct);
        var saved = _store.Tracks[0];
        saved.Enabled = false;
        saved.EndsAt = new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc);
        saved.Prizes[1].Name = "kept";
        await _tracks.SaveAsync(STAFF, saved, Ct);

        var capture = Request(prizePoints: 1700);
        var plan = await _tracks.PlanAsync(capture, Ct);

        plan.Tracks[0].Action.Should().Be(RewardTrackImportChange.CHANGED);
        plan.Tracks[0].PrizesChanged.Should().Equal("free30");
        plan.Tracks[0].TasksChanged.Should().BeEmpty();

        await _tracks.ImportAsync(STAFF, capture, Ct);

        var after = _store.Tracks[0];
        after.Enabled.Should().BeFalse();
        after.EndsAt.Should().Be(saved.EndsAt);
        after.Prizes[1].RequiredPoints.Should().Be(1700);
        after.Prizes[1].Name.Should().Be("kept");
    }

    [Fact]
    public async Task Each_change_is_logged_and_the_players_online_are_sent_the_tracks_again()
    {
        await _tracks.ImportAsync(STAFF, Request(), Ct);
        (await _tracks.DeleteAsync(STAFF, "habboween2026", Ct)).Should().BeTrue();
        await _tracks.ReloadAsync(STAFF, Ct);

        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.CommandLogs.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct))
            .Select(x => (x.Command, x.Arguments, x.Source, x.PlayerEntityId))
            .Should()
            .Equal(
                (AdminRewardTracks.COMMAND, "import habboween2026", AdminRewardTracks.SOURCE, 3),
                (AdminRewardTracks.COMMAND, "delete habboween2026", AdminRewardTracks.SOURCE, 3),
                (AdminRewardTracks.COMMAND, "reload", AdminRewardTracks.SOURCE, 3)
            );
        _fakes
            .Log.Of("ReloadTracksAsync")
            .Should()
            .HaveCount(6, "two players online, three changes");
    }

    [Fact]
    public async Task Tracks_are_put_in_order_for_the_progression_menu_and_sent_again()
    {
        // AS3 ProgMenuController.onRewardTracks: a track's menu item follows Introduction in the
        // order RewardTracks lists the tracks, so the panel orders them as the players get them.
        foreach (var id in new[] { "introduction", "habboween2026", "summer2027" })
            await _tracks.SaveAsync(STAFF, new() { Id = id }, Ct);

        var listed = await _tracks.ReorderAsync(STAFF, ["introduction", "summer2027"], Ct);

        listed.Select(x => x.Id).Should().Equal("introduction", "summer2027", "habboween2026");
        _store
            .LiveAt(DateTime.UtcNow)
            .Select(x => x.Id)
            .Should()
            .Equal("introduction", "summer2027", "habboween2026");
        await _store.ReloadAsync(Ct);
        _store
            .Tracks.Select(x => x.Id)
            .Should()
            .Equal("introduction", "summer2027", "habboween2026");

        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.CommandLogs.AsNoTracking().OrderBy(x => x.Id).LastAsync(Ct))
            .Arguments.Should()
            .Be("order introduction summer2027");
        _fakes
            .Log.Of("ReloadTracksAsync")
            .Should()
            .HaveCount(8, "two players online, three saves and the order");
    }

    [Fact]
    public async Task An_order_naming_a_track_twice_or_one_there_is_not_changes_nothing()
    {
        foreach (var id in new[] { "introduction", "habboween2026" })
            await _tracks.SaveAsync(STAFF, new() { Id = id }, Ct);

        await _tracks
            .Invoking(x => x.ReorderAsync(STAFF, ["habboween2026", "nope"], Ct))
            .Should()
            .ThrowAsync<ArgumentException>()
            .WithMessage("*nope*");
        await _tracks
            .Invoking(x => x.ReorderAsync(STAFF, ["habboween2026", "habboween2026"], Ct))
            .Should()
            .ThrowAsync<ArgumentException>()
            .WithMessage("*twice*");

        await _store.ReloadAsync(Ct);
        _store.Tracks.Select(x => x.Id).Should().Equal("introduction", "habboween2026");
    }

    [Fact]
    public async Task What_this_hotel_cannot_do_of_a_track_is_listed()
    {
        var warnings = (await _tracks.PlanAsync(Request(actionType: "SOMETHING_NEW"), Ct))
            .Tracks[0]
            .Warnings;

        warnings
            .Should()
            .Contain(
                "task start_campaign: counted only by a wired Progress Reward Track box naming habboween2026/start_campaign"
            )
            .And.Contain("task pet_visit: the server does not count SOMETHING_NEW")
            .And.Contain(
                "prize furni: Habbo's floor furni 4582 is in no Habbo release taken in here, so nothing says which furni it is"
            );
    }

    [Fact]
    public async Task A_capture_without_tracks_or_with_a_broken_one_is_refused()
    {
        await _tracks
            .Invoking(x => x.PlanAsync(new RewardTrackImportRequest(null, null), Ct))
            .Should()
            .ThrowAsync<ArgumentException>();
        await _tracks
            .Invoking(x => x.PlanAsync(Request(prizePoints: -1), Ct))
            .Should()
            .ThrowAsync<ArgumentException>()
            .WithMessage("*not usable*");
    }

    /// <summary>
    /// Habbo names a furni prize by Habbo's number for the furni, which is no number of this
    /// hotel's: the import reads it through Habbo's records and stores the hotel's definition.
    /// </summary>
    [Fact]
    public async Task A_furni_prize_names_the_hotels_furni_for_habbos_number()
    {
        HabboKnows(4582, "hween_c26_chair");
        // The hotel's furni 4582 is another furni: Habbo's number must not be read as its id.
        HotelHas(Furni(7, "hween_c26_chair"), Furni(4582, "rare_dragon"));

        await _tracks.ImportAsync(STAFF, Request(withFurni: true), Ct);

        var prize = _store.Tracks[0].Prizes.Single(x => x.Id == "furni");
        prize.RewardTypeId.Should().Be("7");
        _tracks
            .PrizeFurni(_store.Tracks[0])
            .Should()
            .Equal(new RewardTrackPrizeFurni("furni", 7, "hween_c26_chair"));
        _tracks.Warnings(_store.Tracks[0]).Should().NotContain(x => x.StartsWith("prize furni"));
    }

    [Fact]
    public async Task A_furni_prize_the_hotel_has_no_furni_for_draws_none_and_says_so()
    {
        HabboKnows(4582, "hween_c26_chair");
        HotelHas(Furni(4582, "rare_dragon"));

        var plan = await _tracks.ImportAsync(STAFF, Request(withFurni: true), Ct);

        plan.Tracks[0]
            .Warnings.Should()
            .Contain("prize furni: no floor furni here is Habbo's hween_c26_chair");
        _store.Tracks[0].Prizes.Single(x => x.Id == "furni").RewardTypeId.Should().Be("0");
        _tracks.PrizeFurni(_store.Tracks[0]).Should().BeEmpty();
    }

    private static FurnitureDefinitionSnapshot Furni(int id, string name) =>
        (
            (FurnitureDefinitionSnapshot)
                RuntimeHelpers.GetUninitializedObject(typeof(FurnitureDefinitionSnapshot))
        ) with
        {
            Id = id,
            Name = name,
            ProductType = ProductType.Floor,
        };

    private void HotelHas(params FurnitureDefinitionSnapshot[] furni)
    {
        _fakes.Handlers[nameof(IFurnitureDefinitionProvider.TryGetDefinition)] = call =>
            furni.FirstOrDefault(x => x.Id == (int)call.Args[0]!);
        _fakes.Handlers[nameof(IFurnitureDefinitionProvider.TryGetDefinitionByName)] = call =>
            furni.FirstOrDefault(x => x.Name == (string)call.Args[0]!);
    }

    /// <summary>A Habbo release taken in that has the furni under Habbo's number.</summary>
    private void HabboKnows(int number, string className)
    {
        _db.Insert(
            new HabboReleaseEntity
            {
                Id = 1,
                Domain = "com",
                Revision = "PRODUCTION-1",
                FurnitureDataHash = string.Empty,
                FurnitureData = [],
                FurnitureCount = 1,
                CheckedAt = DateTime.UtcNow,
            }
        );
        _db.Insert(
            new HabboFurnitureEntity
            {
                ProductType = ProductType.Floor,
                ClassName = className,
                SpriteId = number,
                Data = "{}",
                HabboReleaseEntityId = 1,
            }
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_panel_is_told_whether_its_player_may_manage_the_reward_tracks_and_calendars(
        bool holds
    )
    {
        var port = TestPorts.Free();
        var fakes = new Fakes();
        fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(
                new AdminSessionSnapshot
                {
                    PlayerId = 1,
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                }
            );
        fakes.Handlers["HasAsync"] = call =>
            Task.FromResult(
                (string)call.Args[0]!
                    is not (
                        PermissionNodes.Admin.REWARD_TRACKS_MANAGE
                        or PermissionNodes.Admin.CAMPAIGNS_MANAGE
                    )
                    || holds
            );
        var (server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{port}",
            fakes,
            NullLoggerFactory.Instance
        );
        using var client = new HttpClient();

        await server.StartAsync(Ct);
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"http://127.0.0.1:{port}/api/admin/me"
            );
            request.Headers.Authorization = new("Bearer", "a-session");

            using var response = await client.SendAsync(request, Ct);
            var me = await response.Content.ReadFromJsonAsync<MeResponse>(Ct);

            me!.CanManageRewardTracks.Should().Be(holds);
            me.CanManageCampaigns.Should().Be(holds);
            me.CanViewPlugins.Should().BeTrue();
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Without_the_node_the_reward_track_api_is_refused()
    {
        var port = TestPorts.Free();
        var fakes = new Fakes();
        fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(
                new AdminSessionSnapshot
                {
                    PlayerId = 1,
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                }
            );
        fakes.Handlers["HasAsync"] = call =>
            Task.FromResult((string)call.Args[0]! != PermissionNodes.Admin.REWARD_TRACKS_MANAGE);
        var (server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{port}",
            fakes,
            NullLoggerFactory.Instance
        );
        using var client = new HttpClient();

        await server.StartAsync(Ct);
        try
        {
            foreach (
                var request in new[]
                {
                    new HttpRequestMessage(
                        HttpMethod.Get,
                        $"http://127.0.0.1:{port}/api/admin/reward-tracks"
                    ),
                    new HttpRequestMessage(
                        HttpMethod.Post,
                        $"http://127.0.0.1:{port}/api/admin/reward-tracks/import"
                    )
                    {
                        Content = JsonContent.Create(
                            new { capture = new { tracks = Array.Empty<object>() } }
                        ),
                    },
                    new HttpRequestMessage(
                        HttpMethod.Post,
                        $"http://127.0.0.1:{port}/api/admin/reward-tracks/order"
                    )
                    {
                        Content = JsonContent.Create(new { trackIds = new[] { "introduction" } }),
                    },
                }
            )
            {
                request.Headers.Authorization = new("Bearer", "a-session");
                (await client.SendAsync(request, Ct))
                    .StatusCode.Should()
                    .Be(HttpStatusCode.Forbidden);
            }
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>Two tasks and two prizes of Habbo's Habboween 2026 track, as its client read them.</summary>
    private static RewardTrackImportRequest Request(
        int prizePoints = 1650,
        string actionType = "PET_OTHER_USERS_ROOM",
        bool withFurni = false
    ) =>
        new(
            new RewardTrackCapture([
                new RewardTrackCaptureTrack(
                    "habboween2026",
                    "red",
                    HasPremiumConfig: true,
                    TaskPointsBoost: 1.2,
                    InstantPoints: 0,
                    CostDiamonds: 75,
                    CostCredits: 75,
                    [
                        new(
                            "start_campaign",
                            "CUSTOM_WIRED_ACTION",
                            "",
                            false,
                            [new(1, 100, false)]
                        ),
                        new("pet_visit", actionType, "", false, [new(1, 20, false)]),
                    ],
                    [
                        new("free1", 100, 12, "72", "", 1, false),
                        new("free30", prizePoints, 4, "DAD18", "", 1, false),
                        .. actionType == "SOMETHING_NEW" || withFurni
                            ? new RewardTrackCapturePrize[]
                            {
                                new("furni", 200, 1, "4582", "", 1, true),
                            }
                            : [],
                    ]
                ),
            ]),
            null
        );
}
