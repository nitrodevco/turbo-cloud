using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.Texts;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// A new hotel is filled without staff: each of Habbo's files is taken in once, one at a time, and
/// the artwork published once a sync has it. What a hotel took in before, and every update after
/// the first, is left to staff.
/// </summary>
public sealed class NewHotelFillTests : IDisposable
{
    private const string TEXTS = "StartTextsAsync";
    private const string PRODUCTS = "StartProductsAsync";
    private const string FIGURES = "StartFiguresAsync";
    private const string FURNITURE = "StartAsync";
    private const string PUBLISH = "PublishAsync";
    private const int VERSION = 4;
    private const int TARGET = 2;

    private static readonly byte[] CONTENT = [1, 2, 3];

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly ManualTimeProvider _time = new(ManualTimeProvider.FixedStart);
    private readonly List<AssetPublishSnapshot> _published = [];
    private readonly NewHotelFill _fill;

    private GamedataImportJobSnapshot? _import;
    private AssetJobSnapshot? _assets;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public NewHotelFillTests()
    {
        _fakes.Handlers["get_Current"] = call =>
            call.Interface == typeof(IAssetJobs) ? _assets : _import;
        _fakes.Handlers["ListTargetsAsync"] = _ =>
            Task.FromResult<IReadOnlyList<AssetPublishTargetSnapshot>>([Target()]);
        _fakes.Handlers["GetHistoryAsync"] = _ =>
            Task.FromResult<IReadOnlyList<AssetPublishSnapshot>?>([.. _published]);

        foreach (var start in new[] { TEXTS, PRODUCTS, FIGURES, FURNITURE })
            _fakes.Handlers[start] = _ =>
                Task.FromResult<GamedataImportJobSnapshot?>(
                    _import = Import(GamedataImportPhase.Import)
                );

        _fill = new NewHotelFill(
            _db,
            _fakes.Create<IHabboReleaseService>(),
            _fakes.Create<IGamedataImportJobs>(),
            _fakes.Create<IAssetJobs>(),
            _fakes.Create<IAssetPublishService>(),
            Options.Create(new GamedataConfig { FillNewHotel = true, ReleaseCheckMinutes = 30 }),
            _time,
            NullLogger<NewHotelFill>.Instance
        );
    }

    public void Dispose()
    {
        _fill.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task a_new_hotel_takes_in_each_file_one_at_a_time_and_then_publishes_its_artwork()
    {
        (await StepAsync()).Should().BeFalse();
        Started().Should().BeEmpty("Habbo was not checked yet");

        HabboIsChecked();

        foreach (var start in new[] { TEXTS, PRODUCTS, FIGURES, FURNITURE })
        {
            (await StepAsync()).Should().BeFalse();
            (await StepAsync()).Should().BeFalse("the one started still runs");

            TakenIn(start);
        }

        _assets = Job(AssetJobKind.Sync, AssetJobStatus.Running);
        (await StepAsync()).Should().BeFalse();
        Started().Should().Equal(TEXTS, PRODUCTS, FIGURES, FURNITURE);

        _assets = Job(AssetJobKind.Sync, AssetJobStatus.Done);
        (await StepAsync()).Should().BeFalse();
        _fakes
            .Log.Of(PUBLISH)
            .Should()
            .ContainSingle()
            .Which.Args.Should()
            .Equal(TARGET, false, false, PlayerId.Parse(0), Ct);

        _assets = Job(AssetJobKind.Publish, AssetJobStatus.Done);
        _published.Add(Publish(error: null));
        (await StepAsync()).Should().BeTrue("the hotel has everything");
        Started().Should().Equal(TEXTS, PRODUCTS, FIGURES, FURNITURE, PUBLISH);
    }

    [Fact]
    public async Task an_update_of_what_a_hotel_took_in_before_waits_for_staff()
    {
        HabboIsChecked();
        Insert(TEXTS, VERSION - 1, _time.GetUtcNow().UtcDateTime);
        Insert(PRODUCTS, VERSION - 1, _time.GetUtcNow().UtcDateTime);
        Insert(FIGURES, VERSION - 1, _time.GetUtcNow().UtcDateTime);
        // The release this came from is no longer kept.
        _db.Insert(
            new HabboFurnitureEntity
            {
                ProductType = ProductType.Floor,
                ClassName = "chair",
                SpriteId = 1,
                Data = "{}",
                HabboReleaseEntityId = VERSION - 2,
            }
        );
        _published.Add(Publish(error: null));

        (await StepAsync()).Should().BeTrue();
        Started().Should().BeEmpty();
    }

    // The version an import came from is deleted once two newer ones are found. With the import
    // rolled back Habbo's records are gone too, and the hotel must not be filled again over it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task what_staff_rolled_back_is_not_taken_in_again_once_its_version_is_gone(
        bool detailsDeleted
    )
    {
        GamedataRecordType[] files =
        [
            GamedataRecordType.HabboText,
            GamedataRecordType.HabboProduct,
            GamedataRecordType.HabboFigure,
            GamedataRecordType.HabboFurniture,
        ];

        HabboIsChecked();
        _published.Add(Publish(error: null));

        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        foreach (var type in files)
            dbCtx.Add(
                new GamedataChangeSetEntity
                {
                    Kind = GamedataChangeKind.Import,
                    Summary = "Habbo's",
                    TrimmedChangeCount = detailsDeleted ? 1 : null,
                    TrimmedRecordTypes = detailsDeleted ? GamedataChangeSets.BitsOf([type]) : null,
                    Changes = detailsDeleted
                        ? []
                        : [GamedataChangeSets.Change(type, "a", null, "{}", recordId: 1)],
                }
            );

        await dbCtx.SaveChangesAsync(Ct);

        (await StepAsync()).Should().BeTrue();
        Started().Should().BeEmpty();
    }

    [Fact]
    public async Task an_import_that_failed_is_tried_again_after_the_next_check()
    {
        HabboIsChecked();
        await StepAsync();
        _import = Import(GamedataImportPhase.Failed);

        await StepAsync();
        _time.Advance(TimeSpan.FromMinutes(29));
        await StepAsync();
        Started().Should().Equal(TEXTS);

        _time.Advance(TimeSpan.FromMinutes(1));
        await StepAsync();
        Started().Should().Equal(TEXTS, TEXTS);
    }

    [Fact]
    public async Task a_publish_that_missed_files_is_followed_by_another_after_the_next_sync()
    {
        foreach (var start in new[] { TEXTS, PRODUCTS, FIGURES, FURNITURE })
            Insert(start, VERSION, _time.GetUtcNow().UtcDateTime);

        _published.Add(Publish(error: null) with { DryRun = true });
        _published.Add(Publish(error: "3 files could not be sent"));
        _assets = Job(AssetJobKind.Publish, AssetJobStatus.Done);

        (await StepAsync()).Should().BeFalse();
        Started().Should().BeEmpty();

        _assets = Job(AssetJobKind.Sync, AssetJobStatus.Done);

        (await StepAsync()).Should().BeFalse();
        Started().Should().Equal(PUBLISH);
    }

    [Fact]
    public async Task what_the_server_takes_in_by_itself_is_no_staff_members_in_the_history()
    {
        var content = Encoding.UTF8.GetBytes("a=One\n");
        var config = Options.Create(new GamedataConfig());
        var texts = new GamedataTextService(
            _db,
            config,
            _fakes.Create<IGamedataFileService>(),
            new GamedataWriteLock(),
            _time,
            new HotelTextProvider(_db, config, _time),
            NullLogger<GamedataTextService>.Instance
        );

        _db.Insert(
            new HabboTextVersionEntity
            {
                Id = VERSION,
                Domain = "com",
                Hash = GamedataBytes.Hash(content),
                Content = GamedataBytes.Compress(content),
                TextCount = 1,
                CheckedAt = _time.GetUtcNow().UtcDateTime,
            }
        );

        await texts.ImportAsync(VERSION, PlayerId.Parse(0), Ct);

        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        (await dbCtx.GamedataTexts.SingleAsync(Ct)).Value.Should().Be("One");
        (await dbCtx.GamedataChangeSets.SingleAsync(Ct)).PlayerEntityId.Should().BeNull();
    }

    private Task<bool> StepAsync() => _fill.StepAsync(Ct);

    /// <summary>What was started, in order.</summary>
    private IEnumerable<string> Started() =>
        _fakes
            .Log.Calls.Select(x => x.Method)
            .Where(x => x is TEXTS or PRODUCTS or FIGURES or FURNITURE or PUBLISH);

    private void HabboIsChecked()
    {
        var now = _time.GetUtcNow().UtcDateTime;

        _fakes.Handlers["GetLatestTextsAsync"] = _ =>
            Task.FromResult<HabboTextVersionSnapshot?>(
                new()
                {
                    Id = VERSION,
                    Domain = "com",
                    Hash = "",
                    TextCount = 1,
                    FoundAt = now,
                    CheckedAt = now,
                }
            );
        _fakes.Handlers["GetLatestProductsAsync"] = _ =>
            Task.FromResult<HabboProductVersionSnapshot?>(
                new()
                {
                    Id = VERSION,
                    Domain = "com",
                    Hash = "",
                    ProductCount = 1,
                    FoundAt = now,
                    CheckedAt = now,
                }
            );
        _fakes.Handlers["GetLatestFiguresAsync"] = _ =>
            Task.FromResult<HabboFigureVersionSnapshot?>(
                new()
                {
                    Id = VERSION,
                    Domain = "com",
                    Hash = "",
                    SetCount = 1,
                    ColorCount = 1,
                    FoundAt = now,
                    CheckedAt = now,
                }
            );
        _fakes.Handlers["GetLatestAsync"] = _ =>
            Task.FromResult<HabboReleaseSnapshot?>(
                new()
                {
                    Id = VERSION,
                    Domain = "com",
                    Revision = "PRODUCTION-1",
                    FurnitureDataHash = "",
                    FurnitureCount = 1,
                    FoundAt = now,
                    CheckedAt = now,
                }
            );
    }

    /// <summary>The import started ended well: its version says when it was taken in.</summary>
    private void TakenIn(string start)
    {
        _fakes.Log.Of(start).Should().ContainSingle().Which.Args[0].Should().Be(VERSION);
        Insert(start, VERSION, _time.GetUtcNow().UtcDateTime);
        _import = Import(GamedataImportPhase.Done);
    }

    private void Insert(string start, int id, DateTime importedAt) =>
        _db.Insert(
            start switch
            {
                TEXTS => new HabboTextVersionEntity
                {
                    Id = id,
                    Domain = "com",
                    Hash = $"{id}",
                    Content = CONTENT,
                    CheckedAt = importedAt,
                    ImportedAt = importedAt,
                },
                PRODUCTS => new HabboProductVersionEntity
                {
                    Id = id,
                    Domain = "com",
                    Hash = $"{id}",
                    Content = CONTENT,
                    CheckedAt = importedAt,
                    ImportedAt = importedAt,
                },
                FIGURES => new HabboFigureVersionEntity
                {
                    Id = id,
                    Domain = "com",
                    Hash = $"{id}",
                    Content = CONTENT,
                    CheckedAt = importedAt,
                    ImportedAt = importedAt,
                },
                _ => (object)
                    new HabboReleaseEntity
                    {
                        Id = id,
                        Domain = "com",
                        Revision = "PRODUCTION-1",
                        FurnitureDataHash = $"{id}",
                        FurnitureData = CONTENT,
                        CheckedAt = importedAt,
                        ImportedAt = importedAt,
                    },
            }
        );

    private GamedataImportJobSnapshot Import(GamedataImportPhase phase) =>
        new()
        {
            ReleaseId = VERSION,
            File = GamedataFiles.EXTERNAL_TEXTS,
            Revision = "",
            Phase = phase,
            FilesTotal = 0,
            FilesDone = 0,
            FilesFailed = 0,
            StartedAt = _time.GetUtcNow().UtcDateTime,
            FinishedAt = phase is GamedataImportPhase.Done or GamedataImportPhase.Failed
                ? _time.GetUtcNow().UtcDateTime
                : null,
        };

    private AssetJobSnapshot Job(AssetJobKind kind, AssetJobStatus status) =>
        new()
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            Title = "",
            Status = status,
            Phase = "",
            Total = 0,
            Done = 0,
            Failed = 0,
            Log = [],
            PlayerId = 0,
            StartedAt = _time.GetUtcNow().UtcDateTime,
        };

    private AssetPublishSnapshot Publish(string? error) =>
        new()
        {
            Id = 1,
            TargetId = TARGET,
            PlayerId = 0,
            DryRun = false,
            Uploaded = 1,
            Skipped = 0,
            Deleted = 0,
            Bytes = 1,
            Error = error,
            StartedAt = _time.GetUtcNow().UtcDateTime,
            FinishedAt = _time.GetUtcNow().UtcDateTime,
        };

    private static AssetPublishTargetSnapshot Target() =>
        new()
        {
            Id = TARGET,
            Name = "Asset host",
            Protocol = PublishProtocol.Folder,
            Host = "",
            Port = 0,
            User = "",
            HasPassword = false,
            RemotePath = "/srv/www/assets",
            PublicUrl = "https://assets.example.com",
            AllowSelfSigned = false,
            Pending = 0,
        };
}
