using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Entities.Protocol;
using Turbo.Database.Entities.Settings;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary>
/// <c>scripts/sql/upgrade-old-rows.sql</c>, part by part: each finds an old hotel's rows by what they
/// still hold and leaves the rest alone. What only MySQL runs is in <see cref="MySqlMigrationTests"/>.
/// </summary>
public sealed class UpgradeOldRowsSqlTests : IDisposable
{
    private const string PICTURES = "2026-10-17: starter room pictures under /gamedata";
    private const string GAME_FURNI = "2026-10-18: usage and states of the wired game furni";
    private const string FLAT = "2026-10-21: room backgrounds and the 300 billboard stack flat";
    private const string CANADIAN = "2026-12-16: badges of the closed Canadian hotel";
    private const string ADDRESS = "2026-12-25: the gamedata's public address is the whole one";

    private const string KEY_PAIR = "2026-12-27: the encryption key is kept with the packet ids";
    private const string RECYCLER = "2027-01-01: the client's recycler follows the server's";

    private readonly SqliteDb _db = new();
    private int _nextId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Game_furni_on_the_old_dumps_values_get_habbos_and_staff_choices_stand()
    {
        Furni("wf_arrowplate", FurnitureUsageType.Controller, states: 3);
        Furni("wf_button_arrow", FurnitureUsageType.Controller, states: 2);
        Furni("wf_tile1", FurnitureUsageType.Controller, states: 10);
        Furni("wf_floor_switch1", FurnitureUsageType.Controller, states: 2);
        Furni("wf_floor_switch2", FurnitureUsageType.Controller, states: 4);
        Furni("wf_glowball", FurnitureUsageType.Controller, states: 3);
        Furni("wf_colortile", FurnitureUsageType.Controller, states: 7);
        // Staff gave this one everyone's use: it is not on the dump's values, so it stays.
        Furni("wf_ringplate", FurnitureUsageType.Everybody, states: 3);

        await SqlFiles.UpgradeAsync(_db, GAME_FURNI, Ct);
        await SqlFiles.UpgradeAsync(_db, GAME_FURNI, Ct);

        await using var db = await _db.CreateDbContextAsync(Ct);
        var after = await db
            .FurnitureDefinitions.AsNoTracking()
            .ToDictionaryAsync(x => x.Name, x => (x.UsagePolicy, x.TotalStates), Ct);

        after
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, (FurnitureUsageType, int)>
                {
                    ["wf_arrowplate"] = (FurnitureUsageType.Nobody, 2),
                    ["wf_button_arrow"] = (FurnitureUsageType.Nobody, 2),
                    ["wf_tile1"] = (FurnitureUsageType.Nobody, 10),
                    ["wf_floor_switch1"] = (FurnitureUsageType.Everybody, 2),
                    ["wf_floor_switch2"] = (FurnitureUsageType.Everybody, 4),
                    ["wf_glowball"] = (FurnitureUsageType.Controller, 2),
                    ["wf_colortile"] = (FurnitureUsageType.Controller, 7),
                    ["wf_ringplate"] = (FurnitureUsageType.Everybody, 3),
                }
            );
    }

    /// <summary>
    /// The capture's <c>Objects</c> gives six backgrounds on one tile at z 0 / 0.000002 and the
    /// background and the 300 billboard with stack height <c>"0.0"</c>; ours were 1, so each
    /// background stood a tile above the one below.
    /// </summary>
    [Fact]
    public async Task The_background_and_the_300_billboard_stack_nothing_on_them()
    {
        Furni("ads_background", height: 1);
        Furni("ads_background*3", height: 1);
        Furni("ads_mpu_300", height: 1);
        Furni("ads_mpu_160", height: 1);
        Furni("ads_mpu_300*2", height: 0.5);

        await SqlFiles.UpgradeAsync(_db, FLAT, Ct);

        await using var db = await _db.CreateDbContextAsync(Ct);
        var after = await db
            .FurnitureDefinitions.AsNoTracking()
            .ToDictionaryAsync(x => x.Name, x => x.StackHeight, Ct);

        after
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, double>
                {
                    ["ads_background"] = 0,
                    ["ads_background*3"] = 0,
                    ["ads_mpu_300"] = 0,
                    ["ads_mpu_160"] = 1,
                    ["ads_mpu_300*2"] = 0.5,
                }
            );
    }

    [Fact]
    public async Task A_starter_rooms_picture_address_moves_under_gamedata_once()
    {
        Variable(
            "new.user.flow.room.image.url",
            "\"https://hotel.example/starter-rooms/%type%.png\""
        );
        Variable("other.url", "\"https://hotel.example/starter-rooms/x.png\"");

        await SqlFiles.UpgradeAsync(_db, PICTURES, Ct);
        await SqlFiles.UpgradeAsync(_db, PICTURES, Ct);

        (await VariablesAsync())
            .Should()
            .Equal(
                "\"https://hotel.example/gamedata/starter-rooms/%type%.png\"",
                "\"https://hotel.example/starter-rooms/x.png\""
            );
    }

    [Fact]
    public async Task Habbos_own_starter_room_picture_is_left_alone()
    {
        const string habbo = "\"https://images.habbo.com/c_images/nux/nux_room_%type%_round.png\"";
        Variable("new.user.flow.room.image.url", habbo);

        await SqlFiles.UpgradeAsync(_db, PICTURES, Ct);

        (await VariablesAsync()).Should().Equal(habbo);
    }

    [Fact]
    public async Task Only_the_canadian_badges_taken_from_habbo_are_removed()
    {
        Bundle("ACH_Login1_HHCA.gif");
        Bundle("CA1_HHCA.gif");
        Bundle("ACH_Login1.gif");
        Bundle("XHHCA.gif");
        Bundle("OWN_HHCA.gif", source: AssetBundleSource.Upload);
        Bundle("page_HHCA.gif", kind: AssetBundleKind.CatalogImage);

        await SqlFiles.UpgradeAsync(_db, CANADIAN, Ct);

        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.AssetBundles.AsNoTracking().Select(x => x.Name).ToListAsync(Ct))
            .Should()
            .BeEquivalentTo("ACH_Login1.gif", "OWN_HHCA.gif", "XHHCA.gif", "page_HHCA.gif");
    }

    [Theory]
    [InlineData("\"https://hotel.example\"", "\"https://hotel.example/gamedata\"")]
    [InlineData("\"https://hotel.example/\"", "\"https://hotel.example/gamedata\"")]
    [InlineData("\"https://hotel.example/gamedata\"", "\"https://hotel.example/gamedata\"")]
    [InlineData("\"\"", "\"\"")]
    public async Task The_gamedatas_address_gets_the_path_turbo_no_longer_adds(
        string before,
        string after
    )
    {
        await using (var db = await _db.CreateDbContextAsync(Ct))
        {
            db.ServerSettings.AddRange(
                new ServerSettingEntity { Path = "Turbo:Gamedata:PublicUrl", Value = before },
                new ServerSettingEntity { Path = "Turbo:Web:SiteUrl", Value = before }
            );
            await db.SaveChangesAsync(Ct);
        }

        await SqlFiles.UpgradeAsync(_db, ADDRESS, Ct);

        await using var now = await _db.CreateDbContextAsync(Ct);
        (await now.ServerSettings.ToDictionaryAsync(x => x.Path, x => x.Value, Ct))
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["Turbo:Gamedata:PublicUrl"] = after,
                    ["Turbo:Web:SiteUrl"] = before,
                }
            );
    }

    [Fact]
    public async Task The_encryption_key_kept_as_a_setting_moves_to_the_ids_spoken()
    {
        const string pair = "MIIE+vgIB/ADAN+Bg==";

        await using (var db = await _db.CreateDbContextAsync(Ct))
        {
            db.PacketManifests.AddRange(
                new PacketManifestEntity
                {
                    Slot = PacketManifestSlot.Current,
                    Revision = "TURBO-1",
                    Manifest = "{}",
                },
                new PacketManifestEntity
                {
                    Slot = PacketManifestSlot.Pending,
                    Revision = "TURBO-2",
                    Manifest = "{}",
                }
            );
            // As the settings page saved it: JSON, in which .NET writes a + as an escape.
            db.ServerSettings.Add(
                new ServerSettingEntity
                {
                    Path = "Turbo:Crypto:KeyPair",
                    Value = JsonSerializer.Serialize(pair),
                }
            );
            await db.SaveChangesAsync(Ct);
        }

        await SqlFiles.UpgradeAsync(_db, KEY_PAIR, Ct);
        await SqlFiles.UpgradeAsync(_db, KEY_PAIR, Ct);

        await using var now = await _db.CreateDbContextAsync(Ct);
        (await now.PacketManifests.ToDictionaryAsync(x => x.Slot, x => x.KeyPair, Ct))
            .Should()
            .Equal(
                new Dictionary<PacketManifestSlot, string?>
                {
                    [PacketManifestSlot.Current] = pair,
                    [PacketManifestSlot.Pending] = null,
                }
            );
        now.ServerSettings.Should().BeEmpty();
    }

    [Fact]
    public async Task The_clients_recycler_variables_come_to_follow_the_servers_settings()
    {
        Variable("recycler.number_of_slots", "5");
        Variable("recycler.timeout_seconds", "10");

        await SqlFiles.UpgradeAsync(_db, RECYCLER, Ct);
        await SqlFiles.UpgradeAsync(_db, RECYCLER, Ct);

        await using var db = await _db.CreateDbContextAsync(Ct);
        (
            await db
                .GamedataVariables.AsNoTracking()
                .ToDictionaryAsync(x => x.Key, x => (x.Value, x.SettingPath), Ct)
        )
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, (string, string?)>
                {
                    ["recycler.number_of_slots"] = ("5", "Turbo:Catalog:Recycler:NumberOfSlots"),
                    ["recycler.ducket_cost"] = ("10", "Turbo:Catalog:Recycler:DucketCost"),
                    ["recycler.timeout_seconds"] = ("10", null),
                }
            );
    }

    private void Furni(
        string name,
        FurnitureUsageType usage = FurnitureUsageType.Controller,
        int states = 1,
        double height = 0.2
    ) =>
        _db.Insert(
            new FurnitureDefinitionEntity
            {
                Id = ++_nextId,
                SpriteId = _nextId,
                Name = name,
                ProductType = ProductType.Floor,
                FurniCategory = FurnitureCategory.Default,
                Logic = "none",
                Width = 1,
                Length = 1,
                StackHeight = height,
                CanStack = true,
                CanWalk = true,
                CanSit = false,
                CanLay = false,
                CanRecycle = true,
                CanTrade = true,
                CanGroup = true,
                CanSell = true,
                UsagePolicy = usage,
                TotalStates = states,
            }
        );

    private void Variable(string key, string value) =>
        _db.Insert(
            new GamedataVariableEntity
            {
                Id = ++_nextId,
                Key = key,
                Value = value,
            }
        );

    private void Bundle(
        string name,
        AssetBundleKind kind = AssetBundleKind.Badge,
        AssetBundleSource source = AssetBundleSource.Habbo
    ) =>
        _db.Insert(
            new AssetBundleEntity
            {
                Id = ++_nextId,
                Kind = kind,
                Name = name,
                Source = source,
            }
        );

    private async Task<List<string>> VariablesAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db
            .GamedataVariables.AsNoTracking()
            .OrderBy(x => x.Key)
            .Select(x => x.Value)
            .ToListAsync(Ct);
    }
}
