using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Turbo.Catalog.Editing;
using Turbo.Database.Entities.Catalog;
using Turbo.Database.Entities.Players;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Catalog.Enums;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Tests.Catalog.CatalogFixture;

namespace Turbo.Tests.Catalog;

/// <summary>
/// Backing the catalog up and rolling back to it: a backup outlives the editor that took it (a
/// publish, a restart), and rolling back puts every page, offer, product and featured item back
/// as it was, ids included, as one step that can be undone; what it replaced is backed up first.
/// A rollback is refused, leaving the catalog as it is, when it would take away an offer that
/// sells a limited series or name furniture the hotel no longer has. A file from a computer
/// restores the catalog as a rollback does: SQL that backs its tables up (gzipped or not) or a
/// backup's downloaded file, its rows read and none of it run; refused, saying why, when it can't
/// be read or would leave a catalog that does not hold together.
/// </summary>
public sealed class CatalogBackupTests : IDisposable
{
    private static readonly PlayerId Editor = 1;

    private readonly CatalogFixture _catalog = new();
    private readonly CatalogEditService _service;

    /// <summary>The tables the catalog editor keeps.</summary>
    private static readonly string[] CatalogTables =
    [
        "catalog_pages",
        "catalog_offers",
        "catalog_products",
        "catalog_featured_items",
        "catalog_page_expiries",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public CatalogBackupTests()
    {
        _catalog.Fakes.Handlers["GetOnlinePlayerIds"] = _ => (IReadOnlyCollection<PlayerId>)[];
        _service = NewService();
    }

    public void Dispose() => _catalog.Dispose();

    /// <summary>The editor as a server start makes it, with no history.</summary>
    private CatalogEditService NewService() =>
        new(
            _catalog.Db,
            _catalog.Definitions,
            _catalog.NormalProvider(),
            _catalog.BuildersClubProvider(),
            _catalog.Fakes.Create<ISessionGateway>(),
            _catalog.Fakes.Create<IGrainFactory>(),
            new CapturingLogger<ICatalogEditService>()
        );

    private static CatalogOfferDraft PosterOffer(int pageId) =>
        new(
            pageId,
            string.Empty,
            3,
            0,
            null,
            true,
            true,
            0,
            true,
            new CatalogProductDraft(ProductType.Wall, POSTER, null, 1)
        );

    /// <summary>Edits of every kind, published, so the history can't take them back.</summary>
    private async Task<int> EditAndPublishAsync()
    {
        (await _service.MovePageAsync(Editor, CHILD, HIDDEN_PAGE, 0, Ct)).Saved.Should().BeTrue();
        (await _service.DeleteOfferAsync(Editor, SOLD, Ct)).Saved.Should().BeTrue();
        (
            await _service.SaveFeaturedItemsAsync(
                Editor,
                [new("New", "promo.png", CatalogFrontPageItemType.Page, "chairs", null)],
                Ct
            )
        )
            .Saved.Should()
            .BeTrue();

        var created = await _service.CreateOfferAsync(Editor, PosterOffer(FURNITURE), Ct);

        created.Saved.Should().BeTrue();
        await _service.PublishAsync(Editor, Ct);

        return created.Id;
    }

    [Fact]
    public async Task RollingBack_AfterAPublishAndARestart_PutsBackEveryRowAsTheBackupHasIt()
    {
        var before = _catalog.Rows();
        var backup = await _service.BackupAsync(Editor, "Before the sale", Ct);

        backup.Saved.Should().BeTrue();
        await EditAndPublishAsync();
        _catalog.Rows().Should().NotBe(before);

        var restarted = NewService();
        var rolledBack = await restarted.RollbackAsync(Editor, backup.Id, Ct);

        rolledBack.Error.Should().BeNull();
        _catalog.Rows().Should().Be(before);
        restarted.UnpublishedChanges.Should().Be(1, "a rollback goes live when published");
        restarted
            .History.Undo.Select(x => x.Label)
            .Should()
            .Equal("rolled back to the backup Before the sale");
    }

    [Fact]
    public async Task ARollback_CanBeUndone_AndWhatItReplacedIsBackedUpFirst()
    {
        var backup = await _service.BackupAsync(Editor, "Before the sale", Ct);
        var newOffer = await EditAndPublishAsync();
        var edited = _catalog.Rows();

        (await _service.RollbackAsync(Editor, backup.Id, Ct)).Saved.Should().BeTrue();

        var backups = await _service.GetBackupsAsync(Ct);

        backups
            .Select(x => (x.Name, x.Automatic))
            .Should()
            .Equal(("Before rolling back to Before the sale", true), ("Before the sale", false));
        backups[0].Offers.Should().Be(6, "five of the fixture's offers stayed and one was made");
        backups[0].TakenBy.Should().Be(Editor);

        (await _service.UndoAsync(Editor, Ct)).Error.Should().BeNull();
        _catalog.Rows().Should().Be(edited);

        // And what was replaced can be rolled back to, after a publish too.
        (await _service.RedoAsync(Editor, Ct)).Saved.Should().BeTrue();
        await _service.PublishAsync(Editor, Ct);
        (await _service.RollbackAsync(Editor, backups[0].Id, Ct)).Error.Should().BeNull();
        _catalog.Rows().Should().Be(edited);
        _catalog.Rows().Should().Contain($"offer {newOffer} {FURNITURE}");
    }

    [Fact]
    public async Task ABackup_WithNoName_IsNamedAfterWhenItWasTaken()
    {
        var backup = await _service.BackupAsync(Editor, "  ", Ct);

        backup.Saved.Should().BeTrue();
        (await _service.GetBackupsAsync(Ct)).Single().Name.Should().StartWith("Backup of ");
    }

    [Fact]
    public async Task RollingBack_ToTheCatalogAsItIs_IsRefused()
    {
        var backup = await _service.BackupAsync(Editor, "Now", Ct);

        var rolledBack = await _service.RollbackAsync(Editor, backup.Id, Ct);

        rolledBack.Saved.Should().BeFalse();
        rolledBack.Error.Should().Contain("already");
        (await _service.GetBackupsAsync(Ct)).Should().HaveCount(1, "nothing was replaced");
    }

    [Fact]
    public async Task RollingBack_IsRefused_WhenItWouldTakeAwayAnOfferThatSellsALimitedSeries()
    {
        var backup = await _service.BackupAsync(Editor, "Before", Ct);
        var created = await _service.CreateOfferAsync(Editor, PosterOffer(CHILD), Ct);

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            var product = await db.CatalogProducts.SingleAsync(
                x => x.CatalogOfferEntityId == created.Id,
                Ct
            );

            db.LtdSeries.Add(
                new LtdSeriesEntity
                {
                    CatalogProductEntityId = product.Id,
                    TotalQuantity = 10,
                    RemainingQuantity = 10,
                    RaffleWindowSeconds = 30,
                    IsActive = true,
                }
            );
            await db.SaveChangesAsync(Ct);
        }

        var after = _catalog.Rows();
        var rolledBack = await _service.RollbackAsync(Editor, backup.Id, Ct);

        rolledBack.Saved.Should().BeFalse();
        rolledBack.Error.Should().Contain("limited series");
        _catalog.Rows().Should().Be(after);
        (await _service.GetBackupsAsync(Ct)).Should().HaveCount(1);
    }

    [Fact]
    public async Task RollingBack_IsRefused_WhenTheBackupSellsFurnitureThatIsGone()
    {
        var gone = _catalog.AddDefinition(50, "gone_chair");
        var created = await _service.CreateOfferAsync(
            Editor,
            PosterOffer(CHILD) with
            {
                Product = new CatalogProductDraft(ProductType.Floor, gone.Id, null, 1),
            },
            Ct
        );

        created.Error.Should().BeNull();

        var backup = await _service.BackupAsync(Editor, "With the chair", Ct);

        (await _service.DeleteOfferAsync(Editor, created.Id, Ct)).Saved.Should().BeTrue();

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            db.FurnitureDefinitions.Remove(
                await db.FurnitureDefinitions.SingleAsync(x => x.Id == gone.Id, Ct)
            );
            await db.SaveChangesAsync(Ct);
        }

        var rolledBack = await _service.RollbackAsync(Editor, backup.Id, Ct);

        rolledBack.Saved.Should().BeFalse();
        rolledBack.Error.Should().Contain("furniture the hotel no longer has").And.Contain("50");
        _catalog.Rows().Should().NotContain($"offer {created.Id} ");
    }

    /// <summary>The fixture's root page as <see cref="CatalogFixture.Rows"/> writes it.</summary>
    private static string RootRow(string rows) =>
        rows.Split(Environment.NewLine).Single(x => x.StartsWith($"page {ROOT} "))
        + Environment.NewLine;

    [Fact]
    public async Task Resetting_EmptiesTheCatalogButItsRoot_AndBacksUpWhatWasThereFirst()
    {
        var before = _catalog.Rows();

        var reset = await _service.ResetAsync(Editor, false, Ct);

        reset.Error.Should().BeNull();
        _catalog.Rows().Should().Be(RootRow(before), "only the root is left to build under");
        _service.UnpublishedChanges.Should().Be(1, "a reset goes live when published");
        _service.History.Undo.Select(x => x.Label).Should().Equal("reset the catalog");

        var backup = (await _service.GetBackupsAsync(Ct)).Single();

        backup.Id.Should().Be(reset.Id);
        (backup.Name, backup.Automatic).Should().Be((CatalogEditService.RESET_BACKUP_NAME, true));
        backup.Offers.Should().Be(6, "the fixture has six offers");

        // The backup brings it all back, after a publish and a restart too.
        await _service.PublishAsync(Editor, Ct);

        var restarted = NewService();

        (await restarted.RollbackAsync(Editor, backup.Id, Ct)).Error.Should().BeNull();
        _catalog.Rows().Should().Be(before);
    }

    [Fact]
    public async Task UndoingAReset_PutsBackEveryColumn_ListsAndDisplaysToo()
    {
        var page = Page(60, CHILD, "Spooky", CatalogPageDisplay.BuildersClubOnly, sort: 3);

        page.ImageData = ["", "spromo_spooky"];
        page.TextData = ["Dark magic", "", "<b>more</b>"];
        _catalog.Db.Insert(page);

        var before = _catalog.Rows();

        (await _service.ResetAsync(Editor, false, Ct)).Saved.Should().BeTrue();
        (await _service.UndoAsync(Editor, Ct)).Error.Should().BeNull();

        _catalog.Rows().Should().Be(before);
        (await _service.RedoAsync(Editor, Ct)).Error.Should().BeNull();
        _catalog.Rows().Should().Be(RootRow(before));
    }

    [Fact]
    public async Task AReset_CanBeUndone()
    {
        var before = _catalog.Rows();

        (await _service.ResetAsync(Editor, false, Ct)).Saved.Should().BeTrue();
        (await _service.UndoAsync(Editor, Ct)).Error.Should().BeNull();

        _catalog.Rows().Should().Be(before);
    }

    [Fact]
    public async Task Resetting_IsRefused_WhenAnOfferSellsALimitedSeries_AndKeepsNoBackup()
    {
        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            var product = await db.CatalogProducts.FirstAsync(
                x => x.CatalogOfferEntityId == SOLD,
                Ct
            );

            db.LtdSeries.Add(
                new LtdSeriesEntity
                {
                    CatalogProductEntityId = product.Id,
                    TotalQuantity = 10,
                    RemainingQuantity = 10,
                    RaffleWindowSeconds = 30,
                    IsActive = true,
                }
            );
            await db.SaveChangesAsync(Ct);
        }

        var before = _catalog.Rows();
        var reset = await _service.ResetAsync(Editor, false, Ct);

        reset.Saved.Should().BeFalse();
        reset.Error.Should().Contain("limited series");
        _catalog.Rows().Should().Be(before);
        (await _service.GetBackupsAsync(Ct)).Should().BeEmpty("nothing was taken away");
        _service.UnpublishedChanges.Should().Be(0);
    }

    [Fact]
    public async Task ResettingWithTheLimitedSeries_TakesThemAndTheirSalesAway_ButNotOnUndo()
    {
        _catalog.Db.Insert(
            new PlayerEntity
            {
                Id = 1,
                Name = "buyer",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            var product = await db.CatalogProducts.FirstAsync(
                x => x.CatalogOfferEntityId == SOLD,
                Ct
            );
            var series = new LtdSeriesEntity
            {
                CatalogProductEntityId = product.Id,
                TotalQuantity = 10,
                RemainingQuantity = 9,
                RaffleWindowSeconds = 30,
                IsActive = true,
            };

            db.LtdSeries.Add(series);
            await db.SaveChangesAsync(Ct);
            db.LtdRaffleEntries.Add(
                new LtdRaffleEntryEntity
                {
                    SeriesEntityId = series.Id,
                    PlayerEntityId = 1,
                    BatchId = "batch",
                    EnteredAt = DateTime.UtcNow,
                    Result = "won",
                    SerialNumber = 1,
                }
            );
            await db.SaveChangesAsync(Ct);
        }

        var before = _catalog.Rows();
        var reset = await _service.ResetAsync(Editor, true, Ct);

        reset.Error.Should().BeNull();
        _catalog.Rows().Should().Be(RootRow(before));
        (await _service.GetBackupsAsync(Ct)).Single().Id.Should().Be(reset.Id);

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            (await db.LtdSeries.CountAsync(Ct)).Should().Be(0);
            (await db.LtdRaffleEntries.CountAsync(Ct)).Should().Be(0);
        }

        // The catalog comes back; the series and what it sold do not.
        (await _service.UndoAsync(Editor, Ct)).Error.Should().BeNull();
        _catalog.Rows().Should().Be(before);

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
            (await db.LtdSeries.CountAsync(Ct)).Should().Be(0);
    }

    [Fact]
    public async Task ResettingAnEmptyCatalog_IsRefused()
    {
        (await _service.ResetAsync(Editor, false, Ct)).Saved.Should().BeTrue();

        var again = await _service.ResetAsync(Editor, false, Ct);

        again.Saved.Should().BeFalse();
        again.Error.Should().Contain("already empty");
        (await _service.GetBackupsAsync(Ct)).Should().HaveCount(1);
    }

    /// <summary>A countdown the reception shows to a page.</summary>
    private void Countdown(int pageId, string image) =>
        _catalog.Db.Insert(
            new CatalogPageExpiryEntity
            {
                Id = pageId,
                CatalogPageEntityId = pageId,
                ExpiresAt = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Image = image,
            }
        );

    private async Task<List<string>> CountdownsAsync()
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        return await db
            .CatalogPageExpiries.OrderBy(x => x.Id)
            .Select(x => $"{x.CatalogPageEntityId} {x.ExpiresAt:yyyy-MM-dd} {x.Image}")
            .ToListAsync(Ct);
    }

    [Fact]
    public async Task APageCountedDownTo_ComesBackWithItsCountdown_OnAnUndo_AResetsUndo_AndARollback()
    {
        _catalog.Db.Insert(Page(60, FURNITURE, "Sale", sort: 9));
        Countdown(60, "sale_teaser");
        Countdown(CHILD, "chairs_teaser");
        var countdowns = await CountdownsAsync();

        (await _service.DeletePageAsync(Editor, 60, Ct)).Saved.Should().BeTrue();
        (await CountdownsAsync()).Should().HaveCount(1, "the countdown goes with its page");
        (await _service.UndoAsync(Editor, Ct)).Error.Should().BeNull();
        (await CountdownsAsync()).Should().Equal(countdowns);

        var reset = await _service.ResetAsync(Editor, false, Ct);

        (await CountdownsAsync()).Should().BeEmpty();
        (await _service.UndoAsync(Editor, Ct)).Error.Should().BeNull();
        (await CountdownsAsync()).Should().Equal(countdowns);

        (await _service.RedoAsync(Editor, Ct)).Error.Should().BeNull();
        (await _service.RollbackAsync(Editor, reset.Id, Ct)).Error.Should().BeNull();
        (await CountdownsAsync()).Should().Equal(countdowns);
    }

    [Fact]
    public async Task ABackupTakenBeforeCountdownsWereKept_LeavesTheCountdownsAsTheyAre()
    {
        var backup = await _service.BackupAsync(Editor, "Old", Ct);

        // As backups were before countdowns were kept: no table of them at all.
        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
        {
            var row = await db.CatalogBackups.SingleAsync(x => x.Id == backup.Id, Ct);
            JsonNode document;

            using (
                var unzip = new GZipStream(new MemoryStream(row.Data), CompressionMode.Decompress)
            )
                document = (await JsonNode.ParseAsync(unzip, cancellationToken: Ct))!;

            document["tables"]!.AsObject().Remove("catalog_page_expiries").Should().BeTrue();

            using var zipped = new MemoryStream();

            await using (
                var zip = new GZipStream(zipped, CompressionLevel.Optimal, leaveOpen: true)
            )
                await zip.WriteAsync(
                    System.Text.Encoding.UTF8.GetBytes(document.ToJsonString()),
                    Ct
                );

            row.Data = zipped.ToArray();
            await db.SaveChangesAsync(Ct);
        }

        (await _service.DeleteOfferAsync(Editor, SOLD, Ct)).Saved.Should().BeTrue();
        Countdown(CHILD, "chairs_teaser");

        (await _service.RollbackAsync(Editor, backup.Id, Ct)).Error.Should().BeNull();

        (await CountdownsAsync()).Should().Equal($"{CHILD} 2030-01-01 chairs_teaser");
    }

    [Fact]
    public async Task ADeletedBackup_IsGone()
    {
        var backup = await _service.BackupAsync(Editor, "Old", Ct);

        (await _service.DeleteBackupAsync(Editor, backup.Id, Ct)).Saved.Should().BeTrue();

        (await _service.GetBackupsAsync(Ct)).Should().BeEmpty();
        (await _service.RollbackAsync(Editor, backup.Id, Ct))
            .Error.Should()
            .Be("That backup is gone.");
        (await _service.GetBackupFileAsync(backup.Id, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task ABackupsFile_IsGzippedJson_OfEveryRowItKeeps()
    {
        var backup = await _service.BackupAsync(Editor, "To keep", Ct);
        var listed = (await _service.GetBackupsAsync(Ct)).Single();

        var file = await _service.GetBackupFileAsync(backup.Id, Ct);

        file.Should().NotBeNull();
        file!.Id.Should().Be(backup.Id);
        file.TakenAtUtc.Should().Be(listed.TakenAtUtc);

        JsonNode document;

        using (var unzip = new GZipStream(new MemoryStream(file.Data), CompressionMode.Decompress))
            document = (await JsonNode.ParseAsync(unzip, cancellationToken: Ct))!;

        int[] Ids(string table) =>
            [.. document["tables"]![table]!.AsArray().Select(x => (int)x!["Id"]!)];

        document["version"]!.GetValue<int>().Should().Be(1);
        Ids("catalog_pages").Should().HaveCount(listed.Pages).And.Contain([ROOT, CHILD]);
        Ids("catalog_offers").Should().HaveCount(listed.Offers).And.Contain(SOLD);
    }

    [Fact]
    public async Task RestoringFromADatabaseBackup_PutsTheCatalogBackAsTheFileHasIt_AsAStepThatCanBeUndone()
    {
        var before = _catalog.Rows();
        var file = await DumpAsync(CatalogTables);

        await EditAndPublishAsync();

        var edited = _catalog.Rows();
        var restored = await _service.RestoreFromFileAsync(Editor, "hotel.sql", file, Ct);

        restored.Error.Should().BeNull();
        _catalog.Rows().Should().Be(before);
        _service.UnpublishedChanges.Should().Be(1, "a restore goes live when published");
        _service
            .History.Undo.Select(x => x.Label)
            .Should()
            .Equal("restored the catalog from hotel.sql");
        (await _service.GetBackupsAsync(Ct))
            .Select(x => (x.Id, x.Name, x.Automatic))
            .Should()
            .Equal((restored.Id, "Before restoring hotel.sql", true));

        (await _service.UndoAsync(Editor, Ct)).Error.Should().BeNull();
        _catalog.Rows().Should().Be(edited);
    }

    [Fact]
    public async Task RestoringFromAGzippedDatabaseBackup_OrABackupsDownloadedFile_PutsTheCatalogBack()
    {
        var before = _catalog.Rows();
        var sql = await DumpAsync(CatalogTables);
        var backup = await _service.BackupAsync(Editor, "Before", Ct);
        var downloaded = (await _service.GetBackupFileAsync(backup.Id, Ct))!.Data;

        await EditAndPublishAsync();

        (await _service.RestoreFromFileAsync(Editor, "hotel.sql.gz", Gzip(sql), Ct))
            .Error.Should()
            .BeNull();
        _catalog.Rows().Should().Be(before);

        (await _service.UndoAsync(Editor, Ct)).Error.Should().BeNull();
        _catalog.Rows().Should().NotBe(before);

        (await _service.RestoreFromFileAsync(Editor, "catalog-backup.json.gz", downloaded, Ct))
            .Error.Should()
            .BeNull();
        _catalog.Rows().Should().Be(before);
    }

    [Fact]
    public async Task RestoringFromAFile_LeavesTheTablesItHasNothingOf_AsTheyAre()
    {
        var before = _catalog.Rows();
        var file = await DumpAsync("catalog_featured_items");

        await EditAndPublishAsync();

        var edited = _catalog.Rows();

        (await _service.RestoreFromFileAsync(Editor, "featured.sql", file, Ct))
            .Error.Should()
            .BeNull();

        Lines(_catalog.Rows(), "featured").Should().Equal(Lines(before, "featured"));
        Lines(_catalog.Rows(), "featured", of: false)
            .Should()
            .Equal(Lines(edited, "featured", of: false));
    }

    [Fact]
    public async Task RestoringFromAFile_GivesTheColumnsItLeavesOut_WhatANewRowHas()
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        var pages = await db.CatalogPages.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct);
        var file = Encoding.UTF8.GetBytes(
            "INSERT INTO `catalog_pages` (`id`, `parent_id`, `localization`) VALUES "
                + string.Join(
                    ",\n",
                    pages.Select(x =>
                        $"({x.Id}, {x.ParentEntityId?.ToString() ?? "NULL"}, '{x.Localization.Replace("'", "''")}')"
                    )
                )
                + ";"
        );

        (await _service.RestoreFromFileAsync(Editor, "pages.sql", file, Ct))
            .Error.Should()
            .BeNull();

        var restored = await db.CatalogPages.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct);

        restored
            .Select(x => (x.Id, x.ParentEntityId, x.Localization))
            .Should()
            .Equal(pages.Select(x => (x.Id, x.ParentEntityId, x.Localization)));
        restored
            .Should()
            .OnlyContain(x =>
                x.Layout == "default_3x3"
                && x.Icon == 0
                && x.Display == CatalogPageDisplay.Regular
                && x.MinRank == 1
                && x.Name == null
            );
    }

    [Fact]
    public async Task RestoringFromAFile_IsRefused_WhenItWouldPutAPageUnderItself_AndChangesNothing()
    {
        var before = _catalog.Rows();
        var file = Encoding.UTF8.GetBytes(
            $"""
            -- A catalogue from elsewhere, leaving out what a new page has.
            INSERT INTO `catalog_pages` (`id`, `parent_id`, `localization`) VALUES
            ({ROOT}, NULL, 'root'),
            (2, 3, 'a'),
            (3, 2, 'b');
            """
        );

        var restored = await _service.RestoreFromFileAsync(Editor, "loop.sql", file, Ct);

        restored.Saved.Should().BeFalse();
        restored.Error.Should().MatchRegex("^Page [23] would be under itself\\.$");
        _catalog.Rows().Should().Be(before);
        (await _service.GetBackupsAsync(Ct)).Should().BeEmpty("nothing was replaced");
        _service.History.Undo.Should().BeEmpty();
    }

    [Fact]
    public async Task RestoringFromAFile_TheDatabaseRefuses_IsRefused_AndLeavesNoneOfItsRows()
    {
        int soldProduct;

        await using (var db = await _catalog.Db.CreateDbContextAsync(Ct))
            soldProduct = await db
                .CatalogProducts.Where(x => x.CatalogOfferEntityId == SOLD)
                .Select(x => x.Id)
                .FirstAsync(Ct);

        var file = await DumpAsync(CatalogTables);

        await EditAndPublishAsync();

        var edited = _catalog.Rows();

        // Between the restore's reads and its writes, the product the file puts back with the
        // offer it puts back is taken: the offer is written, then the product is refused.
        _catalog.Db.BeforeNextTransaction = async () =>
        {
            await using var other = await _catalog.Db.CreateDbContextAsync(Ct);

            other.CatalogProducts.Add(
                new CatalogProductEntity
                {
                    Id = soldProduct,
                    CatalogOfferEntityId = IN_CREDITS_ROW,
                    ProductType = ProductType.Floor,
                    FurnitureDefinitionEntityId = CHAIR,
                    Quantity = 1,
                    Offer = null!,
                }
            );
            await other.SaveChangesAsync(Ct);
        };

        var restored = await _service.RestoreFromFileAsync(Editor, "hotel.sql", file, Ct);

        restored.Saved.Should().BeFalse();
        restored.Error.Should().StartWith("The database refused the rows:");
        Lines(_catalog.Rows(), "product", of: false)
            .Should()
            .Equal(Lines(edited, "product", of: false));
        (await _service.GetBackupsAsync(Ct)).Should().BeEmpty("nothing was replaced");
        _service.History.Undo.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Hello", "The file holds none of the catalog's tables*")]
    [InlineData(
        "INSERT INTO `catalog_pages` (`id`, `parent_id`) VALUES (1, NULL);",
        "catalog_pages has no localization column, which every row needs."
    )]
    [InlineData(
        "INSERT INTO `catalog_pages` (`id`, `localization`, `icon`) VALUES (1, 'root', 'big');",
        "Row 1 of catalog_pages has \"big\" in icon, which can't be read as Int32."
    )]
    [InlineData(
        "INSERT INTO `catalog_pages` (`id`, `localization`) VALUES (1, 'a'), (1, 'b');",
        "catalog_pages has the row 1 twice."
    )]
    public async Task RestoringFromAFile_ThatCantBeReadAsTheCatalogs_IsRefused_SayingWhy(
        string sql,
        string why
    )
    {
        var before = _catalog.Rows();

        var restored = await _service.RestoreFromFileAsync(
            Editor,
            "bad.sql",
            Encoding.UTF8.GetBytes(sql),
            Ct
        );

        restored.Saved.Should().BeFalse();
        restored.Error.Should().Match(why);
        _catalog.Rows().Should().Be(before);
    }

    /// <summary><paramref name="tables"/> as the database page backs them up: SQL, from this database.</summary>
    private async Task<byte[]> DumpAsync(params string[] tables)
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);
        var output = new StringWriter();

        await TestDatabaseDump.Create().WriteAsync(db, tables, "A test", output, Ct);

        return Encoding.UTF8.GetBytes(output.ToString());
    }

    /// <summary>The lines <see cref="CatalogFixture.Rows"/> gives rows of one kind (page, offer, product, featured), or of every other.</summary>
    private static string[] Lines(string rows, string kind, bool of = true) =>
        [.. rows.Split('\n').Where(x => x.StartsWith(kind + " ") == of)];

    private static byte[] Gzip(byte[] data)
    {
        using var zipped = new MemoryStream();

        using (var zip = new GZipStream(zipped, CompressionLevel.Fastest))
            zip.Write(data);

        return zipped.ToArray();
    }
}
