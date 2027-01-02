using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Database.Entities.Furniture;
using Turbo.Gamedata.ChatStyles;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Figures;
using Turbo.Gamedata.Furniture;
using Turbo.Habbo.Client;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Assets;
using Turbo.Tests.Gamedata;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// What the panel's Import page asks (<c>docs/admin-panel.md</c>, <i>Import</i>), over the real
/// asset folder, figure data and furni library: a file is said for what it is before anything is
/// kept, and a clothing bundle dropped in by itself is worn by the players staff chose.
/// </summary>
public sealed class ImportEndpointsTests : IAsyncDisposable
{
    private const string SHIRT = "shirt_M_neon";
    private const int SHIRT_PIECE = 20_000;
    private const int HANGER = 1;
    private const int POSTER = 2;

    private static readonly PlayerId STAFF = new(1);

    private readonly FigureHotel _hotel = new();
    private readonly HttpClient _client = new();
    private readonly ChatStyleServiceTests.Host _habbo = new();
    private readonly IHostedService _server;
    private readonly string _url = $"http://127.0.0.1:{TestPorts.Free()}";

    /// <summary>The nodes the staff member holds.</summary>
    private Func<string, bool> _holds = _ => true;

    public ImportEndpointsTests()
    {
        var fakes = _hotel.Fakes;

        fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(
                new AdminSessionSnapshot
                {
                    PlayerId = STAFF.Value,
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                }
            );
        fakes.Handlers["HasAsync"] = call => Task.FromResult(_holds((string)call.Args[0]!));
        fakes.RegisterLogics(["default_floor", PurchasableClothing.LOGIC_NAME], ["default_wall"]);

        var furniture = TestFurniLibrary.Create(_hotel.Db, fakes, _hotel.Writes);

        fakes.Instances[(typeof(IDbContextFactory<TurboDbContext>), null)] = _hotel.Db;
        fakes.Instances[(typeof(IAssetBundleStore), null)] = _hotel.Folder.Store;
        fakes.Instances[(typeof(IAssetBundleService), null)] = _hotel.Assets;
        fakes.Instances[(typeof(IGamedataFurnitureService), null)] = furniture;
        fakes.Instances[(typeof(IGamedataFigureService), null)] = _hotel.Figures;
        fakes.Instances[(typeof(IGamedataClothingService), null)] = new GamedataClothingService(
            _hotel.Db,
            _hotel.Folder.Store,
            _hotel.Figures,
            furniture,
            NullLogger<GamedataClothingService>.Instance
        );
        fakes.Instances[(typeof(IChatStyleService), null)] = new ChatStyleService(
            _hotel.Db,
            _hotel.Folder.Store,
            fakes.Create<IChatStyleProvider>(),
            new HabboClientService(
                _habbo,
                _hotel.Folder.Store.ClientOptions(
                    new TestOptionsMonitor<GamedataConfig>(new GamedataConfig())
                ),
                TimeProvider.System,
                NullLogger<HabboClientService>.Instance
            ),
            Options.Create(new GamedataConfig()),
            TimeProvider.System,
            NullLogger<ChatStyleService>.Instance
        );
        (_server, _, _) = AdminApiServerTests.Build(_url, fakes, NullLoggerFactory.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync(CancellationToken.None);
        _habbo.Dispose();
        _hotel.Dispose();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public async Task A_clothing_bundle_dropped_in_by_itself_is_worn_by_those_staff_chose_and_no_others(
        int club,
        bool owned
    )
    {
        await StartAsync();

        // What it says of itself: a shirt for men, its first layer in the first colour.
        var read = (await JsonAsync(await ReadAsync($"{SHIRT}.nitro", Shirt()))).GetProperty(
            "bundle"
        );
        var piece = read.GetProperty("clothing");

        read.GetProperty("kind").GetString().Should().Be("figure");
        read.GetProperty("inHotel").GetBoolean().Should().BeFalse();
        piece.GetProperty("kind").GetString().Should().Be("ch");
        piece.GetProperty("gender").GetString().Should().Be("M");
        PartsOf(piece, "parts").Should().Equal(("ch", 900, 1), ("ls", 900, 1), ("ch", 901, 2));

        // Read, and nothing kept.
        (await UnwornAsync()).Should().BeEmpty();
        File.Exists(_hotel.Folder.Store.FullPathOf(AssetBundleKind.Figure, SHIRT))
            .Should()
            .BeFalse();

        await KeepAsync(SHIRT, Shirt());
        (await IdsAsync(await MakeAsync(Piece(club: club, owned: owned))))
            .Should()
            .Equal(SHIRT_PIECE);

        var figures = await _hotel.FigureData.GetAsync(Ct);

        bool Wears(AvatarGenderType gender, bool isMember, bool owns) =>
            FigureRules
                .Fit(
                    figures,
                    $"ch-{SHIRT_PIECE}-10-10",
                    gender,
                    isMember ? FigureRules.CLUB_LEVEL : 0,
                    owns ? new HashSet<int> { SHIRT_PIECE } : []
                )
                .Contains($"ch-{SHIRT_PIECE}", StringComparison.Ordinal);

        Wears(AvatarGenderType.Male, isMember: true, owns: true).Should().BeTrue();
        Wears(AvatarGenderType.Male, isMember: false, owns: true).Should().Be(club == 0);
        Wears(AvatarGenderType.Male, isMember: true, owns: false).Should().Be(!owned);
        Wears(AvatarGenderType.Female, isMember: true, owns: true).Should().BeFalse();
    }

    [Fact]
    public async Task A_piece_only_its_owner_may_wear_is_given_by_the_furni_staff_pick()
    {
        await StartAsync();
        _hotel.Db.Insert(Furni(HANGER, ProductType.Floor, "hanger", "default_floor"));
        _hotel.Db.Insert(Furni(POSTER, ProductType.Wall, "poster", "default_wall"));
        await KeepAsync(SHIRT, Shirt());

        // A poster can't be used for clothing: said before any piece is made.
        var refused = await MakeAsync(Piece(owned: true), POSTER);

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(refused)).Should().Contain("wall item");
        (await UnwornAsync()).Should().Equal(SHIRT);

        await IdsAsync(await MakeAsync(Piece(owned: true), HANGER));
        (await GivenAsync()).Should().Be("20000");

        // The next piece is given beside it.
        await IdsAsync(await MakeAsync(Piece(owned: true), HANGER));
        (await GivenAsync()).Should().Be("20000,20001");

        async Task<string?> GivenAsync()
        {
            await using var db = await _hotel.Db.CreateDbContextAsync(Ct);
            var hanger = await db.FurnitureDefinitions.SingleAsync(x => x.Id == HANGER, Ct);

            hanger.FurniCategory.Should().Be(FurnitureCategory.FigurePurchasableSet);
            hanger.Logic.Should().Be(PurchasableClothing.LOGIC_NAME);

            return hanger.CustomParams;
        }
    }

    [Fact]
    public async Task Clothing_kept_without_a_piece_is_listed_until_one_is_made_of_it()
    {
        await StartAsync();
        await KeepAsync(SHIRT, Shirt());
        (await UnwornAsync()).Should().Equal(SHIRT);

        // The form later is the one that was skipped, the parts now under the hotel's own numbers.
        var bundle = await JsonAsync(await GetAsync($"/gamedata/clothing/bundles/{SHIRT}"));

        PartsOf(bundle, "parts")
            .Should()
            .Equal(("ch", 20_000, 1), ("ls", 20_000, 1), ("ch", 20_001, 2));
        await IdsAsync(await MakeAsync(Piece(numbers: (20_000, 20_001))));
        (await UnwornAsync()).Should().BeEmpty();

        // Making one changes the hotel's clothing, so it needs that node.
        _holds = node => node != PermissionNodes.Gamedata.MANAGE;
        (await MakeAsync(Piece())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_newer_file_of_clothing_keeps_its_pieces_and_says_which_parts_it_gained_and_lost()
    {
        await StartAsync();
        await KeepAsync(SHIRT, Shirt());
        await IdsAsync(await MakeAsync(Piece()));

        var newer = FigureHotel.Library(SHIRT, ("ch", 900), ("ls", 900), ("ch", 902));
        var read = (await JsonAsync(await ReadAsync($"{SHIRT}.nitro", newer))).GetProperty(
            "bundle"
        );
        var clothing = read.GetProperty("clothing");

        read.GetProperty("inHotel").GetBoolean().Should().BeTrue();
        clothing
            .GetProperty("pieces")
            .EnumerateArray()
            .Select(x => x.GetInt32())
            .Should()
            .Equal(SHIRT_PIECE);
        clothing
            .GetProperty("parts")
            .EnumerateArray()
            .Where(x => x.GetProperty("isNew").GetBoolean())
            .Select(x => x.GetProperty("number").GetInt32())
            .Should()
            .Equal(902);
        PartsOf(clothing, "lost").Should().Equal(("ch", 20_001, 0));

        // Staff add the new part to the piece, which stays the one players wear.
        await KeepAsync(SHIRT, newer);
        (
            await IdsAsync(
                await MakeAsync(
                    new
                    {
                        bundle = SHIRT,
                        parts = new[]
                        {
                            new
                            {
                                type = "ch",
                                number = 902,
                                color = 1,
                            },
                        },
                        pieceId = SHIRT_PIECE,
                    }
                )
            )
        )
            .Should()
            .Equal(SHIRT_PIECE);

        await using var db = await _hotel.Db.CreateDbContextAsync(Ct);

        (
            await db
                .FigureSetParts.Where(x => x.FigureSetEntityId == SHIRT_PIECE)
                .Select(x => x.Part!.FileId)
                .ToListAsync(Ct)
        )
            .Should()
            .BeEquivalentTo([900, 900, 901, 902]);
    }

    [Fact]
    public async Task A_bundle_of_Habbos_name_is_kept_only_once_staff_say_that_Habbos_goes()
    {
        const string HABBOS = "shirt_U_habbo";

        await StartAsync();
        await _hotel.HabboShipsAsync(HABBOS, ("ch", 77));

        var mine = FigureHotel.Library(HABBOS, ("ch", 77), ("ls", 77));

        (await JsonAsync(await ReadAsync($"{HABBOS}.nitro", mine)))
            .GetProperty("bundle")
            .GetProperty("isHabbo")
            .GetBoolean()
            .Should()
            .BeTrue();

        // Under another name it is the hotel's own.
        (await JsonAsync(await ReadAsync($"{HABBOS}.nitro", mine, SHIRT)))
            .GetProperty("bundle")
            .GetProperty("isHabbo")
            .GetBoolean()
            .Should()
            .BeFalse();

        var refused = await PostAsync("/assets/upload", Form($"{HABBOS}.nitro", mine));

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(refused)).Should().Contain("Habbo");
        (await PostAsync("/assets/upload", Form($"{HABBOS}.nitro", mine, ("replaceHabbo", "true"))))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_picture_goes_where_the_client_asks_for_one_of_its_kind()
    {
        const string BADGE = "c_images/album1584/ABC01.gif";

        await StartAsync();

        var badge = TestPictures.Png(40, 40);

        // As small as a badge is one, and the client asks for it as .gif.
        Placing(await ReadAsync("ABC01.png", badge)).Should().Be((BADGE, false, false));
        // A catalog icon is known by its name; a larger picture is for staff to say.
        Placing(await ReadAsync("icon_9001.png", TestPictures.Png()))
            .Should()
            .Be(("c_images/catalogue/icon_9001.png", false, false));
        Placing(await ReadAsync("summer.png", TestPictures.Png(300, 90)))
            .Should()
            .Be((null, false, false));
        Placing(
                await ReadAsync(
                    "summer.png",
                    TestPictures.Png(300, 90),
                    "c_images/Quests/summer.png"
                )
            )
            .Should()
            .Be(("c_images/Quests/summer.png", false, false));

        (await KeepFileAsync(BADGE, badge)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (
            await File.ReadAllBytesAsync(
                _hotel.Folder.Store.FullPathOf(AssetBundleKind.Badge, "ABC01.gif"),
                Ct
            )
        )
            .Should()
            .Equal(badge);
        Placing(await ReadAsync("ABC01.png", badge)).Should().Be((BADGE, true, true));
        Placing(await ReadAsync("ABC01.png", TestPictures.Png(39, 40)))
            .Should()
            .Be((BADGE, true, false));

        // Nowhere else in the asset folder, and nothing that is no picture.
        (await KeepFileAsync("bundled/furniture/lamp.nitro", badge))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        (await KeepFileAsync(BADGE, "just words"u8.ToArray()))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        (await ReadAsync("notes.txt", "just words"u8.ToArray()))
            .StatusCode.Should()
            .Be(HttpStatusCode.UnprocessableEntity);

        (string?, bool, bool) Placing(HttpResponseMessage response)
        {
            var file = JsonAsync(response).GetAwaiter().GetResult().GetProperty("file");

            file.GetProperty("problem").ValueKind.Should().Be(JsonValueKind.Null);

            return (
                file.GetProperty("path").GetString(),
                file.GetProperty("inHotel").GetBoolean(),
                file.GetProperty("isUnchanged").GetBoolean()
            );
        }
    }

    [Fact]
    public async Task Each_file_needs_the_node_of_the_page_it_would_be_changed_on()
    {
        const string BADGE = "c_images/album1584/ABC01.gif";
        const string HEADER = "c_images/catalogue/summer.gif";

        await StartAsync();

        var picture = TestPictures.Png(40, 40);

        _holds = node => node != PermissionNodes.Catalog.MANAGE;
        (await KeepFileAsync(HEADER, picture)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await KeepFileAsync(BADGE, picture)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        _holds = node => node != PermissionNodes.Gamedata.MANAGE;
        (await KeepFileAsync(HEADER, picture)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await KeepFileAsync(BADGE, picture)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Who sees only the catalog is told of pictures, and not what is among the bundles.
        _holds = node => node is PermissionNodes.Admin.PANEL or PermissionNodes.Admin.CATALOG_VIEW;
        (await ReadAsync("ABC01.png", picture)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync($"{SHIRT}.nitro", Shirt()))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);

        _holds = node => node == PermissionNodes.Admin.PANEL;
        (await ReadAsync("ABC01.png", picture)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_chat_bubbles_library_says_which_bubbles_it_brings_and_is_taken_in_as_one()
    {
        const string FILE = $"{ChatStyleLibrary.LIBRARY}.nitro";

        await StartAsync();

        var bubbles = ChatStyleServiceTests.Bundle();
        var read = (await JsonAsync(await ReadAsync(FILE, bubbles))).GetProperty("chatStyles");

        read.GetProperty("styles").GetInt32().Should().Be(3);
        read.GetProperty("added").GetInt32().Should().Be(3);
        (await KeptAsync()).Should().BeEmpty();

        // The bubbles are the content's: who may not see it is told nothing of them.
        _holds = node => node != PermissionNodes.Admin.CONTENT_VIEW;
        (await ReadAsync(FILE, bubbles)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // And who sees only the content is told of them, and nothing of the other bundles.
        _holds = node => node is PermissionNodes.Admin.PANEL or PermissionNodes.Admin.CONTENT_VIEW;
        (await ReadAsync(FILE, bubbles)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync($"{SHIRT}.nitro", Shirt()))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        (await PostAsync("/content/chat-styles/import", Form(FILE, bubbles)))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);

        _holds = _ => true;
        (await PostAsync("/content/chat-styles/import", Form(FILE, bubbles)))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
        (await KeptAsync()).Should().Equal(0, 24, 37);
        (await JsonAsync(await ReadAsync(FILE, bubbles)))
            .GetProperty("chatStyles")
            .GetProperty("isUnchanged")
            .GetBoolean()
            .Should()
            .BeTrue();

        async Task<List<int>> KeptAsync()
        {
            await using var db = await _hotel.Db.CreateDbContextAsync(Ct);

            return await db
                .PlayerChatStyles.Select(x => x.ClientStyleId)
                .OrderBy(x => x)
                .ToListAsync(Ct);
        }
    }

    [Fact]
    public async Task A_furniture_bundle_says_which_furni_it_would_make_before_it_is_kept()
    {
        await StartAsync();

        var chest = LegacyNitroBundleTests.Legacy("old_chest");
        var read = (await JsonAsync(await ReadAsync("old_chest.nitro", chest))).GetProperty(
            "bundle"
        );
        var draft = read.GetProperty("furniture");

        read.GetProperty("kind").GetString().Should().Be("furniture");
        read.GetProperty("problem").ValueKind.Should().Be(JsonValueKind.Null);
        draft.GetProperty("existing").GetArrayLength().Should().Be(0);
        JsonDocument
            .Parse(draft.GetProperty("fields").GetString()!)
            .RootElement.GetProperty("classname")
            .GetString()
            .Should()
            .Be("old_chest");
        (await GetAsync("/assets/bundles/furniture/old_chest"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);

        // The same file again, once the hotel has it, is nothing new.
        await KeepAsync("old_chest", chest);
        (await JsonAsync(await ReadAsync("old_chest.nitro", chest)))
            .GetProperty("bundle")
            .GetProperty("isUnchanged")
            .GetBoolean()
            .Should()
            .BeTrue();
    }

    /// <summary>The hotel with Habbo's figure data taken in, answering.</summary>
    private async Task StartAsync()
    {
        await _hotel.Figures.ImportAsync(_hotel.Version(1, string.Empty), STAFF, Ct);
        await _server.StartAsync(Ct);
    }

    /// <summary>A shirt of two layers, the first with a sleeve.</summary>
    private static byte[] Shirt() =>
        FigureHotel.Library(SHIRT, ("ch", 900), ("ls", 900), ("ch", 901));

    /// <summary>The piece staff make of the shirt, its parts as its file numbers them unless given.</summary>
    private static object Piece(
        int club = 0,
        bool owned = false,
        (int First, int Second)? numbers = null
    )
    {
        var (first, second) = numbers ?? (900, 901);

        return new
        {
            bundle = SHIRT,
            parts = new[]
            {
                new
                {
                    type = "ch",
                    number = first,
                    color = 1,
                },
                new
                {
                    type = "ls",
                    number = first,
                    color = 1,
                },
                new
                {
                    type = "ch",
                    number = second,
                    color = 2,
                },
            },
            kind = "ch",
            gender = "M",
            club,
            owned,
            hides = Array.Empty<string>(),
        };
    }

    private static FurnitureDefinitionEntity Furni(
        int id,
        ProductType type,
        string name,
        string logic
    )
    {
        var furni = FurnitureRecords.Blank(type, 500 + id, name, logic);

        furni.Id = id;

        return furni;
    }

    private static List<(string?, int, int)> PartsOf(JsonElement bundle, string list) =>
        [
            .. bundle
                .GetProperty(list)
                .EnumerateArray()
                .Select(x =>
                    (
                        x.GetProperty("type").GetString(),
                        x.GetProperty("number").GetInt32(),
                        x.GetProperty("color").GetInt32()
                    )
                ),
        ];

    private async Task KeepAsync(string name, byte[] bundle)
    {
        var kept = await PostAsync("/assets/upload", Form($"{name}.nitro", bundle));

        kept.StatusCode.Should().Be(HttpStatusCode.OK, await kept.Content.ReadAsStringAsync(Ct));
    }

    private Task<HttpResponseMessage> KeepFileAsync(string path, byte[] data) =>
        PostAsync("/import/files", Form("file", data, ("path", path)));

    private Task<HttpResponseMessage> ReadAsync(
        string fileName,
        byte[] data,
        string? name = null
    ) =>
        PostAsync(
            "/import/read",
            name is null ? Form(fileName, data) : Form(fileName, data, ("name", name))
        );

    private Task<HttpResponseMessage> MakeAsync(object piece, int? furnitureId = null) =>
        PostAsync(
            "/gamedata/clothing",
            new StringContent(
                JsonSerializer.Serialize(new { pieces = new[] { piece }, furnitureId }),
                Encoding.UTF8,
                "application/json"
            )
        );

    private static async Task<int[]> IdsAsync(HttpResponseMessage made)
    {
        made.StatusCode.Should().Be(HttpStatusCode.OK, await made.Content.ReadAsStringAsync(Ct));

        return
        [
            .. (await JsonAsync(made))
                .GetProperty("ids")
                .EnumerateArray()
                .Select(x => x.GetInt32()),
        ];
    }

    private async Task<string?[]> UnwornAsync() =>
        [
            .. (await JsonAsync(await GetAsync("/gamedata/clothing/unworn")))
                .EnumerateArray()
                .Select(x => x.GetString()),
        ];

    private static MultipartFormDataContent Form(
        string fileName,
        byte[] data,
        params (string Name, string Value)[] fields
    )
    {
        var file = new ByteArrayContent(data);

        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        var form = new MultipartFormDataContent { { file, "file", fileName } };

        foreach (var (name, value) in fields)
            form.Add(new StringContent(value), name);

        return form;
    }

    private Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

    private Task<HttpResponseMessage> PostAsync(string path, HttpContent content) =>
        SendAsync(HttpMethod.Post, path, content);

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        HttpContent? content = null
    )
    {
        var request = new HttpRequestMessage(method, $"{_url}/api/admin{path}")
        {
            Content = content,
        };

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<string?> MessageAsync(HttpResponseMessage response) =>
        (await JsonAsync(response)).GetProperty("message").GetString();

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
}
