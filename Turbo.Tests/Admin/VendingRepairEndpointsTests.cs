using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players.Permissions;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

public sealed class VendingRepairEndpointsTests : IAsyncDisposable
{
    private readonly Fakes _fakes = new();
    private readonly HttpClient _client = new();
    private readonly IHostedService _server;
    private readonly int _port = TestPorts.Free();
    private bool _canView = true;
    private bool _canManage = true;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public VendingRepairEndpointsTests()
    {
        _fakes.Handlers["GetSessionAsync"] = _ =>
            Task.FromResult<AdminSessionSnapshot?>(
                new AdminSessionSnapshot
                {
                    PlayerId = 1,
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                }
            );
        _fakes.Handlers["HasAsync"] = call =>
            Task.FromResult(
                (string)call.Args[0]! switch
                {
                    PermissionNodes.Admin.GAMEDATA_VIEW => _canView,
                    PermissionNodes.Gamedata.MANAGE => _canManage,
                    _ => true,
                }
            );
        _fakes.Handlers["PreviewVendingRepairAsync"] = _ =>
            Task.FromResult(
                new VendingRepairPreviewSnapshot
                {
                    Items =
                    [
                        new VendingRepairItemSnapshot
                        {
                            Id = 42,
                            ClassName = "fridge",
                            Version = "expected-version",
                            Before = "{}",
                            After = "{\"logic\":\"vending_machine\"}",
                            HandItems = [3, 4, 5, 6],
                            Animates = true,
                            CurrentUsagePolicy = 0,
                            DefaultUsagePolicy = 2,
                        },
                    ],
                    Total = 1,
                    Page = 0,
                    PageSize = 60,
                }
            );
        (_server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{_port}",
            _fakes,
            NullLoggerFactory.Instance
        );
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Preview_is_readable_without_manage_but_applying_requires_manage()
    {
        await _server.StartAsync(Ct);
        _canManage = false;
        using var preview = await PreviewAsync();
        preview.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await preview.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("items")[0]
            .GetProperty("version")
            .GetString()
            .Should()
            .Be("expected-version");
        var asked = _fakes
            .Log.On<IGamedataFurnitureService>()
            .Single(x => x.Method == "PreviewVendingRepairAsync");
        ((IReadOnlyCollection<int>)asked.Args[0]!).Should().Equal(42, 43);
        asked.Args[1].Should().Be(1);
        using var denied = await RepairAsync();
        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _fakes
            .Log.On<IGamedataFurnitureService>()
            .Should()
            .NotContain(x => x.Method == "RepairVendingAsync");
    }

    [Fact]
    public async Task Both_routes_require_view_permission()
    {
        await _server.StartAsync(Ct);
        _canView = false;
        using var preview = await PreviewAsync();
        using var repair = await RepairAsync();
        preview.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        repair.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.BadRequest)]
    [InlineData(true, HttpStatusCode.Conflict)]
    public async Task Invalid_and_stale_selections_have_distinct_responses(
        bool stale,
        HttpStatusCode expected
    )
    {
        await _server.StartAsync(Ct);
        _fakes.Handlers["RepairVendingAsync"] = _ =>
            stale
                ? throw new VendingRepairConflictException("Refresh this preview.")
                : throw new ArgumentException("Invalid selection.");
        using var response = await RepairAsync();
        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task Apply_passes_expected_versions_and_explicit_access_selection()
    {
        await _server.StartAsync(Ct);
        using var response = await RepairAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var call = _fakes
            .Log.On<IGamedataFurnitureService>()
            .Single(x => x.Method == "RepairVendingAsync");
        var item = ((IReadOnlyCollection<VendingRepairSelectionSnapshot>)call.Args[0]!).Single();
        item.Id.Should().Be(42);
        item.Version.Should().Be("expected-version");
        item.UseDefaultUsagePolicy.Should().BeTrue();
    }

    private Task<HttpResponseMessage> PreviewAsync() =>
        PostAsync("vending-repair/preview", new { ids = new[] { 42, 43 }, page = 1 });

    private Task<HttpResponseMessage> RepairAsync() =>
        PostAsync(
            "vending-repair",
            new
            {
                items = new[]
                {
                    new
                    {
                        id = 42,
                        version = "expected-version",
                        useDefaultUsagePolicy = true,
                    },
                },
            }
        );

    private async Task<HttpResponseMessage> PostAsync(string route, object body)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"http://127.0.0.1:{_port}/api/admin/gamedata/furniture/{route}"
        );
        request.Headers.Authorization = new("Bearer", "fixture-session");
        request.Content = JsonContent.Create(body);

        return await _client.SendAsync(request, Ct);
    }
}
