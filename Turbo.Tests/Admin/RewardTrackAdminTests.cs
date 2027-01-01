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
using Turbo.Admin.Commands;
using Turbo.Admin.Content;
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
/// The panel's reward tracks: saved, removed and ordered, every change logged and sent to the
/// players online as a reload, and all of it behind <c>admin.rewardtracks.manage</c>. Tracks
/// from a pack are <c>RewardTrackContentTests</c>, and tracks from a capture of Habbo
/// <c>RewardTrackCaptureTests</c>.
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
            new AdminActionLog(_db, NullLogger<AdminActionLog>.Instance),
            TimeProvider.System,
            NullLogger<AdminRewardTracks>.Instance
        );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Each_change_is_logged_and_the_players_online_are_sent_the_tracks_again()
    {
        await _tracks.SaveAsync(STAFF, new() { Id = "habboween2026" }, Ct);
        (await _tracks.DeleteAsync(STAFF, "habboween2026", Ct)).Should().BeTrue();
        (await _tracks.DeleteAsync(STAFF, "habboween2026", Ct)).Should().BeFalse();
        await _tracks.ReloadAsync(STAFF, Ct);

        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.CommandLogs.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct))
            .Select(x => (x.Command, x.Arguments, x.Source, x.PlayerEntityId))
            .Should()
            .Equal(
                (AdminRewardTracks.COMMAND, "save habboween2026", AdminActionLog.SOURCE, 3),
                (AdminRewardTracks.COMMAND, "delete habboween2026", AdminActionLog.SOURCE, 3),
                (AdminRewardTracks.COMMAND, "reload", AdminActionLog.SOURCE, 3)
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
    public async Task What_this_hotel_cannot_do_of_a_track_is_listed_and_a_furni_prize_shows_its_furni()
    {
        HotelHas(Furni(7, 41, "hween_c26_chair"));

        var track = await _tracks.SaveAsync(
            STAFF,
            new()
            {
                Id = "habboween2026",
                Tasks =
                [
                    new()
                    {
                        Id = "start_campaign",
                        ActionType = "CUSTOM_WIRED_ACTION",
                        Levels = [new() { RequiredCount = 1, Points = 100 }],
                    },
                    new()
                    {
                        Id = "pet_visit",
                        ActionType = "SOMETHING_NEW",
                        Levels = [new() { RequiredCount = 1, Points = 20 }],
                    },
                ],
                Prizes =
                [
                    new()
                    {
                        Id = "chair",
                        ProductType = ProductDisplayType.FloorItem,
                        RewardTypeId = "41",
                    },
                    new()
                    {
                        Id = "gone",
                        ProductType = ProductDisplayType.FloorItem,
                        RewardTypeId = "4582",
                    },
                ],
            },
            Ct
        );

        _tracks
            .Warnings(track)
            .Should()
            .Equal(
                "task pet_visit: the server does not count SOMETHING_NEW",
                "task start_campaign: counted only by a wired Progress Reward Track box naming habboween2026/start_campaign",
                "prize gone: no furni of sprite 4582 here"
            );
        _tracks
            .PrizeFurni(track)
            .Should()
            .Equal(new RewardTrackPrizeFurni("chair", 7, "hween_c26_chair"));
    }

    [Fact]
    public async Task A_track_the_rules_refuse_is_not_saved_and_says_why()
    {
        await _tracks
            .Invoking(x =>
                x.SaveAsync(
                    STAFF,
                    new()
                    {
                        Id = "habboween2026",
                        Prizes = [new() { Id = "free1", RequiredPoints = -1 }],
                    },
                    Ct
                )
            )
            .Should()
            .ThrowAsync<ArgumentException>()
            .WithMessage("*prize free1*");

        _store.Tracks.Should().BeEmpty();

        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.CommandLogs.AsNoTracking().AnyAsync(Ct)).Should().BeFalse();
    }

    private static FurnitureDefinitionSnapshot Furni(int id, int sprite, string name) =>
        (
            (FurnitureDefinitionSnapshot)
                RuntimeHelpers.GetUninitializedObject(typeof(FurnitureDefinitionSnapshot))
        ) with
        {
            Id = id,
            SpriteId = sprite,
            Name = name,
            ProductType = ProductType.Floor,
        };

    private void HotelHas(params FurnitureDefinitionSnapshot[] furni)
    {
        _fakes.Handlers[nameof(IFurnitureDefinitionProvider.TryGetDefinitionBySprite)] = call =>
            furni.FirstOrDefault(x => x.SpriteId == (int)call.Args[1]!);
        _fakes.Handlers[nameof(IFurnitureDefinitionProvider.TryGetDefinitionByName)] = call =>
            furni.FirstOrDefault(x => x.Name == (string)call.Args[0]!);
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
                        HttpMethod.Put,
                        $"http://127.0.0.1:{port}/api/admin/reward-tracks/introduction"
                    )
                    {
                        Content = JsonContent.Create(new { theme = "blue" }),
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
}
