using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Players.Permissions;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The panel's catalogue import (<c>/api/admin/catalog/import</c>): seeing what a capture would do
/// takes <c>admin.catalog.import</c>, making it <c>catalog.manage</c> as well; staff without them
/// are refused before the capture is read. Having it add the currencies this hotel lacks takes what
/// the Currencies page asks for adding one. A JSON capture may be larger than the server takes of
/// a request otherwise, as both of Habbo's catalogues are.
/// </summary>
public sealed class CatalogImportEndpointsTests : IAsyncDisposable
{
    private readonly Fakes _fakes = new();
    private readonly HttpClient _client = new();
    private readonly int _port;
    private readonly IHostedService _server;

    /// <summary>The nodes the staff member holds.</summary>
    private Func<string, bool> _holds = _ => true;

    public CatalogImportEndpointsTests()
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
    public async Task Without_the_import_node_neither_the_plan_nor_the_import_is_made()
    {
        _holds = node => node != PermissionNodes.Admin.CATALOG_IMPORT;
        await _server.StartAsync(Ct);

        (await SendAsync("/api/admin/catalog/import/preview"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
        (await SendAsync("/api/admin/catalog/import"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task With_the_import_node_but_not_manage_the_plan_is_read_but_not_made()
    {
        _holds = node => node != PermissionNodes.Catalog.MANAGE;
        await _server.StartAsync(Ct);

        // Let through, a capture with no index is refused for what it is.
        var plan = await SendAsync("/api/admin/catalog/import/preview");
        plan.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonDocument
            .Parse(await plan.Content.ReadAsStringAsync(Ct))
            .RootElement.GetProperty("message")
            .GetString()
            .Should()
            .Contain("neither the normal catalogue's index");

        (await SendAsync("/api/admin/catalog/import"))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(PermissionNodes.Content.MANAGE)]
    [InlineData(PermissionNodes.Admin.CONTENT_VIEW)]
    public async Task Adding_the_missing_currencies_takes_what_adding_one_on_the_content_page_does(
        string missing
    )
    {
        _holds = node => node != missing;
        await _server.StartAsync(Ct);

        (await SendAsync("/api/admin/catalog/import", addMissingCurrencies: true))
            .StatusCode.Should()
            .Be(HttpStatusCode.Forbidden);

        // Let through, a capture with no index is refused for what it is.
        (await SendAsync("/api/admin/catalog/import"))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        (await SendAsync("/api/admin/catalog/import/preview", addMissingCurrencies: true))
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_capture_larger_than_a_request_may_otherwise_be_is_read()
    {
        await _server.StartAsync(Ct);

        // Past the 30 MB the server takes of any other request; read, it has no index.
        var body =
            $"{{\"capture\":{{\"padding\":\"{new string('a', 31 * 1024 * 1024)}\"}},\"removeUnknownPages\":false}}";
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"http://127.0.0.1:{_port}/api/admin/catalog/import/preview"
        )
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new("Bearer", "a-session");

        var plan = await _client.SendAsync(request, Ct);

        plan.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonDocument
            .Parse(await plan.Content.ReadAsStringAsync(Ct))
            .RootElement.GetProperty("message")
            .GetString()
            .Should()
            .Contain("neither the normal catalogue's index");
    }

    private async Task<HttpResponseMessage> SendAsync(
        string path,
        bool addMissingCurrencies = false
    )
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{_port}{path}")
        {
            Content = JsonContent.Create(
                new
                {
                    capture = new { },
                    removeUnknownPages = false,
                    addMissingCurrencies,
                }
            ),
        };

        request.Headers.Authorization = new("Bearer", "a-session");

        return await _client.SendAsync(request, Ct);
    }
}
