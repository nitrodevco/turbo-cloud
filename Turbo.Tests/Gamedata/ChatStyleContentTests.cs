using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Assets.Conversion;
using Turbo.Assets.Nitro;
using Turbo.Database.Entities.Players;
using Turbo.Gamedata.ChatStyles;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Habbo.Client;
using Turbo.Habbo.Client;
using Turbo.Players.Providers;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Content;
using Turbo.Plugins.Data;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Plugins.Enums.PluginContentOutcome;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// Chat styles in a plugin's content (<c>docs/packs.md</c>), over the real plugin manager, ledger
/// and chat style service: a pack's styles are saved with the bitmaps beside its list and built
/// into the client's bundle once, a plugin made from the hotel's styles holds their bitmaps, a
/// style of Habbo's is never written over, and a style players own stays when its plugin goes.
/// </summary>
public sealed class ChatStyleContentTests
{
    private const string KEY = "bubbles";

    private const string POINTS =
        """{"scale9":{"x":29,"y":17,"width":1,"height":1},"textFieldMargins":{"x":28,"y":4,"width":12,"height":7},"fontSize":12}""";

    private static readonly PlayerId STAFF = new(7);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_packs_styles_are_drawn_from_its_bitmaps_in_one_build_and_follow_its_next_version()
    {
        using var hotel = new Hotel();

        var first = await hotel.InstallAsync(
            "1.0.0",
            Pack(
                $"[{Style(60, "pack_plane", "\"staffOnly\": true")}, {Style(61, "pack_cloud")}]",
                [.. Look("pack_plane"), .. Look("pack_cloud", colour: true)]
            )
        );

        Outcomes(first).Should().Equal(("60", Given), ("61", Given));

        var styles = (await hotel.Styles.ListAsync(Ct)).Styles.ToDictionary(x => x.ClientStyleId);

        (styles[60].AssetId, styles[60].StaffOnly, styles[60].Drawable)
            .Should()
            .Be(("pack_plane", true, true));
        styles[60]
            .Bitmaps.Should()
            .BeEquivalentTo("chat_bubble_base", "chat_bubble_pointer", "selector_preview");
        styles[61].Bitmaps.Should().Contain("chat_bubble_color");
        // Chat follows at once, and the client's bundle holds both.
        hotel.Provider.GetChatStyle(60)!.StaffOnly.Should().BeTrue();
        hotel.BuiltIds().Should().Equal(60, 61);

        // Saved as the plugin's, and the bundle built once for them both.
        var log = hotel.Log.Entries.Select(x => x.Message).ToList();

        log.Where(x => x.Contains("saved chat style"))
            .Should()
            .Equal(
                "Plugin bubbles (player 7) saved chat style 60 (pack_plane) with 3 bitmaps",
                "Plugin bubbles (player 7) saved chat style 61 (pack_cloud) with 4 bitmaps"
            );
        log.Count(x => x.StartsWith("Built the", StringComparison.Ordinal)).Should().Be(1);

        // The next version draws the plane's pointer anew and leaves the cloud its colour layer no more.
        var pointer = ChatStyleServiceTests.Png(9, 6, 1);
        var next = await hotel.InstallAsync(
            "1.1.0",
            Pack(
                $"[{Style(60, "pack_plane", "\"staffOnly\": true")}, {Style(61, "pack_cloud")}]",
                [
                    .. Look("pack_plane").Where(x => x.File != "chat_bubble_pointer"),
                    ("pack_plane", "chat_bubble_pointer", pointer),
                    .. Look("pack_cloud"),
                ]
            )
        );

        Outcomes(next).Should().Equal(("60", Updated), ("61", Updated));
        RgbaImage
            .Decode((await hotel.Styles.GetBitmapAsync(styles[60].Id, "chat_bubble_pointer", Ct))!)
            .SameAs(RgbaImage.Decode(pointer))
            .Should()
            .BeTrue();
        (await hotel.Styles.ListAsync(Ct))
            .Styles.Single(x => x.ClientStyleId == 61)
            .Bitmaps.Should()
            .NotContain("chat_bubble_color");

        // And a version that changes nothing writes nothing.
        Outcomes(
                await hotel.InstallAsync(
                    "1.2.0",
                    Pack(
                        $"[{Style(60, "pack_plane", "\"staffOnly\": true")}, {Style(61, "pack_cloud")}]",
                        [
                            .. Look("pack_plane").Where(x => x.File != "chat_bubble_pointer"),
                            ("pack_plane", "chat_bubble_pointer", pointer),
                            .. Look("pack_cloud"),
                        ]
                    )
                )
            )
            .Should()
            .Equal(("60", Unchanged), ("61", Unchanged));
    }

    [Fact]
    public async Task A_plugin_made_from_the_hotels_styles_holds_their_bitmaps_and_another_hotel_takes_them_as_they_were()
    {
        using var hotel = new Hotel();

        await hotel.Styles.SaveAsync(
            0,
            new ChatStyleEdit
            {
                ClientStyleId = 70,
                AssetId = "own_bats",
                ClubOnly = true,
                // The keys in another order than a pack writes them.
                RegPoints =
                    """{"textFieldMargins":{"x":28,"y":4,"width":12,"height":7},"scale9":{"x":29,"y":17,"width":1,"height":1},"fontSize":12}""",
                Files = Look("own_bats", colour: true)
                    .ToDictionary(x => x.File, x => (byte[]?)x.Png),
            },
            STAFF,
            Ct
        );

        var section = hotel.Content.Find(ChatStyleContentSection.NAME)!;
        var rows = await section.ReadAsync(null, Ct);
        var files = await section.WritePackAsync([.. rows.Where(x => x.Key == "70")], Ct);

        files
            .Keys.Should()
            .BeEquivalentTo(
                "chat-styles.json",
                "chat-styles/own_bats/chat_bubble_base.png",
                "chat-styles/own_bats/chat_bubble_pointer.png",
                "chat-styles/own_bats/selector_preview.png",
                "chat-styles/own_bats/chat_bubble_color.png"
            );

        // The list says the style; its bitmaps are the files, and the list says nothing of them.
        var listed = JsonNode
            .Parse(Encoding.UTF8.GetString(files["chat-styles.json"]))!
            .AsArray()
            .Single()!
            .AsObject();

        listed
            .Select(x => x.Key)
            .Should()
            .Equal(
                "clientStyleId",
                "assetId",
                "clubOnly",
                "ambassadorOnly",
                "staffOnly",
                "purchasable",
                "system",
                "staffOverrideable",
                "allowHtml",
                "notification",
                "regPoints"
            );
        listed["regPoints"]!
            .AsObject()
            .Select(x => x.Key)
            .Should()
            .Equal("fontSize", "scale9", "textFieldMargins");

        (string Name, byte[] Data)[] pack = [.. files.Select(x => ($"content/{x.Key}", x.Value))];

        // The hotel it was made from has every style of it already, as it is.
        Outcomes(await hotel.InstallAsync("1.0.0", pack)).Should().Equal(("70", Adopted));

        using var other = new Hotel();

        Outcomes(await other.InstallAsync("1.0.0", pack)).Should().Equal(("70", Given));

        var taken = (await other.Styles.ListAsync(Ct)).Styles.Single(x => x.ClientStyleId == 70);

        (taken.AssetId, taken.ClubOnly, taken.Drawable).Should().Be(("own_bats", true, true));
        taken.Bitmaps.Should().HaveCount(4);
        (
            await other
                .Content.Find(ChatStyleContentSection.NAME)!
                .ReadAsync(new ContentLookup(["70"], []), Ct)
        )
            .Single()
            .Value.Should()
            .Be(rows.Single(x => x.Key == "70").Value);
    }

    [Fact]
    public async Task A_style_the_hotel_has_is_kept_until_staff_replace_it_and_one_of_habbos_never_is()
    {
        using var hotel = new Hotel();

        // Habbo's client draws normal (0) and bats (24); the hotel added 70 itself.
        hotel.Db.Insert(
            new PlayerChatStyleEntity
            {
                Id = 2,
                ClientStyleId = 24,
                Name = "bats_old",
            }
        );
        await hotel.TakeHabbosAsync();
        await hotel.Styles.SaveAsync(
            0,
            new ChatStyleEdit
            {
                ClientStyleId = 70,
                AssetId = "own_plane",
                RegPoints = POINTS,
                Files = Look("own_plane", colour: true)
                    .ToDictionary(x => x.File, x => (byte[]?)x.Png),
            },
            STAFF,
            Ct
        );

        var pack = Pack(
            $"[{Style(24, "pack_bats")}, {Style(70, "pack_plane", "\"clubOnly\": true")}]",
            [.. Look("pack_bats"), .. Look("pack_plane")]
        );

        Outcomes(await hotel.InstallAsync("1.0.0", pack))
            .Should()
            .Equal(("24", Kept), ("70", Kept));

        var replaced = await hotel.RetryAsync(new PluginContentOptions(STAFF, Overwrite: true));

        Outcomes(replaced).Should().Equal(("24", Refused), ("70", Updated));
        replaced
            .Content!.Sections.Single()
            .Items[0]
            .Reason.Should()
            .Contain("never replaces Habbo's");

        var styles = (await hotel.Styles.ListAsync(Ct)).Styles.ToDictionary(x => x.ClientStyleId);

        styles[24].AssetId.Should().Be("bats");
        (styles[70].AssetId, styles[70].ClubOnly).Should().Be(("pack_plane", true));
        // The pack's style has no colour layer, so the hotel's row has none now.
        styles[70].Bitmaps.Should().NotContain("chat_bubble_color");
    }

    [Fact]
    public async Task A_style_whose_file_is_no_bitmap_is_not_read_one_named_like_another_is_refused_alone_and_a_plan_saves_nothing()
    {
        using var hotel = new Hotel();

        var pack = Pack(
            $"[{Style(60, "pack_torn")}, {Style(61, "normal")}, {Style(62, "pack_pair")}, {Style(63, "pack_pair")}, {Style(64, "../up")}]",
            [("pack_torn", "chat_bubble_base", "not a png"u8.ToArray()), .. Look("pack_pair")]
        );

        await using (var package = new MemoryStream(PluginPackages.Zip(KEY, "1.0.0", pack)))
        {
            var plan = await hotel.Plugins.PlanInstallAsync(
                package,
                _ => null,
                new PluginContentOptions(STAFF),
                Ct
            );

            Outcomes(plan).Should().Equal(("61", Refused), ("62", Given), ("63", Refused));
        }

        (await hotel.Styles.ListAsync(Ct)).Styles.Select(x => x.ClientStyleId).Should().Equal(0);
        hotel.Log.Entries.Should().BeEmpty("a plan saves and builds nothing");

        var installed = await hotel.InstallAsync("1.0.0", pack);
        var report = installed.Content!.Sections.Single();

        Outcomes(installed).Should().Equal(("61", Refused), ("62", Given), ("63", Refused));
        report.Items[0].Reason.Should().Be("Another chat style is called normal.");
        // The pack's own second style of a name is checked against its first.
        report.Items[2].Reason.Should().Be("Another chat style is called pack_pair.");
        report
            .Faults.Select(x => (x.Item, x.Why))
            .Should()
            .SatisfyRespectively(
                x =>
                {
                    x.Item.Should().Be("item 1");
                    x.Why.Should().StartWith("chat_bubble_base is not an image");
                },
                x =>
                {
                    x.Item.Should().Be("item 5");
                    x.Why.Should().Contain("letters, digits, _ and -");
                }
            );
        (await hotel.Styles.ListAsync(Ct))
            .Styles.Select(x => x.ClientStyleId)
            .Should()
            .Equal(0, 62);
    }

    [Fact]
    public async Task A_style_players_own_stays_when_its_plugin_goes_and_the_rest_go_with_it()
    {
        using var hotel = new Hotel();

        await hotel.InstallAsync(
            "1.0.0",
            Pack(
                $"[{Style(60, "pack_plane", "\"purchasable\": true")}, {Style(61, "pack_cloud")}]",
                [.. Look("pack_plane"), .. Look("pack_cloud")]
            )
        );

        var styles = (await hotel.Styles.ListAsync(Ct)).Styles.ToDictionary(x => x.ClientStyleId);
        var alice = new PlayerEntity
        {
            Id = 20,
            Name = "Alice",
            Figure = "hd-180-1",
            Gender = AvatarGenderType.Female,
            PlayerStatus = PlayerStatusType.Offline,
        };

        await using (var db = await hotel.Db.CreateDbContextAsync(Ct))
        {
            db.PlayerOwnedChatStyles.Add(
                new PlayerChatStyleOwnedEntity
                {
                    PlayerEntityId = alice.Id,
                    ChatStyleId = styles[60].Id,
                    PlayerEntity = alice,
                    ChatStyle = await db.PlayerChatStyles.SingleAsync(
                        x => x.Id == styles[60].Id,
                        Ct
                    ),
                }
            );
            await db.SaveChangesAsync(Ct);
        }

        var plan = (await hotel.Plugins.PlanUninstallAsync(KEY, Ct))!;

        plan.Data.Where(x => x.Kind == PluginDataKind.Content)
            .Select(x => (x.Name, x.Count, x.Detail))
            .Should()
            .Equal(("Chat styles", 1L, "Stay: 1 in use."));
        hotel.BuiltIds().Should().Equal(60, 61);

        var result = await hotel.Plugins.UninstallAsync(
            KEY,
            PluginUninstallMode.DeleteData,
            STAFF,
            Ct
        );

        result!.Ok.Should().BeTrue(result.Message);
        (await hotel.Styles.ListAsync(Ct))
            .Styles.Select(x => x.ClientStyleId)
            .Should()
            .Equal(0, 60);
        hotel.BuiltIds().Should().Equal(60);
        hotel
            .Log.Entries.Select(x => x.Message)
            .Should()
            .Contain("Plugin bubbles (player 7) removed chat style 61 (pack_cloud)");
    }

    /// <summary>A style as a pack's list holds it: its client id, its asset id, the reg points, and what else is given.</summary>
    private static string Style(int id, string assetId, string? more = null) =>
        $$"""{ "clientStyleId": {{id}}, "assetId": "{{assetId}}", "regPoints": {{POINTS}}{{(
            more is null ? "" : ", " + more
        )}} }""";

    /// <summary>The bitmaps the client draws a style from, and its colour layer when asked.</summary>
    private static (string AssetId, string File, byte[] Png)[] Look(
        string assetId,
        bool colour = false
    ) =>
        [
            (assetId, "chat_bubble_base", ChatStyleServiceTests.Png(40, 30, 5)),
            (assetId, "chat_bubble_pointer", ChatStyleServiceTests.Png(9, 6, 0)),
            (assetId, "selector_preview", ChatStyleServiceTests.Png(30, 20, 0)),
            .. colour
                ? [(assetId, "chat_bubble_color", ChatStyleServiceTests.Png(40, 30, 0))]
                : Array.Empty<(string, string, byte[])>(),
        ];

    /// <summary>A plugin's files: the list of its styles, and each bitmap in the folder of its style.</summary>
    private static (string Name, byte[] Data)[] Pack(
        string styles,
        (string AssetId, string File, byte[] Png)[] bitmaps
    ) =>
        [
            ($"content/{ChatStyleContentSection.NAME}.json", Encoding.UTF8.GetBytes(styles)),
            .. bitmaps.Select(x =>
                ($"content/{ChatStyleContentSection.NAME}/{x.AssetId}/{x.File}.png", x.Png)
            ),
        ];

    private static (string Key, PluginContentOutcome Outcome)[] Outcomes(
        PluginActionResult result
    ) => [.. result.Content!.Sections.Single().Items.Select(x => (x.Key, x.Outcome))];

    /// <summary>
    /// A hotel whose chat style service and plugin system are the real ones, over a database, an
    /// asset folder and a plugins folder of its own. It starts with the normal bubble (0), as a
    /// hotel does, without a look.
    /// </summary>
    private sealed class Hotel : IDisposable
    {
        private readonly AssetFolder _assets;
        private readonly ChatStyleServiceTests.Host _habbo = new();
        private readonly HabboClientService _client;
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "turbo-chat-style-content-" + Guid.NewGuid().ToString("N")
        );

        public Hotel()
        {
            Directory.CreateDirectory(_folder);
            _assets = new AssetFolder(Db);
            Provider = new ChatStyleProvider(Db, NullLogger<IChatStyleProvider>.Instance);
            _client = new HabboClientService(
                _habbo,
                _assets.Store.ClientOptions(
                    new TestOptionsMonitor<GamedataConfig>(new GamedataConfig())
                ),
                TimeProvider.System,
                NullLogger<HabboClientService>.Instance
            );
            Styles = new ChatStyleService(
                Db,
                _assets.Store,
                Provider,
                _client,
                Options.Create(new GamedataConfig()),
                TimeProvider.System,
                Log
            );
            Db.Insert(
                new PlayerChatStyleEntity
                {
                    Id = 1,
                    ClientStyleId = 0,
                    Name = "normal",
                }
            );

            var ledger = new PluginContentLedger(Db);
            var host = new ServiceCollection()
                .AddSingleton<IContentSection>(new ChatStyleContentSection(Styles))
                .AddSingleton(sp => new PluginManager(
                    sp,
                    new AssemblyProcessor([]),
                    Options.Create(
                        new PluginConfig { PluginFolderPath = _folder, UploadEnabled = true }
                    ),
                    NullLogger<PluginManager>.Instance
                ))
                .BuildServiceProvider();
            var tables = new PluginTables(
                Db,
                TestDatabaseDump.Create(),
                NullLogger<PluginTables>.Instance
            );

            Content = new PluginContent(host, ledger, NullLogger<PluginContent>.Instance);
            Plugins = new PluginAdministration(
                host.GetRequiredService<PluginManager>(),
                tables,
                [
                    tables,
                    new PluginContentData(Content, ledger, NullLogger<PluginContentData>.Instance),
                ],
                NullLogger<PluginAdministration>.Instance,
                Content
            );
        }

        public SqliteDb Db { get; } = new();

        public CapturingLogger<ChatStyleService> Log { get; } = new();

        public ChatStyleProvider Provider { get; }

        public ChatStyleService Styles { get; }

        public PluginContent Content { get; }

        public PluginAdministration Plugins { get; }

        public void Dispose()
        {
            _habbo.Dispose();
            _assets.Dispose();
            Db.Dispose();

            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }

        /// <summary>Staff install the plugin at a version, its content these files.</summary>
        public async Task<PluginActionResult> InstallAsync(
            string version,
            (string Name, byte[] Data)[] files
        )
        {
            await using var package = new MemoryStream(PluginPackages.Zip(KEY, version, files));
            var result = await Plugins.InstallAsync(
                package,
                _ => null,
                new PluginContentOptions(STAFF),
                Ct
            );

            result.Ok.Should().BeTrue(result.Message);

            return result;
        }

        /// <summary>Staff install the content of the plugin as it lies in its folder again, as asked.</summary>
        public async Task<PluginActionResult> RetryAsync(PluginContentOptions options)
        {
            var result = (
                await Plugins.InstallContentAsync(KEY, _ => null, options, dryRun: false, Ct)
            )!;

            result.Ok.Should().BeTrue(result.Message);

            return result;
        }

        /// <summary>The styles of Habbo's client (normal and bats) taken in, as Sync &amp; publish does.</summary>
        public async Task TakeHabbosAsync()
        {
            TestClientRelease.Serve(
                (url, data) => _habbo.Files[url] = data,
                (ChatStyleLibrary.CLIENT_LIBRARY, ChatStyleServiceTests.ChatLibrary(newer: false))
            );
            await _client.CheckAsync(wait: true, Ct);
            await Styles.ImportFromClientAsync(STAFF, replaceChanged: false, Ct);
        }

        /// <summary>The client ids of the styles in the bundle the client draws them from, in its order.</summary>
        public int[] BuiltIds() =>
            [
                .. JsonNode.Parse(
                    NitroBundle
                        .Read(
                            File.ReadAllBytes(
                                _assets.Store.FullPathOf(
                                    AssetBundleKind.Template,
                                    ChatStyleLibrary.LIBRARY
                                )
                            )
                        )
                        .Files[ChatStyleLibrary.DEFINITIONS_FILE]
                )!["styles"]!
                    .AsArray()
                    .Select(x => x!["id"]!.GetValue<int>()),
            ];
    }
}
