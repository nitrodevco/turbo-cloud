using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Catalog;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Players;
using Turbo.Players.Configuration;
using Turbo.Primitives.Catalog;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Catalog.Grains;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Tests.Catalog.CatalogFixture;

namespace Turbo.Tests.Catalog;

/// <summary>
/// The index says whether the <c>new_additions</c> page has something the player has not seen, and
/// the client then opens the catalogue there and answers
/// <c>MarkCatalogNewAdditionsPageOpened</c> (Flash <c>HabboCatalog.onCatalogIndex</c>). Ours always
/// said no, and the answer went nowhere. What Habbo counts as new is not recorded: an offer the
/// page did not list when the player last opened it is inferred.
/// </summary>
[Trait("evidence", "inferred")]
public sealed class CatalogNewAdditionsTests : IDisposable
{
    private const int PLAYER = 7;
    private const int ADDITIONS = 40;
    private const int UNDER_ADDITIONS = 41;
    private const int FIRST = 400;
    private const int SECOND = 401;
    private const int MOVED = SOLD;

    private readonly CatalogFixture _catalog = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public CatalogNewAdditionsTests() =>
        _catalog.Db.Insert(
            new PlayerEntity
            {
                Id = PLAYER,
                Name = "shopper",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );

    public void Dispose() => _catalog.Dispose();

    [Fact]
    public async Task A_page_with_offers_is_new_until_the_player_opens_it_and_stays_seen_after_a_restart()
    {
        AddAdditionsPage();
        _catalog.AddOffer(FIRST, ADDITIONS, credits: 5);

        (await IndexSaysNewAsync()).Should().BeTrue();
        (await IndexSaysNewAsync()).Should().BeTrue("only opening the page marks it seen");

        await OpenPageAsync();

        (await IndexSaysNewAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task An_offer_added_after_it_was_opened_is_new()
    {
        AddAdditionsPage();
        _catalog.AddOffer(FIRST, ADDITIONS, credits: 5);
        await OpenPageAsync();

        _catalog.AddOffer(SECOND, ADDITIONS, credits: 5);

        (await IndexSaysNewAsync()).Should().BeTrue();
    }

    /// <summary>Staff move offers between pages, and one keeps its id and its date as it goes.</summary>
    [Fact]
    public async Task An_older_offer_moved_onto_the_page_is_new()
    {
        AddAdditionsPage();
        _catalog.AddOffer(FIRST, ADDITIONS, credits: 5);
        await OpenPageAsync();

        await ChangeAsync(db =>
            db.CatalogOffers.Where(x => x.Id == MOVED)
                .ExecuteUpdateAsync(x => x.SetProperty(o => o.CatalogPageEntityId, ADDITIONS), Ct)
        );

        (await IndexSaysNewAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task An_offer_taken_off_the_page_is_no_news()
    {
        AddAdditionsPage();
        _catalog.AddOffer(FIRST, ADDITIONS, credits: 5);
        _catalog.AddOffer(SECOND, ADDITIONS, credits: 5);
        await OpenPageAsync();

        await ChangeAsync(db =>
            db.CatalogOffers.Where(x => x.Id == SECOND)
                .ExecuteUpdateAsync(x => x.SetProperty(o => o.Visible, false), Ct)
        );

        (await IndexSaysNewAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task The_pages_under_it_count_too()
    {
        AddAdditionsPage();
        _catalog.Db.Insert(Page(UNDER_ADDITIONS, ADDITIONS, "This week"));
        _catalog.AddOffer(FIRST, UNDER_ADDITIONS, credits: 5);

        (await IndexSaysNewAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task A_hotel_without_the_page_or_with_nothing_on_it_has_no_additions()
    {
        (await IndexSaysNewAsync()).Should().BeFalse();

        AddAdditionsPage();

        (await IndexSaysNewAsync()).Should().BeFalse();
    }

    /// <summary>The client opens the front page in place of a hidden one (<c>CatalogNavigator.openPage</c>).</summary>
    [Fact]
    public async Task A_page_still_hidden_has_no_additions()
    {
        AddAdditionsPage(CatalogPageDisplay.Invisible);
        _catalog.AddOffer(FIRST, ADDITIONS, credits: 5);

        (await IndexSaysNewAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task The_Builders_Club_catalogue_never_has_any()
    {
        AddAdditionsPage(CatalogPageDisplay.BuildersClubOnly);
        _catalog.AddOffer(FIRST, ADDITIONS, credits: 5);

        (await IndexSaysNewAsync("BUILDERS_CLUB")).Should().BeFalse();
    }

    private void AddAdditionsPage(CatalogPageDisplay display = CatalogPageDisplay.Regular)
    {
        var page = Page(ADDITIONS, FURNITURE, "New", display);

        page.Name = CatalogNewAdditions.PAGE_NAME;
        _catalog.Db.Insert(page);
    }

    private async Task ChangeAsync(Func<Turbo.Database.Context.TurboDbContext, Task<int>> change)
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        (await change(db)).Should().Be(1);
    }

    /// <summary>The flag after the index's tree, as the client is sent it.</summary>
    private async Task<bool> IndexSaysNewAsync(string catalogType = "NORMAL")
    {
        var harness = await HarnessAsync();
        var replies = await harness.SendAsync(
            PacketHarness.Incoming("GetCatalogIndexMessageEvent"),
            PacketHarness.Payload(w => w.String(catalogType)),
            PLAYER
        );
        var packet = replies.Should().ContainSingle().Subject;

        packet.Header.Should().Be(PacketHarness.Outgoing("CatalogIndexMessageComposer"));
        SkipNode(packet);

        var isNew = packet.PopBoolean();

        packet.PopString().Should().Be(catalogType);

        return isNew;
    }

    private async Task OpenPageAsync()
    {
        var harness = await HarnessAsync();

        await harness.SendAsync(
            PacketHarness.Incoming("MarkCatalogNewAdditionsPageOpenedMessageEvent"),
            [],
            PLAYER
        );
    }

    /// <summary>One node as NodeData.as reads it, and its children.</summary>
    private static void SkipNode(ClientPacket packet)
    {
        packet.PopBoolean();
        packet.PopInt();
        packet.PopInt();
        packet.PopString();
        packet.PopString();

        for (var offers = packet.PopInt(); offers > 0; offers--)
            packet.PopInt();

        for (var children = packet.PopInt(); children > 0; children--)
            SkipNode(packet);
    }

    /// <summary>
    /// The server as it starts on what the database holds now: the catalogue read anew, and a grain
    /// that has kept nothing in memory.
    /// </summary>
    private async Task<PacketHarness> HarnessAsync()
    {
        var normal = _catalog.NormalProvider();
        var buildersClub = _catalog.BuildersClubProvider();

        await normal.ReloadAsync(Ct);
        await buildersClub.ReloadAsync(Ct);

        var harness = new PacketHarness();
        var grain = (IPlayerCatalogAdditionsGrain)
            GrainHarness.Create(
                typeof(CatalogModule).Assembly,
                "Turbo.Catalog.Grains.PlayerCatalogAdditionsGrain",
                _catalog.Fakes,
                _catalog.Db,
                PLAYER
            );

        await ((Grain)grain).OnActivateAsync(Ct);

        harness.Fakes.Instances[(typeof(IPlayerCatalogAdditionsGrain), (object)(long)PLAYER)] =
            grain;
        harness.Resolver.Overrides[typeof(ICatalogService)] = new CatalogService(
            NullLogger<ICatalogService>.Instance,
            normal,
            buildersClub,
            _catalog.Db,
            Options.Create(new PlayerConfig()),
            _catalog.Fakes.Create<IGrainFactory>(),
            _catalog.Fakes.Create<IPermissionRegistryProvider>()
        );

        return harness;
    }
}
