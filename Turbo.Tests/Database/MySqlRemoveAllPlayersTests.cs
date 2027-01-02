using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Movements;
using Turbo.Database.Entities.Packs;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Room;
using Turbo.Gamedata.Furniture;
using Turbo.Primitives.Movements.Enums;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Rooms.Copies;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Database;

/// <summary>
/// <c>scripts/sql/remove-all-players.sql</c> on a real server, over a hotel that was used.
/// <see cref="RemoveAllPlayersSqlTests"/> checks that it knows every table.
/// </summary>
public sealed class MySqlRemoveAllPlayersTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Player 7 and room 5 leave nothing for the next ones of their id, and what the hotel made is
    /// kept as it was before anyone used it. The movements' ids go on: a consumer, a plugin's too, asks
    /// for those after the id it read last, and would miss every new one until they passed it.
    /// </summary>
    [Fact]
    public async Task A_used_hotel_keeps_its_setup_and_nothing_of_a_player_or_a_room()
    {
        await using var hotel = await MySqlDb.CreateAsync(Ct);
        await using (var db = await hotel.CreateDbContextAsync(Ct))
        {
            db.RoomModels.AddRange(Model("model_a", custom: false), Model("room_5", custom: true));
            db.Vouchers.Add(
                new VoucherEntity
                {
                    Code = "WELCOME",
                    Note = "",
                    MaxUses = 1,
                    Uses = 1,
                }
            );
            db.CatalogBackups.Add(
                new CatalogBackupEntity
                {
                    Name = "before",
                    PlayerId = 7,
                    Data = [1],
                }
            );
            db.WalletCreditReceipts.Add(
                new WalletCreditReceiptEntity { PlayerId = 7, Reference = "welcome" }
            );
            db.ContentPackItems.AddRange(
                PackItem(RoomContentSection.NAME, "lobby", "5"),
                PackItem(FurnitureContentSection.NAME, "floor:throne", "floor:throne")
            );
            await db.SaveChangesAsync(Ct);
        }

        await MoveAsync(hotel);
        var read = await MoveAsync(hotel);

        await RemoveAllPlayersAsync(hotel);

        await using var after = await hotel.CreateDbContextAsync(Ct);
        (await after.RoomModels.Select(x => x.Name).ToListAsync(Ct)).Should().Equal("model_a");
        (await after.Vouchers.SingleAsync(Ct)).Uses.Should().Be(0);
        (await after.CatalogBackups.SingleAsync(Ct)).PlayerId.Should().Be(0);
        (await after.WalletCreditReceipts.CountAsync(Ct)).Should().Be(0);
        // The pack's furni is the hotel's still; its room 5 would be the next player's.
        (await after.ContentPackItems.Select(x => x.Section).ToListAsync(Ct))
            .Should()
            .Equal(FurnitureContentSection.NAME);
        (await after.AssetMovementOutbox.CountAsync(Ct)).Should().Be(0);
        (await MoveAsync(hotel)).Should().BeGreaterThan(read);
    }

    private static async Task RemoveAllPlayersAsync(MySqlDb hotel)
    {
        await using var db = await hotel.CreateDbContextAsync(Ct);
        await db.Database.OpenConnectionAsync(Ct);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = SqlFiles.Read(SqlFiles.REMOVE_ALL_PLAYERS);
        command.CommandTimeout = 300;
        await command.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<long> MoveAsync(MySqlDb hotel)
    {
        await using var db = await hotel.CreateDbContextAsync(Ct);
        var row = new AssetMovementOutboxEntity
        {
            OperationId = Guid.NewGuid().ToString("N"),
            AssetKind = AssetKind.Currency,
            FromOwner = 7,
            Cause = "test",
            OccurredAt = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
        };
        db.AssetMovementOutbox.Add(row);
        await db.SaveChangesAsync(Ct);

        return row.Id;
    }

    private static ContentPackItemEntity PackItem(string section, string key, string target) =>
        new()
        {
            PackKey = "pack",
            Section = section,
            ItemKey = key,
            State = PackItemState.Given,
            TargetId = target,
        };

    private static RoomModelEntity Model(string name, bool custom) =>
        new()
        {
            Name = name,
            Model = "000",
            DoorX = 0,
            DoorY = 0,
            DoorRotation = Rotation.East,
            Enabled = true,
            Custom = custom,
        };
}
