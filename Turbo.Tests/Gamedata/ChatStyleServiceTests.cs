using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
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
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Providers;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The chat bubble styles whole: a habbo-free-flow-chat-com bundle taken in (each style's look and
/// bitmaps, put back to their own size where the bundle's packer trimmed them, and the library's
/// other bitmaps), who may speak with a style kept as the hotel set it, and the bundle built again
/// after every change - untrimmed, in the client's order, published from the bundle store.
/// </summary>
public sealed class ChatStyleServiceTests : IDisposable
{
    private static readonly PlayerId STAFF = new(7);

    private const string NORMAL_POINTS =
        """{"scale9":{"x":29,"y":17,"width":1,"height":1},"faceXY":{"x":13,"y":12},"textFieldMargins":{"x":28,"y":4,"width":12,"height":7},"pointerY":23,"fontSize":12,"fontFace":"Ubuntu","textColorRGB":0}""";

    private readonly SqliteDb _db = new();
    private readonly AssetFolder _folder;
    private readonly ChatStyleProvider _provider;
    private readonly Host _host = new();
    private readonly ChatStyleService _styles;

    /// <summary>The service, with <c>Turbo:Gamedata:ClientChatStyles</c> as given.</summary>
    private ChatStyleService Styles(string clientChatStyles) =>
        new(
            _db,
            _folder.Store,
            _provider,
            new HabboClientService(
                _host,
                _folder.Store.ClientOptions(
                    new TestOptionsMonitor<GamedataConfig>(new GamedataConfig())
                ),
                TimeProvider.System,
                NullLogger<HabboClientService>.Instance
            ),
            Options.Create(new GamedataConfig { ClientChatStyles = clientChatStyles }),
            TimeProvider.System,
            NullLogger<ChatStyleService>.Instance
        );

    public ChatStyleServiceTests()
    {
        _folder = new AssetFolder(_db);
        _provider = new ChatStyleProvider(_db, NullLogger<IChatStyleProvider>.Instance);
        _styles = Styles("follow");

        // The hotel's rows before any look: who may speak with each, as it set it.
        _db.Insert(
            new PlayerChatStyleEntity
            {
                Id = 1,
                ClientStyleId = 0,
                Name = "normal",
            }
        );
        _db.Insert(
            new PlayerChatStyleEntity
            {
                Id = 2,
                ClientStyleId = 24,
                Name = "bats_old",
            }
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _host.Dispose();
        _folder.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task a_new_style_is_offered_a_number_of_the_hotels_own_until_none_is_left()
    {
        // From 1000 the client reads a bubble as an NFT one.
        (await _styles.ListAsync(Ct)).NextId.Should().Be(500);

        Add(500);
        Add(999);
        (await _styles.ListAsync(Ct)).NextId.Should().Be(501);

        foreach (var number in Enumerable.Range(501, 498))
            Add(number);

        (await _styles.ListAsync(Ct)).NextId.Should().BeNull();

        void Add(int number) =>
            _db.Insert(
                new PlayerChatStyleEntity
                {
                    Id = number,
                    ClientStyleId = number,
                    Name = $"own_{number}",
                }
            );
    }

    [Fact]
    public async Task a_bundle_taken_in_gives_each_style_its_look_and_the_hotel_keeps_who_may_use_it()
    {
        var result = await _styles.ImportBundleAsync(Bundle(), STAFF, Ct);

        result
            .Should()
            .Be(
                new ChatStyleImportResult
                {
                    Added = 1,
                    Updated = 2,
                    LibraryBitmaps = 1,
                }
            );

        var list = await _styles.ListAsync(Ct);

        // In the bundle's order, the client picker's.
        list.Styles.Select(x => (x.ClientStyleId, x.AssetId, x.Drawable))
            .Should()
            .Equal((24, "bats", true), (0, "normal", true), (37, "ambassador", true));
        list.LibraryBitmaps.Should().Be(1);

        // The bundle says bats is the club's; the hotel had it as everyone's, and keeps it so.
        var bats = list.Styles[0];

        bats.ClubOnly.Should().BeFalse();
        bats.Bitmaps.Should()
            .BeEquivalentTo(
                "chat_bubble_base",
                "chat_bubble_color",
                "chat_bubble_pointer",
                "selector_preview"
            );
        JsonNode.Parse(bats.RegPoints!)!["pointerY"]!.GetValue<int>().Should().Be(20);

        // A style new to the hotel takes who may use it from the bundle, and chat follows at once.
        _provider.GetChatStyle(37)!.AmbassadorOnly.Should().BeTrue();

        // A bitmap the packer trimmed is its own size again: the nine-slice counts from its edges.
        var base24 = RgbaImage.Decode(
            (await _styles.GetBitmapAsync(bats.Id, "chat_bubble_base", Ct))!
        );

        (base24.Width, base24.Height).Should().Be((40, 30));
        base24.Alpha(0, 0).Should().Be(0);
        base24.Alpha(10, 10).Should().Be(255);

        // Built again, untrimmed, with the hotel's flags, and kept as a template bundle.
        var built = BuiltBundle();
        var definitions = JsonNode.Parse(built.Files[ChatStyleLibrary.DEFINITIONS_FILE])![
            "styles"
        ]!.AsArray();

        definitions.Select(x => x!["id"]!.GetValue<int>()).Should().Equal(24, 0, 37);
        definitions[0]!["flags"]!.AsObject().Should().NotContainKey("hcOnly");
        definitions[0]!["bitmaps"]!
            .AsArray()
            .Select(x => x!.GetValue<string>())
            .Should()
            .Equal("chat_bubble_color");
        definitions[2]!["flags"]!["ambassadorOnly"]!.GetValue<bool>().Should().BeTrue();

        var frames = JsonNode.Parse(built.Files[$"{ChatStyleLibrary.LIBRARY}_spritesheet.json"])![
            "frames"
        ]!.AsObject();
        var frame = frames[$"{ChatStyleLibrary.LIBRARY}-style_bats_chat_bubble_base"]!;

        frame["trimmed"]!.GetValue<bool>().Should().BeFalse();
        (frame["frame"]!["w"]!.GetValue<int>(), frame["frame"]!["h"]!.GetValue<int>())
            .Should()
            .Be((40, 30));
        frames.Should().ContainKey($"{ChatStyleLibrary.LIBRARY}-ui_arrow");

        var row = await RowAsync();

        row.Source.Should().Be(AssetBundleSource.Built);
        row.Hash.Should().NotBeNull();
        (await _styles.ListAsync(Ct)).Bundle!.Hash.Should().Be(row.Hash);
    }

    [Fact]
    public async Task a_bundle_says_what_it_would_change_before_it_is_taken_in()
    {
        var preview = await _styles.PreviewBundleAsync(Bundle(), Ct);

        (preview!.Styles, preview.Added, preview.Updated, preview.IsUnchanged)
            .Should()
            .Be((3, 1, 2, false));
        preview
            .Items.Select(x => (x.ClientStyleId, x.AssetId, x.Action))
            .Should()
            .Equal(
                (24, "bats", FurnitureImportAction.Update),
                (0, "normal", FurnitureImportAction.Update),
                (37, "ambassador", FurnitureImportAction.Add)
            );
        preview.Items[0].Changes.Should().Contain(["assetId", "regPoints", "chat_bubble_base"]);

        // Said, and nothing of it done.
        (await _styles.ListAsync(Ct)).Styles.Should().HaveCount(2).And.NotContain(x => x.Drawable);

        await _styles.ImportBundleAsync(Bundle(), STAFF, Ct);

        // The same file again changes nothing, until the hotel changes a bubble's look.
        (await _styles.PreviewBundleAsync(Bundle(), Ct))!.IsUnchanged.Should().BeTrue();

        await using (var ctx = await _db.CreateDbContextAsync(Ct))
            await ctx
                .PlayerChatStyles.Where(x => x.ClientStyleId == 24)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.AllowHtml, true), Ct);

        var again = await _styles.PreviewBundleAsync(Bundle(), Ct);

        again!.IsUnchanged.Should().BeFalse();
        again.Items.Should().ContainSingle().Which.Changes.Should().Equal("allowHTML");

        // Any other file is none of the chat bubbles' library.
        (await _styles.PreviewBundleAsync("just words"u8.ToArray(), Ct)).Should().BeNull();
        (await _styles.PreviewBundleAsync(NitroConverterTests.Swf(), Ct)).Should().BeNull();
    }

    [Fact]
    public async Task a_style_changed_is_built_into_the_bundle_and_one_it_cant_keep_changes_nothing()
    {
        await _styles.ImportBundleAsync(Bundle(), STAFF, Ct);

        var normal = (await _styles.ListAsync(Ct)).Styles.Single(x => x.ClientStyleId == 0);
        var before = BuiltBundle();

        await _styles.SaveAsync(
            normal.Id,
            new ChatStyleEdit
            {
                RegPoints = NORMAL_POINTS.Replace(
                    "\"fontSize\":12",
                    "\"fontSize\":10",
                    StringComparison.Ordinal
                ),
                StaffOverrideable = true,
                Files = new Dictionary<string, byte[]?> { ["chat_bubble_base"] = Png(50, 20, 0) },
            },
            STAFF,
            Ct
        );

        var bats = (await _styles.ListAsync(Ct)).Styles.Single(x => x.ClientStyleId == 24);

        await _styles.SaveAsync(bats.Id, new ChatStyleEdit { StaffOnly = true }, STAFF, Ct);

        var built = BuiltBundle();
        var entry = JsonNode.Parse(built.Files[ChatStyleLibrary.DEFINITIONS_FILE])!["styles"]!
            .AsArray()
            .Single(x => x!["id"]!.GetValue<int>() == 0)!;

        entry["regPoints"]!["fontSize"]!.GetValue<int>().Should().Be(10);
        entry["flags"]!["staffOverrideable"]!.GetValue<bool>().Should().BeTrue();

        // The client's picker is told of a staff only bubble too, and so is a hotel that takes the bundle.
        JsonNode.Parse(built.Files[ChatStyleLibrary.DEFINITIONS_FILE])!["styles"]!
            .AsArray()
            .Single(x => x!["id"]!.GetValue<int>() == 24)!["flags"]!["staffOnly"]!
            .GetValue<bool>()
            .Should()
            .BeTrue();
        built
            .Files[$"{ChatStyleLibrary.LIBRARY}.png"]
            .Should()
            .NotEqual(before.Files[$"{ChatStyleLibrary.LIBRARY}.png"]);

        async Task Refused(int id, ChatStyleEdit edit, string why)
        {
            var save = () => _styles.SaveAsync(id, edit, STAFF, Ct);

            (await save.Should().ThrowAsync<ArgumentException>())
                .Which.Message.Should()
                .Contain(why);
        }

        await Refused(
            normal.Id,
            new ChatStyleEdit { RegPoints = """{"scale9":{"x":1,"y":1,"width":1,"height":1}}""" },
            "textFieldMargins"
        );
        await Refused(
            normal.Id,
            new ChatStyleEdit
            {
                RegPoints = NORMAL_POINTS.Replace("}", ",\"wobble\":3}", StringComparison.Ordinal),
            },
            "wobble"
        );
        await Refused(
            normal.Id,
            new ChatStyleEdit
            {
                RegPoints = NORMAL_POINTS.Replace(
                    "\"pointerY\":23",
                    "\"pointerY\":\"low\"",
                    StringComparison.Ordinal
                ),
            },
            "pointerY"
        );
        await Refused(
            normal.Id,
            new ChatStyleEdit
            {
                Files = new Dictionary<string, byte[]?>
                {
                    ["chat_bubble_base"] = "not a png"u8.ToArray(),
                },
            },
            "not an image"
        );
        await Refused(
            normal.Id,
            new ChatStyleEdit
            {
                Files = new Dictionary<string, byte[]?> { ["sparkle"] = Png(2, 2, 0) },
            },
            "sparkle"
        );
        await Refused(0, new ChatStyleEdit { ClientStyleId = 50, AssetId = "bats" }, "called bats");
        await Refused(normal.Id, new ChatStyleEdit { ClubOnly = true }, "everyone's");

        BuiltBundle()
            .Files[ChatStyleLibrary.DEFINITIONS_FILE]
            .Should()
            .Equal(built.Files[ChatStyleLibrary.DEFINITIONS_FILE]);
    }

    [Fact]
    public async Task a_copy_starts_with_the_bitmaps_of_its_style_and_a_removed_one_leaves_the_bundle()
    {
        await _styles.ImportBundleAsync(Bundle(), STAFF, Ct);

        var bats = (await _styles.ListAsync(Ct)).Styles.Single(x => x.AssetId == "bats");
        var copy = await _styles.SaveAsync(
            0,
            new ChatStyleEdit
            {
                ClientStyleId = 60,
                AssetId = "bats_mine",
                RegPoints = bats.RegPoints,
                CopyFrom = bats.Id,
                Files = new Dictionary<string, byte[]?> { ["chat_bubble_color"] = null },
            },
            STAFF,
            Ct
        );

        var listed = (await _styles.ListAsync(Ct)).Styles.Single(x => x.Id == copy);

        listed
            .Bitmaps.Should()
            .BeEquivalentTo("chat_bubble_base", "chat_bubble_pointer", "selector_preview");
        listed.Drawable.Should().BeTrue();
        Ids(BuiltBundle()).Should().Equal(24, 0, 37, 60);

        (await _styles.DeleteAsync(copy, STAFF, Ct)).Should().BeTrue();
        Ids(BuiltBundle()).Should().Equal(24, 0, 37);
        _provider.GetChatStyle(60).Should().BeNull();
    }

    [Fact]
    public async Task a_style_habbo_ships_without_a_pointer_is_drawn_without_one()
    {
        var regPoints = string.Join(
            "\r\n",
            "9sliceXY = 29,17",
            "9sliceWH = 1,1",
            "faceXY = 13,12",
            "textFieldMargins = 28,4,12,7"
        );
        var hab = NitroConverterTests.Hab(
            (
                "chatstyles_xml",
                "text/xml",
                Encoding.UTF8.GetBytes(
                    """<chatstyles><style id="253" assetId="nopointer"/></chatstyles>"""
                )
            ),
            ("style_nopointer_regpoints", "text/plain", Encoding.UTF8.GetBytes(regPoints)),
            ("style_nopointer_chat_bubble_base", "image/png", Png(40, 30, 5)),
            ("style_nopointer_selector_preview", "image/png", Png(30, 20, 0)),
            ("style_nopointer_icon", "image/png", Png(12, 12, 0))
        );

        TestClientRelease.Serve(
            (url, data) => _host.Files[url] = data,
            (ChatStyleLibrary.CLIENT_LIBRARY, hab)
        );
        await Client().CheckAsync(wait: true, Ct);
        await _styles.ImportFromClientAsync(STAFF, false, Ct);

        var style = (await _styles.ListAsync(Ct)).Styles.Single(x => x.ClientStyleId == 253);

        style.Bitmaps.Should().BeEquivalentTo("chat_bubble_base", "selector_preview", "icon");
        style.Drawable.Should().BeTrue();

        // In the bundle the client loads, its definition listing the icon: the client asks for a pointer unprompted and finds none.
        var built = BuiltBundle();
        var definition = JsonNode.Parse(built.Files[ChatStyleLibrary.DEFINITIONS_FILE])!["styles"]!
            .AsArray()
            .Single(x => x!["id"]!.GetValue<int>() == 253)!;

        definition["bitmaps"]!.AsArray().Select(x => x!.GetValue<string>()).Should().Equal("icon");
        built.Files[$"{ChatStyleLibrary.LIBRARY}.json"].Should().NotBeNull();
        JsonNode
            .Parse(built.Files[$"{ChatStyleLibrary.LIBRARY}_spritesheet.json"])!
            .ToJsonString()
            .Should()
            .Contain("style_nopointer_chat_bubble_base")
            .And.NotContain("style_nopointer_chat_bubble_pointer");
    }

    [Fact]
    public async Task the_styles_of_habbos_html_client_are_taken_with_its_librarys_other_bitmaps()
    {
        var none = () => _styles.ImportFromClientAsync(STAFF, false, Ct);

        (await none.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should()
            .Contain("No release");

        // As the client writes them: CRLF lines, colours in hex.
        var regPoints = string.Join(
            "\r\n",
            "9sliceXY = 29,17",
            "9sliceWH = 1,1",
            "faceXY = 13,12",
            "textFieldMargins = 28,4,12,7",
            "pointerY = 23",
            "textColorRGB = 0x0000FF",
            "fontFace = Ubuntu",
            "fontSize = 12"
        );
        var hab = NitroConverterTests.Hab(
            (
                "chatstyles_xml",
                "text/xml",
                Encoding.UTF8.GetBytes(
                    """<chatstyles><!-- <style id="9" assetId="gone"/> --><style id="0" assetId="normal" staffOverrideable="true"/><style id="24" assetId="bats" hcOnly="true" systemStyle="false"/><style id="25" assetId="nolook"/></chatstyles>"""
                )
            ),
            ("style_normal_regpoints", "text/plain", Encoding.UTF8.GetBytes(regPoints)),
            ("style_normal_chat_bubble_base", "image/png", Png(40, 30, 5)),
            ("style_normal_chat_bubble_pointer", "image/png", Png(9, 6, 0)),
            ("style_normal_selector_preview", "image/png", Png(30, 20, 0)),
            ("style_bats_regpoints", "text/plain", Encoding.UTF8.GetBytes(regPoints)),
            ("style_bats_chat_bubble_base", "image/png", Png(40, 30, 0)),
            ("style_bats_chat_bubble_pointer", "image/png", Png(9, 6, 0)),
            ("style_bats_selector_preview", "image/png", Png(30, 20, 0)),
            ("style_bats_chat_bubble_color", "image/png", Png(40, 30, 0)),
            ("tray_bar", "image/png", Png(4, 4, 0))
        );

        TestClientRelease.Serve(
            (url, data) => _host.Files[url] = data,
            (ChatStyleLibrary.CLIENT_LIBRARY, hab)
        );
        await Client().CheckAsync(wait: true, Ct);

        var result = await _styles.ImportFromClientAsync(STAFF, false, Ct);

        // normal (0) and bats (24) the hotel has; the commented one and the one without regpoints are none.
        result
            .Should()
            .Be(
                new ChatStyleImportResult
                {
                    Added = 0,
                    Updated = 2,
                    LibraryBitmaps = 1,
                }
            );

        var list = await _styles.ListAsync(Ct);
        var bats = list.Styles.Single(x => x.AssetId == "bats");

        bats.Bitmaps.Should()
            .BeEquivalentTo(
                "chat_bubble_base",
                "chat_bubble_color",
                "chat_bubble_pointer",
                "selector_preview"
            );

        var points = JsonNode.Parse(bats.RegPoints!)!;

        points["scale9"]!.ToJsonString().Should().Be("""{"x":29,"y":17,"width":1,"height":1}""");
        points["textColorRGB"]!.GetValue<int>().Should().Be(0xFF);
        points["fontFace"]!.GetValue<string>().Should().Be("Ubuntu");

        // A bitmap kept whole, its transparent border and all: the nine-slice counts from its edges.
        var normal = list.Styles.Single(x => x.AssetId == "normal");

        RgbaImage
            .Decode((await _styles.GetBitmapAsync(normal.Id, "chat_bubble_base", Ct))!)
            .Width.Should()
            .Be(40);

        // Built with the library's own bitmap beside the styles.
        JsonNode.Parse(BuiltBundle().Files[$"{ChatStyleLibrary.LIBRARY}_spritesheet.json"])![
            "frames"
        ]!
            .AsObject()
            .Should()
            .ContainKey($"{ChatStyleLibrary.LIBRARY}-tray_bar");
    }

    [Fact]
    public async Task The_styles_follow_a_new_release_and_keep_what_was_changed_here_unless_told_to_replace_it()
    {
        async Task<byte[]> PointerAsync(string assetId) =>
            (
                await _styles.GetBitmapAsync(
                    (await _styles.ListAsync(Ct)).Styles.Single(x => x.AssetId == assetId).Id,
                    "chat_bubble_pointer",
                    Ct
                )
            )!;

        await ReleaseAsync(newer: false);

        // A release whose chat the hotel hasn't taken: its styles are taken, once.
        (await _styles.FollowClientAsync(STAFF, Ct))!.Updated.Should().Be(2);
        (await _styles.FollowClientAsync(STAFF, Ct)).Should().BeNull();
        (await Styles("off").FollowClientAsync(STAFF, Ct)).Should().BeNull();

        // normal is changed here.
        var normal = (await _styles.ListAsync(Ct)).Styles.Single(x => x.AssetId == "normal");
        var points = JsonNode.Parse(normal.RegPoints!)!.AsObject();

        normal.FromClient.Should().BeTrue();
        normal.ChangedHere.Should().BeFalse();
        points["fontSize"] = 20;
        await _styles.SaveAsync(
            normal.Id,
            new ChatStyleEdit { RegPoints = points.ToJsonString() },
            STAFF,
            Ct
        );
        (await _styles.ListAsync(Ct))
            .Styles.Single(x => x.AssetId == "normal")
            .ChangedHere.Should()
            .BeTrue();

        var before = await PointerAsync("normal");

        // A new release: bats takes the client's new pointer, fresh is added, normal stays the hotel's.
        await ReleaseAsync(newer: true);

        var followed = (await _styles.FollowClientAsync(STAFF, Ct))!;

        followed.Added.Should().Be(1);
        followed.Updated.Should().Be(1);
        followed.Kept.Should().Be(1);
        (await PointerAsync("normal")).Should().Equal(before);
        (await PointerAsync("bats")).Should().Equal(Png(9, 6, 1));
        (await _styles.ListAsync(Ct)).Styles.Select(x => x.AssetId).Should().Contain("fresh");

        // Told to replace what was changed here, the hotel's normal goes too.
        var replaced = await _styles.ImportFromClientAsync(STAFF, replaceChanged: true, Ct);

        replaced.Kept.Should().Be(0);
        (await PointerAsync("normal")).Should().Equal(Png(9, 6, 1));

        var list = (await _styles.ListAsync(Ct)).Styles.Single(x => x.AssetId == "normal");

        list.ChangedHere.Should().BeFalse();
        JsonNode.Parse(list.RegPoints!)!["fontSize"]!.GetValue<int>().Should().Be(12);
    }

    /// <summary>
    /// What was taken is remembered beside the releases, on disk: a hotel begun again on a new
    /// database had none of the client's bubbles until Habbo next changed its chat library.
    /// </summary>
    [Fact]
    public async Task A_new_database_takes_the_styles_of_a_release_the_last_one_had_taken()
    {
        await ReleaseAsync(newer: false);
        (await _styles.FollowClientAsync(STAFF, Ct)).Should().NotBeNull();

        await using (var db = await _db.CreateDbContextAsync(Ct))
        {
            await db.PlayerChatStyleBitmaps.ExecuteDeleteAsync(Ct);
            await db.PlayerChatStyles.ExecuteDeleteAsync(Ct);
        }

        (await _styles.FollowClientAsync(STAFF, Ct))!.Added.Should().Be(2);
        (await _styles.FollowClientAsync(STAFF, Ct)).Should().BeNull("they are there now");
    }

    [Fact]
    public async Task a_reset_puts_every_style_of_the_clients_back_to_the_clients_own_and_leaves_the_hotels()
    {
        await ReleaseAsync(newer: false);
        await _styles.ImportFromClientAsync(STAFF, false, Ct);

        // bats changed here: how it is drawn, and who may speak with it.
        var bats = (await _styles.ListAsync(Ct)).Styles.Single(x => x.AssetId == "bats");
        var points = JsonNode.Parse(bats.RegPoints!)!.AsObject();

        points["fontSize"] = 20;
        await _styles.SaveAsync(
            bats.Id,
            new ChatStyleEdit { RegPoints = points.ToJsonString(), ClubOnly = true },
            STAFF,
            Ct
        );
        // And a style of the hotel's own, which the client has not.
        await _styles.SaveAsync(
            0,
            new ChatStyleEdit
            {
                ClientStyleId = 60,
                AssetId = "mine",
                RegPoints = bats.RegPoints,
                CopyFrom = bats.Id,
            },
            STAFF,
            Ct
        );

        var reset = await _styles.ResetToClientAsync(STAFF, Ct);

        reset.Kept.Should().Be(0);

        var styles = (await _styles.ListAsync(Ct)).Styles;

        bats = styles.Single(x => x.AssetId == "bats");
        bats.ChangedHere.Should().BeFalse();
        bats.ClubOnly.Should().BeFalse();
        JsonNode.Parse(bats.RegPoints!)!["fontSize"]!.GetValue<int>().Should().Be(12);
        _provider.GetChatStyle(24)!.ClubOnly.Should().BeFalse();
        styles.Select(x => x.AssetId).Should().Contain("mine");
        Ids(BuiltBundle()).Should().Contain(60);
    }

    [Fact]
    public async Task A_preview_says_what_taking_in_the_clients_styles_would_add_update_and_keep_and_writes_nothing()
    {
        var none = () => _styles.PreviewClientAsync(Ct);

        (await none.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should()
            .Contain("No release");

        await ReleaseAsync(newer: false);

        // Never taken: normal (0) gets its look, bats_old (24) its look and the client's asset id.
        var first = await _styles.PreviewClientAsync(Ct);

        first.Version.Should().Be(TestClientRelease.VERSION);
        first.TakenVersion.Should().BeNull();
        first.TakenAt.Should().BeNull();
        (first.Styles, first.Added, first.Updated, first.Kept, first.Unchanged, first.ChangedHere)
            .Should()
            .Be((2, 0, 2, 0, 0, 0));
        first
            .Items.Select(x => (x.ClientStyleId, x.Action))
            .Should()
            .Equal((0, FurnitureImportAction.Update), (24, FurnitureImportAction.Update));
        first.Items[1].AssetId.Should().Be("bats");
        first
            .Items[1]
            .Changes.Should()
            .Equal(
                "assetId",
                "regPoints",
                "chat_bubble_base",
                "chat_bubble_pointer",
                "selector_preview"
            );
        first.Items[0].Changes.Should().NotContain("assetId");

        // A preview writes nothing.
        (await _styles.ListAsync(Ct)).Styles.Select(x => x.AssetId).Should().Contain("bats_old");

        await _styles.ImportFromClientAsync(STAFF, false, Ct);

        var taken = await _styles.PreviewClientAsync(Ct);

        taken.TakenVersion.Should().Be(TestClientRelease.VERSION);
        taken.TakenAt.Should().NotBeNull();
        (taken.Added, taken.Updated, taken.Kept, taken.Unchanged).Should().Be((0, 0, 0, 2));
        taken.Items.Should().BeEmpty();

        // normal changed here, as Habbo still draws it: nothing waits, and replacing would replace it.
        var normal = (await _styles.ListAsync(Ct)).Styles.Single(x => x.AssetId == "normal");
        var points = JsonNode.Parse(normal.RegPoints!)!.AsObject();

        points["fontSize"] = 20;
        await _styles.SaveAsync(
            normal.Id,
            new ChatStyleEdit { RegPoints = points.ToJsonString() },
            STAFF,
            Ct
        );

        var changed = await _styles.PreviewClientAsync(Ct);

        (changed.Updated, changed.Kept, changed.Unchanged, changed.ChangedHere)
            .Should()
            .Be((0, 0, 2, 1));
        changed.Items.Should().BeEmpty();

        // Habbo draws the pointers anew and adds fresh: bats is updated, normal keeps the hotel's look.
        await ReleaseAsync(newer: true);

        var newer = await _styles.PreviewClientAsync(Ct);

        (newer.Styles, newer.Added, newer.Updated, newer.Kept, newer.ChangedHere)
            .Should()
            .Be((3, 1, 1, 1, 1));
        newer
            .Items.Select(x => (x.AssetId, x.Action, string.Join(",", x.Changes)))
            .Should()
            .Equal(
                ("normal", FurnitureImportAction.Keep, "regPoints,chat_bubble_pointer"),
                ("bats", FurnitureImportAction.Update, "chat_bubble_pointer"),
                ("fresh", FurnitureImportAction.Add, "")
            );

        // And taking them in does what it said.
        var result = await _styles.ImportFromClientAsync(STAFF, false, Ct);

        (result.Added, result.Updated, result.Kept).Should().Be((1, 1, 1));
    }

    /// <summary>The chat library of a release: normal and bats, and with `newer` a pointer drawn otherwise and a new style.</summary>
    internal static byte[] ChatLibrary(bool newer)
    {
        var regPoints = Encoding.UTF8.GetBytes(
            "9sliceXY = 29,17\r\n9sliceWH = 1,1\r\ntextFieldMargins = 28,4,12,7\r\nfontSize = 12"
        );
        var styles =
            """<style id="0" assetId="normal"/><style id="24" assetId="bats"/>"""
            + (newer ? """<style id="40" assetId="fresh"/>""" : "");
        var files = new List<(string, string, byte[])>
        {
            (
                "chatstyles_xml",
                "text/xml",
                Encoding.UTF8.GetBytes($"<chatstyles>{styles}</chatstyles>")
            ),
        };

        foreach (var style in newer ? new[] { "normal", "bats", "fresh" } : ["normal", "bats"])
        {
            files.Add(($"style_{style}_regpoints", "text/plain", regPoints));
            files.Add(($"style_{style}_chat_bubble_base", "image/png", Png(40, 30, 5)));
            files.Add(
                ($"style_{style}_chat_bubble_pointer", "image/png", Png(9, 6, newer ? 1 : 0))
            );
            files.Add(($"style_{style}_selector_preview", "image/png", Png(30, 20, 0)));
        }

        return NitroConverterTests.Hab([.. files]);
    }

    [Fact]
    public async Task build_now_builds_the_chat_bundle_again_and_a_build_of_what_changed_does_not()
    {
        await _styles.ImportBundleAsync(Bundle(), STAFF, Ct);

        var path = _folder.Store.FullPathOf(AssetBundleKind.Template, ChatStyleLibrary.LIBRARY);

        // Lost, or built by an older server: only a build can bring it back as the styles are now.
        File.Delete(path);
        // A release without a chat library: nothing of the client's is taken, so nothing else builds it.
        TestClientRelease.Serve(
            (url, data) => _host.Files[url] = data,
            ("generated/habbo-window-manager-com.hab", ClientThemeTests.WindowManagerHab())
        );
        await Client().CheckAsync(wait: true, Ct);

        var builder = new ClientBundleBuilder(
            _db,
            _folder.Store,
            Client(),
            _styles,
            TimeProvider.System,
            NullLogger<ClientBundleBuilder>.Instance
        );
        var log = new List<string>();

        await builder.BuildAsync(null, STAFF, force: false, takeTemplates: false, log.Add, Ct);

        File.Exists(path).Should().BeFalse();

        await builder.BuildAsync(null, STAFF, force: true, takeTemplates: false, log.Add, Ct);

        Ids(BuiltBundle()).Should().Equal(24, 0, 37);
        log.Should().Contain(x => x.StartsWith($"Built {ChatStyleLibrary.LIBRARY}"));
    }

    private async Task ReleaseAsync(bool newer)
    {
        await Client().ForgetAsync(TestClientRelease.VERSION, Ct);
        TestClientRelease.Serve(
            (url, data) => _host.Files[url] = data,
            (ChatStyleLibrary.CLIENT_LIBRARY, ChatLibrary(newer))
        );
        await Client().CheckAsync(wait: true, Ct);
    }

    private HabboClientService Client() =>
        new(
            _host,
            _folder.Store.ClientOptions(
                new TestOptionsMonitor<GamedataConfig>(new GamedataConfig())
            ),
            TimeProvider.System,
            NullLogger<HabboClientService>.Instance
        );

    private static int[] Ids(NitroBundle bundle) =>
        [
            .. JsonNode.Parse(bundle.Files[ChatStyleLibrary.DEFINITIONS_FILE])!["styles"]!
                .AsArray()
                .Select(x => x!["id"]!.GetValue<int>()),
        ];

    private NitroBundle BuiltBundle() =>
        NitroBundle.Read(
            File.ReadAllBytes(
                _folder.Store.FullPathOf(AssetBundleKind.Template, ChatStyleLibrary.LIBRARY)
            )
        );

    private async Task<Turbo.Database.Entities.Assets.AssetBundleEntity> RowAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db.AssetBundles.SingleAsync(x => x.Kind == AssetBundleKind.Template, Ct);
    }

    /// <summary>
    /// A habbo-free-flow-chat-com bundle as nitro-studio publishes one, but packed trimmed: bats
    /// (24, the club's, with a colour layer), normal (0) and ambassador (37), and one bitmap of
    /// the library's own.
    /// </summary>
    internal static byte[] Bundle()
    {
        var images = new ImageBundle();

        void Add(string name, byte[] png)
        {
            images.Images[name] = RgbaImage.Decode(png);
            images.Reference(name);
        }

        foreach (
            var (asset, extra) in new[] { ("bats", true), ("normal", false), ("ambassador", false) }
        )
        {
            // The base has a transparent border the trimming packer cuts away.
            Add($"{ChatStyleLibrary.LIBRARY}-style_{asset}_chat_bubble_base", Png(40, 30, 5));
            Add($"{ChatStyleLibrary.LIBRARY}-style_{asset}_chat_bubble_pointer", Png(9, 6, 0));
            Add($"{ChatStyleLibrary.LIBRARY}-style_{asset}_selector_preview", Png(30, 20, 0));

            if (extra)
                Add($"{ChatStyleLibrary.LIBRARY}-style_{asset}_chat_bubble_color", Png(40, 30, 0));
        }

        Add($"{ChatStyleLibrary.LIBRARY}-ui_arrow", Png(4, 4, 0));

        var sheet = SpriteSheetPacker.Pack(images, ChatStyleLibrary.LIBRARY)!;
        var definitions = $$"""
            {"defaultId":0,"styles":[
              {"id":24,"assetId":"bats","flags":{"hcOnly":true},"regPoints":{{NORMAL_POINTS.Replace(
                "\"pointerY\":23",
                "\"pointerY\":20",
                StringComparison.Ordinal
            )}},"bitmaps":["chat_bubble_color"]},
              {"id":0,"assetId":"normal","flags":{"staffOverrideable":true},"regPoints":{{NORMAL_POINTS}},"bitmaps":[]},
              {"id":37,"assetId":"ambassador","flags":{"ambassadorOnly":true},"regPoints":{{NORMAL_POINTS}},"bitmaps":[]}
            ]}
            """;

        return NitroBundle
            .Create(
                new Dictionary<string, byte[]>
                {
                    [$"{ChatStyleLibrary.LIBRARY}_spritesheet.json"] = Encoding.UTF8.GetBytes(
                        sheet.Frames.ToJsonString()
                    ),
                    [$"{ChatStyleLibrary.LIBRARY}.png"] = sheet.Sheet.EncodePng(),
                    [ChatStyleLibrary.DEFINITIONS_FILE] = Encoding.UTF8.GetBytes(definitions),
                }
            )
            .Write();
    }

    /// <summary>An opaque image <paramref name="border"/> pixels in from a transparent edge.</summary>
    internal static byte[] Png(int width, int height, int border)
    {
        var pixels = new byte[width * height * 4];

        for (var y = border; y < height - border; y++)
        for (var x = border; x < width - border; x++)
        {
            var at = ((y * width) + x) * 4;

            pixels[at] = (byte)(x * 5);
            pixels[at + 1] = (byte)(y * 7);
            pixels[at + 3] = 255;
        }

        return new RgbaImage(width, height, pixels).EncodePng();
    }

    /// <summary>Habbo's hosts: what they serve by address, 404 for the rest.</summary>
    internal sealed class Host : HttpMessageHandler, IHttpClientFactory
    {
        public System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> Files { get; } =
            new();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                Files.TryGetValue(request.RequestUri!.ToString(), out var data)
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(data),
                    }
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
            );
    }
}
