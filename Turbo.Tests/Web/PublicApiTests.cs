using System.Collections.Immutable;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Entities.Achievements;
using Turbo.Database.Entities.Guilds;
using Turbo.Database.Entities.Messenger;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Players.Configuration;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Catalog.Marketplace;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Enums.Messenger;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Turbo.Web.Configuration;
using Xunit;

namespace Turbo.Tests.Web;

/// <summary>
/// The public Web API's untagged endpoints (Habbo's OpenAPI document,
/// <c>https://www.habbo.com/api/public/api-docs/</c>) over real HTTP: players, their friends,
/// groups, badges and profile, a group and its members, achievements, a badge's owners, the
/// marketplace batch, the hot looks and the ping, each in the shape Habbo's own API answered
/// (2026-12-13). The room endpoints are with the Wired Variables tests.
/// </summary>
public sealed class PublicApiTests : IAsyncDisposable
{
    private const int ALICE = 1;
    private const int BOB = 2;
    private const int CAROL = 3;
    private const int SYSTEM = 4;
    private const int ROOM = 5;
    private const int GROUP = 6;

    private static readonly DateTime JOINED = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly DateTime SEEN = new(2026, 12, 1, 10, 20, 30, DateTimeKind.Utc);

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly int _port = TestPorts.Free();
    private readonly IHostedService _server;
    private readonly HttpClient _http;

    /// <summary>The next id of a row whose id no test names: the insert writes every column itself.</summary>
    private int _nextRowId = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Writes a "+" as the API sends it, where the default writer would escape it.</summary>
    private static readonly JsonSerializerOptions AS_SENT = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public PublicApiTests()
    {
        InsertPlayer(ALICE, "Alice", AvatarGenderType.Female, "hello", SEEN);
        InsertPlayer(BOB, "bob", AvatarGenderType.Male, null, null);
        InsertPlayer(CAROL, "Carol", AvatarGenderType.Female, "shy", SEEN);
        InsertPlayer(SYSTEM, "Hotel", AvatarGenderType.Male, null, null, system: true);
        _db.Insert(new PlayerSettingsEntity { PlayerEntityId = CAROL, ProfileHidden = true });

        _fakes.Handlers["GetOnlinePlayerIds"] = _ => (IReadOnlyCollection<PlayerId>)[BOB];
        _fakes.Handlers["get_Current"] = _ => ACHIEVEMENTS;
        HotelTextFakes.Use(
            _fakes,
            new Dictionary<string, string>
            {
                ["badge_name_ADM"] = "Hotel Staff",
                ["badge_desc_ADM"] = "A staff member",
                ["badge_name_ACH_Login"] = "Regular %roman%",
                ["badge_desc_ACH_Login"] = "For logging in %limit% days in a row.",
            }
        );

        _server = WebApiHost.Build(
            new WebConfig
            {
                Enabled = true,
                Url = $"http://127.0.0.1:{_port}",
                PublicApi = new PublicApiConfig { MarketplaceBatchLimit = 3 },
            },
            _db,
            _fakes.Create<IGrainFactory>(),
            TimeProvider.System,
            _fakes,
            services =>
                services.AddSingleton(
                    Options.Create(
                        new PlayerConfig
                        {
                            HotLooks =
                            [
                                new HotLookConfig { Gender = "f", Figure = "hd-600-1.ch-630-62" },
                                new HotLookConfig { Gender = "m", Figure = " " },
                            ],
                        }
                    )
                )
        );
        _http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_port}") };
    }

    private static readonly ImmutableArray<AchievementDefinition> ACHIEVEMENTS =
    [
        Achievement(8, "RoomEntry", "explore", AchievementState.Archived, [5, 20]),
        Achievement(4, "Login", "identity", AchievementState.Enabled, [5, 8, 15]),
        Achievement(9, "Secret", "identity", AchievementState.Disabled, [1]),
    ];

    [Fact]
    public async Task A_player_is_found_by_name_or_id_and_answers_as_the_official_api_does()
    {
        Wear(ALICE, "ACH_Login2", 2);
        Wear(ALICE, "ADM", 1);
        Wear(ALICE, "XYZ", 0);
        await _server.StartAsync(Ct);

        var (status, user, etag) = await GetAsync("/api/public/users?name=aLiCe");

        status.Should().Be(200);
        // Field order of Habbo's own answer for /users?name=Frank (2026-12-13).
        user!
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .Equal(
                "uniqueId",
                "name",
                "figureString",
                "motto",
                "online",
                "lastAccessTime",
                "memberSince",
                "profileVisible",
                "currentLevel",
                "currentLevelCompletePercent",
                "totalExperience",
                "starGemCount",
                "selectedBadges"
            );
        user["uniqueId"]!.GetValue<string>().Should().Be("1");
        user["name"]!.GetValue<string>().Should().Be("Alice");
        user["motto"]!.GetValue<string>().Should().Be("hello");
        user["online"]!.GetValue<bool>().Should().BeFalse();
        user["lastAccessTime"]!.GetValue<string>().Should().Be("2026-12-01T10:20:30.000+0000");
        user["memberSince"]!.GetValue<string>().Should().Be("2020-01-02T03:04:05.000+0000");
        user["profileVisible"]!.GetValue<bool>().Should().BeTrue();
        user["currentLevel"]!.GetValue<int>().Should().Be(1);
        // Worn badges in slot order with the client's wording: the base text's %roman% and %limit%.
        user["selectedBadges"]!
            .ToJsonString()
            .Should()
            .Be(
                """[{"badgeIndex":1,"code":"ADM","name":"Hotel Staff","description":"A staff member"},{"badgeIndex":2,"code":"ACH_Login2","name":"Regular II","description":"For logging in 8 days in a row."}]"""
            );

        // The same player by id, under the same entity tag, which answers a 304 when sent back.
        var (_, byId, sameTag) = await GetAsync("/api/public/users/1");

        byId!.ToJsonString().Should().Be(user.ToJsonString());
        etag.Should().StartWith("W/\"").And.Be(sameTag);
        (await GetAsync("/api/public/users/1", etag)).Status.Should().Be(304);

        // Online, never logged in and no motto: the last access is left out.
        var bob = (await GetAsync("/api/public/users/2")).Json!;

        bob["online"]!.GetValue<bool>().Should().BeTrue();
        bob["motto"]!.GetValue<string>().Should().BeEmpty();
        bob.AsObject().ContainsKey("lastAccessTime").Should().BeFalse();

        // A hidden profile answers what Habbo's does (-HappyEnding, 2026-12-13), and no more.
        (await GetAsync("/api/public/users?name=carol"))
            .Json!.ToJsonString()
            .Should()
            .Be(
                """{"uniqueId":"3","name":"Carol","figureString":"hd-180-1","motto":"shy","memberSince":null,"profileVisible":false,"selectedBadges":[]}"""
            );

        (await ErrorAsync("/api/public/users?name=nobody")).Should().Be((404, "not-found"));
        (await ErrorAsync("/api/public/users/999")).Should().Be((404, "not-found"));
        // A system account is no player to the API.
        (await ErrorAsync("/api/public/users/4")).Should().Be((404, "not-found"));
        (await GetAsync("/api/public/users"))
            .Json!.ToJsonString()
            .Should()
            .Be("""{"errors":[{"param":"name","msg":"user.invalid_name"}]}""");
        (await GetAsync("/api/public/users/abc"))
            .Json!.ToJsonString()
            .Should()
            .Be("""{"errors":[{"param":"id","msg":"user.invalid_id","value":"abc"}]}""");
    }

    [Fact]
    public async Task A_players_friends_groups_badges_and_profile_are_listed_unless_the_profile_is_hidden()
    {
        Befriend(ALICE, CAROL);
        Befriend(ALICE, BOB);
        Befriend(ALICE, SYSTEM);
        InsertGroup();
        Wear(ALICE, "XYZ", 0);
        Wear(ALICE, "ADM", 1);
        await _server.StartAsync(Ct);

        // By name; the system account is left out.
        (await GetAsync("/api/public/users/1/friends"))
            .Json!.ToJsonString()
            .Should()
            .Be(
                """[{"name":"bob","motto":"","online":true,"uniqueId":"2","figureString":"hd-180-1"},{"name":"Carol","motto":"shy","online":false,"uniqueId":"3","figureString":"hd-180-1"}]"""
            );
        // Field order of Habbo's own answer; bob only asked to join, so the group is not his.
        (await GetAsync("/api/public/users/1/groups"))
            .Json!.ToJsonString()
            .Should()
            .Be(
                """[{"id":"6","name":"Explorers","description":"We explore","type":"EXCLUSIVE","roomId":"5","badgeCode":"b0102","primaryColour":"005299","secondaryColour":"715831","online":false,"isAdmin":true}]"""
            );
        (await GetAsync("/api/public/users/2/groups")).Json!.AsArray().Should().BeEmpty();
        // A badge the hotel has no texts for is named by its code, as Habbo's API names one.
        (await GetAsync("/api/public/users/1/badges"))
            .Json!.ToJsonString()
            .Should()
            .Be(
                """[{"code":"ADM","name":"Hotel Staff","description":"A staff member"},{"code":"XYZ","name":"XYZ","description":""}]"""
            );

        var profile = (await GetAsync("/api/public/users/1/profile")).Json!;

        profile
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .Equal("user", "groups", "badges", "friends", "rooms");
        profile["user"]!["name"]!.GetValue<string>().Should().Be("Alice");
        profile["groups"]!.AsArray().Should().ContainSingle();
        profile["badges"]!.AsArray().Should().HaveCount(2);
        profile["friends"]!.AsArray().Should().HaveCount(2);
        profile["rooms"]!.AsArray().Select(x => (int)x!["id"]!).Should().Equal(ROOM);

        // A hidden profile is not found, not an empty list; nor is a player who does not exist.
        foreach (var list in new[] { "friends", "groups", "badges", "rooms", "profile" })
        {
            (await ErrorAsync($"/api/public/users/3/{list}")).Should().Be((404, "not-found"));
            (await ErrorAsync($"/api/public/users/999/{list}")).Should().Be((404, "not-found"));
        }

        (await GetAsync("/api/public/users/x1/friends"))
            .Json!.ToJsonString()
            .Should()
            .Be("""{"errors":[{"param":"id","msg":"user.invalid_id","value":"x1"}]}""");
    }

    [Fact]
    public async Task A_group_and_its_members_answer_as_the_official_api_does()
    {
        InsertGroup();
        await _server.StartAsync(Ct);

        (await GetAsync("/api/public/groups/6"))
            .Json!.ToJsonString()
            .Should()
            .Be(
                """{"id":"6","name":"Explorers","description":"We explore","type":"EXCLUSIVE","roomId":"5","badgeCode":"b0102","primaryColour":"005299","secondaryColour":"715831"}"""
            );
        // Those who only asked to join are no members; memberSince is when the player joined the hotel.
        (await GetAsync("/api/public/groups/6/members"))
            .Json!.ToJsonString(AS_SENT)
            .Should()
            .Be(
                """[{"gender":"f","motto":"hello","habboFigure":"hd-180-1","memberSince":"2020-01-02T03:04:05.000+00:00","uniqueId":"1","name":"Alice","online":false,"isAdmin":true},{"gender":"f","motto":"shy","habboFigure":"hd-180-1","memberSince":"2020-01-02T03:04:05.000+00:00","uniqueId":"3","name":"Carol","online":false,"isAdmin":false}]"""
            );

        (await ErrorAsync("/api/public/groups/7")).Should().Be((404, "not-found"));
        (await ErrorAsync("/api/public/groups/7/members")).Should().Be((404, "not-found"));
        (await ErrorAsync("/api/public/groups/abc")).Should().Be((404, "not-found"));
        (await ErrorAsync("/api/public/groups/abc/members")).Should().Be((404, "not-found"));
    }

    [Fact]
    public async Task Achievements_a_players_standing_and_a_badges_owners_answer_as_the_official_api_does()
    {
        _db.Insert(
            new AchievementProgressEntity
            {
                PlayerId = CAROL,
                AchievementId = 4,
                Value = 9,
                EarnedLevel = 2,
            }
        );
        _db.Insert(
            new AchievementProgressEntity
            {
                PlayerId = CAROL,
                AchievementId = 8,
                Value = 3,
                EarnedLevel = 0,
            }
        );
        _db.Insert(
            new AchievementProgressEntity
            {
                PlayerId = CAROL,
                AchievementId = 9,
                Value = 1,
                EarnedLevel = 1,
            }
        );
        Wear(ALICE, "ADM", 1);
        Wear(BOB, "ADM", 0);
        await _server.StartAsync(Ct);

        // By id; a disabled achievement is not published.
        (await GetAsync("/api/public/achievements"))
            .Json!.ToJsonString()
            .Should()
            .Be(
                """[{"achievement":{"id":4,"name":"Login","state":"ENABLED","category":"identity"},"levelRequirements":[{"level":1,"requiredScore":5},{"level":2,"requiredScore":8},{"level":3,"requiredScore":15}]},{"achievement":{"id":8,"name":"RoomEntry","state":"ARCHIVED","category":"explore"},"levelRequirements":[{"level":1,"requiredScore":5},{"level":2,"requiredScore":20}]}]"""
            );
        // A hidden profile answers too, and a level still ahead is listed as 0, as Habbo's.
        (await GetAsync("/api/public/achievements/3"))
            .Json!.ToJsonString()
            .Should()
            .Be(
                """[{"achievement":{"id":4,"name":"Login","state":"ENABLED","category":"identity"},"level":2,"score":9},{"achievement":{"id":8,"name":"RoomEntry","state":"ARCHIVED","category":"explore"},"level":0,"score":3}]"""
            );
        (await GetAsync("/api/public/achievements/1")).Json!.AsArray().Should().BeEmpty();
        (await ErrorAsync("/api/public/achievements/999")).Should().Be((404, "not-found"));
        (await GetAsync("/api/public/achievements/abc"))
            .Json!.ToJsonString()
            .Should()
            .Be("""{"errors":[{"param":"id","msg":"user.invalid_id","value":"abc"}]}""");

        (await GetAsync("/api/public/badge/owners/ADM"))
            .Json!.ToJsonString()
            .Should()
            .Be("""{"ownerCount":2,"name":"Hotel Staff","description":"A staff member"}""");
        // No such badge is a badge nobody has (Habbo's NOPE_NOPE_1, 2026-12-13).
        (await GetAsync("/api/public/badge/owners/NOPE_1"))
            .Json!.ToJsonString()
            .Should()
            .Be("""{"ownerCount":0,"name":"NOPE_1","description":""}""");
    }

    [Fact]
    public async Task The_marketplace_batch_answers_floor_and_wall_furni_and_refuses_what_is_no_batch()
    {
        _fakes.Handlers["GetPublicStatsAsync"] = call =>
            Task.FromResult<ImmutableArray<MarketplacePublicStatsSnapshot>>([
                .. ((ImmutableArray<string>)call.Args[1]!)
                    .Where(_ => (ProductType)call.Args[0]! == ProductType.Floor)
                    .Select(name => new MarketplacePublicStatsSnapshot
                    {
                        Item = name,
                        StatsDate = new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc),
                        History =
                        [
                            new MarketplacePublicDayStats
                            {
                                DayOffset = -1,
                                AveragePrice = 1191,
                                SoldItems = 1,
                                CreditSum = 1191,
                                OpenOffers = 2,
                            },
                        ],
                        SoldItemCount = 0,
                        CreditSum = 0,
                        AveragePrice = 1119,
                        TotalOpenOffers = 0,
                        CurrentOpenOffers = 4,
                        CurrentPrice = 1225,
                        HistoryLimitInDays = 30,
                    }),
            ]);
        await _server.StartAsync(Ct);

        var (status, body) = await PostAsync(
            """{"roomItems":[{"item":"throne"}],"wallItems":[{"item":"poster_1"}]}"""
        );

        // Field for field Habbo's own answer for a throne (2026-12-13): history numbers as text.
        status.Should().Be(200);
        body.Should()
            .Be(
                """{"status":"OK","roomItemData":[{"item":"throne","extraData":null,"statsDate":"2026-12-13","history":[{"dayOffset":"-1","averagePrice":"1191","totalSoldItems":"1","totalCreditSum":"1191","totalOpenOffers":"2"}],"soldItemCount":0,"creditSum":0,"averagePrice":1119,"totalOpenOffers":0,"currentOpenOffers":4,"currentPrice":1225,"historyLimitInDays":30}],"wallItemData":[]}"""
            );
        _fakes
            .Log.Of("GetPublicStatsAsync")
            .Select(x => ((ProductType)x.Args[0]!, ((ImmutableArray<string>)x.Args[1]!).Single()))
            .Should()
            .BeEquivalentTo([(ProductType.Floor, "throne"), (ProductType.Wall, "poster_1")]);

        (await PostAsync("{}"))
            .Should()
            .Be((200, """{"status":"OK","roomItemData":[],"wallItemData":[]}"""));
        (await PostAsync("nope")).Should().Be((400, "Bad JSON"));
        (await PostAsync("""{"roomItems":"x"}""")).Should().Be((400, "Bad request"));
        (await PostAsync("""{"wallItems":[{"name":"x"}]}""")).Should().Be((400, "Bad request"));
        // More furni than the hotel lets one call name.
        (
            await PostAsync(
                """{"roomItems":[{"item":"a"},{"item":"b"}],"wallItems":[{"item":"c"},{"item":"d"}]}"""
            )
        )
            .Should()
            .Be((400, "Bad request"));
    }

    [Fact]
    public async Task The_ping_answers_empty_and_the_hot_looks_are_the_avatar_editors_as_xml()
    {
        await _server.StartAsync(Ct);

        using var ping = await _http.GetAsync("/api/public/ping", Ct);

        ((int)ping.StatusCode).Should().Be(200);
        (await ping.Content.ReadAsStringAsync(Ct)).Should().BeEmpty();

        using var looks = await _http.GetAsync("/api/public/lists/hotlooks", Ct);

        looks.Content.Headers.ContentType!.ToString().Should().Be("text/xml; charset=utf-8");
        // A look without a figure is left out, as the avatar editor leaves it out.
        (await looks.Content.ReadAsStringAsync(Ct))
            .Should()
            .MatchRegex(
                """^<habbos url="/habbo-imaging/avatar/"><habbo gender="f" figure="hd-600-1\.ch-630-62" hash="[0-9a-f]{32}" /></habbos>$"""
            );
    }

    private static AchievementDefinition Achievement(
        int id,
        string key,
        string category,
        AchievementState state,
        int[] requirements
    ) =>
        new()
        {
            Id = id,
            Key = key,
            Revision = 1,
            Category = category,
            Source = "test",
            Reducer = AchievementReducer.Counter,
            State = state,
            Levels =
            [
                .. requirements.Select(
                    (requirement, index) =>
                        new AchievementLevelDefinition
                        {
                            Requirement = requirement,
                            BadgeCode = $"ACH_{key}{index + 1}",
                        }
                ),
            ],
        };

    private void InsertPlayer(
        int id,
        string name,
        AvatarGenderType gender,
        string? motto,
        DateTime? lastLogin,
        bool system = false
    ) =>
        _db.Insert(
            new PlayerEntity
            {
                Id = id,
                Name = name,
                Figure = "hd-180-1",
                Gender = gender,
                Motto = motto,
                PlayerStatus = PlayerStatusType.Offline,
                CreatedAt = JOINED,
                LastLoginAt = lastLogin,
                IsSystemAccount = system,
            }
        );

    private void Wear(int playerId, string code, int slot) =>
        _db.Insert(
            new PlayerBadgeEntity
            {
                Id = _nextRowId++,
                PlayerEntityId = playerId,
                BadgeCode = code,
                SlotId = slot,
                PlayerEntity = null!,
            }
        );

    /// <summary>A friendship is a row each way.</summary>
    private void Befriend(int one, int other)
    {
        foreach (var (player, friend) in new[] { (one, other), (other, one) })
            _db.Insert(
                new MessengerFriendEntity
                {
                    Id = _nextRowId++,
                    PlayerEntityId = player,
                    FriendPlayerEntityId = friend,
                    RelationType = MessengerFriendRelationType.Zero,
                    PlayerEntity = null!,
                    FriendPlayerEntity = null!,
                }
            );
    }

    /// <summary>Alice's exclusive group in her room: Carol a member, Bob only asking to join.</summary>
    private void InsertGroup()
    {
        _db.Insert(
            new RoomModelEntity
            {
                Id = 1,
                Name = "model_a",
                Model = "00\r00",
                DoorX = 0,
                DoorY = 0,
                DoorRotation = Rotation.North,
                Enabled = true,
                Custom = false,
            }
        );
        _db.Insert(
            new RoomEntity
            {
                Id = ROOM,
                Name = "Base camp",
                PlayerEntityId = ALICE,
                RoomModelEntityId = 1,
                DoorMode = RoomDoorModeType.Open,
                UsersNow = 0,
                PlayersMax = 25,
                WallHeight = -1,
                HideWalls = false,
                ThicknessWall = RoomThicknessType.Normal,
                ThicknessFloor = RoomThicknessType.Normal,
                AllowBlocking = true,
                AllowPets = true,
                AllowPetsEat = true,
                TradeType = RoomTradeModeType.Disabled,
                MuteType = ModSettingType.Owner,
                KickType = ModSettingType.Owner,
                BanType = ModSettingType.Owner,
                ChatFloodType = ChatFloodSensitivityType.Minimal,
                LastActive = DateTime.UtcNow,
                PlayerEntity = null!,
                RoomModelEntity = null!,
            }
        );
        _db.Insert(Colour(GuildColorSlotType.Primary, 3, "005299"));
        _db.Insert(Colour(GuildColorSlotType.Secondary, 3, "715831"));
        _db.Insert(
            new GuildEntity
            {
                Id = GROUP,
                Name = "Explorers",
                Description = "We explore",
                BadgeCode = "b0102",
                PrimaryColorId = 3,
                SecondaryColorId = 3,
                GuildType = GuildType.Exclusive,
                RightsLevel = GuildRightsLevel.Admins,
                PlayerEntityId = ALICE,
                RoomEntityId = ROOM,
            }
        );
        _db.Insert(Member(ALICE, GuildMemberRank.Owner));
        _db.Insert(Member(BOB, GuildMemberRank.Requested));
        _db.Insert(Member(CAROL, GuildMemberRank.Member));
    }

    private GuildColorEntity Colour(GuildColorSlotType slot, int colorId, string color) =>
        new()
        {
            Id = _nextRowId++,
            Slot = slot,
            ColorId = colorId,
            Color = color,
        };

    private GuildMemberEntity Member(int playerId, GuildMemberRank rank) =>
        new()
        {
            Id = _nextRowId++,
            GuildEntityId = GROUP,
            PlayerEntityId = playerId,
            Rank = rank,
            IsFavourite = false,
        };

    private async Task<(int Status, JsonNode? Json, string? ETag)> GetAsync(
        string path,
        string? ifNoneMatch = null
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        if (ifNoneMatch is not null)
            request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);

        using var response = await _http.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);

        return (
            (int)response.StatusCode,
            text.Length == 0 ? null : JsonNode.Parse(text),
            response.Headers.ETag?.ToString()
        );
    }

    private async Task<(int Status, string? Error)> ErrorAsync(string path)
    {
        var (status, json, _) = await GetAsync(path);

        return (status, (string?)json?["error"]);
    }

    private async Task<(int Status, string Body)> PostAsync(string body)
    {
        using var response = await _http.PostAsync(
            "/api/public/marketplace/stats/batch",
            new StringContent(body, Encoding.UTF8, "application/json"),
            Ct
        );

        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _server.StopAsync(CancellationToken.None);
        _db.Dispose();
    }
}
