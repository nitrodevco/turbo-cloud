using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Files;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.History;
using Turbo.Gamedata.HotelView;
using Turbo.Gamedata.Plugins;
using Turbo.Gamedata.Texts;
using Turbo.Gamedata.Variables;
using Turbo.Habbo;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Tests.Assets;
using Turbo.Tests.Catalog;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The hotel view tool: the reception's <c>landing.view.*</c> variables and the texts its promos
/// show, saved together into the files the client loads, as one change set that rolls back as one.
/// </summary>
public sealed class HotelViewTests : IDisposable
{
    private static readonly PlayerId STAFF = new(7);

    private readonly CatalogFixture _catalog = new();
    private readonly SettingsHarness _settings;
    private readonly HabboVariables _habbo = new();
    private readonly AssetFolder _assets;

    // December 2026: the schedules below are written around it.
    private readonly ManualTimeProvider _time = new(
        new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)
    );

    public HotelViewTests()
    {
        _settings = new SettingsHarness(_catalog.Db, "{}", (_, _) => { });
        _assets = new AssetFolder(_catalog.Db);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _assets.Dispose();
        _habbo.Dispose();
        _settings.Dispose();
        _catalog.Dispose();
    }

    [Fact]
    public async Task a_promo_saved_with_its_texts_reaches_the_client_and_rolls_back_as_one()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync(
            "landing.view.dynamic.slot.2.widget",
            "\"bonusrare\"",
            STAFF,
            Ct
        );
        await hotel.Texts.SaveAsync("landing.view.summer.header", "Old header", STAFF, Ct);

        var set = await hotel.View.SaveAsync(
            new HotelViewEdit
            {
                Variables = new Dictionary<string, string?>
                {
                    ["landing.view.dynamic.slot.2.widget"] = "\"widgetcontainer\"",
                    ["landing.view.dynamic.slot.2.conf"] = "\"2026-10-01 10:00,summer\"",
                    ["landing.view.summer.widget"] = "\"generic\"",
                    ["landing.view.summer.conf"] =
                        "\"caption,landing.view.summer.header;catalogbutton,landing.view.summer.button,summer\"",
                },
                Texts = new Dictionary<string, string?>
                {
                    ["landing.view.summer.header"] = "Summer is here",
                    ["landing.view.summer.button"] = "Shop now",
                },
            },
            STAFF,
            Ct
        );

        set.Should().NotBeNull();
        set!.ChangeCount.Should().Be(6);

        var variables = await VariablesAsync(hotel);
        var texts = await TextsAsync(hotel);

        variables["landing.view.dynamic.slot.2.widget"]!
            .GetValue<string>()
            .Should()
            .Be("widgetcontainer");
        variables["landing.view.summer.conf"]!
            .GetValue<string>()
            .Should()
            .StartWith("caption,landing.view.summer.header");
        texts.Should().Contain("landing.view.summer.header=Summer is here");
        texts.Should().Contain("landing.view.summer.button=Shop now");
        (await hotel.View.GetVariablesAsync(Ct))
            .Select(x => x.Key)
            .Should()
            .Contain("landing.view.summer.widget");

        await hotel.History.RollbackAsync(set.Id, STAFF, Ct);

        var rolledBack = await VariablesAsync(hotel);
        var textsBack = await TextsAsync(hotel);

        rolledBack["landing.view.dynamic.slot.2.widget"]!
            .GetValue<string>()
            .Should()
            .Be("bonusrare");
        rolledBack.ContainsKey("landing.view.summer.widget").Should().BeFalse();
        textsBack.Should().Contain("landing.view.summer.header=Old header");
        textsBack.Should().NotContain(x => x.StartsWith("landing.view.summer.button="));
    }

    [Fact]
    public async Task the_client_is_sent_only_the_promos_and_backgrounds_a_schedule_still_shows()
    {
        var hotel = Hotel();
        string[] always =
        [
            "landing.view.dynamic.slot.1.widget",
            "landing.view.dynamic.slot.1.conf",
            "landing.view.dynamic.slot.2.widget",
            "landing.view.dynamic.slot.2.conf",
            "landing.view.dynamic.slot.6.conf",
            "landing.view.dynamic.leftPaneWidth",
            "landing.view.bgtiming",
            "landing.view.background_left.uri",
            "landing.view.bgobject.1",
            "landing.view.common.textcolor",
            "landing.view.goal.avatarlist.1",
        ];
        string[] showing =
        [
            "landing.view.showing.widget",
            "landing.view.showing.conf",
            "landing.view.showing.layout",
        ];
        string[] coming = ["landing.view.coming.widget", "landing.view.coming.conf"];
        string[] autumn =
        [
            "landing.view.autumn.background_left.uri",
            "landing.view.autumn.background_hotel_top.visible",
        ];
        string[] winter = ["landing.view.winter.bgobject.1"];
        string[] never =
        [
            "landing.view.over.widget",
            "landing.view.over.conf",
            "landing.view.over.layout",
            "landing.view.forgotten.widget",
            "landing.view.spring.background_left.uri",
            "landing.view.spring.bgobject.2",
            // Slot 2 shows a promo of its own: what its conf says is no schedule.
            "landing.view.generic.widget",
            "landing.view.old_goal.avatarlist.1",
        ];
        var variables = new[] { always, showing, coming, autumn, winter, never }
            .SelectMany(x => x)
            .ToDictionary(x => x, x => (string?)"\"x\"");

        variables["landing.view.dynamic.slot.1.widget"] = "\"widgetcontainer\"";
        variables["landing.view.dynamic.slot.1.conf"] =
            "\"2026-11-01 10:00,over;2026-11-20 10:00,showing;2026-12-10 10:00,coming\"";
        variables["landing.view.dynamic.slot.2.widget"] = "\"generic\"";
        variables["landing.view.dynamic.slot.2.conf"] = "\"2026-11-01 10:00,generic\"";
        variables["landing.view.dynamic.slot.6.conf"] =
            "\"2026-10-01 10:00,old_goal;2026-11-01 10:00,goal\"";
        variables["landing.view.bgtiming"] = "\"2026-11-01 00:00,autumn;2026-12-20 00:00,winter\"";

        await hotel.View.SaveAsync(new HotelViewEdit { Variables = variables }, STAFF, Ct);

        (await ReceptionAsync(hotel))
            .Should()
            .BeEquivalentTo([.. always, .. showing, .. coming, .. autumn, .. winter]);

        // Each schedule moves on by itself: nobody saves anything.
        _time.Advance(TimeSpan.FromDays(10));
        (await ReceptionAsync(hotel))
            .Should()
            .BeEquivalentTo([.. always, .. coming, .. autumn, .. winter]);

        _time.Advance(TimeSpan.FromDays(10));
        (await ReceptionAsync(hotel)).Should().BeEquivalentTo([.. always, .. coming, .. winter]);

        // What isn't sent is kept, for staff to schedule again.
        (await hotel.View.GetVariablesAsync(Ct))
            .Select(x => x.Key)
            .Should()
            .BeEquivalentTo(variables.Keys);
    }

    [Fact]
    public async Task a_save_removes_what_is_set_to_null_and_one_changing_nothing_makes_no_set()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("landing.view.old.widget", "\"generic\"", STAFF, Ct);

        var removed = await hotel.View.SaveAsync(
            new HotelViewEdit
            {
                Variables = new Dictionary<string, string?>
                {
                    ["landing.view.old.widget"] = null,
                    ["landing.view.never.widget"] = null,
                },
            },
            STAFF,
            Ct
        );

        removed!.ChangeCount.Should().Be(1);
        (await hotel.View.GetVariablesAsync(Ct)).Should().BeEmpty();

        var again = await hotel.View.SaveAsync(
            new HotelViewEdit
            {
                Variables = new Dictionary<string, string?> { ["landing.view.old.widget"] = null },
            },
            STAFF,
            Ct
        );

        again.Should().BeNull();
    }

    [Fact]
    public async Task The_next_limited_rare_switch_is_saved_though_it_is_named_otherwise()
    {
        var hotel = Hotel();

        await hotel.View.SaveAsync(
            new HotelViewEdit
            {
                Variables = new Dictionary<string, string?>
                {
                    ["next.limited.rare.countdown.widget.disabled"] = "true",
                },
            },
            STAFF,
            Ct
        );

        (await VariablesAsync(hotel))["next.limited.rare.countdown.widget.disabled"]!
            .GetValue<bool>()
            .Should()
            .BeTrue();
        (await hotel.View.GetVariablesAsync(Ct))
            .Should()
            .ContainSingle(x => x.Key == "next.limited.rare.countdown.widget.disabled");
    }

    [Theory]
    [InlineData("socket.url", "\"wss://elsewhere\"")]
    [InlineData("landing.view.", "\"x\"")]
    [InlineData("landing.view.summer.widget", "not json")]
    public async Task a_save_with_anything_it_cant_take_saves_nothing(string key, string value)
    {
        var hotel = Hotel();

        var save = () =>
            hotel.View.SaveAsync(
                new HotelViewEdit
                {
                    Variables = new Dictionary<string, string?>
                    {
                        ["landing.view.common.textcolor"] = "\"ffffff\"",
                        [key] = value,
                    },
                },
                STAFF,
                Ct
            );

        await save.Should().ThrowAsync<ArgumentException>();
        (await hotel.View.GetVariablesAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task habbos_reception_is_shown_beside_ours_written_as_ours_is_and_saved_as_any_edit()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("landing.view.promo.conf", "\"old\"", STAFF, Ct);
        await hotel.Variables.SaveAsync("landing.view.slot.count", "3", STAFF, Ct);
        await hotel.Variables.SaveAsync("landing.view.gone.widget", "\"x\"", STAFF, Ct);
        await hotel.Variables.SaveAsync(HotelViewService.OTHER_KEYS[0], "true", STAFF, Ct);

        _habbo.Text = string.Join(
            '\n',
            "landing.view.promo.conf=new;stuff",
            "landing.view.slot.count=5",
            "landing.view.fresh.enabled=true",
            "next.limited.rare.countdown.widget.disabled=false",
            "socket.url=wss://habbo",
            "landing.view.=bare"
        );

        var preview = await hotel.View.PreviewHabboAsync(everything: true, Ct);

        // Only the reception's keys, each written as the hotel's is: a text, a number where ours
        // is one, a flag where ours is one or there is none and it reads as one.
        preview
            .Variables.Select(x => (x.Key, x.Value, x.Current))
            .Should()
            .Equal(
                ("landing.view.fresh.enabled", "true", null),
                ("landing.view.promo.conf", "\"new;stuff\"", "\"old\""),
                ("landing.view.slot.count", "5", "3"),
                ("next.limited.rare.countdown.widget.disabled", "false", "true")
            );
        preview.Missing.Should().Equal("landing.view.gone.widget");

        // Nothing changed by looking; taking Habbo's is an edit like any other.
        (await hotel.View.GetVariablesAsync(Ct))
            .Should()
            .Contain(x => x.Key == "landing.view.promo.conf" && x.Value == "\"old\"");

        await hotel.View.SaveAsync(
            new HotelViewEdit
            {
                Variables = preview.Variables.ToDictionary(x => x.Key, x => (string?)x.Value),
                Texts = new Dictionary<string, string?>(),
            },
            STAFF,
            Ct
        );

        var file = await VariablesAsync(hotel);

        (await hotel.View.GetVariablesAsync(Ct))
            .Should()
            .Contain(x => x.Key == "landing.view.promo.conf" && x.Value == "\"new;stuff\"");
        file["landing.view.slot.count"]!.GetValue<int>().Should().Be(5);
        file[HotelViewService.OTHER_KEYS[0]]!.GetValue<bool>().Should().BeFalse();
        file.Should().NotContainKey("socket.url");
    }

    [Fact]
    public async Task habbos_current_view_is_what_its_schedules_still_show_with_the_pictures_we_lack()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync(
            "image.library.url",
            "\"https://images.hotel.example/c_images/\"",
            STAFF,
            Ct
        );
        await hotel.Variables.SaveAsync("landing.view.mine.widget", "\"generic\"", STAFF, Ct);
        await hotel.Variables.SaveAsync("landing.view.over.widget", "\"generic\"", STAFF, Ct);
        await _assets.Store.WriteAsync(
            AssetBundleKind.LibraryImage,
            "web_promo_small/had_it.png",
            [1],
            Ct
        );

        _habbo.Text = string.Join(
            '\n',
            "image.library.url=//images.habbo.com/c_images/",
            "socket.url=wss://habbo",
            "landing.view.dynamic.slot.1.widget=widgetcontainer",
            "landing.view.dynamic.slot.1.conf=2025-01-01 10:00,old;2026-11-01 10:00,over;2026-11-20 10:00,showing;2026-12-10 10:00,coming",
            "landing.view.dynamic.slot.1.title=",
            "landing.view.dynamic.slot.2.widget=generic",
            "landing.view.dynamic.slot.2.conf=image,${image.library.url}web_promo_small/had_it.png;caption,landing.view.x",
            "landing.view.old.widget=generic",
            "landing.view.old.conf=image,${image.library.url}web_promo/old.png",
            "landing.view.over.widget=generic",
            "landing.view.showing.widget=generic",
            "landing.view.showing.conf=image,${image.library.url}web_promo/showing.png?v=2;promoimage,https://images.habbo.com/c_images/web_promo/absolute.png",
            "landing.view.coming.widget=generic",
            "landing.view.coming.layout=${image.library.url}web_promo/coming.png,10,20",
            "landing.view.bgtiming=2026-01-01 00:00,summer;2026-11-25 00:00,winter",
            "landing.view.summer.background_left.uri=${image.library.url}reception/summer.png",
            "landing.view.winter.background_left.uri=${image.library.url}reception/winter.png",
            "landing.view.winter.bgobject.1=bird;animated;2;10;0;0",
            "landing.view.winter.bgobject.2=cloud;line;1;2;3;4",
            "landing.view.winter.bgobject.3=web_promo/flake;randomwalk;1;2;3;4",
            "landing.view.winter.bgobject.4=",
            // Habbo's snow, as its December 2026 variables have it: moving objects of no set's.
            "landing.view.bgobject.1=xmas2012/snowflake_size_1;randomwalk;50;-20;0;50;10;30;500",
            // Its own layers and the bonus rare's picture are full addresses of its library.
            "landing.view.background_left.uri=https://images.habbo.com/c_images/reception/background_left_xmas26.png",
            "landing.view.bonus.rare.image.uri=//images.habbo.com/c_images/web_promo_small/bonusbag26_4.png"
        );

        var preview = await hotel.View.PreviewHabboAsync(everything: false, Ct);

        preview
            .Variables.Select(x => x.Key)
            .Should()
            .Equal(
                "landing.view.background_left.uri",
                "landing.view.bgobject.1",
                "landing.view.bgtiming",
                "landing.view.bonus.rare.image.uri",
                "landing.view.coming.layout",
                "landing.view.coming.widget",
                "landing.view.dynamic.slot.1.conf",
                "landing.view.dynamic.slot.1.widget",
                "landing.view.dynamic.slot.2.conf",
                "landing.view.dynamic.slot.2.widget",
                "landing.view.showing.conf",
                "landing.view.showing.widget",
                "landing.view.winter.background_left.uri",
                "landing.view.winter.bgobject.1",
                "landing.view.winter.bgobject.2",
                "landing.view.winter.bgobject.3"
            );

        // A schedule comes without the entries that are over, whose promos don't come either.
        preview
            .Variables.Where(x => x.Key.EndsWith("slot.1.conf") || x.Key.EndsWith("bgtiming"))
            .Select(x => x.Value)
            .Should()
            .Equal(
                "\"2026-11-25 00:00,winter\"",
                "\"2026-11-20 10:00,showing;2026-12-10 10:00,coming\""
            );
        preview.Missing.Should().Equal("landing.view.mine.widget", "landing.view.over.widget");

        // Habbo's full addresses come as the client's own library's, to load from the hotel's copy.
        preview
            .Variables.Where(x =>
                x.Key
                    is "landing.view.background_left.uri"
                        or "landing.view.bonus.rare.image.uri"
                        or "landing.view.showing.conf"
            )
            .Select(x => x.Value)
            .Should()
            .Equal(
                "\"${image.library.url}reception/background_left_xmas26.png\"",
                "\"${image.library.url}web_promo_small/bonusbag26_4.png\"",
                "\"image,${image.library.url}web_promo/showing.png?v=2;promoimage,${image.library.url}web_promo/absolute.png\""
            );

        string[] pictures =
        [
            "reception/background_left_xmas26.png",
            "reception/bird1.png",
            "reception/bird2.png",
            "reception/cloud.png",
            "reception/winter.png",
            "web_promo/absolute.png",
            "web_promo/coming.png",
            "web_promo/flake.png",
            "web_promo/showing.png",
            "web_promo_small/bonusbag26_4.png",
            "xmas2012/snowflake_size_1.png",
        ];

        preview.Pictures.Should().Equal(pictures);

        // Everything is every promo Habbo keeps, those long over too.
        var everything = await hotel.View.PreviewHabboAsync(everything: true, Ct);

        everything
            .Variables.Select(x => x.Key)
            .Should()
            .Contain(["landing.view.old.conf", "landing.view.summer.background_left.uri"]);
        everything.Pictures.Should().Contain("web_promo/old.png");
        everything.Missing.Should().Equal("landing.view.mine.widget");

        // A client still loading its pictures from Habbo's library is offered them all the same:
        // copied, they are the hotel's to host.
        await hotel.Variables.SaveAsync(
            "image.library.url",
            "\"//images.habbo.com/c_images/\"",
            STAFF,
            Ct
        );
        (await hotel.View.PreviewHabboAsync(everything: false, Ct))
            .Pictures.Should()
            .Equal(pictures);
    }

    [Theory]
    [InlineData("2026-11-01 10:00,over;2026-11-20 10:00,showing", false)]
    [InlineData("2026-11-20 10:00,showing", false)]
    [InlineData("2026-11-20 10:00,ours", true)]
    public async Task a_schedule_of_ours_that_differs_only_in_what_is_over_is_no_change(
        string ours,
        bool changes
    )
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync("landing.view.bgtiming", $"\"{ours}\"", STAFF, Ct);
        _habbo.Text = "landing.view.bgtiming=2025-01-01 10:00,old;2026-11-20 10:00,showing";

        var schedule = (await hotel.View.PreviewHabboAsync(everything: false, Ct))
            .Variables.Should()
            .ContainSingle()
            .Subject;

        schedule.Current.Should().Be($"\"{ours}\"");
        schedule.Value.Should().Be(changes ? "\"2026-11-20 10:00,showing\"" : schedule.Current);
    }

    [Fact]
    public async Task habbos_variables_under_a_prefix_are_shown_beside_ours_and_change_nothing()
    {
        var hotel = Hotel();

        await hotel.Variables.SaveAsync(
            "notifications.new_feature.active",
            "\"rewardtrack_intro\"",
            STAFF,
            Ct
        );
        await hotel.Variables.SaveAsync(
            "notifications.new_feature.color.old_promo",
            "\"#ffffff\"",
            STAFF,
            Ct
        );
        await hotel.Variables.SaveAsync("notifications.new_feature.enabled", "false", STAFF, Ct);
        _habbo.Text = string.Join(
            '\n',
            "notifications.new_feature.active=rewardtrack_intro,cursed_dragon_adoption",
            "notifications.new_feature.enabled=false",
            "notifications.new_feature.expiry.cursed_dragon_adoption=2026-11-05 23:59",
            "notifications.new_featured=not under the prefix",
            "socket.url=wss://habbo"
        );

        var preview = await hotel.Variables.PreviewHabboAsync("notifications.new_feature.", Ct);

        // Only the prefix's keys, each written as the hotel's is: a text, a flag where ours is one.
        preview
            .Variables.Select(x => (x.Key, x.Value, x.Current))
            .Should()
            .Equal(
                (
                    "notifications.new_feature.active",
                    "\"rewardtrack_intro,cursed_dragon_adoption\"",
                    "\"rewardtrack_intro\""
                ),
                ("notifications.new_feature.enabled", "false", "false"),
                (
                    "notifications.new_feature.expiry.cursed_dragon_adoption",
                    "\"2026-11-05 23:59\"",
                    null
                )
            );
        preview.Missing.Should().Equal("notifications.new_feature.color.old_promo");
        preview.Prefix.Should().Be("notifications.new_feature.");

        // Looking changes nothing.
        (await VariablesAsync(hotel))["notifications.new_feature.active"]!
            .GetValue<string>()
            .Should()
            .Be("rewardtrack_intro");

        var noPrefix = () => hotel.Variables.PreviewHabboAsync(" ", Ct);

        await noPrefix.Should().ThrowAsync<ArgumentException>();

        _habbo.Text = null;

        var unreadable = () => hotel.Variables.PreviewHabboAsync("notifications.new_feature.", Ct);

        await unreadable.Should().ThrowAsync<System.Net.Http.HttpRequestException>();
    }

    [Fact]
    public async Task habbos_reception_texts_come_from_the_newest_texts_found_beside_ours()
    {
        var hotel = Hotel();

        (await hotel.View.GetHabboTextsAsync(["landing.view.promo.header"], Ct))
            .Should()
            .Match<HotelViewHabboTexts>(x => x.Texts.IsEmpty && x.CheckedAt == null);

        _catalog.Db.Insert(Texts(1, "landing.view.promo.header=Old Habbo\n"));
        _catalog.Db.Insert(
            Texts(2, "landing.view.promo.header=Hello\nlanding.view.promo.body=Read on\nother=x\n")
        );
        await hotel.Texts.SaveAsync("landing.view.promo.header", "Ours", STAFF, Ct);

        var texts = await hotel.View.GetHabboTextsAsync(
            ["landing.view.promo.header", "landing.view.promo.body", "not.at.habbo", " "],
            Ct
        );

        texts
            .Texts.Select(x => (x.Key, x.Value, x.Current))
            .Should()
            .Equal(
                ("landing.view.promo.body", "Read on", null),
                ("landing.view.promo.header", "Hello", "Ours")
            );
        texts.CheckedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task habbo_unreadable_is_said_and_changes_nothing()
    {
        var hotel = Hotel();

        _habbo.Text = null;

        var preview = () => hotel.View.PreviewHabboAsync(everything: false, Ct);

        await preview.Should().ThrowAsync<System.Net.Http.HttpRequestException>();
    }

    private static Turbo.Database.Entities.Gamedata.HabboTextVersionEntity Texts(
        int id,
        string text
    ) =>
        new()
        {
            Id = id,
            Domain = "com",
            Hash = $"hash{id}",
            Content = GamedataBytes.Compress(Encoding.UTF8.GetBytes(text)),
            TextCount = 1,
            CheckedAt = DateTime.UtcNow,
        };

    /// <summary>Habbo's external variables, as its gamedata host serves them; none is a 404.</summary>
    private sealed class HabboVariables
        : System.Net.Http.HttpMessageHandler,
            System.Net.Http.IHttpClientFactory
    {
        public string? Text { get; set; }

        public System.Net.Http.HttpClient CreateClient(string name) =>
            new(this, disposeHandler: false);

        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(
            System.Net.Http.HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                Text is null
                    ? new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
                    : new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
                    {
                        Content = new System.Net.Http.StringContent(Text),
                    }
            );
    }

    private HotelGamedata Hotel()
    {
        var config = Options.Create(new GamedataConfig());
        var writes = new GamedataWriteLock();
        var files = new GamedataFileService(
            _catalog.Db,
            config,
            new FurnitureOfferCatalog(_catalog.NormalProvider(), _catalog.BuildersClubProvider()),
            _settings.Settings,
            new Fakes().Create<IAssetBundleStore>(),
            _time,
            new LoadedPluginGamedata(),
            NullLogger<GamedataFileService>.Instance
        );
        var hotelTexts = new HotelTextProvider(_catalog.Db, config, TimeProvider.System);

        return new HotelGamedata(
            files,
            new HotelViewService(
                _catalog.Db,
                config,
                Options.Create(_assets.Config),
                files,
                writes,
                _settings.Settings,
                hotelTexts,
                new HabboGamedataClient(_habbo, NullLogger<HabboGamedataClient>.Instance),
                _assets.Store,
                _time,
                NullLogger<HotelViewService>.Instance
            ),
            new GamedataVariableService(
                _catalog.Db,
                config,
                files,
                writes,
                _settings.Settings,
                new HabboGamedataClient(_habbo, NullLogger<HabboGamedataClient>.Instance),
                NullLogger<GamedataVariableService>.Instance
            ),
            new GamedataTextService(
                _catalog.Db,
                config,
                files,
                writes,
                TimeProvider.System,
                hotelTexts,
                NullLogger<GamedataTextService>.Instance
            ),
            new GamedataHistoryService(
                _catalog.Db,
                config,
                _catalog.Definitions,
                files,
                writes,
                hotelTexts,
                _catalog.Fakes.Create<IFigureDataProvider>(),
                NullLogger<GamedataHistoryService>.Instance
            )
        );
    }

    /// <summary>The variables file the client would load now.</summary>
    private static async Task<JsonObject> VariablesAsync(HotelGamedata hotel)
    {
        var current = await hotel.Files.GetCurrentAsync(GamedataFiles.EXTERNAL_VARIABLES, Ct);

        return JsonNode
            .Parse(Encoding.UTF8.GetString(GamedataBytes.Decompress(current.Gzipped)))!
            .AsObject();
    }

    /// <summary>The reception's variables in that file.</summary>
    private static async Task<IEnumerable<string>> ReceptionAsync(HotelGamedata hotel) =>
        (await VariablesAsync(hotel))
            .Select(x => x.Key)
            .Where(x => x.StartsWith("landing.view.", StringComparison.Ordinal));

    /// <summary>The external texts file the client would load now, a line per text.</summary>
    private static async Task<string[]> TextsAsync(HotelGamedata hotel)
    {
        var current = await hotel.Files.GetCurrentAsync(GamedataFiles.EXTERNAL_TEXTS, Ct);

        return Encoding
            .UTF8.GetString(GamedataBytes.Decompress(current.Gzipped))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private sealed record HotelGamedata(
        GamedataFileService Files,
        HotelViewService View,
        GamedataVariableService Variables,
        GamedataTextService Texts,
        GamedataHistoryService History
    );
}
