using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The pictures of an imported room's background and billboards: taken from the host they are on
/// into the hotel's own image library, where a publish sends them from, with the furni pointed at
/// the hotel's address for them. One that can't be had leaves its furni as it came.
/// </summary>
public sealed class RoomCopyPicturesTests : IDisposable
{
    private const string OWN_LIBRARY = "https://assets.example/c_images/";
    private const string SKY = "https://images.habbo.com/c_images/user-rooms-bgs/Night%20Sky.png";

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1];
    private static readonly byte[] Gif = [.. "GIF89a"u8, 2];

    private readonly RoomCopyWorld _copies = new();
    private readonly AssetFolder _folder;
    private readonly Host _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RoomCopyPicturesTests()
    {
        var db = _copies.World.Db;

        _folder = new AssetFolder(db);
        _copies.Library = new ImageLibraryCopies(
            db,
            _host,
            Options.Create(_folder.Config),
            new AssetBundleService(
                db,
                Options.Create(_folder.Config),
                _folder.Store,
                new AssetBundleChecks(db, Options.Create(_folder.Config), _folder.Store),
                _folder.FigureLibraries,
                _folder.EffectLibraries,
                _folder.PetLibraries,
                TimeProvider.System,
                NullLogger<IAssetBundleService>.Instance
            ),
            NullLogger<IImageLibraryCopies>.Instance
        );
        _copies.Define("ads_background", RoomBrandingFurniture.LOGIC_NAME);
        _copies.Define("ads_mpu_160", RoomBrandingFurniture.LOGIC_NAME);
        _copies.Define("mannequin");
    }

    public void Dispose()
    {
        _copies.Dispose();
        _folder.Dispose();
    }

    private void LibraryAt(string address) =>
        _copies.World.Db.Insert(
            new GamedataVariableEntity
            {
                Key = ClientImageVariables.IMAGE_LIBRARY,
                Value = $"\"{address}\"",
            }
        );

    private static RoomCopy Copy(params (string Name, string Picture)[] furni) =>
        new()
        {
            Format = RoomCopy.FORMAT,
            Version = RoomCopy.VERSION,
            Complete = true,
            Room = new()
            {
                Name = "Hills",
                OwnerName = "Someone",
                MaxUsers = 10,
            },
            Model = new()
            {
                Name = "model",
                Map = ["xxxxx", "x0000", "00000", "x0000"],
                DoorX = 0,
                DoorY = 2,
                DoorDirection = 2,
            },
            Paint = new(),
            FloorItems =
            [
                .. furni.Select(
                    (x, i) =>
                        new RoomCopyFloorItem
                        {
                            Id = 11 + i,
                            Name = x.Name,
                            X = 1,
                            Y = 1,
                            Z = i,
                            Data = new()
                            {
                                Kind = RoomCopyStuffKind.Map,
                                Map = new Dictionary<string, string?>
                                {
                                    ["state"] = "1",
                                    [RoomBrandingFurniture.IMAGE_URL] = x.Picture,
                                    ["offsetX"] = "-40",
                                },
                            },
                        }
                ),
            ],
        };

    /// <summary>What the client is told each built furni shows, in the copy's order.</summary>
    private List<string> Pictures() =>
        [
            .. _copies
                .World.Rows()
                .OrderBy(x => x.Id)
                .Select(x =>
                    JsonNode.Parse(x.ExtraData!)![ExtraDataSectionType.STUFF]!["Data"]![
                        RoomBrandingFurniture.IMAGE_URL
                    ]!.GetValue<string>()
                ),
        ];

    /// <summary>What staff are told of the pictures, among the rest of what a copy this bare lacks.</summary>
    private static List<RoomCopyNote> Notes(RoomCopyPlan plan) =>
        [.. plan.Notes.Where(x => x.Text.StartsWith("Background and billboard pictures"))];

    private async Task<List<string>> KeptAsync()
    {
        await using var db = await _copies.World.Db.CreateDbContextAsync(Ct);

        return await db
            .AssetBundles.AsNoTracking()
            .Where(x =>
                x.Kind == AssetBundleKind.LibraryImage
                && x.Source == AssetBundleSource.Upload
                && x.Hash != null
            )
            .OrderBy(x => x.Name)
            .Select(x => x.Name)
            .ToListAsync(Ct);
    }

    [Fact]
    public async Task A_built_room_shows_the_hotels_own_copies_of_its_pictures()
    {
        LibraryAt(OWN_LIBRARY);
        _host.Files[SKY] = Png;
        _host.Files["https://other.example/img.php?id=4"] = Gif;

        var built = await _copies.BuildAsync(
            Copy(
                ("ads_background", SKY),
                // The client asks for these over https whatever they say.
                ("ads_background", SKY.Replace("https:", "http:")),
                ("ads_mpu_160", "//other.example/img.php?id=4"),
                ("ads_background", "")
            ),
            Ct
        );

        var kept = await KeptAsync();
        var sky = kept.Should().ContainSingle(x => x.StartsWith("ads_bg/night_sky-")).Subject;
        var billboard = kept.Should().ContainSingle(x => x.StartsWith("ads_bg/img-")).Subject;

        kept.Should().HaveCount(2);
        _host.Requests.Should().HaveCount(2, "one picture is asked for once");
        sky.Should().EndWith(".png");
        billboard.Should().EndWith(".gif", "it is named by what it is");
        Pictures()
            .Should()
            .Equal(OWN_LIBRARY + sky, OWN_LIBRARY + sky, OWN_LIBRARY + billboard, "");
        (
            await File.ReadAllBytesAsync(
                _folder.Store.FullPathOf(AssetBundleKind.LibraryImage, sky),
                Ct
            )
        )
            .Should()
            .Equal(Png);
        Notes(built.Plan)
            .Should()
            .ContainSingle()
            .Which.Text.Should()
            .Contain("show once its assets are published");

        // Building the same file again brings nothing new.
        await _copies.BuildAsync(Copy(("ads_background", SKY)), Ct);
        (await KeptAsync()).Should().Equal(kept);
    }

    [Fact]
    public async Task A_picture_that_cannot_be_had_keeps_its_address_and_the_room_is_built()
    {
        const string GONE = "https://gone.example/bg.png";
        const string PAGE = "https://page.example/bg.png";

        LibraryAt(OWN_LIBRARY);
        _host.Files[SKY] = Png;
        _host.Files[PAGE] = "<html>Not here</html>"u8.ToArray();

        var built = await _copies.BuildAsync(
            Copy(
                ("ads_background", GONE),
                ("ads_background", PAGE),
                ("ads_background", "${image.library.url}bg.png"),
                ("ads_background", SKY)
            ),
            Ct
        );

        var kept = (await KeptAsync()).Should().ContainSingle().Subject;

        Pictures().Should().Equal(GONE, PAGE, "${image.library.url}bg.png", OWN_LIBRARY + kept);
        Notes(built.Plan)
            .Should()
            .ContainSingle(x => x.Text.Contains("could not be downloaded"))
            .Which.Count.Should()
            .Be(3);
    }

    [Fact]
    public async Task Without_an_address_of_its_own_the_hotel_leaves_the_pictures_where_they_are()
    {
        LibraryAt("//images.habbo.com/c_images/");
        _host.Files[SKY] = Png;

        var built = await _copies.BuildAsync(Copy(("ads_background", SKY)), Ct);

        Pictures().Should().Equal(SKY);
        _host.Requests.Should().BeEmpty();
        (await KeptAsync()).Should().BeEmpty();
        Notes(built.Plan)
            .Should()
            .ContainSingle()
            .Which.Text.Should()
            .Contain("no https address for pictures of its own");
    }

    [Fact]
    public async Task The_hotels_own_pictures_and_other_furnis_data_are_left_alone()
    {
        const string OWN = OWN_LIBRARY + "ads_bg/night_sky-0123456789ab.png";

        LibraryAt(OWN_LIBRARY);
        _host.Files[SKY] = Png;

        var built = await _copies.BuildAsync(Copy(("ads_background", OWN), ("mannequin", SKY)), Ct);

        Pictures().Should().Equal(OWN, SKY);
        _host.Requests.Should().BeEmpty();
        Notes(built.Plan).Should().BeEmpty();
    }

    [Fact]
    public async Task The_preview_says_the_pictures_are_copied_and_downloads_none()
    {
        LibraryAt(OWN_LIBRARY);
        _host.Files[SKY] = Png;

        var plan = await (await _copies.ServiceAsync(Ct)).PlanAsync(
            Copy(("ads_background", SKY), ("ads_mpu_160", SKY)),
            Ct
        );

        Notes(plan.Value!).Should().ContainSingle().Which.Count.Should().Be(1, "it is one picture");
        _host.Requests.Should().BeEmpty();
        (await KeptAsync()).Should().BeEmpty();
    }

    /// <summary>Every other host: the files given, and a 404 for the rest.</summary>
    private sealed class Host : HttpMessageHandler, IHttpClientFactory
    {
        public ConcurrentDictionary<string, byte[]> Files { get; } = new();

        public ConcurrentQueue<string> Requests { get; } = new();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var url = request.RequestUri!.AbsoluteUri;

            Requests.Enqueue(url);

            return Task.FromResult(
                Files.TryGetValue(url, out var data)
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(data),
                    }
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
            );
        }
    }
}
