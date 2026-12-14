using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Catalog.Editing;
using Turbo.Primitives.Players.Permissions;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// Downloading a catalog backup (<c>/api/admin/catalog/backups/{id}/file</c>): the file is the
/// backup as it is kept, gzipped JSON, under the name the list gives it, for anyone who can see
/// the catalog; a backup that is gone is a 404. Restoring the catalog from a file sent from a
/// computer (<c>/api/admin/catalog/backups/restore</c>): the file reaches the catalog editor
/// whole, for staff who may change the catalog, and the answer is the history after it.
/// </summary>
public sealed class CatalogBackupEndpointsTests : IAsyncDisposable
{
    private const string FILE_NAME = "catalog-backup-7-20261213-1405.json.gz";

    private static readonly DateTime TakenAt = new(2026, 12, 13, 14, 5, 30, DateTimeKind.Utc);
    private static readonly byte[] Data = [0x1f, 0x8b, 8, 0, 1, 2, 3];

    private readonly Fakes _fakes = new();
    private readonly HttpClient _client = new();
    private readonly int _port;
    private readonly IHostedService _server;

    /// <summary>The nodes the staff member holds.</summary>
    private Func<string, bool> _holds = _ => true;

    /// <summary>What the catalog editor answers a restore from a file.</summary>
    private CatalogEditResult _restore = CatalogEditResult.Done(9);

    /// <summary>The file the catalog editor was given to restore from.</summary>
    private (string Name, byte[] Data)? _restored;

    public CatalogBackupEndpointsTests()
    {
        _port = TestPorts.Free();

        _fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(
                new AdminSessionSnapshot
                {
                    PlayerId = 1,
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                }
            );
        _fakes.Handlers["HasAsync"] = call => Task.FromResult(_holds((string)call.Args[0]!));
        _fakes.Handlers["GetBackupFileAsync"] = call =>
            Task.FromResult<CatalogBackupFile?>(
                (int)call.Args[0]! == 7 ? new CatalogBackupFile(7, TakenAt, Data) : null
            );
        _fakes.Handlers["RestoreFromFileAsync"] = call =>
        {
            _restored = ((string)call.Args[1]!, (byte[])call.Args[2]!);

            return Task.FromResult(_restore);
        };
        _fakes.Handlers["get_History"] = _ => new CatalogHistory(
            [new("restored the catalog from hotel.sql", 1, TakenAt, 40)],
            [],
            false
        );
        _fakes.Handlers["GetBackupsAsync"] = _ =>
            Task.FromResult<IReadOnlyList<CatalogBackupSummary>>([
                new(7, "Before the sale", 1, TakenAt, false, 3, 20, 20, 1),
            ]);

        (_server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{_port}",
            _fakes,
            NullLoggerFactory.Instance
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_backups_file_is_sent_as_kept_under_the_name_the_list_gives_it()
    {
        await _server.StartAsync(Ct);

        var listed = JsonDocument
            .Parse(
                await (await GetAsync("/api/admin/catalog/backups")).Content.ReadAsStringAsync(Ct)
            )
            .RootElement.GetProperty("items")[0]
            .GetProperty("fileName")
            .GetString();
        var file = await GetAsync("/api/admin/catalog/backups/7/file");

        listed.Should().Be(FILE_NAME);
        file.StatusCode.Should().Be(HttpStatusCode.OK);
        file.Content.Headers.ContentType!.MediaType.Should().Be("application/gzip");
        file.Content.Headers.ContentDisposition!.FileName!.Trim('"').Should().Be(FILE_NAME);
        (await file.Content.ReadAsByteArrayAsync(Ct)).Should().Equal(Data);
    }

    [Fact]
    public async Task Staff_who_can_only_see_the_catalog_can_download_a_backup()
    {
        _holds = node => node != PermissionNodes.Catalog.MANAGE;
        await _server.StartAsync(Ct);

        (await GetAsync("/api/admin/catalog/backups/7/file"))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Staff_who_cannot_see_the_catalog_are_refused()
    {
        _holds = node => node != PermissionNodes.Admin.CATALOG_VIEW;
        await _server.StartAsync(Ct);

        (await GetAsync("/api/admin/catalog/backups/7/file"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_backup_that_is_gone_is_not_found()
    {
        await _server.StartAsync(Ct);

        (await GetAsync("/api/admin/catalog/backups/8/file"))
            .StatusCode.Should()
            .Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_file_sent_to_restore_from_reaches_the_editor_whole_and_the_answer_is_the_history()
    {
        var sql = Encoding.UTF8.GetBytes("INSERT INTO `catalog_pages` VALUES (1);");

        await _server.StartAsync(Ct);

        var answer = await RestoreAsync(Upload("hotel.sql", sql));

        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        _restored!.Value.Name.Should().Be("hotel.sql");
        _restored.Value.Data.Should().Equal(sql);
        JsonDocument
            .Parse(await answer.Content.ReadAsStringAsync(Ct))
            .RootElement.GetProperty("undo")[0]
            .GetProperty("label")
            .GetString()
            .Should()
            .Be("restored the catalog from hotel.sql");
    }

    [Fact]
    public async Task A_restore_the_editor_refuses_is_a_conflict_saying_why()
    {
        _restore = CatalogEditResult.Refused("Page 2 would be under itself.");
        await _server.StartAsync(Ct);

        var answer = await RestoreAsync(Upload("loop.sql", [1]));

        answer.StatusCode.Should().Be(HttpStatusCode.Conflict);
        JsonDocument
            .Parse(await answer.Content.ReadAsStringAsync(Ct))
            .RootElement.GetProperty("message")
            .GetString()
            .Should()
            .Be("Page 2 would be under itself.");
    }

    [Fact]
    public async Task Staff_who_can_only_see_the_catalog_cannot_restore_it()
    {
        _holds = node => node != PermissionNodes.Catalog.MANAGE;
        await _server.StartAsync(Ct);

        (await RestoreAsync(Upload("hotel.sql", [1])))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        _restored.Should().BeNull();
    }

    [Fact]
    public async Task A_restore_with_no_file_is_a_bad_request()
    {
        await _server.StartAsync(Ct);

        var answer = await RestoreAsync(
            new MultipartFormDataContent { { new StringContent("x"), "other" } }
        );

        answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _restored.Should().BeNull();
    }

    private static MultipartFormDataContent Upload(string fileName, byte[] data) =>
        new() { { new ByteArrayContent(data), "file", fileName } };

    private async Task<HttpResponseMessage> RestoreAsync(HttpContent form)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"http://127.0.0.1:{_port}/api/admin/catalog/backups/restore"
        )
        {
            Content = form,
        };

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }

    private async Task<HttpResponseMessage> GetAsync(string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{_port}{path}");

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }
}
