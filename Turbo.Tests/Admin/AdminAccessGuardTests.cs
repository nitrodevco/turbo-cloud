using System.Net.Http;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Admin.Api;
using Turbo.Admin.Configuration;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// Every admin route says who may call it, as every packet handler that needs a permission
/// carries <c>[RequiresPermission]</c> (<c>PermissionGateTests</c>): its group's or its own
/// <see cref="AdminAccess"/>, or a note saying why the panel alone is enough. Each route used to
/// check in its handler, and a route whose author forgot was open to anyone with
/// <c>admin.panel</c>; a change (anything but a GET) also has to say what changing needs.
/// </summary>
public sealed class AdminAccessGuardTests : IAsyncDisposable
{
    private readonly IHostedService _server;
    private readonly int _port = TestPorts.Free();

    public AdminAccessGuardTests()
    {
        (_server, _, _) = AdminApiServerTests.Build(
            $"http://127.0.0.1:{_port}",
            new Fakes(),
            NullLoggerFactory.Instance
        );
    }

    public async ValueTask DisposeAsync() => await _server.StopAsync(CancellationToken.None);

    [Fact]
    public async Task Every_route_behind_the_session_declares_who_may_call_it()
    {
        var routes = await RoutesAsync();

        routes.Should().HaveCountGreaterThan(300, "the panel's routes were all found");
        string.Join(
                ", ",
                routes
                    .Where(x => !x.Notes.Any(n => n.Kind == AdminAccessNoteKind.PanelOnly))
                    .Where(x => !x.Access.Any(a => !a.ChangesOnly))
                    .Select(x => x.Name)
            )
            .Should()
            .BeEmpty("a route needs a node to be seen, or says the panel alone is enough");
    }

    [Fact]
    public async Task Every_route_that_changes_something_declares_what_changing_needs()
    {
        var routes = await RoutesAsync();

        string.Join(
                ", ",
                routes
                    .Where(x => x.Changes)
                    .Where(x => x.Notes.Count == 0)
                    .Where(x => !x.Access.Any(a => a.ChangesOnly || a.OnRoute))
                    .Select(x => x.Name)
            )
            .Should()
            .BeEmpty(
                "a change needs its group's RequirePermissionToChange, a node of its own, or a note on why it needs no more"
            );
    }

    [Fact]
    public async Task A_note_gives_its_reason_and_a_panel_only_route_asks_for_no_node()
    {
        var routes = await RoutesAsync();

        string.Join(
                ", ",
                routes
                    .Where(x => x.Notes.Any(n => string.IsNullOrWhiteSpace(n.Reason)))
                    .Select(x => x.Name)
            )
            .Should()
            .BeEmpty();
        string.Join(
                ", ",
                routes
                    .Where(x => x.Notes.Any(n => n.Kind == AdminAccessNoteKind.PanelOnly))
                    .Where(x => x.Access.Count > 0)
                    .Select(x => x.Name)
            )
            .Should()
            .BeEmpty();
    }

    /// <summary>
    /// A panel on an address of its own asks the browser's question before each change, and the
    /// answer lists the methods it may use. PATCH was not on it, so renaming a picture in the
    /// media library, and a plugin's PATCH route, failed there and nowhere else.
    /// </summary>
    [Fact]
    public async Task Every_method_a_route_answers_may_be_called_from_the_panels_address()
    {
        var routes = await RoutesAsync();
        using var client = new HttpClient();
        var refused = new List<string>();

        foreach (var method in routes.Select(x => x.Method).Distinct())
        {
            // Any route of that method without a parameter to fill in.
            var path = routes.First(x => x.Method == method && !x.Path.Contains('{')).Path;
            using var question = new HttpRequestMessage(
                HttpMethod.Options,
                $"http://127.0.0.1:{_port}/{path.TrimStart('/')}"
            );

            question.Headers.Add("Origin", new AdminConfig().PanelUrl);
            question.Headers.Add("Access-Control-Request-Method", method);

            using var answer = await client.SendAsync(
                question,
                TestContext.Current.CancellationToken
            );

            if (
                !answer.Headers.TryGetValues("Access-Control-Allow-Methods", out var allowed)
                || !string.Join(',', allowed)
                    .Split(',', StringSplitOptions.TrimEntries)
                    .Contains(method)
            )
                refused.Add($"{method} {path}");
        }

        routes.Select(x => x.Method).Should().Contain("PATCH", "the media library edits with it");
        refused.Should().BeEmpty();
    }

    private sealed record Route(
        string Method,
        string Path,
        bool Changes,
        IReadOnlyList<AdminAccess> Access,
        IReadOnlyList<AdminAccessNote> Notes
    )
    {
        public string Name => $"{Method} {Path}";
    }

    private async Task<List<Route>> RoutesAsync()
    {
        await _server.StartAsync(TestContext.Current.CancellationToken);

        return
        [
            .. ((Turbo.WebApi.WebApiHost)_server)
                .Endpoints.Where(x => x.Metadata.GetMetadata<AdminSessionRequired>() is not null)
                .SelectMany(x =>
                    (x.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["ANY"]).Select(
                        method => new Route(
                            method,
                            x.RoutePattern.RawText ?? string.Empty,
                            !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method),
                            x.Metadata.GetOrderedMetadata<AdminAccess>(),
                            x.Metadata.GetOrderedMetadata<AdminAccessNote>()
                        )
                    )
                ),
        ];
    }
}
